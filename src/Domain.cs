using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Vigie;

internal sealed record Partie(DateTime Date, string Hero, string Mode, int Place, int? Mmr, string Note, string? Source = null);

internal sealed class Preferences
{
    public string? Logs { get; set; }
    public bool Hud { get; set; } = true;
    public bool Right { get; set; } = true;
    public double Opacity { get; set; } = .95;
    public string Notes { get; set; } = "";
    public List<string> Tribes { get; set; } = [];
    public List<string> Favorites { get; set; } = [];
    public Dictionary<string, int> TargetCopies { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> TargetPriority { get; set; } = new(StringComparer.Ordinal);
    public bool WishlistSound { get; set; }
    public double HudScale { get; set; } = 1;
    public Dictionary<HudModule, double> HudPanelScales { get; set; } = [];
    public double HudVertical { get; set; } = 64;
    public bool Compact { get; set; }
    public bool HudStreamer { get; set; }
    public bool RivalHover { get; set; } = true;
    public bool TavernHoverAdvice { get; set; } = true;
    public Dictionary<HudModule, HudPlacement>? HudPlacements { get; set; }
    public int HudLayoutRevision { get; set; }
    public Dictionary<HudModule, int> HudMoves { get; set; } = [];
    public Dictionary<string, WishlistSignal> WishlistSignals { get; set; } = new(StringComparer.Ordinal);
    public string? TrackedComposition { get; set; }
    public string[] TrackedCards { get; set; } = [];
    public BattleBytesLock? TrackedBattleBytes { get; set; }
    public HudPlacement CompositionHudPlacement { get; set; } = new(0, .98);
    public Dictionary<string, HudPlacement> TavernAnchors { get; set; } = new(StringComparer.Ordinal);
    public bool SearchStrategySources { get; set; }
    public string StrategyPatch { get; set; } = StrategyReferences.CurrentPatch;
    public RecruitmentExperience RecruitmentExperience { get; set; } = RecruitmentExperience.Habitue;
    public Dictionary<VisualField, VisualZone>? VisualZones { get; set; }
    public bool VisualWatch { get; set; }
}

internal sealed class Storage(string folder)
{
    public string Folder { get; } = folder;
    public static Storage Default() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DifewOverlay.Source"));

    public T Read<T>(string name, T fallback)
    {
        if (!IsLocalName(name)) return fallback;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Folder, name)), Options) ?? fallback; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return fallback; }
    }

    public bool Exists(string name) => IsLocalName(name) && File.Exists(Path.Combine(Folder, name));

    private static bool IsLocalName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.EndsWith(' ') && !name.EndsWith('.');

    public void Write<T>(string name, T value)
    {
        if (!IsLocalName(name)) throw new InvalidDataException("Nom de fichier de stockage invalide.");
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, name);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value, Options));
        File.Move(path + ".tmp", path, true);
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}

internal sealed class Card
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Text { get; set; }
    public string? Type { get; set; }
    public string? Race { get; set; }
    public string[]? Races { get; set; }
    public int TechLevel { get; set; }
    public int Cost { get; set; }
    public int Armor { get; set; }
    public int BattlegroundsTimewarpCard { get; set; }
    public TimewarpPool DifewTimewarpPool { get; set; }
    public int Attack { get; set; }
    public int Health { get; set; }
    public int BattlegroundsNormalDbfId { get; set; }
    public int DbfId { get; set; }
    public bool IsBattlegroundsPoolMinion { get; set; }
    public bool IsBattlegroundsPoolSpell { get; set; }
    public bool BaconHeroCanBeDrafted { get; set; }
    public bool BattlegroundsHero { get; set; }
    public bool IsBattlegroundsDuosExclusive { get; set; }
    public bool IsBattlegroundsTrinket { get; set; }
    public string[]? Mechanics { get; set; }
    [JsonIgnore] public bool IsBg => Id.StartsWith("BG", StringComparison.Ordinal) || Id.StartsWith("TB_Bacon", StringComparison.Ordinal);
    [JsonIgnore] public bool IsCatalog => IsBattlegroundsPoolMinion || IsBattlegroundsPoolSpell || BaconHeroCanBeDrafted
        || BattlegroundsHero || IsBattlegroundsTrinket || IsBg && Type is "BATTLEGROUND_TRINKET";
    [JsonIgnore] public string Rules => WebUtility.HtmlDecode(Regex.Replace((Text ?? "").Replace("<br>", "\n"), "<[^>]*>", ""))
        .Replace("[x]", "").Replace("$", "").Replace("#", "");
    [JsonIgnore] public IEnumerable<string> Tribes => (Races?.Length > 0 ? Races : Race is null ? [] : [Race])
        .Select(x => Catalog.TribeNames.GetValueOrDefault(x, x));
    [JsonIgnore] public string Category => Type switch { "HERO" => "Héros", "MINION" => "Serviteur", "SPELL" or "BATTLEGROUND_SPELL" when !IsBattlegroundsTrinket => "Sort", _ => "Bibelot" };
}

internal sealed record CatalogUpdate(DateTime CheckedAt, string Build, int Added, int Removed, int Changed,
    string[] NewMechanics, CatalogDifference[]? Differences = null);
internal sealed record CatalogCache(Card[] Cards, CatalogUpdate? Update, CatalogUpdate? LastChange = null);

[Flags]
internal enum TimewarpPool { None = 0, Minor = 1, Major = 2 }

internal sealed class Catalog(Storage storage, bool bundled = true, CatalogCache? snapshot = null)
{
    public const string Source = "https://api.hearthstonejson.com/v1/latest/frFR/cards.json";
    private const int MaxCatalogueBytes = 64 * 1024 * 1024;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxCatalogueBytes };
    private CatalogCache cached = snapshot ?? storage.Read<CatalogCache?>("catalogue.json", null) ??
        (bundled ? new Storage(AppContext.BaseDirectory).Read<CatalogCache?>("catalogue.json", null) : null) ?? new([], null);

    private Dictionary<string, Card>? index;
    private Dictionary<int, string>? identifiers;
    private Dictionary<string, Card> Index => index ??= cached.Cards.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
    public IEnumerable<Card> Cards => cached.Cards.Where(c => c.IsCatalog);
    public IEnumerable<Card> TimewarpCards => cached.Cards.Where(c =>
        (c.BattlegroundsTimewarpCard > 0 || TimewarpPoolOf(c) != TimewarpPool.None) &&
        c.BattlegroundsNormalDbfId == 0 && c.Type is "MINION" or "SPELL" or "BATTLEGROUND_SPELL");
    public static TimewarpPool TimewarpPoolOf(Card card) => card.DifewTimewarpPool;
    public CatalogUpdate? Update => cached.Update;
    public CatalogUpdate? LastChange => cached.LastChange ?? (cached.Update is { Differences.Length: > 0 } change ? change : null);
    public Catalog Freeze() => new(storage, false, cached);
    public Card? Find(string id) => Index.GetValueOrDefault(id);
    public string BaseId(string id) => Find(id) is { BattlegroundsNormalDbfId: > 0 } card
        ? (identifiers ??= cached.Cards.Where(c => c.DbfId > 0).GroupBy(c => c.DbfId)
            .ToDictionary(g => g.Key, g => g.First().Id)).GetValueOrDefault(card.BattlegroundsNormalDbfId, id) : id;
    public static readonly Dictionary<string, string> TribeNames = new()
    {
        ["ABERRATION"] = "Aberrations",
        ["BEAST"] = "Bêtes", ["DEMON"] = "Démons", ["DRAGON"] = "Dragons", ["ELEMENTAL"] = "Élémentaires",
        ["MECHANICAL"] = "Méca", ["MURLOC"] = "Murlocs", ["NAGA"] = "Nagas", ["PIRATE"] = "Pirates",
        ["QUILBOAR"] = "Huran", ["UNDEAD"] = "Morts-vivants", ["ALL"] = "Tous"
    };

    public async Task Refresh(string? import = null, string? definition = null)
    {
        if (import is not null && new FileInfo(import).Length > MaxCatalogueBytes)
            throw new InvalidDataException("Le catalogue dépasse la limite de 64 Mio.");
        using var response = import is null ? await Http.GetAsync(Source) : null;
        using var stream = response is not null ? await response.EnsureSuccessStatusCode().Content.ReadAsStreamAsync()
            : File.OpenRead(import!);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var received = new Dictionary<string, Card>(StringComparer.OrdinalIgnoreCase);
        await foreach (var card in JsonSerializer.DeserializeAsyncEnumerable<Card>(stream, options))
        {
            if (card is not null && !string.IsNullOrEmpty(card.Id) && !string.IsNullOrEmpty(card.Name) && (card.IsBg || card.IsCatalog))
                received[card.Id] = card;
        }
        var current = received.Values.Where(c => c.IsCatalog).ToArray();
        if (current.Length == 0) throw new InvalidDataException("Aucune carte Champs de bataille dans ce fichier.");
        var all = current.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var old = Cards.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var differences = old.Count == 0 ? [] : CatalogDiff.Compare(old, all);
        var newMechanics = current.SelectMany(c => c.Mechanics ?? []).Distinct()
            .Except(old.Values.SelectMany(c => c.Mechanics ?? [])).Order().ToArray();
        var version = response?.RequestMessage?.RequestUri?.Segments.ElementAtOrDefault(2)?.Trim('/');
        var change = new CatalogUpdate(DateTime.Now, import is not null ? definition ?? "Import local" :
            version is not (null or "latest") ? version : response?.Headers.ETag?.Tag ?? "Dernier catalogue publié",
            all.Keys.Except(old.Keys).Count(), old.Keys.Except(all.Keys).Count(),
            differences.Count(c => c.Change == CatalogChange.Modified),
            old.Count == 0 ? [] : newMechanics, differences);
        var updated = new CatalogCache(received.Values.ToArray(), change, differences.Length > 0 ? change : LastChange);
        storage.Write("catalogue.json", updated);
        cached = updated;
        index = received;
        identifiers = null;
    }

    public static string SearchKey(string text) => string.Concat(text.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToUpperInvariant();
}
