using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Vigie;

internal sealed record BattleBytesLock(string Group, string Family, string Key, string[] Flex);

public partial class MainWindow
{
    private bool IsBattleBytesShopCard(string id) => catalog.Find(id) is
        { Type: "MINION", IsBattlegroundsPoolMinion: true, BattlegroundsTimewarpCard: 0 } card &&
        Catalog.TimewarpPoolOf(card) == TimewarpPool.None;

    private StackPanel BattleBytesPanel(bool compact, LiveState state)
    {
        var report = Meta.BattleBytesCompositions;
        var panel = new StackPanel();
        var groups = new Dictionary<string, PublicComposition[]>
        {
            ["Variantes"] = report.Archetypes ?? [],
            ["Références"] = report.Compositions,
            ["Familles"] = report.Families ?? [],
            ["En observation"] = report.PendingArchetypes ?? []
        };
        var families = CompositionFamilies(state);
        const string allFamilies = "Toutes les familles";
        string group = prefs.TrackedBattleBytes is { } tracked && groups.ContainsKey(tracked.Group)
            ? tracked.Group : groups.FirstOrDefault(item => item.Value.Length > 0).Key ?? "Variantes";
        string family = allFamilies;
        bool lobbyOnly = false;
        string searchText = "";
        PublicComposition? selected = groups[group].FirstOrDefault(IsTracked);
        PublicComposition[] visible = [];
        bool rebuilding = false;

        var detail = new StackPanel();
        AutomationProperties.SetName(detail, "Cartes de la composition BattleBytes");
        var count = T("", 11, "Muted", bottom: 5);
        var status = T("", 11, "Mint", bottom: 5);
        var filters = Wrap();
        var results = new StackPanel();
        Selector list = compact
            ? new ComboBox { Margin = new Thickness(0, 0, 0, 6), MaxDropDownHeight = 250 }
            : new ListBox { MaxHeight = 430, BorderThickness = new Thickness(0), Background = B("Panel"), Foreground = B("Ink") };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(list, "Liste des compositions BattleBytes");

        if (compact) panel.Children.Add(T("BattleBytes", 16, "Gold", true, bottom: 4));
        string mode = state.Mode == "Duo" ? "Données Solo · Partie en Duos" : "Solo";
        panel.Children.Add(T(report.Games > 0 ? $"{mode} · {report.Patch} · {report.Published:dd/MM/yyyy}" :
            "Activez la veille méta pour charger les statistiques BattleBytes.", 11, "Mint", bottom: 6));
        filters.Children.Add(Choice(groups.Keys.ToArray(), group, "Catégorie BattleBytes", value =>
        {
            group = value;
            DrawList();
        }));
        var tribes = groups.Values.SelectMany(items => items).Select(Tribe).Distinct().Order().ToArray();
        filters.Children.Add(Choice([allFamilies, .. tribes], family, "Famille BattleBytes", value =>
        {
            family = value;
            DrawList();
        }));
        var search = Input("", "Rechercher une carte BattleBytes");
        search.MinHeight = compact ? 28 : 35;
        search.Margin = new Thickness(0, 0, 0, 7);
        search.TextChanged += (_, _) =>
        {
            searchText = Catalog.SearchKey(search.Text.Trim());
            DrawList();
        };

        Add(panel, filters, T("Rechercher par nom de carte", 11, "Muted", bottom: 3), search);
        panel.Children.Add(status);
        if (state.Active && families.Count > 0)
            panel.Children.Add(Check("Familles du lobby", false, value => { lobbyOnly = value; DrawList(); }));

        list.SelectionChanged += (_, _) =>
        {
            if (rebuilding || list.SelectedIndex < 0) return;
            selected = visible[list.SelectedIndex];
            DrawDetail();
        };
        Add(results, count, list);
        panel.Children.Add(compact ? (UIElement)results : Split(Panel(results, 12), Panel(detail, 16), 1, 2));
        if (compact) panel.Children.Add(detail);
        panel.Children.Add(StrategyLink("Source BattleBytes", MetaWatch.BattleBytesComps));
        panel.IsVisibleChanged += (_, _) => { if (panel.IsVisible) DrawDetail(); };
        DrawList();
        return panel;

        string Tribe(PublicComposition entry) => Catalog.TribeNames.GetValueOrDefault(entry.Tribe ?? "", "Mixte");

        string Key(PublicComposition entry) => entry.Key ?? entry.Cards.FirstOrDefault() ?? "";

        bool IsTracked(PublicComposition entry) => prefs.TrackedBattleBytes is { } locked &&
            locked.Group == group && locked.Family == Tribe(entry) && locked.Key == Key(entry);

        string Title(PublicComposition entry)
        {
            string? key = entry.Key ?? entry.Cards.FirstOrDefault();
            return key is null ? Tribe(entry) : $"{Tribe(entry)} · {DisplayName(key)}";
        }

        bool Available(string id) => !lobbyOnly ||
            catalog.Find(catalog.BaseId(id)) is { } card && CompositionLobby.Allows(card, state.Mode, families);

        bool Matches(PublicComposition entry) => (family == allFamilies || Tribe(entry) == family) &&
            (!lobbyOnly || (Tribe(entry) == "Mixte" || families.Contains(Tribe(entry))) && entry.Cards.Any(Available)) &&
            (searchText.Length == 0 || Catalog.SearchKey(Title(entry)).Contains(searchText) ||
                entry.Cards.Concat(entry.Addons ?? []).Concat(entry.Timewarp ?? [])
                    .Concat((entry.Stages ?? []).SelectMany(stage => stage.Cards))
                    .Any(id => Available(id) && Catalog.SearchKey(DisplayName(id)).Contains(searchText)));

        void DrawList()
        {
            visible = groups[group].Where(Matches).ToArray();
            int retained = Array.IndexOf(visible, selected);
            rebuilding = true;
            list.ItemsSource = compact
                ? visible.Select(Title).ToArray()
                : visible.Select(entry => T(Title(entry), 13, strong: true, top: 5, bottom: 5)).ToArray();
            list.SelectedIndex = visible.Length == 0 ? -1 : Math.Max(0, retained);
            rebuilding = false;
            selected = list.SelectedIndex < 0 ? null : visible[list.SelectedIndex];
            count.Text = $"{visible.Length} / {groups[group].Length} compositions";
            list.Visibility = visible.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            DrawDetail();
        }

        void DrawDetail()
        {
            detail.Children.Clear();
            status.Text = prefs.TrackedBattleBytes is not null ? $"Suivi actif · {prefs.TrackedComposition}" : "";
            status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (selected is not { } entry)
            {
                detail.Children.Add(T("Aucune composition pour ces filtres.", 13, "Muted"));
                return;
            }

            string stats = entry.Games == 0 ? "Échantillon en cours" :
                $"{entry.Games:N0} plateaux · place moyenne {entry.Place:N2} · Top 4 {entry.Top4:P0}" +
                (entry.First is double first ? $" · 1er {first:P0}" : "");
            Add(detail, T(Title(entry), compact ? 14 : 21, "Gold", true, bottom: 4),
                T(stats, 11, "Mint", bottom: 8));
            if (group != "En observation")
            {
                var core = entry.Cards.Select(catalog.BaseId).Where(IsBattleBytesShopCard).Distinct().ToArray();
                var flex = (entry.Addons ?? []).Select(catalog.BaseId).Where(IsBattleBytesShopCard).Distinct().Except(core).ToArray();
                bool locked = IsTracked(entry);
                var follow = Btn(locked ? "Déverrouiller" : "Verrouiller la compo", () =>
                {
                    if (IsTracked(entry)) FollowComposition(null, []);
                    else FollowComposition("BattleBytes · " + Title(entry), core, new(group, Tribe(entry), Key(entry), flex));
                    DrawDetail();
                }, main: !locked);
                AutomationProperties.SetName(follow, "Verrouillage de la composition BattleBytes");
                follow.IsEnabled = locked || core.Length + flex.Length > 0;
                follow.HorizontalAlignment = HorizontalAlignment.Left;
                follow.Margin = new Thickness(0, 0, 0, 5);
                detail.Children.Add(follow);
                if (locked)
                {
                    bool paused = state.Active && LockedShopTarget(state) is { Core.Length: 0, Flex.Length: 0 };
                    detail.Children.Add(T(paused ? "Suivi en pause · aucune pièce jouable dans ce lobby." :
                        "Auras et conseils d’achat actifs pour les pièces en boutique.", 11, paused ? "Gold" : "Mint"));
                }
            }
            CardList("Cartes principales", entry.Cards);
            CardList("Cartes complémentaires", entry.Addons ?? []);
            foreach (var stage in entry.Stages ?? [])
                CardList($"Tours {stage.From}–{stage.To} · {stage.Games:N0} plateaux", stage.Cards);
            CardList("Chronodistorsions", entry.Timewarp ?? []);
        }

        void CardList(string label, IEnumerable<string> ids)
        {
            var cards = ids.Where(Available).Distinct().ToArray();
            if (cards.Length == 0) return;
            detail.Children.Add(T(label, 12, "Gold", true, top: 6, bottom: 3));
            foreach (string id in cards)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
                if (Face(id) is { } face)
                {
                    var tile = HudCardArt.Tile(face, hudArt, compact ? 34 : 43, compact ? 26 : 34);
                    tile.Margin = new Thickness(0, 0, 6, 0);
                    row.Children.Add(tile);
                    row.ToolTip = face.Rules;
                }
                row.Children.Add(T(DisplayName(id), compact ? 11 : 13));
                detail.Children.Add(row);
            }
        }
    }
}
