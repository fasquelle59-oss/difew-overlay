using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Vigie;

internal enum KnowledgeKind
{
    Regle, Catalogue, Heros, Compositions, Essentiels, Secondaires, PlateauFinal, Transition, Economie,
    Montee, Synergie, Contre, Classement, StrategieHeros, Ressource
}

internal enum EvidenceOrigin { Editeur, Donnees, Auteur, Reference }
internal enum EvidenceStatus { Compatible, AutrePatch, Archive, SansPatch, CarteAbsente }

internal sealed record StrategyEvidence(KnowledgeKind Kind, string Subject, string Summary, EvidenceOrigin Origin,
    string Publisher, string Url, string? Patch, DateTimeOffset? Published, string Dataset, string Mode = "tous",
    string[]? Cards = null, int? Sample = null, int? Contributors = null, double? Value = null, string? Licence = null);
internal sealed record StrategyFeed(int Schema, string Licence, StrategyEvidence[] Records);
internal sealed record GuideSubscription(string Url, DateTimeOffset? Checked = null, DateTimeOffset? Success = null,
    StrategyEvidence[]? Records = null, string Status = "En attente de la première lecture.");
internal sealed record StrategySource(string Name, string Url, string? Licence, DateTimeOffset Updated);
internal sealed record SourceDiscovery(DateTimeOffset Checked, DateTimeOffset? Success, StrategySource[] Sources, string Status);
internal sealed record StrategyTopic(KnowledgeKind Kind, string Subject, string Mode, string? Patch, EvidenceStatus Status,
    StrategyEvidence[] Evidence, int Datasets, bool Divergent);

internal sealed partial class StrategyLibrary
{
    private static readonly HttpClient Default = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 * 1024 };
    private static readonly Uri DiscoveryEndpoint = new("https://api.github.com/search/repositories?" +
        "q=hearthstone+battlegrounds+in%3Aname%2Cdescription+archived%3Afalse+fork%3Afalse&sort=updated&per_page=20");
    private static readonly JsonSerializerOptions FeedJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private readonly Storage storage;
    private readonly HttpClient client;
    private StrategyEvidence[] imports;
    private GuideSubscription[] subscriptions;
    public SourceDiscovery? Discovery { get; private set; }
    public IReadOnlyList<GuideSubscription> Subscriptions => subscriptions;

    public StrategyLibrary(Storage storage, HttpClient? client = null)
    {
        this.storage = storage;
        this.client = client ?? Default;
        imports = storage.Read<StrategyEvidence[]>("veille-guides.json", []).Where(item => Valid(item, imported: true)).ToArray();
        subscriptions = storage.Read<GuideSubscription[]>("veille-abonnements.json", [])
            .Where(item => item is not null && ValidFeedUrl(item.Url)).DistinctBy(item => item.Url).Take(8).ToArray();
        if (storage.Read<SourceDiscovery?>("veille-sources.json", null) is { Sources: not null } discovery) Discovery = discovery;
    }

    [GeneratedRegex(@"\A(?<major>[0-9]{2,3})\.(?<minor>[0-9]{1,3})(?:\.(?<fix>[0-9]{1,3}))?(?:\.[0-9]{3,8})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PatchFormat();
    [GeneratedRegex(@"\Ahttps://raw\.githubusercontent\.com/[a-zA-Z0-9][a-zA-Z0-9-]{0,38}/[a-zA-Z0-9][a-zA-Z0-9._-]{0,99}/(?:refs/heads/)?[a-zA-Z0-9][a-zA-Z0-9._-]{0,99}/difew-knowledge\.json\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex FeedUrlFormat();

    internal static bool ValidFeedUrl(string? address) => address is { Length: <= 300 } && FeedUrlFormat().IsMatch(address);

    public static string? Patch(string? input)
    {
        if (input is null) return null;
        var match = PatchFormat().Match(input.Trim());
        if (!match.Success) return null;
        return $"{int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture)}." +
            $"{int.Parse(match.Groups["minor"].Value, CultureInfo.InvariantCulture)}." +
            $"{(match.Groups["fix"].Success ? int.Parse(match.Groups["fix"].Value, CultureInfo.InvariantCulture) : 0)}";
    }

    public static bool PublicLink(string? input, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var address) || address.Scheme != "https" ||
            address.UserInfo.Length != 0 || !address.IsDefaultPort || address.HostNameType != UriHostNameType.Dns ||
            !address.IdnHost.Contains('.') || address.IsLoopback || address.IdnHost.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) return false;
        uri = address;
        return true;
    }

    private static string CanonicalLink(string url)
    {
        if (!PublicLink(url, out var address)) return url;
        string path = address.AbsolutePath.TrimEnd('/');
        if (address.IdnHost == "hearthstone.blizzard.com" && address.Segments is [_, _, "news/", var id, ..] &&
            id.TrimEnd('/').All(char.IsAsciiDigit))
            return address.IdnHost + "/news/" + id.TrimEnd('/');
        if (address.IdnHost is "youtube.com" or "www.youtube.com" && address.AbsolutePath == "/watch")
            return "youtube.com/watch?" + (address.Query.Split('&').FirstOrDefault(part => part.TrimStart('?').StartsWith("v=", StringComparison.Ordinal))?.TrimStart('?') ?? address.Query);
        return address.IdnHost.ToLowerInvariant() + path;
    }

    private static bool ValidSource(StrategyEvidence row, bool imported) => PublicLink(row.Url, out _) ||
        !imported && row.Origin == EvidenceOrigin.Donnees && Uri.TryCreate(row.Url, UriKind.Absolute, out var local) &&
        local.IsLoopback && local.Scheme is "http" or "https" && local.UserInfo.Length == 0;

    private static bool Valid(StrategyEvidence? row, bool imported) => row is not null &&
        Enum.IsDefined(row.Kind) && Enum.IsDefined(row.Origin) && (imported ? row.Origin == EvidenceOrigin.Auteur : true) &&
        row.Subject is { Length: >= 1 and <= 100 } && row.Summary is { Length: >= 1 and <= 700 } &&
        row.Publisher is { Length: >= 1 and <= 70 } && row.Dataset is { Length: >= 1 and <= 100 } &&
        row.Url is { Length: <= 400 } && ValidSource(row, imported) &&
        (row.Patch is null || Patch(row.Patch) is not null) && row.Mode is "solo" or "duo" or "tous" &&
        (row.Cards is null || row.Cards.Length <= 14 && row.Cards.All(CommunityDraft.ValidCard)) &&
        (row.Value is null or >= 0 and <= 1) && (row.Sample is null or >= 1 and <= 10_000_000) &&
        (row.Contributors is null || row.Contributors >= 1 && row.Contributors <= row.Sample) &&
        (!imported || row.Published is not null && row.Sample is null && row.Value is null);

    public int Import(string path, DateTimeOffset now)
    {
        var file = new FileInfo(path);
        if (file.Length > 512 * 1024) throw new InvalidDataException("Le fichier dépasse 512 Kio.");
        using var stream = file.OpenRead();
        var incoming = ReadFeed(stream, now, publicFeed: false);
        var next = incoming.Concat(imports).GroupBy(row => (row.Kind, Catalog.SearchKey(row.Subject), row.Mode, row.Patch,
                row.Dataset.ToUpperInvariant(), CanonicalLink(row.Url)))
            .Select(g => g.OrderByDescending(row => row.Published).First())
            .OrderByDescending(row => row.Published).Take(1000).ToArray();
        storage.Write("veille-guides.json", next);
        imports = next;
        return incoming.Length;
    }

    private static StrategyEvidence[] ReadFeed(Stream stream, DateTimeOffset now, bool publicFeed)
    {
        var feed = JsonSerializer.Deserialize<StrategyFeed>(stream, FeedJson);
        if (feed is not { Schema: 1, Records.Length: <= 250 } ||
            !(feed.Licence is "CC0-1.0" or "CC-BY-4.0" or "CC-BY-SA-4.0" || !publicFeed && feed.Licence == "permission-explicite") ||
            feed.Records.Any(row => !Valid(row, imported: true) || row.Published > now.AddDays(1)))
            throw new InvalidDataException("Vérifiez la licence, les dates, les patches et les sources du fichier de guides.");
        return feed.Records.Select(row => row with { Patch = Patch(row.Patch), Licence = feed.Licence }).ToArray();
    }

    public void AddSubscription(string address)
    {
        var url = address.Trim();
        if (!ValidFeedUrl(url)) throw new FormatException("Renseignez le lien Raw GitHub d’un fichier difew-knowledge.json publié sous licence ouverte.");
        if (subscriptions.Any(item => item.Url == url)) return;
        if (subscriptions.Length >= 8) throw new InvalidOperationException("La veille accepte huit flux de guides.");
        SaveSubscriptions([.. subscriptions, new(url)]);
    }

    public void RemoveSubscription(string url) => SaveSubscriptions(subscriptions.Where(item => item.Url != url).ToArray());

    public async Task RefreshSubscriptions(DateTimeOffset now, CancellationToken token, bool force = false)
    {
        var due = subscriptions.Where(item => force || item.Checked is not { } last || last < now.AddHours(-24)).ToArray();
        if (due.Length == 0) return;
        var updated = (await Task.WhenAll(due.Select(Read))).ToDictionary(item => item.Url);
        SaveSubscriptions(subscriptions.Select(item => updated.GetValueOrDefault(item.Url) ?? item).ToArray());

        async Task<GuideSubscription> Read(GuideSubscription item)
        {
            try
            {
                using var response = await client.GetAsync(item.Url, token);
                response.EnsureSuccessStatusCode();
                var payload = await response.Content.ReadAsByteArrayAsync(token);
                if (payload.Length > 512 * 1024) throw new InvalidDataException("Le flux dépasse 512 Kio.");
                using var stream = new MemoryStream(payload, writable: false);
                var records = ReadFeed(stream, now, publicFeed: true);
                return item with { Checked = now, Success = now, Records = records, Status = $"{records.Length} références reçues." };
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException ||
                ex is OperationCanceledException && !token.IsCancellationRequested)
            {
                return item with { Checked = now, Status = "Flux indisponible ou licence non reconnue. Dernière version conservée." };
            }
        }
    }

    private void SaveSubscriptions(GuideSubscription[] next)
    {
        storage.Write("veille-abonnements.json", next);
        subscriptions = next;
    }

    public StrategyTopic[] Topics(string patch, string? mode, DateTimeOffset now, Catalog catalog, IEnumerable<StrategyEvidence>? extra = null)
    {
        string selected = Patch(patch) ?? throw new FormatException("Indiquez le patch, par exemple 37.2.0.");
        var subscribed = subscriptions.SelectMany(item => item.Records ?? []).Where(row => Valid(row, imported: true));
        return StrategyReferences.Published.Concat(imports).Concat(subscribed).Concat(extra ?? []).Where(row => Valid(row, imported: false) &&
                (mode is null || row.Mode == "tous" || row.Mode == mode))
            .GroupBy(row => (row.Kind, Name: Catalog.SearchKey(row.Subject), row.Mode, Patch: Patch(row.Patch)))
            .Select(group =>
            {
                var entries = group.GroupBy(row => CanonicalLink(row.Url), StringComparer.Ordinal)
                    .Select(gr => gr.OrderBy(row => row.Origin).ThenByDescending(row => row.Published).First())
                    .OrderBy(row => row.Origin).ThenByDescending(row => row.Published).ToArray();
                var current = entries[0];
                var status = entries.Select(row => Current(row, selected, now, catalog)).Min();
                var independentlyMeasured = entries.Where(row => status == EvidenceStatus.Compatible &&
                        Current(row, selected, now, catalog) == EvidenceStatus.Compatible && row.Value is not null &&
                        row.Sample is >= 30 && row.Contributors is >= 10)
                    .GroupBy(row => row.Dataset, StringComparer.OrdinalIgnoreCase)
                    .Select(source => source.OrderByDescending(row => row.Published).First().Value!.Value).ToArray();
                bool different = independentlyMeasured.Length > 1 && independentlyMeasured.Max() - independentlyMeasured.Min() >= .12;
                return new StrategyTopic(current.Kind, current.Subject, current.Mode, group.Key.Patch, status, entries,
                    entries.Select(row => row.Dataset).Distinct(StringComparer.OrdinalIgnoreCase).Count(), different);
            }).OrderBy(row => row.Status).ThenBy(row => row.Kind).ThenBy(row => row.Subject).ToArray();
    }

    internal static EvidenceStatus Current(StrategyEvidence row, string active, DateTimeOffset now, Catalog catalog)
    {
        var patch = Patch(row.Patch);
        if (patch is null) return EvidenceStatus.SansPatch;
        if (patch != active) return EvidenceStatus.AutrePatch;
        if (row.Cards?.Any(id => catalog.Find(id) is not { IsCatalog: true }) == true) return EvidenceStatus.CarteAbsente;
        return row is { Origin: EvidenceOrigin.Auteur or EvidenceOrigin.Donnees, Published: { } date } && date < now.AddDays(-30)
            ? EvidenceStatus.Archive : EvidenceStatus.Compatible;
    }

    internal static StrategyEvidence[] CommunityEvidence(CommunityStats stats, DateTimeOffset now, Uri source, Func<string, string> heroName)
    {
        var entries = new List<StrategyEvidence>();
        foreach (var row in stats.Rows)
        {
            Add(row, "Première place", row.FirstPlace);
            if (stats.Mode == "solo" && row.TopFour is double top4) Add(row, "Top 4", top4);
            if (stats.Mode == "duo" && row.TopTwo is double top2) Add(row, "Top 2", top2);
        }
        return [.. entries];

        void Add(CommunityHeroStats row, string goal, double value)
        {
            string hero = heroName(row.Hero);
            entries.Add(new(KnowledgeKind.Classement, $"{hero} · {goal}",
                $"{value:P0} · {row.Samples} parties de {row.Contributors} contributeurs · place moyenne {row.AveragePlace:F2}",
                EvidenceOrigin.Donnees, "Pilote communautaire Difew", source.AbsoluteUri, stats.Patch, now,
                "difew:" + source.Authority, stats.Mode, Sample: row.Samples, Contributors: row.Contributors, Value: value));
        }
    }

    public async Task<SourceDiscovery> FindSources(DateTimeOffset now, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, DiscoveryEndpoint);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("DifewOverlay", "0.16"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        SourceDiscovery next;
        try
        {
            using var response = await client.SendAsync(request, token);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: token);
            var results = json.RootElement.GetProperty("items").EnumerateArray().Take(20)
                .Select(ParseRepository).OfType<StrategySource>().DistinctBy(x => x.Url, StringComparer.OrdinalIgnoreCase).ToArray();
            next = new(now, now, results, "Vérification terminée.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException ||
            ex is OperationCanceledException && !token.IsCancellationRequested)
        {
            next = new(now, Discovery?.Success, Discovery?.Sources ?? [], "Recherche indisponible. Les liens précédents sont conservés.");
        }
        storage.Write("veille-sources.json", next);
        Discovery = next;
        return next;
    }

    private static StrategySource? ParseRepository(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("full_name", out var name) || name.ValueKind != JsonValueKind.String ||
            !item.TryGetProperty("html_url", out var link) || link.ValueKind != JsonValueKind.String ||
            !PublicLink(link.GetString(), out var url) || url.IdnHost != "github.com" ||
            !item.TryGetProperty("pushed_at", out var update) || update.ValueKind != JsonValueKind.String || !update.TryGetDateTimeOffset(out var updated))
            return null;
        var fullName = name.GetString()!;
        if (fullName.Length is < 3 or > 120 || url.AbsolutePath.Trim('/') != fullName || url.Query.Length != 0 || url.Fragment.Length != 0) return null;
        string? licence = item.TryGetProperty("license", out var details) && details.ValueKind == JsonValueKind.Object &&
            details.TryGetProperty("spdx_id", out var spdx) && spdx.ValueKind == JsonValueKind.String ? spdx.GetString() : null;
        return new(fullName, url.AbsoluteUri, licence is not "NOASSERTION" and { Length: <= 50 } ? licence : null, updated);
    }
}
