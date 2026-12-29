using System.Windows;
using System.Windows.Controls;

namespace Vigie;

internal sealed record SavedComposition(string Name, string[] Cards);
internal sealed record ObservedPair(string[] Cards, int Games, int OwnGames, int TopFinishes, int MeasuredGames);

public partial class MainWindow
{
    private const string SavedCompositionsFile = "mes-compositions.json";
    private int compositionRevision;
    private (int Revision, string Mode, CatalogUpdate? Build, ObservedPair[] Pairs, LocalTransition[] Transitions)? compositionCache;

    private LocalTransition[] LearnTransitions(string mode)
    {
        LearnCompositions(mode);
        return compositionCache?.Transitions ?? [];
    }

    private void FollowComposition(string? name, string[] cards, BattleBytesLock? battleBytes = null)
    {
        prefs.TrackedComposition = name;
        prefs.TrackedCards = cards;
        prefs.TrackedBattleBytes = battleBytes;
        expandedLineup = name;
        playState = null;
        tipState = null;
        SavePreferences();
        UpdateHud();
    }

    private ObservedPair[] LearnCompositions(string mode)
    {
        if (compositionCache is { } cache && cache.Revision == compositionRevision && cache.Mode == mode &&
            cache.Build == catalog.Update) return cache.Pairs;
        var counts = new Dictionary<(string First, string Second), (int Games, int Own, int Top)>();
        var transitions = new List<TransitionSample>();
        int measured = 0;
        foreach (var game in games.Where(g => g.Mode == mode && g.Source is not null).OrderByDescending(g => g.Date)
            .DistinctBy(g => g.Source).Take(500))
        {
            if (storage.Read<Replay?>($"replay-{game.Source}.json", null) is not { } replay) continue;
            if (LocalTransitions.Extract(game, replay, catalog) is { } sample) transitions.Add(sample);
            var own = new HashSet<(string, string)>();
            var seen = new HashSet<(string, string)>();
            foreach (var trace in replay.Combats ?? [])
                if (trace.Opening is { Round: >= 6 } combat)
                {
                    Read(combat.Friendly, own);
                    Read(combat.Enemy, seen);
                }
            if (own.Count == 0 && replay.Timeline.LastOrDefault(m => m.Round >= 6 && m.Board.Length > 0) is { } late)
                Read(late.Board, own);
            seen.UnionWith(own);
            if (seen.Count > 0) measured++;
            foreach (var pair in seen)
            {
                var previous = counts.GetValueOrDefault(pair);
                bool played = own.Contains(pair);
                counts[pair] = (previous.Games + 1, previous.Own + (played ? 1 : 0),
                    previous.Top + (played && game.Place <= (mode == "Duo" ? 2 : 4) ? 1 : 0));
            }
        }
        var learned = counts.Where(item => item.Value.Games >= 2).OrderByDescending(item => item.Value.Games)
            .ThenByDescending(item => item.Value.Own).ThenBy(item => item.Key.First).ThenBy(item => item.Key.Second)
            .Select(item => new ObservedPair([item.Key.First, item.Key.Second], item.Value.Games, item.Value.Own, item.Value.Top, measured)).ToArray();
        compositionCache = (compositionRevision, mode, catalog.Update, learned, LocalTransitions.Summarize(transitions, mode));
        return learned;

        void Read(Observation[] board, HashSet<(string, string)> output)
        {
            var ids = board.Select(c => catalog.BaseId(c.Id)).Distinct().Where(id => catalog.Find(id) is { IsBattlegroundsPoolMinion: true })
                .Order(StringComparer.Ordinal).ToArray();
            for (int first = 0; first < ids.Length; first++)
                for (int second = first + 1; second < ids.Length; second++)
                    output.Add((ids[first], ids[second]));
        }
    }

    private Border CompositionLibraryPanel(LiveState state)
    {
        var root = new StackPanel();
        var list = new StackPanel();
        var search = Input("", "Rechercher une composition ou une carte");
        var mode = state.Mode == "Duo" ? "Duo" : "Solo";
        var study = demo ? null : StudyFor(state);
        var saved = storage.Read(SavedCompositionsFile, new List<SavedComposition>());
        var choices = Wrap();
        choices.Children.Add(Choice(["Solo", "Duo"], mode, "Mode de la bibliothèque", value => { mode = value; Draw(); }));
        choices.Children.Add(Btn("Arrêter le suivi", () => { FollowComposition(null, []); Draw(); }));
        var name = Input("", "Nom de ma composition");
        var save = Btn("Enregistrer mon plateau", () =>
        {
            var board = state.Board ?? [];
            var label = name.Text.Trim();
            if (label.Length == 0) label = $"Mon plateau · {DateTime.Now:dd/MM HH:mm}";
            Save(label[..Math.Min(60, label.Length)], board.Select(c => catalog.BaseId(c.Id)).Distinct().ToArray());
            name.Clear();
        });
        save.IsEnabled = !demo && state.Board is { Length: > 0 } && !state.Fight;
        Add(root, T("Mes compos et combos observés", 19, strong: true, bottom: 4),
            T("Les replays locaux enrichissent les associations. Le classement Méta observée utilise les statistiques communautaires du même patch, mode et tour.", 12, "Muted", bottom: 5),
            choices, name, save, search, new ScrollViewer { MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
        search.TextChanged += (_, _) => Draw();
        Draw();
        return Panel(root);

        void Save(string label, string[] cards)
        {
            int index = saved.FindIndex(item => string.Equals(item.Name, label, StringComparison.CurrentCultureIgnoreCase));
            var entry = new SavedComposition(label, cards);
            if (index >= 0) saved[index] = entry;
            else saved.Insert(0, entry);
            Persist(() => storage.Write(SavedCompositionsFile, saved));
            Draw();
        }

        void Draw()
        {
            list.Children.Clear();
            string query = Catalog.SearchKey(search.Text.Trim());
            if (prefs.TrackedComposition is string tracked) list.Children.Add(T($"Suivi actif · {tracked}", 13, "Gold", top: 5));
            foreach (var item in saved.Where(item => Matches(item.Name, item.Cards)))
                Row(item.Name, item.Cards, "Personnel", false, () =>
                {
                    saved.Remove(item);
                    Persist(() => storage.Write(SavedCompositionsFile, saved));
                    Draw();
                });
            if (study is not null && study.Mode == mode.ToLowerInvariant())
            {
                foreach (var community in study.Compositions.Where(item => Matches("", item.Pieces)))
                {
                    bool favourable = community.Evidence == "positive" &&
                        Math.Min(community.Observed.Samples, community.Comparison.Samples) >= 30;
                    Row(CardNames(community.Pieces), community.Pieces,
                        $"{(favourable ? "Méta observée" : "Combo communautaire")} · {study.Patch} · T{study.Round} · Top {study.Top} {community.Observed.Top:P0} · {community.Observed.Samples} parties", true);
                }
            }
            var combos = LearnCompositions(mode).Where(item => Matches("", item.Cards)).Take(40).ToArray();
            if (combos.Length == 0)
                list.Children.Add(T("Aucune association locale correspondante observée dans au moins deux parties.", 12, "Muted", top: 5));
            foreach (var pair in combos)
                Row(CardNames(pair.Cards), pair.Cards,
                    $"Combo observé · {pair.Games} parties · joué {pair.OwnGames} fois · {pair.TopFinishes} bons classements personnels", true);

            bool Matches(string label, string[] cards) => query.Length == 0 ||
                Catalog.SearchKey(label + " " + CardNames(cards)).Contains(query, StringComparison.Ordinal);
        }

        string CardNames(string[] cards) => string.Join(" + ", cards.Select(DisplayName));

        void Row(string label, string[] cards, string evidence, bool canSave, Action? remove = null)
        {
            var entry = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
            var actions = Wrap();
            actions.Children.Add(Btn("Suivre", () => { FollowComposition(label, cards); Draw(); }));
            if (canSave) actions.Children.Add(Btn("Enregistrer", () => Save(label, cards)));
            if (remove is not null) actions.Children.Add(Btn("Retirer", remove));
            Add(entry, T(label, 14, strong: true), T(evidence, 12, "Muted", bottom: 3), actions);
            list.Children.Add(entry);
        }
    }
}
