using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Vigie;

internal sealed record WatchedMeta(DateTimeOffset Attempted, DateTimeOffset? Updated, string Status, StrategyEvidence[] Records);

internal sealed partial class MetaWatch(Storage storage, Catalog? catalog = null, HttpClient? transport = null)
{
    private const string YoutubeCache = "veille-youtube.json";
    private static readonly (string Id, string Name)[] VideoChannels =
        [("UCK3rJ7OXrXZIcnw-xYrSXOg", "JeefHS"), ("UCb1UDLJOk4n7qZa-Y0z7Yig", "Shadybunny"), ("UCAmCO0WOtAG4sGxd61JTnGA", "Sevel")];
    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 700_000 };
    private readonly HttpClient client = transport ?? Http;
    internal WatchedMeta Youtube { get; private set; } = storage.Read(YoutubeCache, new WatchedMeta(default, null, "En attente", []));
    internal WatchedMeta Reddit { get; private set; } = new(default, null, "En attente", []);
    private bool busy;

    internal IEnumerable<StrategyEvidence> Records(DateTimeOffset now) =>
        Youtube.Records.Where(row => row.Published >= now.AddDays(-30))
            .Concat(Reddit.Updated > now.AddHours(-6) ? Reddit.Records : [])
            .Concat(redditManual.Records.Where(row => row.Published >= now.AddDays(-7)));

    internal async Task Refresh(DateTimeOffset now, CancellationToken token, bool force = false)
    {
        if (busy) return;
        busy = true;
        try { await Task.WhenAll(RefreshYoutube(), RefreshReddit(now, token, force), RefreshBattleBytes(now, token, force)); }
        finally { busy = false; }

        async Task RefreshYoutube()
        {
            if (!force && Youtube.Attempted > now.AddHours(-6)) return;
            var watched = await Task.WhenAll(VideoChannels.Select(async channel =>
            {
                try
                {
                    string payload = await client.GetStringAsync($"https://www.youtube.com/feeds/videos.xml?channel_id={channel.Id}", token);
                    var records = ReadYoutube(payload, channel.Id, now, channel.Name, catalog);
                    if (records.Length > 0) return records;
                    payload = await client.GetStringAsync($"https://www.youtube.com/xml/feeds/videos.xml?channel_id={channel.Id}", token);
                    return ReadYoutube(payload, channel.Id, now, channel.Name, catalog);
                }
                catch (Exception ex) when (ex is HttpRequestException or XmlException ||
                    ex is OperationCanceledException && !token.IsCancellationRequested)
                {
                    return null;
                }
            }));
            var records = watched.SelectMany((feed, index) => feed ??
                Youtube.Records.Where(row => row.Publisher == VideoChannels[index].Name + " · YouTube" &&
                    row.Published >= now.AddDays(-30)).ToArray()).DistinctBy(row => row.Url)
                .OrderByDescending(row => row.Published).ToArray();
            int reachable = watched.Count(feed => feed is not null);
            Youtube = new(now, reachable > 0 ? now : Youtube.Updated,
                reachable == 0 ? "Flux indisponibles · dernier cache utilisé" : $"{records.Length} vidéo(s) · {reachable}/{VideoChannels.Length} flux lus", records);
            try { storage.Write(YoutubeCache, Youtube); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static StrategyEvidence[] ReadYoutube(string payload, string channel, DateTimeOffset now, string author = "JeefHS", Catalog? catalog = null)
    {
        using var reader = XmlReader.Create(new StringReader(payload), new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 700_000 });
        var feed = XDocument.Load(reader);
        XNamespace atom = "http://www.w3.org/2005/Atom";
        XNamespace yt = "http://www.youtube.com/xml/schemas/2015";
        XNamespace media = "http://search.yahoo.com/mrss/";
        var records = new List<StrategyEvidence>();
        foreach (var video in (feed.Root?.Elements(atom + "entry") ?? []).Take(20))
        {
            string? id = (string?)video.Element(yt + "videoId");
            string? title = (string?)video.Element(atom + "title");
            if ((string?)video.Element(yt + "channelId") != channel || id is not { Length: 11 } ||
                !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') || string.IsNullOrWhiteSpace(title) ||
                !DateTimeOffset.TryParse((string?)video.Element(atom + "published"), CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date) || date < now.AddDays(-30) || date > now.AddDays(1)) continue;
            var description = (string?)video.Element(media + "group")?.Element(media + "description") ?? "";
            records.Add(Reference(title, $"{title}\n{description}", author + " · YouTube",
                $"https://www.youtube.com/watch?v={id}", date, "youtube-" + channel, catalog));
        }
        return records.DistinctBy(row => row.Url).ToArray();
    }

    internal static StrategyEvidence[] ReadReddit(string payload, DateTimeOffset now, Catalog? catalog = null)
    {
        using var doc = JsonDocument.Parse(payload);
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("children", out var posts) || posts.ValueKind != JsonValueKind.Array) throw new JsonException();
        var records = new List<StrategyEvidence>();
        foreach (var entry in posts.EnumerateArray().Take(30))
        {
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("data", out var post) || post.ValueKind != JsonValueKind.Object ||
                Read(post, "subreddit") != "BobsTavern" ||
                !post.TryGetProperty("created_utc", out var time) || time.ValueKind != JsonValueKind.Number ||
                !time.TryGetDouble(out double unix) || unix < 0 || unix > now.AddDays(1).ToUnixTimeSeconds() ||
                Read(post, "id") is not { Length: >= 5 and <= 12 } id || !id.All(char.IsAsciiLetterOrDigit) ||
                Read(post, "title") is not { Length: > 0 } title ||
                Read(post, "author") is "[deleted]" || Read(post, "selftext") is "[removed]" or "[deleted]") continue;
            var date = DateTimeOffset.FromUnixTimeSeconds((long)unix);
            if (date < now.AddDays(-7)) continue;
            string body = Read(post, "selftext") ?? "";
            records.Add(Reference(title, $"{title}\n{body}", "r/BobsTavern · Reddit", $"https://www.reddit.com/r/BobsTavern/comments/{id}/",
                date, "reddit-bobstavern", catalog));
        }
        return records.DistinctBy(row => row.Url).ToArray();

        static string? Read(JsonElement value, string name) =>
            value.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
    }

    private static StrategyEvidence Reference(string title, string metadata, string publisher,
        string url, DateTimeOffset date, string dataset, Catalog? catalog)
    {
        var match = MentionedPatch().Match(metadata[..Math.Min(metadata.Length, 3000)]);
        string? patch = match.Success ? StrategyLibrary.Patch(match.Groups[1].Value) : null;
        var key = Catalog.SearchKey(title);
        var kind = key.Contains("CURVE") || key.Contains("LEVEL") ? KnowledgeKind.Montee :
            key.Contains("COMP") || key.Contains("BUILD") || key.Contains("COMBO") ? KnowledgeKind.Compositions : KnowledgeKind.Ressource;
        string text = string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0) text = "Publication";
        return new(kind, text[..Math.Min(100, text.Length)],
            "Piste à vérifier · publication détectée automatiquement. Aucun résultat de partie déduit.",
            EvidenceOrigin.Reference, publisher, url, patch, date, dataset, Cards: catalog is null ? null : MetaCards.Mentions(metadata, catalog));
    }

    [GeneratedRegex(@"\b(?:patch|mise à jour)\s*[:v ]*([0-9]{2,3}\.[0-9]{1,3}(?:\.[0-9]{1,3})?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MentionedPatch();
}
