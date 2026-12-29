using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private int heroCohortsRevision;

    private StackPanel HeroCoveragePanel(string initialMode)
    {
        var root = new StackPanel();
        var rows = new StackPanel();
        var query = Input("", "Rechercher un héros des Champs de bataille");
        var banner = T("", 12, "Muted", bottom: 6);
        string current = initialMode == "Duo" ? "duo" : "solo";
        int page = 0;
        const int pageSize = 12;
        var navigation = Wrap();
        var previous = Btn("Précédent", () => { });
        var indicator = T("", 11, "Muted", right: 7);
        var next = Btn("Suivant", () => { });
        previous.Click += (_, _) => { page--; Draw(); };
        next.Click += (_, _) => { page++; Draw(); };
        var mode = Choice(["Solo", "Duos"], initialMode == "Duo" ? "Duos" : "Solo", "Mode des statistiques de héros", value =>
        {
            current = value == "Duos" ? "duo" : "solo";
            page = 0;
            Draw();
        });
        navigation.Children.Add(previous);
        navigation.Children.Add(indicator);
        navigation.Children.Add(next);
        Add(root, banner, mode, query, navigation, rows);
        query.TextChanged += (_, _) => { page = 0; Draw(); };
        Draw();
        return root;

        void Draw()
        {
            rows.Children.Clear();
            var patch = prefs.StrategyPatch;
            var now = DateTimeOffset.UtcNow;
            var cohort = FindHeroCohort(patch, current, now);
            var notes = cohort is null ? [] : HeroGrades.Compute(cohort.Stats);
            var draftable = HeroGrades.Candidates(catalog, current);
            var reference = FindPublicHeroReference(patch, current, now);
            var referenceRows = reference?.Heroes.ToDictionary(hero => hero.Id) ?? [];
            string? Letter(Card card) => notes.GetValueOrDefault(card.Id)?.Letter ??
                referenceRows.GetValueOrDefault(card.Id)?.Tier ?? HeroVideoNotes.For(card.Id, patch, current);
            int measured = draftable.Count(card => Letter(card) is not null);
            int videoCount = draftable.Count(card => !notes.ContainsKey(card.Id) &&
                referenceRows.GetValueOrDefault(card.Id)?.Tier is null && HeroVideoNotes.For(card.Id, patch, current) is not null);
            banner.Text = $"{patch} · {(current == "duo" ? "Duos" : "Solo")} · {measured}/{draftable.Length} héros avec une note";
            if (cohort is not null) banner.Text += "\n" + cohort.Provenance;
            else if (measured == 0) rows.Children.Add(T("Aucune cohorte qualifiée pour ce patch et ce mode.", 12, "Gold", bottom: 6));
            if (videoCount > 0) rows.Children.Add(T($"{videoCount} repères · {HeroVideoNotes.Source}", 11, "Violet", bottom: 4));
            if (reference is not null)
                Add(rows, T($"Repères BattleBytes · {reference.Patch} · {reference.Published:dd/MM} · {reference.Games} parties",
                    11, "Muted", bottom: 3), StrategyLink("Méthode et classement de la source", MetaWatch.BattleBytesHeroes));
            string key = Catalog.SearchKey(query.Text.Trim());
            var matches = draftable.Where(card => Catalog.SearchKey(card.Name).Contains(key, StringComparison.Ordinal))
                .OrderBy(card => Letter(card) ?? "Z", new TierOrder())
                .ThenBy(card => card.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            int totalPages = Math.Max(1, (matches.Length + pageSize - 1) / pageSize);
            page = Math.Clamp(page, 0, totalPages - 1);
            indicator.Text = $"{page + 1}/{totalPages}";
            previous.IsEnabled = page > 0;
            next.IsEnabled = page + 1 < totalPages;
            foreach (var card in matches.Skip(page * pageSize).Take(pageSize))
            {
                var note = notes.GetValueOrDefault(card.Id);
                var row = Wrap();
                if (Face(card.Id) is { } face) row.Children.Add(HudCardArt.Tile(face, hudArt, 24, 21));
                row.Children.Add(T(card.Name, 12, strong: true, right: 7));
                var raw = cohort?.Stats.Rows.FirstOrDefault(entry => entry.Hero == card.Id);
                var video = HeroVideoNotes.For(card.Id, patch, current);
                var publicHero = referenceRows.GetValueOrDefault(card.Id);
                var label = note is not null
                    ? HeroGrades.Describe(note, current)
                    : publicHero?.Tier is { } publicGrade ? $"{publicGrade} · BattleBytes"
                    : video is not null ? $"{video} · vidéo 37.2" : raw is not null ? $"— · {raw.Samples} parties" : "—";
                row.Children.Add(T(label, 12, note is not null ? "Gold" : Letter(card) is not null ? "Violet" : "Muted"));
                rows.Children.Add(row);
                if (publicHero is not null && (publicHero.Tier is not null || video is null))
                    rows.Children.Add(T($"{publicHero.Games} résultats BattleBytes · Top 4 {publicHero.Top4:P0} · place {publicHero.Place:N2}",
                        11, "Muted", bottom: 3));
            }
            if (draftable.Length == 0) rows.Children.Add(T("Catalogue des héros indisponible.", 12, "Muted"));
            if (reference is null && measured == 0 && current == "solo")
                rows.Children.Add(StrategyLink("Voir les statistiques BattleBytes", MetaWatch.BattleBytesHeroes));
        }
    }

    private HeroCohort? FindHeroCohort(string patch, string? mode, DateTimeOffset now)
    {
        heroCohorts ??= storage.Read(HeroCohortsFile, new Dictionary<string, HeroCohort>());
        var cohort = heroCohorts.GetValueOrDefault($"{patch}:{mode}");
        return cohort?.IsCurrent(patch, mode, now) == true ? cohort : null;
    }

    private sealed class TierOrder : IComparer<string>
    {
        public int Compare(string? first, string? second) => SortKey(first) - SortKey(second);
        private static int SortKey(string? tier) => tier is { Length: 1 } ? "SABCDEZ".IndexOf(tier[0]) : 7;
    }
}
