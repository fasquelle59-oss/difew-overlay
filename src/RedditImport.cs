using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vigie;

internal sealed record RedditAccess(string ClientId, string Secret, string Refresh, string UserAgent)
{
    private const string Credentials = "veille-reddit-acces.json";
    internal bool IsValid => ClientId is { Length: >= 1 and <= 200 } && Secret is { Length: <= 500 } &&
        Refresh is { Length: >= 1 and <= 1800 } && UserAgent is { Length: >= 8 and <= 200 } &&
        new[] { ClientId, Secret, Refresh, UserAgent }.All(text => text.All(c => c is >= ' ' and <= '~'));

    internal static RedditAccess? Read(Storage storage)
    {
        var env = new RedditAccess(Env("CLIENT_ID"), Env("CLIENT_SECRET"), Env("REFRESH_TOKEN"), Env("USER_AGENT"));
        if (env.IsValid) return env;
        var encrypted = storage.Read<string?>(Credentials, null);
        if (encrypted is null) return null;
        try
        {
            var stored = JsonSerializer.Deserialize<RedditAccess>(CommunityVault.Unprotect(encrypted));
            return stored?.IsValid == true ? stored : null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or System.ComponentModel.Win32Exception) { return null; }

        static string Env(string key) => Environment.GetEnvironmentVariable($"DIFEW_REDDIT_{key}")?.Trim() ?? "";
    }

    internal void Save(Storage storage)
    {
        if (!IsValid) throw new FormatException("Renseigne l’identifiant, le jeton de renouvellement et l’agent Reddit de ton application approuvée.");
        storage.Write(Credentials, CommunityVault.Protect(JsonSerializer.Serialize(this)));
    }

    internal static void Clear(Storage storage) => storage.Write<string?>(Credentials, null);
}

internal sealed partial class MetaWatch
{
    private const string RedditExcerptCache = "veille-reddit-extraits.json";
    private WatchedMeta redditManual = storage.Read(RedditExcerptCache, new WatchedMeta(default, null, "", []));
    private readonly SemaphoreSlim redditRefresh = new(1, 1);

    internal async Task RefreshReddit(DateTimeOffset now, CancellationToken token, bool force = false)
    {
        if (force) await redditRefresh.WaitAsync(token);
        else if (Reddit.Attempted > now.AddHours(-6) || !await redditRefresh.WaitAsync(0, token)) return;
        try
        {
            var access = RedditAccess.Read(storage);
            if (access is null)
            {
                Reddit = new(now, null, "Accès OAuth Reddit approuvé requis", []);
                return;
            }
            Reddit = await FetchReddit(access, now, token);
        }
        finally { redditRefresh.Release(); }
    }

    internal async Task<WatchedMeta> FetchReddit(RedditAccess access, DateTimeOffset now, CancellationToken token)
    {
        if (!access.IsValid) return new(now, null, "Accès Reddit incomplet", []);
        try
        {
            using var auth = new HttpRequestMessage(HttpMethod.Post, "https://www.reddit.com/api/v1/access_token");
            auth.Headers.TryAddWithoutValidation("User-Agent", access.UserAgent);
            auth.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{access.ClientId}:{access.Secret}")));
            auth.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token", ["refresh_token"] = access.Refresh
            });
            using var reply = await client.SendAsync(auth, token);
            if (!reply.IsSuccessStatusCode) return new(now, null, Status(reply.StatusCode), []);
            using var grant = JsonDocument.Parse(await reply.Content.ReadAsStringAsync(token));
            if (grant.RootElement.ValueKind != JsonValueKind.Object ||
                !grant.RootElement.TryGetProperty("access_token", out var value) || value.ValueKind != JsonValueKind.String ||
                string.IsNullOrEmpty(value.GetString())) return new(now, null, "Jeton Reddit refusé ou expiré", []);
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://oauth.reddit.com/r/BobsTavern/new?limit=30&raw_json=1");
            request.Headers.TryAddWithoutValidation("User-Agent", access.UserAgent);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value.GetString());
            using var response = await client.SendAsync(request, token);
            if (!response.IsSuccessStatusCode) return new(now, null, Status(response.StatusCode), []);
            var records = ReadReddit(await response.Content.ReadAsStringAsync(token), now, catalog);
            return new(now, now, $"{records.Length} discussion(s) lue(s) via Reddit", records);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or FormatException ||
            ex is OperationCanceledException && !token.IsCancellationRequested)
        {
            return new(now, null, "Flux Reddit inaccessible ou réponse invalide", []);
        }

        static string Status(HttpStatusCode code) => code switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => $"Reddit · accès refusé ({(int)code})",
            HttpStatusCode.TooManyRequests => "Reddit · limite de requêtes (429)",
            _ => $"Flux Reddit indisponible ({(int)code})"
        };
    }

    internal StrategyEvidence ImportRedditExcerpt(string address, string title, string excerpt, DateTimeOffset now)
    {
        if (!StrategyLibrary.PublicLink(address.Trim(), out var link) || link.IdnHost is not ("reddit.com" or "www.reddit.com") ||
            (RedditPostPath().Match(link.AbsolutePath) is not { Success: true } match))
            throw new FormatException("Colle le lien complet d’une discussion Reddit sur les Champs de bataille.");
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(excerpt) || title.Length > 200 || excerpt.Length > 2000)
            throw new FormatException("Renseigne un titre et un extrait de 2 000 caractères maximum.");
        string subreddit = match.Groups["sub"].Value.ToLowerInvariant();
        if (subreddit == "bobstavern") subreddit = "BobsTavern";
        if (subreddit == "battlegroundshs") subreddit = "BattlegroundsHS";
        string url = $"https://www.reddit.com/r/{subreddit}/comments/{match.Groups["id"].Value}/";
        var current = Reference(title, $"{title}\n{excerpt}", "Reddit · extrait importé", url, now, "reddit-extrait", catalog) with
        {
            Summary = "Piste tirée d’un extrait importé. La date de publication reste à vérifier."
        };
        var records = new[] { current }.Concat(redditManual.Records.Where(row => row.Url != url &&
            row.Published >= now.AddDays(-7))).Take(20).ToArray();
        var updated = new WatchedMeta(now, now, $"{records.Length} extrait(s) importé(s)", records);
        storage.Write(RedditExcerptCache, updated);
        redditManual = updated;
        return current;
    }

    internal string RedditImportStatus(DateTimeOffset now)
    {
        int recent = redditManual.Records.Count(row => row.Published >= now.AddDays(-7));
        return recent == 0 ? "" : $" · {recent} extrait(s) importé(s)";
    }
    internal DateTimeOffset RedditImportRevision => redditManual.Attempted;

    [GeneratedRegex(@"\A/r/(?<sub>BobsTavern|BattlegroundsHS|hearthstone)/comments/(?<id>[a-z0-9]{5,12})(?:/[^/]*)?/?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RedditPostPath();
}
