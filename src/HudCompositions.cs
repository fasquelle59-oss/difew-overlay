using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Vigie;

public partial class MainWindow
{
    private HudWindow? compositionHud;
    private StackPanel? compositionHudRows;
    private StackPanel? compositionCardFilters;
    private int compositionHudView;
    private const int CompositionControlsHeight = 466;
    private string? compositionHudKey;
    private Action<LiveState>? refreshCompositionPool;
    private TextBlock? compositionTurn;
    private readonly CompositionLobby compositionLobby = new();
    private Action<int>? selectCompositionTab;
    private string? manualCompositionMatch;
    private Observation[]? compositionObservedShop;

    private IReadOnlyCollection<string> CompositionFamilies(LiveState state) => demo ? prefs.Tribes :
        state.MatchId is not { } match || match != compositionLobby.Match ? [] :
        manualCompositionMatch == match && prefs.Tribes.Count == 5 ? prefs.Tribes : compositionLobby.Confirmed;

    private IReadOnlyCollection<string> PlayableFamilies(LiveState state)
    {
        var known = CompositionFamilies(state);
        return known.Count > 0 ? known : state.MatchId is not null && state.MatchId == compositionLobby.Match
            ? compositionLobby.Spotted : [];
    }

    private void UpdateCompositionMatch(LiveState state)
    {
        if (demo) return;
        if (compositionLobby.Enter(state))
        {
            compositionHudView = 0;
            expandedLineup = null;
            expandedLineupGuide = null;
            comparisonFirst = null;
            comparisonSecond = null;
            compositionHudKey = null;
            compositionObservedShop = null;
            playState = null;
            tipState = null;
            nextCompositionFamilyRead = default;
            selectCompositionTab?.Invoke(0);
        }
        if (state.MatchId is not null && state.MatchId == compositionLobby.Match &&
            state.Shop is { } offers && !ReferenceEquals(compositionObservedShop, offers))
        {
            compositionObservedShop = offers;
            compositionLobby.ObserveShop(offers, catalog);
        }
    }

    private void SetCompositionHud(bool open)
    {
        compositionLobby.Open = open;
        if (!open && compositionHudView == 11)
        {
            CancelPlacementTrial();
            compositionHudKey = null;
        }
        if (!open && gameHandle != 0 && Win.GetForegroundWindow() == compositionHud?.Handle)
            Win.SetForegroundWindow(gameHandle);
        UpdateHud();
    }

    private void PresentCompositionHud(LiveState state, HudBounds game, double pixels, double userScale, bool draggable = false)
    {
        UpdateCompositionMatch(state);
        if (!compositionLobby.Open || prefs.HudStreamer)
        {
            compositionHud?.Conceal();
            return;
        }
        if (compositionHud is null)
        {
            compositionHud = new HudWindow { Art = hudArt };
            compositionHudRows = new StackPanel();
            compositionCardFilters = new StackPanel();
            var body = new StackPanel();
            bool switchingTabs = false;
            var picker = Choice(["Optimales pour moi", "Les plus jouées", "Les plus performantes", "Pool partagé", "Veille méta", "Notes des héros", "Mes transitions"],
                "Optimales pour moi", "Classement des compositions", value =>
                {
                    if (switchingTabs) return;
                    compositionHudView = value switch { "Les plus jouées" => 1, "Les plus performantes" => 2, "Pool partagé" => 3,
                        "Veille méta" => 4, "Notes des héros" => 5, "Mes transitions" => 6, _ => 0 };
                    compositionHudKey = null;
                    UpdateHud();
                    if (compositionHudView == 2 && !demo && !recruitmentBusy) _ = RefreshRecruitmentStudy(State);
                });
            var tabs = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 6) };
            var nav = new Button[] { Btn("Compos"), Btn("Serviteurs"), Btn("Pouvoirs"), Btn("Comparer"), Btn("Placement"), Btn("BattleBytes") };
            for (int i = 0; i < nav.Length; i++)
            {
                int tab = i;
                var button = nav[i];
                button.FontSize = 10;
                button.Padding = new Thickness(1, 5, 1, 5);
                button.BorderThickness = new Thickness(0, 0, 0, 2);
                button.Margin = new Thickness(0, 0, 2, 0);
                button.Click += (_, _) =>
                {
                    selectCompositionTab?.Invoke(tab);
                    UpdateHud();
                };
                button.Foreground = B(i == 0 ? "Gold" : "Muted");
                if (i == 0)
                {
                    button.Background = HudTheme.Selection;
                    button.BorderBrush = HudTheme.Rim;
                }
                tabs.Children.Add(button);
            }
            selectCompositionTab = tab =>
            {
                if (compositionHudView == 11 && tab != 4) CancelPlacementTrial();
                compositionHudView = tab switch { 1 => 8, 2 => 9, 3 => 10, 4 => 11, 5 => 7, _ => 0 };
                compositionCardFilters.Children.Clear();
                picker.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
                switchingTabs = true;
                if (tab == 0) picker.SelectedIndex = 0;
                switchingTabs = false;
                for (int index = 0; index < nav.Length; index++)
                {
                    var item = nav[index];
                    item.Foreground = HudTheme.Tone(index == tab ? "Gold" : "Muted");
                    if (index == tab)
                    {
                        item.Background = HudTheme.Selection;
                        item.BorderBrush = HudTheme.Rim;
                    }
                    else
                    {
                        item.ClearValue(Control.BackgroundProperty);
                        item.ClearValue(Control.BorderBrushProperty);
                    }
                }
                compositionHudKey = null;
            };
            var toolbar = new DockPanel();
            var close = Btn("×", () => SetCompositionHud(false));
            close.Padding = new Thickness(8, 2, 8, 2);
            System.Windows.Automation.AutomationProperties.SetName(close, "Fermer le panneau des compositions");
            DockPanel.SetDock(close, Dock.Right);
            toolbar.Children.Add(close);
            compositionTurn = T("", 12, "Mint", true);
            toolbar.Children.Add(compositionTurn);
            var layout = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(body, Dock.Top);
            layout.Children.Add(body);
            Add(body, toolbar, tabs, picker, compositionCardFilters);
            layout.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = compositionHudRows });
            var controls = Panel(layout, 7);
            controls.Margin = new Thickness(0);
            controls.Height = CompositionControlsHeight;
            compositionHud.AttachControls(controls);
            if (compositionHudView == 10) selectCompositionTab(3);
            if (compositionHudView == 11) selectCompositionTab(4);
            compositionHud.PreviewKeyDown += (_, args) =>
            {
                if (args.Key != Key.Escape) return;
                SetCompositionHud(false);
                if (gameHandle != 0) Win.SetForegroundWindow(gameHandle);
                UpdateHud();
                args.Handled = true;
            };
        }
        compositionTurn!.Text = state.Round > 0 ? $"Tour {state.Round} · N{state.Tier?.ToString() ?? "—"}" : "Préparation du lobby";
        var spec = new HudSpec(HudModule.Compositions, "Compos et combos", "Violet", 344, 0);
        var title = compositionHudView switch { 3 => "POOL PARTAGÉ", 4 => "VEILLE MÉTA", 5 => "NOTES DES HÉROS",
            7 => "COMPOSITIONS BATTLEBYTES", 8 => "SERVITEURS DU LOBBY", 9 => "POUVOIRS DE HÉROS",
            10 => "COMPARER DEUX COMPOS", 11 => "TEST DE PLACEMENT", _ => "COMPOS ET COMBOS" };
        var frame = new HudPanel(spec, title, null, [], CompositionControlsHeight);
        double scale = HudLayout.FitScale(userScale, frame, game, pixels);
        var placement = prefs.CompositionHudPlacement ?? new HudPlacement(0, .98);
        var bounds = HudLayout.Resolve(game, placement, spec, frame.Height, scale * pixels);
        compositionHud.Dragged = (x, y) =>
        {
            prefs.CompositionHudPlacement = HudLayout.Reposition(game, placement, spec, frame.Height, scale * pixels, x, y);
            SavePreferences();
        };
        compositionHud.UpdateDrag(draggable);
        compositionHud.Present(frame, bounds, scale, .98);
        var rows = compositionHudRows!;
        if (compositionHudView == 11)
        {
            PresentPlacementTrial(rows, state);
            return;
        }
        if (compositionHudView is 8 or 9)
        {
            PresentCompositionCards(rows, state, compositionHudView == 9);
            return;
        }
        if (compositionHudView == 5)
        {
            string signature = $"heros:{prefs.StrategyPatch}:{state.Mode}:{heroCohortsRevision}:{Meta.BattleBytes?.Published}";
            if (compositionHudKey == signature) return;
            compositionHudKey = signature;
            rows.Children.Clear();
            rows.Children.Add(HeroCoveragePanel(state.Mode == "Duo" ? "Duo" : "Solo"));
            return;
        }
        if (compositionHudView == 7)
        {
            var report = Meta.BattleBytesCompositions;
            var availableFamilies = CompositionFamilies(state);
            var battleBytesLock = prefs.TrackedBattleBytes;
            string signature = $"public:{report.Published}:{catalog.Update?.CheckedAt}:{state.Active}:{state.Mode}:{string.Join(',', availableFamilies.Order())}:{battleBytesLock?.Group}:{battleBytesLock?.Family}:{battleBytesLock?.Key}";
            if (compositionHudKey == signature) return;
            compositionHudKey = signature;
            rows.Children.Clear();
            rows.Children.Add(BattleBytesPanel(compact: true, state));
            return;
        }
        if (compositionHudView == 3)
        {
            if (compositionHudKey == "pool")
            {
                refreshCompositionPool?.Invoke(state);
                return;
            }
            compositionHudKey = "pool";
            rows.Children.Clear();
            rows.Children.Add(PoolSearchPanel(out var refresh, lobbyOnly: true));
            refreshCompositionPool = refresh;
            return;
        }
        if (compositionHudView == 4)
        {
            var evidence = MetaEvidence().ToArray();
            var availableFamilies = PlayableFamilies(state);
            var articles = evidence
                .Where(entry => entry.Patch is null || entry.Patch == prefs.StrategyPatch ||
                    prefs.StrategyPatch == StrategyReferences.CurrentPatch && entry.Patch == "37.2.0")
                .Where(entry => entry.Cards is not { Length: > 0 } cards ||
                    cards.Any(id => PlayableLineupCards([id], state, availableFamilies)))
                .OrderByDescending(entry => entry.Patch == prefs.StrategyPatch).ThenByDescending(entry => entry.Published).Take(8).ToArray();
            var hints = MetaCards.Relevant(state, catalog, prefs.StrategyPatch, availableFamilies, evidence, confirmedOnly: true).Take(5).ToArray();
            string importStatus = Meta.RedditImportStatus(DateTimeOffset.UtcNow);
            string signature = "veille:" + string.Join(',', articles.Select(entry => entry.Url)) + Meta.Youtube.Status + Meta.Reddit.Status + Meta.BattleBytesStatus +
                importStatus + Meta.RedditImportRevision +
                string.Join(',', availableFamilies) + state.Mode +
                string.Join(',', hints.Select(hint => $"{hint.Card}:{hint.InShop}:{hint.Owned}:{hint.Sources.Length}"));
            if (compositionHudKey == signature) return;
            compositionHudKey = signature;
            rows.Children.Clear();
            Add(rows, Btn("Importer depuis Reddit", OpenRedditTools),
                T($"YouTube · {Meta.Youtube.Status}\nReddit · {Meta.Reddit.Status}{importStatus}\nBattleBytes · {Meta.BattleBytesStatus}",
                    11, "Muted", bottom: 5));
            if (hints.Length > 0) rows.Children.Add(T("PISTES POUR CE TOUR", 12, "Gold", true, top: 4));
            foreach (var hint in hints)
            {
                var name = DisplayName(hint.Card);
                var row = Wrap();
                if (MetaFace(hint.Card, hint) is { } face)
                    row.Children.Add(HudCardArt.Tile(face, hudArt, 26, 22));
                row.Children.Add(T(name, 13, strong: true, right: 7));
                row.Children.Add(T(hint.InShop ? "En boutique" : hint.Owned ? "Déjà détenue" : "À surveiller", 11, "Mint"));
                Add(rows, row, T(hint.Sources[0].Summary, 11, "Muted", bottom: 3),
                    StrategyLink(hint.Sources[0].Publisher, hint.Sources[0].Url));
            }
            foreach (var article in articles)
                Add(rows, T(article.Subject, 13, strong: true, top: 5),
                    T($"{article.Publisher} · {MetaDate(article)} · {PatchLabel(article.Patch)}", 11, "Muted"),
                    T(string.Join(" · ", (article.Cards ?? []).Where(id => PlayableLineupCards([id], state, availableFamilies)).Select(DisplayName)), 11, "Muted"),
                    StrategyLink("Consulter la source", article.Url));
            return;
        }
        var study = demo ? null : StudyFor(state);
        var families = PlayableFamilies(state);
        var paths = compositionHudView is 0 or 10 ? RankLineups(state, families, study) : [];
        var fits = compositionHudView is 0 or 10 ? MeasureLineups(state, paths) : [];
        var pivot = LineupComparison.FindPivot(state, fits, prefs.TrackedComposition);
        if (compositionHudView == 10)
        {
            PresentLineupComparison(rows, state, fits, pivot);
            return;
        }
        var currentIdeas = compositionHudView == 0 ? CurrentMetaIdeas(state) : [];
        string key = string.Join('|', compositionHudView, state.MatchId, state.Mode, state.Round, state.Tier, state.Gold, state.Life,
            state.Fight, state.InCombatAnimation, state.Choices?.Length ?? 0, pivot?.To.Name, pivot?.To.PurchaseCost,
            pivot?.Bridge?.Offer.Id, pivot?.Bridge?.Cost, pivot?.Bridge?.Swaps, pivot?.Bridge?.InReserve,
            prefs.StrategyPatch, prefs.TrackedComposition, string.Join(',', families), CompositionFamilies(state).Count, compositionRevision,
            catalog.Update?.CheckedAt, study is null ? 0 : recruitmentStudyTime.UtcTicks,
            Signature(state.Board), Signature(state.Hand), Signature(state.Shop),
            string.Join(',', currentIdeas.Select(idea => idea.Source.Url + idea.Title)));
        if (key == compositionHudKey) return;
        compositionHudKey = key;
        rows.Children.Clear();
        if (pivot is not null) rows.Children.Add(PivotAlert(pivot));
        if (prefs.TrackedComposition is { } tracked && !paths.Any(p => p.Path.Definition.Name == tracked))
        {
            if (compositionHudView == 0 && LockedShopTarget(state) is { Core.Length: 0, Flex.Length: 0 })
                rows.Children.Add(T($"Suivi en pause · {tracked}\nFamille non détectée. Auras de compo suspendues.", 11, "Gold", bottom: 3));
            rows.Children.Add(Btn("Déverrouiller la composition", () => FollowComposition(null, [])));
        }
        var mode = state.Mode == "Duo" ? "Duo" : "Solo";
        if (compositionHudView == 6)
        {
            var board = (state.Board ?? []).Select(card => catalog.BaseId(card.Id)).ToHashSet();
            var transitions = LearnTransitions(mode).Where(item => PlayableLineupCards(item.Before.Concat(item.After), state, families))
                .OrderByDescending(item => item.Before.Count(board.Contains)).Take(5).ToArray();
            rows.Children.Add(T(transitions.Length == 0 ? "Échantillon local insuffisant." :
                "Transitions personnelles revues dans les parties récentes.", 12, "Muted", bottom: 4));
            foreach (var item in transitions)
            {
                var tiles = Wrap();
                AddTiles(item.Before);
                tiles.Children.Add(T(" → ", 13, "Gold"));
                AddTiles(item.After);
                Add(rows, tiles, T($"{item.Earlier} anciennes · {item.Recent} récentes · {item.RecentTop} Top {(mode == "Duo" ? 2 : 4)} récents",
                    11, "Muted", bottom: 6));

                void AddTiles(string[] ids)
                {
                    foreach (var id in ids)
                        if (Face(id) is { } face) tiles.Children.Add(HudCardArt.Tile(face, hudArt, 29, 24));
                }
            }
            return;
        }
        if (compositionHudView == 1)
        {
            var observed = LearnCompositions(mode).Where(item => PlayableLineupCards(item.Cards, state, families)).Take(6).ToArray();
            if (observed.Length == 0) rows.Children.Add(T("Aucune composition compatible dans les replays locaux.", 12, "Muted"));
            foreach (var pair in observed)
                AddRow(string.Join(" + ", pair.Cards.Select(DisplayName)), pair.Cards,
                    $"{pair.Games}/{pair.MeasuredGames} parties · {pair.Games / (double)pair.MeasuredGames:P0} · historiques locaux");
            return;
        }
        if (compositionHudView == 2)
        {
            var supported = (study?.Compositions ?? []).Where(item => item.Observed.Samples >= 30 && item.Tier == state.Tier &&
                PlayableLineupCards(item.Pieces, state, families))
                .OrderByDescending(item => item.Observed.Low).Take(6).ToArray();
            if (supported.Length == 0)
                rows.Children.Add(T(recruitmentBusy ? "Recherche d’observations…" : "Pas assez de parties au même patch, tour et niveau.", 12, "Muted"));
            foreach (var entry in supported)
                AddRow(string.Join(" + ", entry.Pieces.Select(DisplayName)), entry.Pieces,
                    $"Top {study!.Top} {entry.Observed.Top:P0} · Top 1 {entry.Observed.FirstPlace:P0} · {entry.Observed.Samples} parties · {study.Patch}");
            return;
        }
        DrawLineups(rows, state, families, paths);
        if (currentIdeas.Length > 0) rows.Children.Add(T("COMBOS ET PISTES DU TOUR", 11, "Gold", true, top: 7));
        foreach (var idea in currentIdeas)
        {
            var cards = Wrap();
            foreach (var id in idea.Cards)
                if (MetaFace(id, idea.Source) is { } face) cards.Children.Add(HudCardArt.Tile(face, hudArt, 29, 24));
            Add(rows, T(idea.Title, 13, strong: true, top: 5), cards, T(MetaDetail(idea), 11, "Muted", bottom: 3),
                StrategyLink(idea.Source.Publisher, idea.Source.Url));
            if (idea.Documented)
                rows.Children.Add(Btn(prefs.TrackedComposition == idea.Title ? "Déverrouiller" : "Verrouiller ce combo", () =>
                    FollowComposition(prefs.TrackedComposition == idea.Title ? null : idea.Title, idea.Cards)));
        }

        static string Signature(Observation[]? cards) => string.Join(',', (cards ?? []).Select(c => $"{c.Id}:{c.Price}"));
        string PatchLabel(string? patch) => patch is null ? "Patch à vérifier" :
            patch == prefs.StrategyPatch ? patch : patch + " · référence antérieure";

        void AddRow(string title, string[] ids, string detail)
        {
            var tiles = Wrap();
            foreach (var id in ids)
                if (Face(id) is { } face) tiles.Children.Add(HudCardArt.Tile(face, hudArt, 29, 24));
            Add(rows, T(title, 13, strong: true, top: 5), tiles, T(detail, 12, "Muted", bottom: 3),
                Btn(prefs.TrackedComposition == title ? "Déverrouiller" : "Verrouiller", () =>
                    FollowComposition(prefs.TrackedComposition == title ? null : title, ids)));
        }
    }

    private LiveState? rankedLineupState;
    private string? rankedLineupKey;
    private (CompositionPath Path, double? Chance)[] rankedLineups = [];

    private ShopCompositionTarget? ShopTargetFor(LiveState state, ShopCompositionTarget? locked)
    {
        var families = PlayableFamilies(state);
        if (locked is not null) return ValidateLockedTarget(locked, state, families);
        return RankLineups(state, families, demo ? null : StudyFor(state)).FirstOrDefault().Path is { } path
            ? ShopCompositionTarget.From(path) : null;
    }

    private bool PlayableLineupCards(IEnumerable<string> ids, LiveState state, IReadOnlyCollection<string> families) =>
        ids.All(id => catalog.Find(catalog.BaseId(id)) is { } card &&
            (card.IsBattlegroundsPoolMinion || card.IsBattlegroundsPoolSpell) && CompositionLobby.Allows(card, state.Mode, families));

    private ShopCompositionTarget ValidateLockedTarget(ShopCompositionTarget target, LiveState state, IReadOnlyCollection<string> families)
    {
        if (prefs.TrackedBattleBytes is { } battleBytes)
        {
            var confirmed = CompositionFamilies(state);
            if (confirmed.Count > 0 && battleBytes.Family != "Mixte" && !confirmed.Contains(battleBytes.Family))
                return target with { Core = [], Flex = [] };
            return target with { Core = target.Core.Where(Available).ToArray(), Flex = target.Flex.Where(Available).ToArray() };

            bool Available(string id) => IsBattleBytesShopCard(id) &&
                catalog.Find(id) is { } card && (state.Mode == "Duo" || !card.IsBattlegroundsDuosExclusive) &&
                (confirmed.Count == 0 || CompositionLobby.Allows(card, state.Mode, confirmed));
        }
        var definition = CompositionPlanner.Definitions.FirstOrDefault(plan => plan.Name == target.Name);
        if (definition?.Types.Any(type => !families.Contains(type)) == true || !PlayableLineupCards(target.Core, state, families))
            return target with { Core = [], Flex = [] };
        return target with { Flex = target.Flex.Where(id => PlayableLineupCards([id], state, families)).ToArray() };
    }

    private (CompositionPath Path, double? Chance)[] RankLineups(LiveState state, IReadOnlyCollection<string> families,
        CommunityAnalysis? study)
    {
        string key = string.Join('|', prefs.StrategyPatch, catalog.Update?.CheckedAt, string.Join(',', families),
            CompositionFamilies(state).Count, string.Join(',', compositionLobby.Spotted), study is null ? 0 : recruitmentStudyTime.UtcTicks);
        if (ReferenceEquals(rankedLineupState, state) && rankedLineupKey == key) return rankedLineups;
        rankedLineupState = state;
        rankedLineupKey = key;
        var shopSlots = ShopSlots(state).Count(slot => catalog.Find(slot.Id)?.IsBattlegroundsPoolMinion == true);
        var remaining = CompositionFamilies(state).Count == 5 && state.Tier is int tier && shopSlots > 0
            ? PoolCards(state, families).Where(card => card.TechLevel <= tier).ToDictionary(card => card.Id, card => card)
            : [];
        var observedCopies = remaining.Count == 0 ? [] : VisibleCopies(state, includeShop: false);
        var stock = remaining.Values.ToDictionary(card => card.Id, card => CopiesLeft(card, observedCopies));
        int population = stock.Values.Sum();
        var score = CompositionPlanner.LobbyRanking(state, catalog, compositionLobby.Spotted);
        return rankedLineups = CompositionPlanner.Analyse(state, catalog, families, prefs.StrategyPatch, study, confirmedOnly: true)
            .Where(p => p.PatchKnown)
            .Select(path => (Path: path, Chance: ChanceToFind(path)))
            .OrderByDescending(item => score(item.Path)).ThenByDescending(item => item.Chance)
            .ThenBy(item => item.Path.Definition.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

        double? ChanceToFind(CompositionPath path)
        {
            var visible = path.Available.Select(card => catalog.BaseId(card.Id)).ToHashSet();
            var missing = path.Missing.Where(card => !visible.Contains(card.Id)).ToArray();
            return missing.Length == 0 || shopSlots == 0 || population < shopSlots ? null :
                PoolEstimator.Estimate(population, missing.Sum(card => stock.GetValueOrDefault(card.Id)), shopSlots, 1, 1).HitPerOffer;
        }
    }

    private IEnumerable<StrategyEvidence> MetaEvidence() => StrategyReferences.Published
        .Where(entry => entry.Cards is { Length: > 0 } || entry.Publisher == "Blizzard Entertainment · YouTube")
        .Concat(Meta.Records(DateTimeOffset.UtcNow)).DistinctBy(entry => entry.Url);

    private HudCardFace? MetaFace(string id, MetaHint hint) => MetaFace(id, hint.Sources[0]);

    private HudCardFace? MetaFace(string id, StrategyEvidence source, string? detail = null) => Face(id) is { } face ? face with
    {
        Rules = face.Rules + $"\n\nVeille · {source.Publisher} · {MetaDate(source)} · {source.Patch}\n" + (detail ?? source.Summary)
    } : null;

    private static string MetaDate(StrategyEvidence source) =>
        source.Dataset == "reddit-extrait" ? $"Importé le {source.Published:dd/MM}" : $"{source.Published:dd/MM}";

    private LiveState? metaContext;
    private string? metaContextKey;
    private MetaOpportunity[] metaIdeas = [];

    private MetaOpportunity[] CurrentMetaIdeas(LiveState state)
    {
        var families = PlayableFamilies(state);
        string key = string.Join('|', prefs.StrategyPatch, string.Join(',', families), catalog.Update?.CheckedAt,
            Meta.Youtube.Attempted, Meta.Reddit.Attempted, Meta.RedditImportRevision,
            Meta.RedditImportStatus(DateTimeOffset.UtcNow));
        if (ReferenceEquals(metaContext, state) && metaContextKey == key) return metaIdeas;
        metaContext = state;
        metaContextKey = key;
        return metaIdeas = MetaCards.Opportunities(state, catalog, prefs.StrategyPatch, families, MetaEvidence(), confirmedOnly: true);
    }

    private string MetaDetail(MetaOpportunity idea)
    {
        var pieces = new List<string> { idea.Documented ? "Interaction documentée" : "Mention à vérifier" };
        AddPieces("Plateau", idea.OnBoard);
        AddPieces("Main", idea.InHand);
        AddPieces("En boutique", idea.InShop);
        AddPieces("À trouver", idea.Missing);
        return string.Join(" · ", pieces) + "\n" + idea.Condition;

        void AddPieces(string label, string[] ids)
        {
            if (ids.Length > 0) pieces.Add(label + " · " + string.Join(", ", ids.Select(DisplayName)));
        }
    }

    private HudLine? CurrentMetaLine(LiveState state)
    {
        if (state.Fight || state.Shop is not { Length: > 0 }) return null;
        var locked = LockedShopTarget(state);
        var idea = CurrentMetaIdeas(state).FirstOrDefault(entry =>
            entry.InShop.Any(id => locked is null || locked.Includes(id)));
        if (idea is null) return null;
        string id = idea.InShop.First(id => locked is null || locked.Includes(id));
        return new HudLine("Veille · " + DisplayName(id), idea.Documented ? "Interaction" : "Mention", "Mint",
            Card: MetaFace(id, idea.Source, MetaDetail(idea)));
    }
}
