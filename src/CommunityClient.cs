using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Vigie;

internal sealed record CommunitySnapshot(int Round, int Tier, int Gold, int Life, string[] Board, string[] Offers);
internal sealed record CommunityDecision(int Order, int Round, string Action, string? Target, int? Tier, int? Gold,
    int? Life, string[] Board, string[] Offers, string[] Hand);
internal sealed record CommunityGame(Guid Id, string Patch, string Mode, long PlayedAt, string Hero, int Place,
    CommunitySnapshot[]? Snapshots, CommunityDecision[]? Decisions = null);
internal sealed record CommunityIdentity(string Endpoint, string ProtectedToken, int RetentionDays);
internal sealed record CommunityRegistration(string Token, int RetentionDays);
internal sealed record CommunityAcceptance(bool Accepted, bool Duplicate);
internal sealed record CommunityDeletion(bool Removed);
internal sealed record CommunityHeroStats(string Hero, int Samples, int Contributors, double AveragePlace,
    double FirstPlace, double? TopFour, double? TopTwo);
internal sealed record CommunityStats(string Patch, string Mode, int MinContributors, CommunityHeroStats[] Rows,
    DateTimeOffset? ObservedFrom = null, DateTimeOffset? ObservedTo = null);

internal static partial class CommunityDraft
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    [GeneratedRegex(@"\A[0-9]{2,3}\.[0-9]{1,3}(?:\.[0-9]{1,3})?(?:\.[0-9]{3,8})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PatchFormat();
    [GeneratedRegex(@"\A(?:BG|TB_Bacon)[A-Za-z0-9_]{2,54}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CardFormat();

    public static CommunityGame Build(Partie game, Replay replay, string patch, string token, bool includeSnapshots, DateTimeOffset now)
    {
        var mode = game.Mode switch { "Solo" => "solo", "Duo" => "duo", _ => "" };
        if (mode.Length == 0 || game.Place < 1 || game.Place > (mode == "solo" ? 8 : 4))
            throw new FormatException("Le mode et le classement doivent être confirmés dans le journal.");
        if (game.Source is not { Length: 64 } source || source != replay.Id || !source.All(Uri.IsHexDigit) ||
            replay.HeroId is not string hero || !ValidCard(hero))
            throw new FormatException("Relisez les journaux de cette partie pour retrouver l’identifiant du héros.");
        ValidatePatch(patch);
        var time = new DateTimeOffset(game.Date).ToUnixTimeMilliseconds();
        time -= time % 3_600_000;
        if (time < now.AddDays(-60).ToUnixTimeMilliseconds() || time > now.AddHours(1).ToUnixTimeMilliseconds())
            throw new FormatException("Le serveur accepte les parties des 60 derniers jours.");
        if (!CommunityClient.ValidToken(token)) throw new FormatException("Identité communautaire illisible.");
        byte[] key = Encoding.ASCII.GetBytes(token);
        Guid id;
        try { id = new Guid(HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(source)).AsSpan(0, 16)); }
        finally { CryptographicOperations.ZeroMemory(key); }
        var draft = new CommunityGame(id, patch, mode, time, hero, game.Place, null);
        if (!includeSnapshots) return draft;
        var snapshots = replay.Timeline
            .Where(moment => moment is { Phase: "Recrutement", Round: >= 1 and <= 60, Level: >= 1 and <= 7,
                Gold: >= 0 and <= 100, Life: >= 0 and <= 1000 })
            .Where(moment => ValidCards(moment.Board.Select(c => c.Id)) && ValidCards(moment.Shop.Select(c => c.Id)))
            .GroupBy(moment => moment.Round).Select(group => group.Last()).OrderBy(moment => moment.Round).Take(40)
            .Select(moment => new CommunitySnapshot(moment.Round, moment.Level!.Value, moment.Gold!.Value,
                moment.Life!.Value, moment.Board.Select(c => c.Id).ToArray(), moment.Shop.Select(c => c.Id).ToArray()));
        int remaining = 32_000 - JsonSerializer.SerializeToUtf8Bytes(draft, Json).Length - 64;
        var packedRounds = Pack(snapshots, ref remaining);
        var packedDecisions = Pack(OrderedDecisions(replay.Decisions ?? []).Take(120), ref remaining);
        return draft with { Snapshots = packedRounds, Decisions = packedDecisions };
    }

    public static string Preview(CommunityGame game) => JsonSerializer.Serialize(game, new JsonSerializerOptions(Json) { WriteIndented = true });

    public static void ValidatePatch(string patch)
    {
        if (!PatchFormat().IsMatch(patch)) throw new FormatException("Renseignez le patch du jeu, par exemple 37.2.0.");
    }

    public static bool ValidCard(string? id) => id is not null && CardFormat().IsMatch(id);

    private static bool ValidCards(IEnumerable<string> cards) => cards.Count() <= 10 && cards.All(ValidCard);

    private static CommunityDecision? MakeDecision(ShopDecision decision, int order)
    {
        string? kind = decision.Action switch
        {
            "Achat" => "buy", "Achat de sort" => "buySpell", "Vente" => "sell", "Actualisation" => "roll",
            "Bascule du gel" => "freezeToggle", "Montée de taverne" => "upgrade", _ => null
        };
        if (kind is null || order > 1000 || decision.Round is < 1 or > 60 || decision.Gold is < 0 or > 100 ||
            decision.Life is < 0 or > 1000 || decision.Tier is < 1 or > 7 || decision.Target is not null && !ValidCard(decision.Target) ||
            !ValidCards(decision.Board) || !ValidCards(decision.Shop) || !ValidCards(decision.Hand)) return null;
        return new(order, decision.Round, kind, decision.Target, decision.Tier, decision.Gold, decision.Life,
            decision.Board, decision.Shop, decision.Hand);
    }

    private static IEnumerable<CommunityDecision> OrderedDecisions(ShopDecision[] decisions)
    {
        int lastRound = 1;
        for (int i = 0; i < decisions.Length && i < 1000; i++)
        {
            if (MakeDecision(decisions[i], i + 1) is not { } entry || entry.Round < lastRound) continue;
            lastRound = entry.Round;
            yield return entry;
        }
    }

    private static T[]? Pack<T>(IEnumerable<T> items, ref int remaining)
    {
        var packed = new List<T>();
        foreach (var item in items)
        {
            int size = JsonSerializer.SerializeToUtf8Bytes(item, Json).Length + 1;
            if (size > remaining) break;
            remaining -= size;
            packed.Add(item);
        }
        return packed.Count > 0 ? [.. packed] : null;
    }
}

internal sealed partial class CommunityClient
{
    private static readonly HttpClient Default = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false
    }) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 512 * 1024 };

    private readonly HttpClient http;
    public CommunityClient(HttpClient? http = null) => this.http = http ?? Default;

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{43}\z", RegexOptions.CultureInvariant)]
    private static partial Regex TokenFormat();

    public static Uri Endpoint(string input)
    {
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var address) || address.UserInfo.Length > 0 ||
            address.Query.Length > 0 || address.Fragment.Length > 0 ||
            !(address.Scheme == "https" || address.Scheme == "http" && address.IsLoopback))
            throw new FormatException("Indiquez l’adresse HTTPS du serveur, ou une adresse HTTP sur cet ordinateur.");
        return new Uri(address.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
    }

    public async Task<CommunityRegistration> Register(Uri endpoint)
    {
        var registration = await Send<CommunityRegistration>(endpoint, HttpMethod.Post, "v1/identity");
        if (!ValidToken(registration.Token) || registration.RetentionDays is < 1 or > 365)
            throw new InvalidOperationException("Réponse inattendue du serveur communautaire.");
        return registration;
    }

    public async Task<CommunityAcceptance> Submit(Uri endpoint, string token, CommunityGame game)
    {
        using var content = JsonContent.Create(game, options: CommunityDraft.Json);
        var response = await Send<CommunityAcceptance>(endpoint, HttpMethod.Post, "v1/games", token, content);
        if (!response.Accepted && !response.Duplicate)
            throw new InvalidOperationException("Le serveur n’a pas confirmé le dépôt de la partie.");
        return response;
    }

    public async Task Delete(Uri endpoint, string token)
    {
        var response = await Send<CommunityDeletion>(endpoint, HttpMethod.Delete, "v1/identity", token);
        if (!response.Removed) throw new InvalidOperationException("Le serveur n’a pas confirmé la suppression.");
    }

    public async Task<CommunityStats> Stats(Uri endpoint, string patch, string mode)
    {
        CommunityDraft.ValidatePatch(patch);
        if (mode is not ("solo" or "duo")) throw new FormatException("Choisissez le mode Solo ou Duos.");
        var stats = await Send<CommunityStats>(endpoint, HttpMethod.Get, $"v1/stats?patch={patch}&mode={mode}");
        if (stats.Patch != patch || stats.Mode != mode || stats.MinContributors is < 1 or > 1000 || stats.Rows is null ||
            (stats.ObservedFrom is null) != (stats.ObservedTo is null) || stats.ObservedFrom > stats.ObservedTo ||
            stats.Rows.Any(row => row is null || !CommunityDraft.ValidCard(row.Hero) || row.Contributors < stats.MinContributors ||
                row.Samples < row.Contributors || row.AveragePlace < 1 || row.AveragePlace > (mode == "solo" ? 8 : 4) ||
                row.FirstPlace is < 0 or > 1 || row.TopFour is < 0 or > 1 || row.TopTwo is < 0 or > 1))
            throw new InvalidOperationException("Les agrégats transmis par le serveur sont invalides.");
        return stats;
    }

    public async Task<CommunityAnalysis> Analysis(Uri endpoint, string patch, string mode, int round)
    {
        CommunityDraft.ValidatePatch(patch);
        if (mode is not ("solo" or "duo") || round is < 1 or > 60)
            throw new FormatException("Choisissez le mode et un tour de 1 à 60.");
        var result = await Send<CommunityAnalysis>(endpoint, HttpMethod.Get, $"v1/analysis?patch={patch}&mode={mode}&round={round}");
        if (!result.IsValid(patch, mode, round)) throw new InvalidOperationException("L’analyse reçue contient des données invalides.");
        return result;
    }

    public static bool ValidToken(string? token) => token is not null && TokenFormat().IsMatch(token);

    private async Task<T> Send<T>(Uri endpoint, HttpMethod method, string path, string? token = null, HttpContent? payload = null)
        where T : class
    {
        using var request = new HttpRequestMessage(method, new Uri(Endpoint(endpoint.AbsoluteUri), path)) { Content = payload };
        if (token is not null)
        {
            if (!ValidToken(token)) throw new InvalidOperationException("Identité communautaire illisible.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Le serveur ne reconnaît plus cette identité.",
                HttpStatusCode.TooManyRequests => "Le serveur a atteint sa limite de requêtes. Réessayez plus tard.",
                HttpStatusCode.UnprocessableEntity => "Le serveur a refusé les données de cette partie.",
                _ => $"Le serveur a répondu avec le code {(int)response.StatusCode}."
            });
        return await response.Content.ReadFromJsonAsync<T>() ??
            throw new InvalidOperationException("Réponse vide du serveur communautaire.");
    }
}
