using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vigie;

internal sealed record PublicHero(string Id, string? Tier, int Games, double Place, double Top4);
internal sealed record PublicCompositionStage(int From, int To, int Games, string[] Cards);
internal sealed record PublicComposition(string[] Cards, int Games, double Place, double Top4,
    string? Tribe = null, string? Key = null, string[]? Addons = null, string[]? Timewarp = null,
    PublicCompositionStage[]? Stages = null, double? First = null);
internal sealed record PublicReference(DateTimeOffset Published, string Patch, int Games,
    PublicHero[] Heroes, PublicComposition[] Compositions, string[]? Patches = null,
    PublicComposition[]? Families = null, PublicComposition[]? Archetypes = null,
    PublicComposition[]? PendingArchetypes = null)
{
    internal bool CoversSolo(string patch, string? mode, DateTimeOffset now) =>
        mode == "solo" && Published >= now.AddDays(-7) && Published <= now.AddMinutes(10) &&
        (Patches ?? [Patch]).Contains(patch, StringComparer.Ordinal);
}

internal sealed partial class MetaWatch
{
    private const string BattleBytesCache = "reference-battlebytes.json";
    internal const string BattleBytesData = "https://www.battlebytes.net/data/stats.json";
    internal const string BattleBytesHeroes = "https://www.battlebytes.net/heroes/";
    internal const string BattleBytesComps = "https://www.battlebytes.net/comps/";
    internal PublicReference? BattleBytes { get; private set; } = storage.Read<PublicReference?>(BattleBytesCache, null);
    private static readonly PublicReference EmptyCompositions = new(DateTimeOffset.MinValue, "—", 0, [], []);
    internal PublicReference BattleBytesCompositions => BattleBytes ?? EmptyCompositions;
    internal string BattleBytesStatus { get; private set; } = "En attente";
    private DateTimeOffset battleBytesAttempted;

    private async Task RefreshBattleBytes(DateTimeOffset now, CancellationToken token, bool force)
    {
        if (!force && battleBytesAttempted > now.AddHours(-24)) return;
        battleBytesAttempted = now;
        try
        {
            string json = await client.GetStringAsync(BattleBytesData, token);
            var incoming = ReadBattleBytes(json, now);
            if (BattleBytes is null || incoming.Published >= BattleBytes.Published)
            {
                BattleBytes = incoming;
                try { storage.Write(BattleBytesCache, incoming); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            BattleBytesStatus = $"{BattleBytes.Patch} · {BattleBytes.Games} parties · {BattleBytes.Published:dd/MM}";
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException ||
            ex is OperationCanceledException && !token.IsCancellationRequested)
        {
            BattleBytesStatus = BattleBytes is null ? "Flux indisponible" : "Dernier relevé disponible hors ligne";
        }
    }

    internal static PublicReference ReadBattleBytes(string json, DateTimeOffset now)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!Field(root, "meta", JsonValueKind.Object, out var meta) || Integer(meta, "v") != 1 ||
            !DateTimeOffset.TryParse(String(meta, "generated"), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var published) ||
            published < now.AddDays(-90) || published > now.AddMinutes(10) ||
            Integer(meta, "games") is not int games || games is < 1 or > 10_000_000 ||
            !Field(meta, "patches", JsonValueKind.Array, out var builds) || builds.GetArrayLength() is < 1 or > 20 ||
            !Field(root, "heroes", JsonValueKind.Array, out var heroes) ||
            !Field(root, "comps", JsonValueKind.Array, out var comps)) throw new JsonException();
        var patches = builds.EnumerateArray().Select(build => build.ValueKind == JsonValueKind.String
            ? ProviderPatch().Match(build.GetString()!).Groups[1].Value : "").Distinct().ToArray();
        if (patches.Any(patch => !Version.TryParse(patch, out _)) ||
            patches.Select(Version.Parse).Select(version => (version.Major, version.Minor)).Distinct().Count() != 1)
            throw new JsonException();
        patches = patches.OrderByDescending(Version.Parse).ToArray();

        var rows = new List<PublicHero>();
        foreach (var item in heroes.EnumerateArray().Take(300))
        {
            string? id = String(item, "id");
            string? tier = String(item, "tier");
            if (id is null || !CommunityDraft.ValidCard(id) || !Measures(item, out var measures)) continue;
            rows.Add(new(id, tier is "S" or "A" or "B" or "C" or "D" ? tier : null,
                measures.Count, measures.Place, measures.Top));
        }
        var paths = ReadCompositions(comps).ToArray();
        var families = ReadGroup("types");
        var archetypes = ReadGroup("archetypes");
        var pending = ReadGroup("archetypesPending", pending: true);
        if (rows.Count == 0 && paths.Length == 0 && families is not { Length: > 0 } && archetypes is not { Length: > 0 })
            throw new JsonException();
        return new(published, string.Join(" + ", patches), games, rows.DistinctBy(hero => hero.Id).ToArray(),
            paths, patches, families, archetypes, pending);

        PublicComposition[]? ReadGroup(string field, bool pending = false) =>
            Field(root, field, JsonValueKind.Array, out var group) ? ReadCompositions(group, pending).ToArray() : null;

        IEnumerable<PublicComposition> ReadCompositions(JsonElement group, bool pending = false)
        {
            foreach (var item in group.EnumerateArray().Take(150))
            {
                var ids = ReadCards(item, "core");
                var tribe = String(item, "type");
                string? key = String(item, "key");
                if (key is not null && !CommunityDraft.ValidCard(key)) key = null;
                if (pending)
                {
                    if (key is not null) yield return new([key], 0, 0, 0, tribe, key);
                    continue;
                }
                if (ids.Length == 0 || !Measures(item, out var measures)) continue;
                var stages = new List<PublicCompositionStage>();
                if (Field(item, "stages", JsonValueKind.Array, out var array))
                    foreach (var stage in array.EnumerateArray().Take(10))
                        if (Integer(stage, "from") is >= 1 and <= 100 and int from &&
                            Integer(stage, "to") is >= 1 and <= 100 and int to && to >= from &&
                            Integer(stage, "games") is > 0 and int count && count <= measures.Count * 8 &&
                            ReadCards(stage, "cards") is { Length: > 0 } cards)
                            stages.Add(new(from, to, count, cards));
                double first = Number(item, "first");
                yield return new(ids, measures.Count, measures.Place, measures.Top, tribe, key ?? ids[0],
                    ReadCards(item, "addon"), ReadCards(item, "timewarp"), stages.ToArray(), first is >= 0 and <= 1 ? first : null);
            }
        }

        static string[] ReadCards(JsonElement row, string field) =>
            Field(row, field, JsonValueKind.Array, out var cards)
                ? cards.EnumerateArray().Take(30).Select(card => String(card, "id")).OfType<string>()
                    .Where(CommunityDraft.ValidCard).Distinct().ToArray()
                : [];

        bool Measures(JsonElement item, out (int Count, double Place, double Top) values)
        {
            values = (Integer(item, "games") ?? 0, Number(item, "avg"), Number(item, "top4"));
            return values.Count > 0 && values.Count <= games * 8 && values.Place is >= 1 and <= 8 && values.Top is >= 0 and <= 1;
        }

        static bool Field(JsonElement input, string name, JsonValueKind kind, out JsonElement value)
        {
            value = default;
            return input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out value) && value.ValueKind == kind;
        }
        static string? String(JsonElement input, string name) =>
            Field(input, name, JsonValueKind.String, out var value) ? value.GetString() : null;
        static int? Integer(JsonElement input, string name) =>
            Field(input, name, JsonValueKind.Number, out var value) && value.TryGetInt32(out int number) ? number : null;
        static double Number(JsonElement input, string name) =>
            Field(input, name, JsonValueKind.Number, out var value) && value.TryGetDouble(out double number) ? number : double.NaN;
    }

    [GeneratedRegex(@"\A(\d{2,3}\.\d{1,3}\.\d{1,3})(?:\.\d{1,10})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProviderPatch();
}
