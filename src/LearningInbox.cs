using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Vigie;

internal sealed record CapturedCard(string? Id, int Attaque, int Pv, int Niveau, int Position,
    int? Cout, bool? Gelee, bool OffreSpeciale, string? MotsCles);
internal sealed record CapturedDecision(int Ordre, int Tour, string Action, string? CarteJouee, string? Cible,
    int? PositionCible, string?[]? ChoixProposes, int? Or, int? Vie, int? Armure, int? Niveau,
    CapturedCard[]? Boutique, CapturedCard[]? Plateau, CapturedCard[]? Main,
    int? CoutActualisation, int? CoutMontee, bool? BoutiqueGelee, bool? ChoixEnCours);
internal sealed record CapturedTurn(int Tour, string Phase, int? Or, int? Vie, int? Armure, int? Niveau,
    CapturedCard[]? Plateau, CapturedCard[]? Boutique, CapturedCard[]? Adversaire, CapturedCard[]? Main);
internal sealed record CapturedCombat(int Tour, string? Issue, bool Complet, HudForecastSnapshot[]? PrevisionsHud = null);
internal sealed record CapturedGame(int Schema, string Jeu, string Mode, int Place, string? Heros,
    CapturedDecision[] Decisions, CapturedTurn[]? Tours, CapturedCombat[]? Combats);
internal sealed record LearningImport(int Added, int Duplicates, int Rejected);
internal sealed record LearningEntry(string File, string Mode, int Place, string? Hero, int Decisions,
    int Refreshes, int? Tier4Round, string[] Bought, CapturedCombat[] Combats);

internal sealed class LearningInbox(Storage root)
{
    private const int FileLimit = 12 * 1024 * 1024;
    private const long BatchLimit = 150L * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Storage storage = new(Path.Combine(root.Folder, "parties-ia"));

    internal LearningImport Import(IEnumerable<string> paths)
    {
        int added = 0, duplicates = 0, rejected = 0, entries = 0;
        long bytes = 0;
        foreach (var path in paths)
        {
            try
            {
                if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    if (new FileInfo(path).Length > BatchLimit) { rejected++; continue; }
                    using var archive = ZipFile.OpenRead(path);
                    bool found = false;
                    foreach (var record in archive.Entries.Where(entry => entry.Name.StartsWith("partie-", StringComparison.OrdinalIgnoreCase) &&
                        entry.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (entries >= 150) { rejected++; break; }
                        found = true;
                        if (WithinLimits(record.Length)) ImportFile(record.Open(), (int)record.Length);
                    }
                    if (!found) rejected++;
                }
                else
                {
                    long length = new FileInfo(path).Length;
                    if (WithinLimits(length)) ImportFile(File.OpenRead(path), (int)length);
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                rejected++;
            }
        }
        return new(added, duplicates, rejected);

        bool WithinLimits(long size)
        {
            if (++entries <= 150 && size is > 0 and <= FileLimit && bytes + size <= BatchLimit)
            {
                bytes += size;
                return true;
            }
            rejected++;
            return false;
        }

        void ImportFile(Stream stream, int length)
        {
            using (stream)
            {
                try
                {
                    var payload = new byte[length];
                    stream.ReadExactly(payload);
                    if (stream.ReadByte() != -1) { rejected++; return; }
                    var game = JsonSerializer.Deserialize<CapturedGame>(payload, Json);
                    if (!Valid(game)) { rejected++; return; }
                    var id = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(game, Json)));
                    var name = $"partie-{id}.json";
                    if (storage.Exists(name)) { duplicates++; return; }
                    storage.Write(name, game);
                    added++;
                }
                catch (Exception error) when (error is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    rejected++;
                }
            }
        }
    }

    internal LearningEntry[] List() => !Directory.Exists(storage.Folder) ? [] :
        Directory.EnumerateFiles(storage.Folder, "partie-*.json").OrderByDescending(File.GetLastWriteTimeUtc)
            .Select(Path.GetFileName).OfType<string>()
            .Select(file => Open(file) is { } game ? new LearningEntry(file, game.Mode, game.Place, game.Heros, game.Decisions.Length,
                game.Decisions.Count(choice => choice.Action == "Actualisation"),
                (game.Tours ?? []).Where(turn => turn is { Phase: "Recrutement", Niveau: 4 }).Min(turn => (int?)turn.Tour),
                game.Decisions.Where(choice => choice.Action == "Achat").Select(choice => choice.Cible).OfType<string>().ToArray(),
                game.Combats ?? []) : null)
            .OfType<LearningEntry>().ToArray();

    internal CapturedGame? Open(string file)
    {
        var saved = storage.Read<CapturedGame?>(file, null);
        return Valid(saved) ? saved : null;
    }

    internal static Replay ToReplay(CapturedGame game, Catalog catalog)
    {
        var timeline = (game.Tours ?? []).Select(turn => new ReplayMoment(turn.Tour, turn.Phase, turn.Vie, turn.Armure,
            turn.Or, turn.Niveau, Cards(turn.Plateau, catalog), Cards(turn.Boutique, catalog), Cards(turn.Adversaire, catalog))).ToArray();
        var decisions = game.Decisions.OrderBy(choice => choice.Ordre).Select(choice =>
        {
            var shop = Cards(choice.Boutique, catalog);
            var board = Cards(choice.Plateau, catalog);
            var hand = Cards(choice.Main, catalog);
            var context = choice.Boutique is not null && choice.Plateau is not null && choice.Main is not null
                ? new DecisionContext(shop, board, new(hand, null, choice.CoutActualisation, choice.CoutMontee, choice.BoutiqueGelee),
                    choice.Armure, choice.ChoixEnCours == true)
                : null;
            return new ShopDecision(choice.Tour, choice.Action, choice.Cible, choice.Or, choice.Vie, choice.Niveau,
                shop.Select(card => card.Id).ToArray(), board.Select(card => card.Id).ToArray(), hand.Select(card => card.Id).ToArray(),
                context, choice.CarteJouee, choice.ChoixProposes?.OfType<string>().ToArray(), choice.PositionCible);
        }).ToArray();
        return new Replay("ia", timeline, decisions, HeroId: game.Heros);
    }

    internal static Observation[] Cards(CapturedCard[]? cards, Catalog catalog) => (cards ?? []).Select(card =>
        new Observation(card.Id ?? "", card.Id is { } id ? catalog.Find(id)?.Name ?? id : "Carte non identifiée",
            card.Attaque, card.Pv, card.Niveau, card.Position, card.MotsCles ?? "", Price: card.Cout,
            Frozen: card.Gelee, SpecialOffer: card.OffreSpeciale)).ToArray();

    private static bool Valid(CapturedGame? game) =>
        game is { Schema: 1, Jeu: "Hearthstone Champs de bataille", Mode: "Solo" or "Duo" or "Inconnu",
            Place: >= 1 and <= 8, Decisions.Length: > 0 and <= 1000 } &&
        (game.Mode != "Duo" || game.Place <= 4) &&
        game.Decisions.All(choice => choice is { Tour: >= 0 and <= 100, Ordre: > 0, Action.Length: > 0 and <= 80 } &&
            ValidCards(choice.Boutique) && ValidCards(choice.Plateau) && ValidCards(choice.Main)) &&
        game.Decisions.Select(choice => choice.Ordre).Distinct().Count() == game.Decisions.Length &&
        (game.Tours ?? []).All(turn => turn is { Tour: >= 0 and <= 100, Phase: "Recrutement" or "Combat" or "Partie terminée" or "Préparation" } &&
            ValidCards(turn.Plateau) && ValidCards(turn.Boutique) && ValidCards(turn.Adversaire) && ValidCards(turn.Main)) &&
        (game.Combats ?? []).All(combat => combat is { Tour: >= 0 and <= 200 } &&
            (combat.PrevisionsHud is null || combat.PrevisionsHud.Length <= 8 && combat.PrevisionsHud.All(snapshot => snapshot is
            {
                Phase: "Ouverture simulée" or "Première attaque observée",
                Victoire.Length: > 0 and <= 24, Egalite.Length: > 0 and <= 24, Defaite.Length: > 0 and <= 24,
                Gagnes: >= 0, Nuls: >= 0, Perdus: >= 0, NonResolus: >= 0, Version.Length: <= 20
            })));

    private static bool ValidCards(CapturedCard[]? cards) => cards is null || cards is { Length: <= 100 } &&
        cards.All(card => card is { Position: >= 0 and <= 100, Cout: null or >= 0 and <= 100 } && card.Id is null or { Length: <= 80 });
}
