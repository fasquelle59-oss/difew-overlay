using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Vigie;

public partial class MainWindow
{
    private string catalogStatus = "";
    private int catalogPage;
    private string catalogTribe = "Tous les types";
    private string catalogMode = CatalogModes[0];
    private static readonly string[] CatalogModes = ["Tous les modes", "Sans exclusivités Duos", "Exclusivités Duos"];
    private static readonly string[] CatalogTimewarpPools =
        ["Catalogue standard", "Toutes les chronodistorsions", "Chronodistorsion mineure", "Chronodistorsion majeure", "Autres cartes chronodistordues"];
    private string catalogTimewarpPool = CatalogTimewarpPools[0];
    private const int PageSize = 20;

    private async Task RefreshCatalog(string? file = null)
    {
        if (refreshing) return;
        refreshing = true;
        catalogStatus = file is null ? "Téléchargement de HearthstoneJSON…" : "Import du fichier…";
        if (page == 1) Render();
        try
        {
            await catalog.Refresh(file);
            catalogStatus = $"{catalog.Cards.Count()} cartes · cache mis à jour à {DateTime.Now:HH:mm}";
            catalogPage = 0;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or TaskCanceledException or UnauthorizedAccessException)
        {
            catalogStatus = catalog.Cards.Any() ? "Mise à jour impossible · le cache est conservé." :
                "Catalogue indisponible · réessayez en ligne ou importez un fichier cards.json.";
        }
        finally
        {
            refreshing = false;
            if (!closed && page is 0 or 1) Render();
        }
    }

    private void Catalogue()
    {
        Heading("Catalogue de cartes", "Recherchez les cartes en français ou filtrez-les selon votre lobby.");
        var search = Input(catalogQuery, "Rechercher une carte");
        var results = new StackPanel();
        var filters = Wrap();
        filters.Children.Add(T("Chronodistorsion", 12, "Muted", right: 7, top: 5));
        filters.Children.Add(Choice(CatalogTimewarpPools, catalogTimewarpPool, "Chronodistorsion", item =>
        {
            catalogTimewarpPool = item;
            catalogPage = 0;
            Draw();
        }));
        filters.Children.Add(Choice(["Toutes", "Serviteur", "Sort", "Héros", "Bibelot"], catalogKind, "Catégorie", item =>
        {
            catalogKind = item;
            catalogPage = 0;
            Draw();
        }));
        filters.Children.Add(Choice(["Tous", "1", "2", "3", "4", "5", "6", "7"], catalogTier, "Niveau de taverne", item =>
        {
            catalogTier = item;
            catalogPage = 0;
            Draw();
        }));
        filters.Children.Add(Check("Types du lobby", catalogLobby, value => { catalogLobby = value; catalogPage = 0; Draw(); }));
        filters.Children.Add(Check("Wishlist", catalogFavorites, value => { catalogFavorites = value; catalogPage = 0; Draw(); }));
        filters.Children.Add(Choice(["Tous les types", .. Catalog.TribeNames.Values.Where(x => x != "Tous")], catalogTribe, "Type", item =>
        {
            catalogTribe = item;
            catalogPage = 0;
            Draw();
        }));
        filters.Children.Add(Choice(CatalogModes, catalogMode, "Exclusivité Duos", item =>
        {
            catalogMode = item;
            catalogPage = 0;
            Draw();
        }));
        var actions = Wrap();
        var refresh = Btn("Actualiser", async () => await RefreshCatalog(), true);
        refresh.IsEnabled = !refreshing;
        actions.Children.Add(refresh);
        var import = Btn("Importer cards.json", async () =>
        {
            var dialog = new OpenFileDialog { Filter = "Catalogue JSON (*.json)|*.json", Title = "Importer un catalogue HearthstoneJSON" };
            if (dialog.ShowDialog(this) == true) await RefreshCatalog(dialog.FileName);
        });
        import.IsEnabled = !refreshing;
        actions.Children.Add(import);
        var filterBox = new StackPanel();
        Add(filterBox, T("Nom, texte ou identifiant", 12, "Muted", true, bottom: 4), search, Divider(), filters, actions,
            T(catalogStatus.Length > 0 ? catalogStatus : "Source · HearthstoneJSON, cache français local", 12, "Muted", top: 8));
        if (catalog.Update is { } update)
            filterBox.Children.Add(T($"{update.Build} · {update.CheckedAt:g} · +{update.Added} / −{update.Removed} / {update.Changed} modifiées",
                12, "Violet", top: 4));
        if (catalog.LastChange is { Differences.Length: > 0 } patch)
        {
            var details = new StackPanel();
            Add(details, T($"{patch.Build} · {patch.CheckedAt:g}", 12, "Muted", top: 5, bottom: 4));
            if (patch.NewMechanics.Length > 0)
                details.Children.Add(T("Nouveaux mots-clés du catalogue · " + string.Join(" · ", patch.NewMechanics), 12, "Violet", bottom: 5));
            foreach (var change in patch.Differences)
            {
                string state = change.Change switch { CatalogChange.Added => "Ajout", CatalogChange.Removed => "Retrait", _ => "Modification" };
                string fields = change.Fields.Length == 0 ? "" : " · " + string.Join(" · ", change.Fields);
                details.Children.Add(T($"{state} · {change.Name}{fields}", 13, "Muted", bottom: 4));
            }
            filterBox.Children.Add(new Expander
            {
                Header = "Derniers changements du catalogue", Foreground = B("Ink"),
                Margin = new Thickness(0, 7, 0, 0),
                Content = new ScrollViewer { MaxHeight = 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = details }
            });
        }
        PageBody.Children.Add(WishlistSearchPanel());
        PageBody.Children.Add(Panel(new Expander { Header = "Pool partagé", Foreground = B("Ink"), Content = PoolSearchPanel() }, 8));
        PageBody.Children.Add(Panel(filterBox));
        PageBody.Children.Add(results);

        void Draw()
        {
            results.Children.Clear();
            if (!catalog.Cards.Any())
            {
                results.Children.Add(Panel(T("Connectez-vous une fois pour mettre les cartes en cache ou importez le fichier français HearthstoneJSON.", 14, "Muted")));
                return;
            }
            var key = Catalog.SearchKey(catalogQuery.Trim());
            bool timewarp = catalogTimewarpPool != CatalogTimewarpPools[0];
            var cards = (timewarp ? catalog.TimewarpCards : catalog.Cards).Where(c =>
                MatchesTimewarp(c) && (catalogKind == "Toutes" || c.Category == catalogKind) &&
                (catalogTier == "Tous" || c.TechLevel.ToString() == catalogTier) &&
                (catalogMode == CatalogModes[0] || c.IsBattlegroundsDuosExclusive == (catalogMode == CatalogModes[2])) &&
                (catalogTribe == "Tous les types" || c.Tribes.Contains(catalogTribe) || c.Tribes.Contains("Tous")) &&
                (!catalogLobby || prefs.Tribes.Count == 0 || !c.Tribes.Any() || c.Tribes.Contains("Tous") || c.Tribes.Intersect(prefs.Tribes).Any()) &&
                (!catalogFavorites || prefs.Favorites.Contains(c.Id)) &&
                (key.Length == 0 || Catalog.SearchKey(c.Name + " " + c.Rules + " " + c.Id).Contains(key, StringComparison.Ordinal)))
                .OrderBy(c => c.TechLevel).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            int pages = Math.Max(1, (cards.Length + PageSize - 1) / PageSize);
            catalogPage = Math.Clamp(catalogPage, 0, pages - 1);
            var paging = Wrap();
            var previous = Btn("Précédent", () => { catalogPage--; Draw(); });
            var next = Btn("Suivant", () => { catalogPage++; Draw(); });
            previous.IsEnabled = catalogPage > 0;
            next.IsEnabled = catalogPage + 1 < pages;
            paging.Children.Add(previous);
            paging.Children.Add(next);
            paging.Children.Add(T($"{cards.Length} cartes · page {catalogPage + 1}/{pages}", 13, "Muted", right: 12));
            if (timewarp)
                paging.Children.Add(T("Pools du build 260263", 12, "Muted"));
            results.Children.Add(Panel(paging, 9));
            if (cards.Length == 0)
                results.Children.Add(Panel(T("Aucune carte ne correspond aux filtres.", 13, "Muted")));
            foreach (var card in cards.Skip(catalogPage * PageSize).Take(PageSize))
            {
                var layout = new DockPanel();
                var favorite = Btn(prefs.Favorites.Contains(card.Id) ? "★" : "☆", () =>
                {
                    if (!prefs.Favorites.Remove(card.Id)) prefs.Favorites.Add(card.Id);
                    SavePreferences();
                    Draw();
                });
                System.Windows.Automation.AutomationProperties.SetName(favorite, $"Wishlist · {card.Name}");
                favorite.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(favorite, Dock.Right);
                layout.Children.Add(favorite);
                var content = new StackPanel();
                string tags = string.Join(" · ", new[] { card.Category, card.TechLevel > 0 ? $"Niveau {card.TechLevel}" : "",
                    string.Join(" / ", card.Tribes), card.Type == "MINION" ? $"{card.Attack}/{card.Health}" : "",
                    card.IsBattlegroundsDuosExclusive ? "Exclusivité Duos" : "",
                    timewarp ? TimewarpLabel(card) : "",
                    timewarp ? $"{card.Cost} chronon(s)" : card.IsBattlegroundsPoolSpell ? $"{card.Cost} or" : "" }.Where(x => x.Length > 0));
                Add(content, T(card.Name, 17, strong: true), T(tags, 12, "Mint", top: 3), T(card.Rules, 13, "Muted", top: 5));
                if (timewarp && card.Type == "MINION" && !CombatImport.HasKnownCombatRules(card))
                    content.Children.Add(T("Simulation · effet à vérifier", 12, "Muted", top: 4));
                if (timewarp && prefs.StrategyPatch == StrategyReferences.CurrentPatch && Battlegrounds3722.TimewarpRule(card.Id) is { } restriction)
                    content.Children.Add(T(restriction, 13, "Muted", top: 5));
                if (prefs.Favorites.Contains(card.Id))
                {
                    var targetOptions = Wrap();
                    targetOptions.Margin = new Thickness(0, 7, 0, 0);
                    targetOptions.Children.Add(T("Copies", 12, "Muted", right: 7, bottom: 8));
                    targetOptions.Children.Add(Choice(["1", "2", "3"], prefs.TargetCopies.GetValueOrDefault(card.Id, 3).ToString(),
                        $"Nombre de copies · {card.Name}", value => { prefs.TargetCopies[card.Id] = int.Parse(value); SavePreferences(); }));
                    targetOptions.Children.Add(T("Priorité", 12, "Muted", right: 7, bottom: 8));
                    var priorities = new[] { "Normale", "Haute", "Critique" };
                    targetOptions.Children.Add(Choice(priorities, priorities[Math.Clamp(prefs.TargetPriority.GetValueOrDefault(card.Id, 1) - 1, 0, 2)],
                        $"Priorité · {card.Name}", value => { prefs.TargetPriority[card.Id] = Array.IndexOf(priorities, value) + 1; SavePreferences(); }));
                    content.Children.Add(targetOptions);
                }
                layout.Children.Add(content);
                results.Children.Add(Panel(layout, 12));
            }
        }

        bool MatchesTimewarp(Card card)
        {
            var pool = Catalog.TimewarpPoolOf(card);
            return catalogTimewarpPool switch
            {
                "Chronodistorsion mineure" => pool.HasFlag(TimewarpPool.Minor),
                "Chronodistorsion majeure" => pool.HasFlag(TimewarpPool.Major),
                "Autres cartes chronodistordues" => pool == TimewarpPool.None,
                _ => true
            };
        }

        search.TextChanged += (_, _) => { catalogQuery = search.Text; catalogPage = 0; Draw(); };
        Draw();
    }

    private static string TimewarpLabel(Card card) => Catalog.TimewarpPoolOf(card) switch
    {
        TimewarpPool.Minor => "Mineure",
        TimewarpPool.Major => "Majeure",
        TimewarpPool.Minor | TimewarpPool.Major => "Mineure et majeure",
        _ => "Autre carte chronodistordue"
    };

    private static CheckBox Check(string text, bool initial, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = initial, Margin = new Thickness(0, 0, 14, 8) };
        box.Checked += (_, _) => set(true);
        box.Unchecked += (_, _) => set(false);
        return box;
    }

    private static ComboBox Choice(string[] choices, string selected, string name, Action<string> change)
    {
        var box = new ComboBox { ItemsSource = choices, SelectedItem = selected, MinWidth = 94, Margin = new Thickness(0, 0, 10, 8), Padding = new Thickness(6, 4, 6, 4) };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is string value) change(value); };
        return box;
    }

    private static readonly (string Tribe, string Strategy, string Plan, string Position)[] Guides =
    [
        ("Aberrations", "Divinité et invocations", "Associez une source d’invocation à un moteur qui renforce votre Divinité.", "Laissez une place aux tentacules et protégez votre source de croissance."),
        ("Bêtes", "Invocations et râles d’agonie", "Cherchez une source d’invocation et un effet qui récompense les morts ou les invocations.", "Laissez de la place aux jetons et testez l’ordre des râles."),
        ("Démons", "Dévorer et faire grossir la taverne", "Associez une hausse des stats de la boutique à un moyen de les transférer sur votre plateau.", "Gardez une marge de vie si votre moteur en consomme."),
        ("Dragons", "Accumuler les bonus permanents", "Combinez des bonus de recrutement ou de début de combat avec des effets qui les rendent durables.", "Vérifiez les effets ciblant les voisins et les unités à protéger."),
        ("Élémentaires", "Jouer, recycler et développer", "Cherchez une génération de cartes ou d’or, puis un moteur qui récompense les Élémentaires joués.", "Préservez une place libre pour jouer vos cartes de transition."),
        ("Méca", "Magnétisme et boucliers divins", "Privilégiez les cibles qui profitent de plusieurs magnétismes ou d’un renouvellement de bouclier.", "Envoyez un petit attaquant si vous devez retirer un bouclier adverse."),
        ("Murlocs", "Main, statistiques et venin", "Choisissez votre direction selon vos cartes de croissance et gardez un moyen de toucher les grosses unités.", "Évitez que le venin parte trop tôt dans un bouclier."),
        ("Nagas", "Sorts et Envoûtement", "Cherchez des sorts récurrents et un moteur qui convertit leurs effets temporaires en avantage permanent.", "Ciblez en priorité les porteurs qui resteront sur le plateau."),
        ("Pirates", "Économie et cycle", "Utilisez l’or supplémentaire pour recruter davantage, puis convertissez les achats en puissance.", "Gardez de la place pour les achats en chaîne."),
        ("Huran", "Gemmes de sang", "Développez la valeur des gemmes et prévoyez des générateurs réguliers avant d’investir tous vos emplacements.", "Concentrez les gemmes sur les unités que vous comptez conserver."),
        ("Morts-vivants", "Réincarnation et attaques répétées", "Empilez les synergies de mort ou d’attaque persistante et multipliez les corps qui en profitent.", "Libérez tôt les places nécessaires aux réincarnations.")
    ];

    private void Compositions(int initialSection)
    {
        Heading("Compositions");
        var tabs = Wrap();
        tabs.Margin = new Thickness(0, 0, 0, 12);
        var content = new ContentControl();
        var advice = new StackPanel();
        var notesPage = new StackPanel();
        var panel = new StackPanel();
        var choices = Wrap();
        var tips = new StackPanel();
        var livePlans = new StackPanel();
        foreach (var guide in Guides)
        {
            var tribe = guide.Tribe;
            choices.Children.Add(Check(tribe, (State.Active && !demo ? CompositionFamilies(State) : prefs.Tribes).Contains(tribe), value =>
            {
                if (!demo && State is { Active: true, MatchId: { } match } && manualCompositionMatch != match)
                {
                    prefs.Tribes = CompositionFamilies(State).ToList();
                    manualCompositionMatch = match;
                }
                if (value) prefs.Tribes.Add(tribe); else prefs.Tribes.Remove(tribe);
                SavePreferences();
                DrawGuides();
                DrawPaths();
            }));
        }
        Add(panel, T("Types du lobby", 17, strong: true, bottom: 8), choices);
        Add(advice, Panel(panel), livePlans, CompositionLibraryPanel(State), tips);
        notesPage.Children.Add(Panel(StrategyPanel(), 14));
        var notes = Input(prefs.Notes, "Notes de composition", true);
        notes.Height = 88;
        var notePanel = new StackPanel();
        var saved = T("", 12, "Mint", top: 5);
        Add(notePanel, T("Mémo personnel", 17, strong: true, bottom: 8), notes,
            Btn("Enregistrer le mémo", () => { prefs.Notes = notes.Text; SavePreferences(); saved.Text = "Mémo enregistré localement."; }), saved);
        notesPage.Children.Add(Panel(notePanel));
        var battleBytes = BattleBytesPanel(compact: false, State);
        var sections = new[] { battleBytes, advice, notesPage };
        string[] labels = ["BattleBytes", "Conseils Difew", "Veille et notes"];
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            tabs.Children.Add(Btn(labels[i], () => Select(index)));
        }
        Add(PageBody, tabs, content);
        Select(initialSection);
        DrawGuides();
        redrawCompositionPaths = DrawPaths;
        DrawPaths();

        void Select(int index)
        {
            content.Content = sections[index];
            for (int i = 0; i < tabs.Children.Count; i++)
            {
                var button = (Button)tabs.Children[i];
                button.Foreground = B(i == index ? "Gold" : "Muted");
                button.BorderBrush = B(i == index ? "Gold" : "Line");
            }
        }

        void DrawPaths()
        {
            livePlans.Children.Clear();
            var state = State;
            var plans = CompositionPlanner.Analyse(state, catalog, prefs.Tribes, prefs.StrategyPatch, demo ? null : StudyFor(state));
            livePlans.Children.Add(AdaptiveCompositionPanel(state, plans));
        }

        void DrawGuides()
        {
            tips.Children.Clear();
            var observed = (State.Board ?? []).Select(x => catalog.Find(x.Id)).OfType<Card>().ToArray();
            int Fit(string tribe) => observed.Count(card => card.Tribes.Contains(tribe) || card.Tribes.Contains("Tous"));
            foreach (var item in Guides.Where(g => prefs.Tribes.Count == 0 || prefs.Tribes.Contains(g.Tribe))
                .OrderByDescending(g => Fit(g.Tribe)))
            {
                var content = new StackPanel();
                Add(content, T(item.Tribe.ToUpperInvariant(), 11, "Mint", true, bottom: 3), T(item.Strategy, 20, strong: true, bottom: 5),
                    T(item.Plan), T(item.Position, 13, "Muted", top: 4));
                if (observed.Length > 0) content.Children.Add(T($"Affinité observée · {Fit(item.Tribe)}/{observed.Length} serviteurs identifiés",
                    12, "Violet", top: 7));
                tips.Children.Add(Panel(content, 14));
            }
        }
    }
}
