using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Vigie;

public partial class MainWindow
{
    private string? expandedLineup;
    private (string Name, int Round, int Phase)? expandedLineupGuide;
    private Action<LiveState>? refreshLineupCatalogue;

    private void DrawLineups(StackPanel rows, LiveState state, IReadOnlyCollection<string> families,
        (CompositionPath Path, double? Chance)[] paths)
    {
        if (families.Count > 0)
            rows.Children.Add(T(string.Join("   ·   ", families.Order()), 11, "Muted", bottom: 5));
        if (CompositionFamilies(state).Count == 0)
            rows.Children.Add(T(families.Count == 0 ? "En attente des premières familles." :
                "Familles repérées en boutique. La liste s’élargit au fil des offres.", 11, "Muted", bottom: 6));
        if (paths.Length == 0)
        {
            rows.Children.Add(T("Aucune composition disponible pour les familles et le patch détectés.", 12, "Muted"));
            return;
        }

        var tracked = prefs.TrackedComposition;
        if (tracked is not null)
            paths = paths.OrderBy(item => item.Path.Definition.Name != tracked).ToArray();
        var accordions = new List<Expander>(paths.Length);
        bool restoring = true;
        foreach (var (path, chance) in paths)
        {
            var name = path.Definition.Name;
            bool locked = prefs.TrackedComposition == name;
            var heading = new StackPanel();
            string icons = locked ? "★" : (accordions.Count + 1).ToString("00");
            string progress = $"{path.Core.Length - path.Missing.Length}/{path.Core.Length} clés";
            string status = locked ? "Suivie" : path.Current ? "En place" :
                path.Available.Length > 0 ? $"{path.Available.Length} en boutique" : path.NeedsLevel ? "Niveau à monter" : "À préparer";
            Add(heading, T($"{icons}   {name}", 13, locked ? "Gold" : "Ink", true, bottom: 1),
                T($"{progress} · {status}", 11, accordions.Count == 0 ? "Mint" : "Muted"));
            var accordion = new Expander
            {
                Header = heading, Foreground = HudTheme.Violet, Background = locked ? HudTheme.Selection : HudTheme.Row,
                Padding = new Thickness(5, 3, 5, 4), Margin = new Thickness(0, 0, 0, 5),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            accordion.Expanded += (_, args) =>
            {
                if (!ReferenceEquals(args.Source, accordion)) return;
                if (!restoring) expandedLineup = name;
                foreach (var other in accordions)
                    if (other != accordion) other.IsExpanded = false;
                if (accordion.Content is null)
                {
                    var detail = new StackPanel { Margin = new Thickness(8, 3, 7, 7) };
                    var guide = LineupGuide.For(path.Definition);
                    int stage = state.Tier switch { <= 2 => 0, <= 4 => 1, >= 5 => 2, _ => 3 };
                    var targets = stage == 3 ? path.Core : guide.Cards(stage, catalog, state.Mode, families);
                    var offer = path.Available.Concat(ShopSlots(state).Where(x => !x.SpecialOffer &&
                            targets.Any(c => c.Id == catalog.BaseId(x.Id))))
                        .FirstOrDefault(card => (card.Price ?? 3) <= state.Gold);
                    string step = path.HeldCore.FirstOrDefault() is { } heldCard ? $"En main · {heldCard.Name}" :
                        offer is not null ? $"{DisplayName(offer)} · {offer.Price?.ToString() ?? "≈3"} or" :
                        path.Available.Length > 0 ? "Pièce en boutique · vérifie ton or" :
                        path.NeedsLevel ? $"À débloquer · N{path.Missing.Where(card => card.TechLevel > state.Tier).Min(card => card.TechLevel)}" :
                        path.Current ? "Cartes clés en place" : "Cherche les cartes clés";
                    var follow = Btn(locked ? "Arrêter le suivi" : "Suivre cette compo", () =>
                    {
                        compositionHudKey = null;
                        FollowComposition(locked ? null : name, locked ? [] : path.Core.Select(card => card.Id).ToArray());
                    });
                    follow.FontSize = 11;
                    follow.Foreground = HudTheme.Gold;
                    follow.Padding = new Thickness(5, 2, 5, 2);
                    follow.Margin = new Thickness(0);
                    var action = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                    DockPanel.SetDock(follow, Dock.Right);
                    action.Children.Add(follow);
                    action.Children.Add(T(step, 11, "Mint", right: 6));
                    var tabs = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
                    var page = new StackPanel();
                    string[] labels = ["Début", "Transition", "Final", "Combo"];
                    for (int i = 0; i < labels.Length; i++)
                    {
                        int phase = i;
                        var tab = Btn(labels[i], () =>
                        {
                            expandedLineupGuide = (name, state.Round, phase);
                            Show(phase);
                        });
                        tab.Margin = new Thickness(0, 0, 2, 3);
                        tab.FontSize = 11;
                        tab.Padding = new Thickness(1, 4, 1, 4);
                        tab.BorderThickness = new Thickness(0, 0, 0, 2);
                        tabs.Children.Add(tab);
                    }
                    Add(detail, action, tabs, page);
                    accordion.Content = detail;
                    Show(expandedLineupGuide is { } saved && saved.Name == name && saved.Round == state.Round
                        ? saved.Phase : stage);

                    void Show(int phase)
                    {
                        for (int i = 0; i < labels.Length; i++)
                        {
                            var button = (Button)tabs.Children[i];
                            button.Foreground = i == phase ? HudTheme.Ink : HudTheme.Muted;
                            button.Background = i == phase ? HudTheme.RowAlt : Brushes.Transparent;
                            button.BorderBrush = i == phase ? HudTheme.Gold : Brushes.Transparent;
                        }
                        page.Children.Clear();
                        if (phase == 3)
                        {
                            page.Children.Add(T(path.Definition.Growth, 12, "Ink", bottom: 4));
                            Section(page, "Cartes clés", path.Core);
                            Tip("Quand s’engager", path.Definition.Condition);
                            Tip("Dorée à viser", path.Definition.Golden);
                            if (path.Missing.Length > 0)
                                Tip("Achats restants", $"≈ {path.PurchaseBudget} or" + (chance is > 0 ? $" · ≈ {chance:P0} à la relance" : ""));
                            Section(page, "Renforts", path.Flex);
                            return;
                        }
                        var cards = guide.Cards(phase, catalog, state.Mode, families);
                        var hint = phase switch { 0 => guide.Opening, 1 => guide.Pivot, _ => path.Definition.Positioning };
                        var title = phase switch { 0 => "N1–2   ·   Premiers achats", 1 => "N3–4   ·   Pièces de transition",
                            _ => cards.Length == 7 ? "N5–6   ·   Exemple de gauche à droite" : "N5–6   ·   Options disponibles" };
                        page.Children.Add(T(hint, 12, "Ink", top: 2, bottom: 2));
                        Section(page, title, cards, phase == 2 && cards.Length == 7);
                        if (phase == 1) Tip("Quand s’engager", path.Definition.Condition);
                        if (phase == 0) Section(page, "Objectif", path.Core);

                        void Tip(string title, string explanation) =>
                            Add(page, T(title, 11, "Violet", true, top: 4), T(explanation, 12, "Ink", bottom: 4));
                    }
                }
            };
            accordions.Add(accordion);
            rows.Children.Add(accordion);
        }
        int selected = Array.FindIndex(paths, item => item.Path.Definition.Name == expandedLineup);
        accordions[Math.Max(selected, 0)].IsExpanded = true;
        restoring = false;

        void Section(StackPanel detail, string title, Card[] cards, bool ordered = false)
        {
            if (cards.Length == 0) return;
            detail.Children.Add(T(title, 11, "Violet", true, top: 4, bottom: 3));
            var sources = (state.Board ?? []).Select(x => (Id: catalog.BaseId(x.Id), Label: "Plateau", Tone: "Mint"))
                .Concat((state.Hand ?? []).Select(x => (catalog.BaseId(x.Id), "Main", "HudBlue")))
                .Concat(ShopSlots(state).Where(x => !x.SpecialOffer).Select(x => (catalog.BaseId(x.Id), "Boutique", "Gold")))
                .ToList();
            int position = 0;
            foreach (var card in cards)
            {
                int index = sources.FindIndex(x => x.Item1 == card.Id);
                var (_, label, color) = index >= 0 ? sources[index] : (card.Id, card.TechLevel > state.Tier ? "À débloquer" : "À trouver", "Muted");
                if (index >= 0) sources.RemoveAt(index);
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 2), Background = HudTheme.RowAlt };
                if (ordered) row.Children.Add(T((++position).ToString(), 11, "Muted", top: 3, right: 5));
                if (Face(card.Id) is { } face)
                {
                    row.Tag = face;
                    row.Children.Add(HudCardArt.Tile(face, hudArt, 31, 22));
                }
                var status = T($"N{card.TechLevel} · {label}", 10, color, top: 3, right: 3);
                DockPanel.SetDock(status, Dock.Right);
                row.Children.Add(status);
                var cardName = T(card.Name, 11, "Ink", false, top: 2);
                cardName.Margin = new Thickness(4, 2, 3, 0);
                cardName.TextWrapping = TextWrapping.NoWrap;
                cardName.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(cardName);
                detail.Children.Add(row);
            }
        }
    }

    private Border LineupCard(string id, string status, string tone)
    {
        var face = Face(id);
        var row = new DockPanel { LastChildFill = true };
        if (face is not null)
        {
            var art = HudCardArt.Tile(face, hudArt, 62, 34);
            DockPanel.SetDock(art, Dock.Right);
            row.Children.Add(art);
        }
        var words = new StackPanel { Margin = new Thickness(2, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        var card = catalog.Find(id);
        string level = card is { TechLevel: > 0 } ? $"N{card.TechLevel} · " : "";
        var name = T(face?.Name ?? id, 12, strong: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        Add(words, name, T(level + status, 11, tone));
        row.Children.Add(words);
        return new Border
        {
            Tag = face, Background = HudTheme.RowAlt, BorderBrush = HudTheme.Tone(tone),
            BorderThickness = new Thickness(2, 0, 0, 0), CornerRadius = new CornerRadius(3, 8, 3, 3),
            Padding = new Thickness(4, 1, 2, 1), Margin = new Thickness(0, 0, 0, 2), Child = row
        };
    }

    private void PresentCompositionCards(StackPanel rows, LiveState state, bool powers)
    {
        string key = powers ? "lineup-powers" : "lineup-catalogue";
        if (compositionHudKey == key)
        {
            refreshLineupCatalogue?.Invoke(state);
            return;
        }
        compositionHudKey = key;
        rows.Children.Clear();
        var results = new StackPanel();
        string? signature = null;
        if (powers)
        {
            refreshLineupCatalogue = context =>
            {
                string id = context.Power?.Id ?? "";
                string current = $"{id}|{context.Power?.Cost}|{context.Power?.Ready}|{catalog.Update?.CheckedAt}";
                if (current == signature) return;
                signature = current;
                results.Children.Clear();
                if (id.Length > 0 && Face(id) is not null)
                {
                    string cost = context.Power?.Cost is int price ? $"{price} or" : "Coût non observé";
                    if (context.Power?.Ready is bool ready) cost += ready ? " · Prêt" : " · Indisponible";
                    results.Children.Add(LineupCard(id, cost, "Gold"));
                }
                else results.Children.Add(T(context.HeroPower.Length > 0 ? DisplayName(context.HeroPower) :
                    "Pouvoir de ton héros en attente.", 12, "Muted"));
            };
            rows.Children.Add(results);
        }
        else
        {
            LiveState current = state;
            var search = Input("", "Rechercher un serviteur du lobby");
            search.MinHeight = 28;
            search.Margin = new Thickness(0, 0, 0, 4);
            const string allLevels = "Tous les niveaux", unlocked = "Jusqu’à mon niveau";
            const string allFamilies = "Toutes les familles", neutral = "Sans famille";
            var tiers = new[] { allLevels, unlocked, "Niveau 1", "Niveau 2", "Niveau 3", "Niveau 4",
                "Niveau 5", "Niveau 6", "Niveau 7" };
            int limit = 16;
            bool updatingFamilies = false;
            var levelFilter = Choice(tiers, allLevels, "Niveau de taverne des serviteurs", _ => { });
            var familyFilter = Choice([allFamilies, neutral], allFamilies, "Famille des serviteurs", _ => { });
            var shopOnly = new CheckBox { Content = "En boutique", Foreground = HudTheme.Ink,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 4) };
            var queryRow = new DockPanel();
            DockPanel.SetDock(shopOnly, Dock.Right);
            queryRow.Children.Add(shopOnly);
            queryRow.Children.Add(search);
            var filters = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            levelFilter.Margin = new Thickness(0, 0, 4, 5);
            familyFilter.Margin = new Thickness(0, 0, 0, 5);
            filters.Children.Add(levelFilter);
            filters.Children.Add(familyFilter);
            levelFilter.SelectionChanged += (_, _) => ResetResults();
            familyFilter.SelectionChanged += (_, _) => ResetResults();
            shopOnly.Checked += (_, _) => ResetResults();
            shopOnly.Unchecked += (_, _) => ResetResults();
            search.TextChanged += (_, _) => ResetResults();
            Add(compositionCardFilters!, T("Nom du serviteur", 11, "Muted", bottom: 3), queryRow, filters);
            rows.Children.Add(results);
            refreshLineupCatalogue = context =>
            {
                current = context;
                var lobby = PlayableFamilies(context);
                string next = string.Join('|', context.MatchId, context.Mode, context.Tier, catalog.Update?.CheckedAt,
                    CompositionFamilies(context).Count, string.Join(',', lobby),
                    string.Join(',', ShopSlots(context).Select(card => card.Id)));
                if (next == signature) return;
                signature = next;
                string[] choices = [allFamilies, .. lobby.Order(), neutral];
                if (familyFilter.ItemsSource is not string[] existing || !existing.SequenceEqual(choices))
                {
                    string selected = familyFilter.SelectedItem as string ?? allFamilies;
                    updatingFamilies = true;
                    familyFilter.ItemsSource = choices;
                    familyFilter.SelectedItem = choices.Contains(selected) ? selected : allFamilies;
                    updatingFamilies = false;
                }
                Draw();
            };

            void ResetResults()
            {
                if (updatingFamilies) return;
                limit = 16;
                Draw();
            }

            void Draw()
            {
                results.Children.Clear();
                string term = Catalog.SearchKey(search.Text.Trim());
                var visible = ShopSlots(current).Select(card => catalog.BaseId(card.Id)).ToHashSet();
                var lobby = PlayableFamilies(current);
                int tier = levelFilter.SelectedIndex - 1;
                string family = familyFilter.SelectedItem as string ?? allFamilies;
                var cards = PoolCards(current, lobby).Where(card => CompositionLobby.Allows(card, current.Mode, lobby) &&
                        (tier < 1 || card.TechLevel == tier) &&
                        (levelFilter.SelectedItem as string != unlocked || current.Tier is int t && card.TechLevel <= t) &&
                        (shopOnly.IsChecked != true || visible.Contains(card.Id)) &&
                        (family == allFamilies || (family == neutral ? !card.Tribes.Any() :
                            card.Tribes.Any(type => type == family || type == "Tous"))) &&
                        Catalog.SearchKey(card.Name).Contains(term, StringComparison.Ordinal))
                    .OrderByDescending(card => visible.Contains(card.Id)).ThenBy(card => card.TechLevel)
                    .ThenBy(card => card.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                string count = cards.Length == 0 ? "Aucun serviteur pour ces filtres." : $"{cards.Length} serviteurs";
                Add(results, T(count, 11, "Muted", bottom: 4));
                if (CompositionFamilies(current).Count == 0)
                    results.Children.Add(T("Familles ajoutées au fur et à mesure qu’elles sont repérées.", 11, "Muted", bottom: 4));
                foreach (var card in cards.Take(limit))
                    results.Children.Add(LineupCard(card.Id, visible.Contains(card.Id) ? "Boutique" :
                        string.Join(" / ", card.Tribes.DefaultIfEmpty(neutral)), visible.Contains(card.Id) ? "Gold" : "Violet"));
                if (cards.Length > limit) results.Children.Add(Btn("Afficher plus", () => { limit += 16; Draw(); }));
            }
        }
        refreshLineupCatalogue?.Invoke(state);
    }

    internal void VerifyLineupHud(string output)
    {
        var early = new LiveState(Mode: "Solo", Tier: 3, Gold: 1,
            Board: [new("BG19_010", "", 3, 2, 2, 1, "O"), new("BG28_300", "", 1, 1, 1, 2, "O")],
            Shop: [new("BG37_005", "", 3, 3, 2, 1, "", Price: 3)]);
        var candidates = CompositionPlanner.Analyse(early, catalog, ["Bêtes", "Démons"], StrategyReferences.CurrentPatch);
        var candidateScore = CompositionPlanner.LobbyRanking(early, catalog, new HashSet<string>());
        if (candidates.MaxBy(candidateScore)?.Definition.Name != "Bêtes · rats et tortues")
            throw new InvalidOperationException("Une carte facultative hors budget ne doit pas déclasser le Rat déjà en jeu.");
        foreach (var plan in CompositionPlanner.Definitions)
        {
            var guide = LineupGuide.For(plan);
            foreach (var mode in new[] { "Solo", "Duo" })
            {
                var start = guide.Cards(0, catalog, mode, plan.Types);
                var mid = guide.Cards(1, catalog, mode, plan.Types);
                var end = guide.Cards(2, catalog, mode, plan.Types);
                if (start.Length != 2 || start.Any(c => c.TechLevel > 2) ||
                    mid.Length != 3 || mid.Any(c => c.TechLevel > 4) || end.Length != 7)
                    throw new InvalidOperationException($"Parcours incomplet pour {plan.Name} en {mode} ({start.Length}/{mid.Length}/{end.Length})");
            }
        }
        compositionLobby.Open = true;
        prefs.StrategyPatch = StrategyReferences.CurrentPatch;
        prefs.Tribes = ["Dragons", "Huran"];
        prefs.TrackedComposition = null;
        prefs.TrackedCards = [];
        var drake = new Observation("BG24_003", "", 4, 5, 5, 1, "");
        var evoker = new Observation("BG32_822", "", 5, 5, 6, 1, "", Price: 3);
        var state = new LiveState(Active: true, Round: 9, Tier: 6, Gold: 8, Mode: "Solo", Board: [drake], Hand: [],
            Shop: [evoker], Power: new("TB_BaconShop_HP_001", 2, true));
        var area = new HudBounds(20, 20, 1100, 720);
        PresentCompositionHud(state, area, 1, 1);
        try
        {
            var window = compositionHud!;
            var visual = (FrameworkElement)window.Content;
            visual.UpdateLayout();
            var lineups = compositionHudRows!.Children.OfType<Expander>().ToArray();
            if (lineups.Length < 4 || !lineups[0].IsExpanded ||
                !Words((DependencyObject)lineups[0].Content).Contains("N6 · Boutique") ||
                !Words((DependencyObject)lineups[0].Content).Contains("N5 · Plateau"))
                throw new InvalidOperationException("Les compositions filtrées et le statut des pièces doivent être visibles.");
            Diagnostics.Capture(visual, System.IO.Path.Combine(output, "hud-compositions.png"));
            foreach (string phase in new[] { "Début", "Transition", "Combo", "Final" })
            {
                Elements((DependencyObject)lineups[0].Content).OfType<Button>().Single(button => Equals(button.Content, phase))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                visual.UpdateLayout();
                string expected = phase switch { "Début" => "Premiers achats", "Transition" => "Pièces de transition",
                    "Combo" => "Dorée à viser", _ => "Exemple de gauche à droite" };
                if (!Words((DependencyObject)lineups[0].Content).Any(word => word.Contains(expected)))
                    throw new InvalidOperationException($"Étape introuvable dans le HUD : {phase}");
            }
            Elements((DependencyObject)lineups[0].Content).OfType<Button>().Single(button => Equals(button.Content, "Suivre cette compo"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!prefs.TrackedCards.Contains(evoker.Id) || !PlanMarks(state, LockedShopTarget()).GetValueOrDefault(evoker.Id))
                throw new InvalidOperationException("Le suivi doit activer le repère sur la pièce en boutique.");
            lineups[1].IsExpanded = true;
            if (lineups[0].IsExpanded || lineups[1].Content is null)
                throw new InvalidOperationException("L’ouverture d’une compo doit replier la précédente.");
            Tab("Serviteurs");
            PresentCompositionHud(state, area, 1, 1);
            visual.UpdateLayout();
            var search = Elements(visual).OfType<TextBox>().Single();
            search.Text = "drake du neant";
            visual.UpdateLayout();
            if (!Words(compositionHudRows).Contains(catalog.Find(drake.Id)!.Name))
                throw new InvalidOperationException("Le filtre français doit retrouver le serviteur du lobby.");
            var filters = Elements(visual).OfType<ComboBox>().ToArray();
            var tierFilter = filters.Single(box => System.Windows.Automation.AutomationProperties.GetName(box).StartsWith("Niveau de taverne"));
            var tribeFilter = filters.Single(box => System.Windows.Automation.AutomationProperties.GetName(box) == "Famille des serviteurs");
            if (tribeFilter.Items.Contains("Aberrations"))
                throw new InvalidOperationException("Le filtre ne doit proposer que les familles du lobby.");
            var shopFilter = Elements(visual).OfType<CheckBox>().Single(box => Equals(box.Content, "En boutique"));
            shopFilter.IsChecked = true;
            if (Words(compositionHudRows).Contains(catalog.Find(drake.Id)!.Name))
                throw new InvalidOperationException("Le filtre de boutique doit exclure les cartes uniquement sur le plateau.");
            search.Text = "";
            tribeFilter.SelectedItem = "Dragons";
            if (!Words(compositionHudRows).Contains(catalog.Find(evoker.Id)!.Name))
                throw new InvalidOperationException("Les filtres boutique et famille doivent se combiner.");
            tribeFilter.SelectedItem = "Huran";
            if (Words(compositionHudRows).Contains(catalog.Find(evoker.Id)!.Name))
                throw new InvalidOperationException("La carte d’une autre famille doit disparaître.");
            tribeFilter.SelectedItem = "Dragons";
            tierFilter.SelectedItem = "Niveau 5";
            if (Words(compositionHudRows).Contains(catalog.Find(evoker.Id)!.Name) ||
                Words(compositionHudRows).Contains(catalog.Find(drake.Id)!.Name))
                throw new InvalidOperationException("Boutique, famille et niveau doivent être cumulables.");
            shopFilter.IsChecked = false;
            if (!Words(compositionHudRows).Contains(catalog.Find(drake.Id)!.Name) ||
                Words(compositionHudRows).Contains(catalog.Find(evoker.Id)!.Name))
                throw new InvalidOperationException("Le filtre de niveau doit correspondre au niveau exact.");
            Diagnostics.Capture(visual, System.IO.Path.Combine(output, "hud-serviteurs.png"));
            Tab("Pouvoirs");
            PresentCompositionHud(state, area, 1, 1);
            visual.UpdateLayout();
            if (!Words(compositionHudRows).Contains("2 or · Prêt"))
                throw new InvalidOperationException("Le pouvoir doit afficher le coût observé.");

            FollowComposition(null, []);
            demo = false;
            compositionLobby.Open = false;
            var match = state with { MatchId = "partie-A" };
            PresentCompositionHud(match, area, 1, 1);
            if (!window.IsVisible || compositionHudView != 0 || !compositionLobby.Spotted.Contains("Dragons"))
                throw new InvalidOperationException("Une nouvelle partie doit ouvrir les compositions et relever la famille de la boutique.");
            if (RankLineups(match, PlayableFamilies(match), null).Any(item => item.Path.Definition.Types.Any(type => type != "Dragons")))
                throw new InvalidOperationException("Avant confirmation, seules les familles effectivement repérées doivent alimenter les conseils.");
            compositionLobby.Confirm("partie-A", ["Dragons", "Huran", "Méca", "Bêtes", "Pirates"]);
            if (CompositionFamilies(match).Count != 5)
                throw new InvalidOperationException("Les familles confirmées doivent être rattachées à la partie.");
            var huran = new Observation("BG35_431", "", 4, 4, 6, 2, "", Price: 3);
            var refiner = new Observation("BG33_885", "", 4, 4, 5, 3, "", Price: 3);
            var comparisonMarket = match with { Shop = [huran, refiner], Gold = 6 };
            FollowComposition("Dragons · amplifier les bonus de plateau", [drake.Id, evoker.Id]);
            PresentCompositionHud(comparisonMarket, area, 1, 1);
            visual.UpdateLayout();
            Elements(visual).OfType<Button>().Single(button => Equals(button.Content, "Pivot possible · comparer"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PresentCompositionHud(comparisonMarket, area, 1, 1);
            visual.UpdateLayout();
            if (compositionHudView != 10 || !Words(compositionHudRows).Contains("2 · 6 or") ||
                !Words(compositionHudRows).Any(text => text.StartsWith("Pivot possible · Hurans", StringComparison.Ordinal)))
                throw new InvalidOperationException("L’alerte doit ouvrir la comparaison des deux compositions et afficher leur coût total.");
            Diagnostics.Capture(visual, System.IO.Path.Combine(output, "hud-comparaison.png"));
            PresentCompositionHud(comparisonMarket with { Gold = 3 }, area, 1, 1);
            if (!Words(compositionHudRows).Contains("1 · 3 or") ||
                Words(compositionHudRows).Any(text => text.StartsWith("Pivot possible", StringComparison.Ordinal)))
                throw new InvalidOperationException("La comparaison doit conserver les choix et retirer l’alerte si l’or devient insuffisant.");
            var comparisonFits = MeasureLineups(comparisonMarket, RankLineups(comparisonMarket, PlayableFamilies(match), null));
            if (LineupComparison.FindPivot(comparisonMarket with { InCombatAnimation = true }, comparisonFits, prefs.TrackedComposition) is not null ||
                LineupComparison.Measure(comparisonMarket with { Hand = Enumerable.Repeat(drake, 10).ToArray() }, catalog,
                    comparisonFits.Select(fit => fit.Path)).Any(fit => fit.Purchases.Length > 0))
                throw new InvalidOperationException("Le pivot doit respecter la phase et les places en main.");
            var bridgeMarket = comparisonMarket with { Gold = 3, Board =
                [new("BG26_800", "", 4, 2, 1, 1, "O"), new("BG37_330", "", 4, 5, 4, 2, "O"),
                    new("BG37_325", "", 3, 4, 2, 3, "")],
                Shop = [new("BGS_078", "", 5, 3, 3, 1, "", Price: 3)] };
            const string pirates = "Pirates · achats à prix réduit";
            if (BridgePivot(bridgeMarket) is not { Bridge: { Offer.Id: "BGS_078", Cost: 3, Swaps: 0 } } ||
                BridgePivot(bridgeMarket with { Gold = 2 }) is not null ||
                BridgePivot(bridgeMarket with { Board = bridgeMarket.Board[..2] }) is not null)
                throw new InvalidOperationException("Le pivot de transition exige un renfort abordable et des synergies déjà sur le plateau.");
            var fullBoard = bridgeMarket with { Life = 25, Gold = 6,
                Board = [.. Enumerable.Range(1, 6).Select(slot => new Observation("BG26_800", "", 25, 25, 1, slot, "O")),
                    new("BGS_078", "", 25, 25, 3, 7, "")],
                Shop = [new("BG37_330", "", 4, 4, 4, 1, "O", Price: 3)] };
            if (BridgePivot(fullBoard) is not { Bridge: { InReserve: true, Swaps: 0 } } ||
                BridgePivot(fullBoard with { Gold = 4 }) is not null)
                throw new InvalidOperationException("Le pivot préparé doit garder le plateau intact et laisser une marge d’or.");

            turnRecommendations = TurnPlanner.Recommend(fullBoard, catalog,
                [new("Attente", 37, [new("Attends", 6)], "Garde ton plateau.")], new HashSet<string>(), BridgePivot(fullBoard));
            int height = PrepareTurnPlanControls(true);
            var detail = turnPlanControls!.Children.OfType<Border>().Select(border => (StackPanel)border.Child)
                .SelectMany(body => body.Children.OfType<Expander>()).First();
            detail.IsExpanded = true;
            if (PrepareTurnPlanControls(true) <= height ||
                detail.Content is not ScrollViewer { Content: StackPanel steps } ||
                !Words(steps).Any(text => text.Contains("Garde le renfort en main", StringComparison.Ordinal)))
                throw new InvalidOperationException("Le HUD doit dérouler les étapes du pivot sans conseiller de vente.");
            var planWindow = new HudWindow();
            try
            {
                var shopSpec = HudLayout.Modules.First(spec => spec.Module == HudModule.Shop);
                var frame = new HudPanel(shopSpec, "TAVERNE", "Montée de niveau · 4 or", [], PrepareTurnPlanControls(true));
                planWindow.AttachControls(turnPlanControls);
                planWindow.Present(frame, area with { Width = shopSpec.Width, Height = frame.Height }, 1, 1);
                Diagnostics.Capture((FrameworkElement)planWindow.Content, System.IO.Path.Combine(output, "hud-survie-progression.png"));
            }
            finally { planWindow.Close(); }
            LineupPivot? BridgePivot(LiveState market) => LineupComparison.FindPivot(market,
                MeasureLineups(market, RankLineups(market, PlayableFamilies(market), null)), pirates);
            FollowComposition(null, []);
            Tab("Compos");
            PresentCompositionHud(match with { Shop = [huran, refiner] }, area, 1, 1);
            visual.UpdateLayout();
            if (!Words((DependencyObject)compositionHudRows.Children.OfType<Expander>().First().Header)
                .Any(text => text.Contains("Hurans", StringComparison.Ordinal)))
                throw new InvalidOperationException("Deux pièces abordables doivent remonter la composition en tête.");
            prefs.TrackedComposition = null;
            prefs.TrackedCards = [];
            var market = match with { Gold = 3, Board = [], Shop = [huran, refiner], ShopFrozen = false };
            var leader = ShopTargetFor(market, LockedShopTarget())!;
            var advice = CompositionOfferAdvice.For(market, catalog, leader);
            if (advice is not [{ Action: CompositionOfferAction.Buy }, { Action: CompositionOfferAction.Freeze }] ||
                PlanMarks(market, leader).Count != 2)
                throw new InvalidOperationException("La compo prioritaire doit signaler achat et gel sans suivi manuel ni double dépense.");
            if (CompositionOfferAdvice.For(market with { ShopFrozen = true }, catalog, leader)[1].Action != CompositionOfferAction.Frozen ||
                CompositionOfferAdvice.For(market with { ShopFrozen = null }, catalog, leader)[1].Action != CompositionOfferAction.CheckFreeze ||
                CompositionOfferAdvice.For(market with { InCombatAnimation = true }, catalog, leader).Length != 0 ||
                CompositionOfferAdvice.For(market with { Hand = Enumerable.Repeat(drake, 10).ToArray() }, catalog, leader)
                    .Any(item => item.Action == CompositionOfferAction.Buy))
                throw new InvalidOperationException("Le conseil doit respecter le gel observé, la phase et la place en main.");
            var targets = new[] { (huran, WishlistSignal.Freeze), (refiner, WishlistSignal.Buy | WishlistSignal.Freeze) };
            if (CompositionOfferAdvice.ForWishlist(market, catalog, targets) is not
                    [{ Action: CompositionOfferAction.Freeze }, { Action: CompositionOfferAction.Buy }] ||
                CompositionOfferAdvice.ForWishlist(market with { Gold = 0, ShopFrozen = true }, catalog, targets) is not
                    [{ Action: CompositionOfferAction.Frozen }, { Action: CompositionOfferAction.Frozen }] ||
                CompositionOfferAdvice.ForWishlist(market with { InCombatAnimation = true }, catalog, targets).Length != 0 ||
                CompositionOfferAdvice.For(market, catalog, leader, new HashSet<int> { refiner.Slot }, 3, 1)
                    is not [{ Offer.Id: "BG35_431", Action: CompositionOfferAction.Freeze }])
                throw new InvalidOperationException("La wishlist doit respecter chaque alerte et réserver son budget avant la composition.");
            var alternative = new Observation("BG33_883", "", 4, 4, 4, 1, "", Price: 1);
            if (CompositionOfferAdvice.For(market with { Shop = [huran, alternative] }, catalog, leader) is not
                [{ Action: CompositionOfferAction.Buy, Core: true }, { Action: CompositionOfferAction.Wait, Core: false }])
                throw new InvalidOperationException("Une carte facultative ne doit pas consommer l’or réservé à la pièce principale.");
            PresentCompositionHud(match with { Shop = [evoker] }, area, 1, 1);
            visual.UpdateLayout();
            if (!Words((DependencyObject)compositionHudRows.Children.OfType<Expander>().First().Header)
                .Any(text => text.Contains("Dragons", StringComparison.Ordinal)))
                throw new InvalidOperationException("La composition doit être reclassée après un changement de boutique.");
            var aberration = new Observation("BG37_050", "", 4, 4, 4, 2, "", Price: 3);
            var dragonShop = match with { Shop = [evoker] };
            FollowComposition("Aberrations · nourrir la Divinité", [aberration.Id, "BG37_051"]);
            var locked = LockedShopTarget();
            var target = ShopTargetFor(dragonShop, locked);
            PresentCompositionHud(dragonShop, area, 1, 1);
            visual.UpdateLayout();
            if (!Words(compositionHudRows).Any(text => text.Contains("Suivi en pause")))
                throw new InvalidOperationException("Le HUD doit expliquer le verrouillage hors lobby.");
            if (target?.Name != locked?.Name ||
                CompositionOfferAdvice.For(dragonShop, catalog, target).Length > 0 ||
                PlanMarks(dragonShop, target).Count > 0 ||
                RecruitmentPlay(dragonShop).Any(line => line.Card?.Id == evoker.Id))
                throw new InvalidOperationException("Une compo Aberrations verrouillée doit bloquer le conseil et l’aura sur le Dragon.");
            var mixed = dragonShop with { Shop = [evoker, aberration] };
            if (ShopTargetFor(mixed, locked)?.Includes(aberration.Id) != false)
                throw new InvalidOperationException("Les pièces d’une composition incompatible doivent être masquées même si elle est verrouillée.");
            compositionLobby.Confirm("partie-A", ["Aberrations", "Dragons", "Huran", "Méca", "Bêtes"]);
            if (CompositionOfferAdvice.For(mixed, catalog, ShopTargetFor(mixed, locked)) is not
                [{ Offer.Id: "BG37_050", Action: CompositionOfferAction.Buy }] ||
                Advisor.Review(mixed, catalog, [], StrategyReferences.CurrentPatch, RecruitmentExperience.Habitue, locked: locked)
                    .Scores.Keys.Any(offer => offer.Id == evoker.Id))
                throw new InvalidOperationException("La boutique doit conseiller uniquement la pièce appartenant à la compo suivie.");
            FollowComposition(null, []);
            if (ShopTargetFor(dragonShop, LockedShopTarget())?.Includes(evoker.Id) != true)
                throw new InvalidOperationException("Le déverrouillage doit rétablir les conseils de la compo classée en tête.");
            var battleShop = mixed with { Gold = 3, Hand = [], ShopFrozen = false };
            Tab("BattleBytes");
            PresentCompositionHud(battleShop, area, 1, 1);
            visual.UpdateLayout();
            BattleBytesButton().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PresentCompositionHud(battleShop, area, 1, 1);
            visual.UpdateLayout();
            var battleTarget = ShopTargetFor(battleShop, LockedShopTarget());
            if (!Equals(BattleBytesButton().Content, "Déverrouiller") ||
                prefs.TrackedBattleBytes is not { Group: "Variantes", Family: "Dragons" } ||
                storage.Read("reglages.json", new Preferences()).TrackedBattleBytes is not { Key: "BG32_822" } ||
                PlanMarks(battleShop, battleTarget) is not { Count: 1 } marks || !marks.GetValueOrDefault(evoker.Id) ||
                CompositionOfferAdvice.For(battleShop, catalog, battleTarget) is not
                    [{ Offer.Id: "BG32_822", Core: true, Action: CompositionOfferAction.Buy }] ||
                CompositionOfferAdvice.For(battleShop with { Gold = 2 }, catalog, battleTarget) is not
                    [{ Offer.Id: "BG32_822", Action: CompositionOfferAction.Freeze }])
                throw new InvalidOperationException("Le verrou BattleBytes doit persister et conseiller uniquement sa carte en boutique.");
            if (LockedShopTarget(battleShop with { MatchId = null })?.Includes(evoker.Id) != true)
                throw new InvalidOperationException("Le suivi BattleBytes doit reconnaître une offre même avant la confirmation du lobby.");
            compositionLobby.Confirm("partie-A", ["Bêtes", "Huran", "Aberrations", "Méca", "Démons"]);
            if (LockedShopTarget(battleShop) is not { Core.Length: 0, Flex.Length: 0 })
                throw new InvalidOperationException("Le verrou BattleBytes doit se mettre en pause si la famille est absente.");
            BattleBytesButton().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (LockedShopTarget() is not null || prefs.TrackedBattleBytes is not null)
                throw new InvalidOperationException("Le déverrouillage BattleBytes doit libérer les conseils.");
            SetCompositionHud(false);
            PresentCompositionHud(match with { Round = 10 }, area, 1, 1);
            if (window.IsVisible) throw new InvalidOperationException("Le panneau fermé doit le rester pour cette partie.");
            PresentCompositionHud(match with { MatchId = "partie-B", Shop = [] }, area, 1, 1);
            if (!window.IsVisible || CompositionFamilies(match with { MatchId = "partie-B" }).Count != 0 ||
                compositionLobby.Spotted.Count != 0)
                throw new InvalidOperationException("La partie suivante doit rouvrir le panneau avec un nouveau lobby.");

            void Tab(string label) => Elements(visual).OfType<Button>().Single(button => Equals(button.Content, label))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Button BattleBytesButton() => Elements(compositionHudRows!).OfType<Button>().Single(button =>
                System.Windows.Automation.AutomationProperties.GetName(button) == "Verrouillage de la composition BattleBytes");
        }
        finally { compositionHud?.Close(); compositionHud = null; }

        static IEnumerable<string> Words(DependencyObject root) => Elements(root).OfType<TextBlock>().Select(block => block.Text);

        static IEnumerable<DependencyObject> Elements(DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(root, i))) yield return child;
        }
    }
}
