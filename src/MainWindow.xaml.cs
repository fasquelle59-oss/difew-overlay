using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Vigie;

public partial class MainWindow : Window
{
    private readonly Storage storage;
    private readonly Catalog catalog;
    private readonly Preferences prefs;
    private readonly List<Partie> games;
    private readonly LogReader reader = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(850) };
    private readonly DispatcherTimer hudTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly DispatcherTimer strategyTimer = new() { Interval = TimeSpan.FromHours(1) };
    private readonly DispatcherTimer visualTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly Dictionary<HudModule, HudWindow> hudWindows = [];
    private readonly HudForecastCapture forecastCapture;
    private bool demo, busy, refreshing, closed, hotkey, previewHud;
    private LiveState actual = new();
    private int page;
    private string catalogQuery = "", catalogTier = "Tous", catalogKind = "Toutes";
    private bool catalogLobby, catalogFavorites;
    private string simulationLeft = "", simulationRight = "", simulationLeftTier = "4", simulationRightTier = "4";
    private string? simulationSource;
    private int? simulationHitPoints;
    private string? simulationCoverage;
    private string simulationCap = "";
    private string plannerGold = "10", plannerBuy = "2", plannerSell = "0", plannerRoll = "1", plannerLevel = "0", plannerOther = "0";
    private nint hwnd;
    private nint trackedForeground;
    private bool foregroundIsGame;
    private readonly HudContinuity hudContinuity = new();
    private string? liveSignature;
    private string? coachMatch;
    private string? coachLogPath;
    private string? deferredCoachMatch;
    private string? soundSignature;
    private bool pageAnimations;

    private static readonly string[] Labels = ["Vue d’ensemble", "Catalogue", "Compositions", "Simulateur", "Planificateur", "Atelier de macros", "Historique", "Réglages"];
    private static readonly string[] Glyphs = ["\uE80F", "\uE8F1", "\uE8A5", "\uEB3C", "\uE8EF", "\uE943", "\uE81C", "\uE713"];

    private static readonly LiveState Example = new("Capitaine de la Vigie", "Adversaire observé", 7, false, 4, 10, 23, 3, 1, null, true, "Solo",
        [ new("DEMO_A", "Sentinelle de cuivre", 14, 18, 4, 1, "P B"), new("DEMO_B", "Forgecœur", 17, 15, 3, 2, ""), new("DEMO_C", "Gardien des braises", 8, 12, 3, 3, "R"), new("DEMO_D", "Automate de veille", 10, 7, 2, 4, "F") ],
        [ new("DEMO_E", "Mécano des docks", 6, 8, 3, 1, ""), new("DEMO_F", "Éclat des marées", 4, 5, 2, 2, ""), new("DEMO_A", "Sentinelle de cuivre", 5, 7, 4, 3, "P B") ],
        [ new("DEMO_G", "Gardien du pont", 12, 15, 4, 1, "P"), new("DEMO_H", "Traqueur d’écume", 8, 10, 3, 2, "B") ], "démo", 6, 4);
    private LiveState State => demo ? Example : actual;
    private static Brush B(string key) => (Brush)Application.Current.Resources[key];
    private static Brush ColorBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public MainWindow() : this(Storage.Default()) { }

    internal MainWindow(Storage store, bool isDemo = false, bool test = false)
    {
        InitializeComponent();
        storage = store;
        forecastCapture = new(store);
        if (!test) hudArt = new HudCardArt(System.IO.Path.Combine(storage.Folder, "illustrations"));
        catalog = new(store, bundled: !test);
        prefs = store.Read("reglages.json", new Preferences());
        if (!test && prefs.StrategyPatch is "37.2.0" or "37.2.1") prefs.StrategyPatch = StrategyReferences.CurrentPatch;
        games = store.Read("parties.json", new List<Partie>());
        demo = isDemo;
        AutomationPropertiesSetup();
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key != System.Windows.Input.Key.Escape || trainingCancellation is null) return;
            trainingCancellation.Cancel();
            args.Handled = true;
        };
        Navigate(0);
        pageAnimations = !test && SystemParameters.ClientAreaAnimation;
        timer.Tick += async (_, _) => await LoadLog();
        hudTimer.Tick += (_, _) => UpdateHud();
        wheelSave.Tick += (_, _) => SaveHudWheel();
        strategyTimer.Tick += async (_, _) => await RefreshStrategyOnStartup();
        visualTimer.Tick += async (_, _) => await RefreshVisualWatch();
        SourceInitialized += (_, _) =>
        {
            if (test) return;
            var source = (HwndSource)PresentationSource.FromVisual(this);
            hwnd = source.Handle;
            source.AddHook(HotkeyMessage);
            hotkey = Win.RegisterHotKey(hwnd, 1, 0x4003, 0x56);
            Win.RegisterHotKey(hwnd, 2, 0x4003, 0x57);
            Win.RegisterHotKey(hwnd, 6, 0x4003, 0x43);
            Win.RegisterHotKey(hwnd, 15, 0x4003, 0x50);
            foreach (var binding in TavernKeys) Win.RegisterHotKey(hwnd, binding.Id, 0x4003, binding.Key);
            if (!hotkey) HotkeyHelp.Text = "Raccourci indisponible";
        };
        Loaded += async (_, _) =>
        {
            if (test) return;
            timer.Start();
            hudTimer.Start();
            strategyTimer.Start();
            visualTimer.Start();
            _ = RefreshStrategyOnStartup();
            await LoadLog();
        };
        Closed += (_, _) =>
        {
            closed = true;
            hudWheel?.Dispose();
            ApplyHudWheel();
            SaveHudWheel();
            timer.Stop();
            simulationCancellation?.Cancel();
            duoCancellation?.Cancel();
            trainingCancellation?.Cancel();
            forecastRequest?.Cancel();
            CancelPlacementTrial();
            hudTimer.Stop();
            strategyTimer.Stop();
            visualTimer.Stop();
            sourceLifetime.Cancel();
            if (hotkey) Win.UnregisterHotKey(hwnd, 1);
            if (hwnd != 0)
            {
                Win.UnregisterHotKey(hwnd, 2);
                Win.UnregisterHotKey(hwnd, 6);
                Win.UnregisterHotKey(hwnd, 15);
                foreach (var binding in TavernKeys) Win.UnregisterHotKey(hwnd, binding.Id);
            }
            wishlistWindow?.Close();
            tavernTip?.Close();
            nextGoldHud?.Close();
            handCounterHud?.Close();
            cardTip?.Close();
            compositionHud?.Close();
            familyHud?.Close();
            foreach (var window in positionHuds.Values) window.Close();
            foreach (var window in heroBadges.Values) window.Close();
            rivalTip?.Close();
            foreach (var aura in shopAuras.Values) aura.Close();
            foreach (var window in hudWindows.Values) window.Close();
        };
    }

    private void AutomationPropertiesSetup()
    {
        System.Windows.Automation.AutomationProperties.SetName(Navigation, "Navigation principale");
        System.Windows.Automation.AutomationProperties.SetName(Scroll, "Contenu de la page");
    }

    private nint HotkeyMessage(nint handle, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != 0x0312) return 0;
        if (wParam == 2)
        {
            if (foregroundIsGame || Win.GetForegroundWindow() == hwnd) OpenWishlist();
            handled = true;
            return 0;
        }
        if (wParam == 6)
        {
            if (prefs.Hud && !prefs.HudStreamer && foregroundIsGame && State is { Active: true, Place: null } state)
            {
                UpdateCompositionMatch(state);
                compositionLobby.Open = true;
                if (selectCompositionTab is null) compositionHudView = 10;
                else selectCompositionTab(3);
                UpdateHud();
            }
            handled = true;
            return 0;
        }
        if (wParam == 15)
        {
            if (prefs.Hud && !prefs.HudStreamer && foregroundIsGame && State is { Active: true, Place: null })
                OpenPlacementTrial();
            handled = true;
            return 0;
        }
        foreach (var binding in TavernKeys)
            if (wParam == binding.Id)
            {
                CaptureTavernAnchor(binding.Anchor);
                handled = true;
                return 0;
            }
        if (wParam != 1) return 0;
        prefs.Hud = !prefs.Hud;
        previewHud = false;
        SavePreferences();
        UpdateHud();
        if (page is 0 or 7) Render();
        handled = true;
        return 0;
    }

    private async Task LoadLog()
    {
        if (busy) return;
        busy = true;
        try
        {
            var path = prefs.Logs;
            var read = await Task.Run(() => reader.Read(path));
            if (closed) return;
            if (path != prefs.Logs) return;
            var state = hudContinuity.AcceptLog(path, reader.LiveSnapshotReady, read, Environment.TickCount64);
            actual = state;
            UpdateCompositionMatch(state);
            RefreshLiveForecast();
            timer.Interval = TimeSpan.FromMilliseconds(reader.Found ? 850 : 1800);
            bool changed = StoreResults(reader.Completed.Append(read), reader.Replays) > 0;
            bool rated = await ReadLiveRating(path, reader.LiveSnapshotReady, read);
            if (closed || path != prefs.Logs) return;
            bool openedCoach = !demo && TryOpenLiveCoach(path, reader.LiveSnapshotReady, read);
            var signature = string.Join("|", state.Phase, state.Mode, state.Hero, state.HeroPower, state.Opponent, state.Round, state.Tier, state.Gold, state.Life,
                state.Armor, state.Triples, state.Place, state.OpponentRound, reader.Status,
                string.Join(",", state.Board ?? []), string.Join(",", state.Shop ?? []), string.Join(",", state.OpposingBoard ?? []),
                string.Join(",", state.Hand ?? []), string.Join(",", state.Choices ?? []), state.UpgradeCost,
                CurrentDuel()?.Turn, state.InCombatAnimation, state.Deity, state.Partner, state.Power, state.RollCost, state.ShopFrozen, state.RecruitControlsObserved,
                string.Join(",", state.Partner?.Board ?? []), string.Join(",", state.Transfers ?? []));
            if (!demo && !openedCoach && ((page == 0 && liveSignature != signature) || (page == 6 && (changed || rated))))
                Render(page == 6 && historyReplaySource is { } source ? games.FirstOrDefault(game => game.Source == source) : null);
            if (deferredCoachMatch is { } deferred && (ratingResult.PendingMatch != deferred || read.MatchId != deferred))
            {
                deferredCoachMatch = null;
                if (!demo && foregroundIsGame && read.MatchId == deferred && read.Place is not null &&
                    page == 6 && historyReplaySource == deferred)
                    ActivateCoachWindow();
            }
            if (!demo && page == 2 && liveSignature != signature) redrawCompositionPaths?.Invoke();
            liveSignature = signature;
            UpdateStatus();
        }
        finally { busy = false; }
    }

    private bool TryOpenLiveCoach(string? path, bool ready, LiveState state)
    {
        if (!string.Equals(path, coachLogPath, StringComparison.OrdinalIgnoreCase))
        {
            coachLogPath = path;
            coachMatch = null;
            deferredCoachMatch = null;
        }
        if (!ready) return false;
        if (state is { Active: true, Round: > 0, MatchId: { } active })
        {
            coachMatch = active;
            return false;
        }
        if (state.Place is null || state.MatchId is not { } finished || coachMatch != finished ||
            games.FirstOrDefault(game => game.Source == finished) is not { } game ||
            storage.Read<Replay?>($"replay-{finished}.json", null)?.Timeline is not { Length: > 0 })
            return false;

        coachMatch = null;
        Navigate(6, game);
        if (ratingResult.PendingMatch == finished) deferredCoachMatch = finished;
        else ActivateCoachWindow();
        return true;
    }

    private void ActivateCoachWindow()
    {
        if (!IsVisible) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private int StoreResults(IEnumerable<LiveState> results, IEnumerable<Replay> replays)
    {
        int added = 0;
        foreach (var replay in replays)
        {
            var name = $"replay-{replay.Id}.json";
            var previous = storage.Read<Replay?>(name, null);
            if (previous is null || replay.Improves(previous))
            {
                Persist(() => storage.Write(name, replay));
                compositionRevision++;
            }
            if (games.Any(game => game.Source == replay.Id)) SaveAdviceOutcomes(replay);
        }
        foreach (var result in results)
        {
            if (result.Place is not int rank || result.MatchId is not string match || games.Any(g => g.Source == match)) continue;
            games.Add(new(result.ObservedAt ?? DateTime.Now, result.Hero.Length > 0 ? DisplayName(result.Hero) : "Héros inconnu", result.Mode, rank, null,
                "Importé depuis Power.log", match));
            if (adviceMatch == match && storage.Read<Replay?>($"replay-{match}.json", null) is { } finished)
                SaveAdviceOutcomes(finished);
            added++;
        }
        if (added > 0) { SaveGames(); compositionRevision++; }
        return added;
    }

    private void UpdateStatus()
    {
        ModeLabel.Text = demo ? "●  DÉMONSTRATION" : reader.Found ? "●  JOURNAL DÉTECTÉ" : "○  EN ATTENTE";
        ModeLabel.Foreground = demo ? B("Gold") : reader.Found ? B("Mint") : B("Muted");
        ModeButton.Content = demo ? "Quitter la démo" : "Voir la démo";
        Footer.Text = demo ? "Données fictives   •   " + reader.Status : reader.Status;
    }

    private void UpdateHud()
    {
        if (visualCapturing) return;
        if (closed || hwnd == 0) return;
        long now = Environment.TickCount64;
        bool draggable = Win.ControlDown();
        nint foreground = Win.GetForegroundWindow();
        nint root = Win.RootWindow(foreground);
        nint owner = foreground == 0 ? 0 : Win.GetAncestor(foreground, 3);
        bool IsHud(nint handle) => handle != 0 && (compositionHud?.Handle == handle ||
            hudWindows.Values.Any(window => window.Handle == handle));
        bool editing = gameHandle != 0 && (IsHud(root) || IsHud(owner));
        bool dragging = draggable && trackedForeground == gameHandle &&
            (compositionHud is { IsDragging: true } || hudWindows.Values.Any(window => window.IsDragging));
        nint target = hudContinuity.Target(root, gameHandle, editing, now, dragging);
        if (trackedForeground != target)
        {
            trackedForeground = target;
            foregroundIsGame = false;
            Win.GetWindowThreadProcessId(target, out var pid);
            if (target != 0 && pid > 0)
            {
                try
                {
                    using var process = System.Diagnostics.Process.GetProcessById((int)pid);
                    foregroundIsGame = process.ProcessName.Equals("Hearthstone", StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        RefreshLiveForecast();
        bool preview = previewHud && target == hwnd;
        var duel = CurrentDuel();
        var state = StateForScreen(duel);
        var hudForecast = CombatForecastForHud(duel);
        bool resultOnly = !state.Active && hudForecast is { ConfirmedOutcome: not BattleOutcome.Unknown } &&
            !prefs.HudStreamer && HudLayout.For(prefs)[HudModule.Combat].Enabled;
        if ((!prefs.Hud || !foregroundIsGame || !state.Active && !resultOnly) && !preview ||
            target == 0 || Win.IsIconic(target))
        {
            ConcealHud();
            return;
        }
        var point = new Win.Point();
        if (!Win.GetClientRect(target, out var rect) || rect.Right < 350 || rect.Bottom < 330 || !Win.ClientToScreen(target, ref point))
        {
            if (!foregroundIsGame || !hudContinuity.RecentSurface(gameHandle, now)) ConcealHud();
            return;
        }
        if (foregroundIsGame && gameHandle != target) SetGameWindow(target);
        if (foregroundIsGame && root == target) hudContinuity.ObserveSurface(target, now);
        (hudWheel ??= new(QueueHudResize)).Start();
        var example = demo;
        var placements = HudLayout.For(prefs);
        UpdateCompositionMatch(state);
        var locked = LockedShopTarget();
        var shopTarget = prefs.HudStreamer || preview || state.Fight || state.InCombatAnimation || state.Shop is not { Length: > 0 }
            ? null : ShopTargetFor(state, locked);
        var marks = PlanMarks(state, shopTarget);
        var targetCards = prefs.HudStreamer || state.Fight ? [] : WishlistInShop(state);
        var wishlistOffers = CompositionOfferAdvice.ForWishlist(state, catalog,
            targetCards.Select(item => (item.Card, prefs.WishlistSignals.GetValueOrDefault(item.Card.Id))))
            .ToDictionary(item => item.Offer.Slot);
        foreach (var item in wishlistOffers.Values) marks[item.Offer.Id] = true;
        var wishlistBuys = wishlistOffers.Values.Where(item => item.Action == CompositionOfferAction.Buy).ToArray();
        var compositionOffers = CompositionOfferAdvice.For(state, catalog, shopTarget, wishlistOffers.Keys.ToHashSet(),
            wishlistBuys.Sum(item => item.Offer.Price ?? 3), wishlistBuys.Length);
        var shopAdvice = wishlistOffers.Values.Concat(compositionOffers).ToArray();
        var heroChoices = prefs.HudStreamer || preview ? null : HeroChoiceLines(state);
        var panels = preview ? HudSample(prefs.HudStreamer) :
            HudLayout.Panels(state, example, prefs.Compact, prefs.HudStreamer, prefs.Tribes,
                targetCards.Select(x => TargetLabel(x.Card, x.Owned, x.Goal) +
                    (wishlistOffers.TryGetValue(x.Card.Slot, out var item) ? $" · {item.Label}" : "")).ToArray(), DisplayName, DisplayName,
                forecast: hudForecast,
                alerts: LiveTrainingAlerts(state), visual: VisualHud(state), planCards: marks, face: Face,
                heroChoices: heroChoices, play: prefs.HudStreamer ? null : RecruitmentPlay(state),
                meta: prefs.HudStreamer || demo ? null : CurrentMetaLine(state),
                lineupAdvice: shopAdvice.Select(item =>
                {
                    var face = Face(item.Offer.Id);
                    if (face is not null)
                        face = face with { Rules = face.Rules + $"\n\n{AdviceSource(item)}\n{item.Label} · {item.Reason}" };
                    return new HudLine(DisplayName(item.Offer), item.Label, item.Tone, item.Core, face);
                }).ToArray());
        if (resultOnly) panels = panels.Where(panel => panel.Spec.Module == HudModule.Combat).ToArray();
        var soundKey = string.Join("|", actual.MatchId, actual.Round, string.Join(",", targetCards.Select(x => x.Card.Id).Distinct().Order()));
        if (foregroundIsGame && !demo && prefs.WishlistSound && placements[HudModule.Wishlist].Enabled &&
            targetCards.Length > 0 && soundSignature != soundKey)
            System.Media.SystemSounds.Asterisk.Play();
        soundSignature = soundKey;
        var area = new HudBounds(point.X, point.Y, rect.Right, rect.Bottom);
        int turnPanelHeight = PrepareTurnPlanControls(!preview && !prefs.HudStreamer && placements[HudModule.Shop].Enabled);
        uint dpi = Win.GetDpiForWindow(target);
        var pixels = (dpi == 0 ? 96 : dpi) / 96.0;
        double preferredScale = HudLayout.UserScale(prefs.HudScale);
        double scale = HudLayout.InGameScale(preferredScale, area, pixels);
        foreach (var (module, window) in hudWindows)
        {
            if (!placements[module].Enabled || !panels.Any(p => p.Spec.Module == module))
                window.Conceal();
        }
        foreach (var model in panels)
        {
            bool wishlist = model.Spec.Module == HudModule.Wishlist;
            bool shop = model.Spec.Module == HudModule.Shop;
            var panel = wishlist ? model with { Caption = "Recherche et cibles", ExtraHeight = WishlistControlsHeight } :
                shop && turnPanelHeight > 0 ? model with { Lines = model.Lines.Take(3).ToArray(), ExtraHeight = turnPanelHeight } : model;
            double panelScale = HudLayout.FitScale(preferredScale * HudLayout.RelativeScale(prefs, panel.Spec.Module),
                panel, area, pixels);
            double pixelScale = panelScale * pixels;
            var placement = placements[panel.Spec.Module];
            if (!placement.Enabled) continue;
            if (!hudWindows.TryGetValue(panel.Spec.Module, out var window))
            {
                hudWindows[panel.Spec.Module] = window = new HudWindow { Art = hudArt };
                if (shop) window.AttachControls(turnPlanControls!);
                if (wishlist)
                    window.AttachControls(WishlistSearchPanel(embedded: true));
                if (shop || wishlist)
                {
                    window.PreviewKeyDown += (_, args) =>
                    {
                        if (args.Key != System.Windows.Input.Key.Escape || gameHandle == 0) return;
                        Win.SetForegroundWindow(gameHandle);
                        args.Handled = true;
                    };
                }
            }
            var module = panel.Spec.Module;
            window.Dragged = (x, y) =>
            {
                placements[module] = HudLayout.Reposition(area, placements[module], panel.Spec, panel.Height, pixelScale, x, y);
                prefs.HudMoves[module] = prefs.HudMoves.GetValueOrDefault(module) + 1;
                SavePreferences();
            };
            window.UpdateDrag(draggable);
            var bounds = HudLayout.Resolve(area, placements[module], panel.Spec, panel.Height, pixelScale);
            window.Present(panel, bounds, panelScale, HudLayout.Opacity(prefs.Opacity));
            if (module == HudModule.Combat && foregroundIsGame && !preview && !demo &&
                state is { Fight: true, MatchId: { } activeMatch } && duel?.Match == activeMatch &&
                ReferenceEquals(forecastDuel, duel) && liveForecast is { } projection &&
                ReferenceEquals(window.DisplayedPanel, panel))
                forecastCapture.Record(activeMatch, duel.Turn, panel, projection);
        }
        if (!preview && !resultOnly)
        {
            PresentTavernLayers(state, area, pixels, scale, marks, shopAdvice.ToDictionary(item => item.Offer.Slot));
            PresentHeroBadges(heroChoices, area, pixels, scale);
            PresentCompositionHud(state, area, pixels, preferredScale * HudLayout.RelativeScale(prefs, HudModule.Compositions), draggable);
            PresentRivalBoard(state, area, pixels, preferredScale * HudLayout.RelativeScale(prefs, HudModule.Scout), draggable);
        }
        else
        {
            HideTavernLayers();
            compositionHud?.Conceal();
            foreach (var window in heroBadges.Values) window.Conceal();
            rivalTip?.Conceal();
        }
        if (!prefs.HudStreamer) PresentCardPreview(area, pixels, scale);
        else cardTip?.Conceal();

        string AdviceSource(CompositionOfferAdvice item) => wishlistOffers.ContainsKey(item.Offer.Slot) ? "Wishlist" :
            $"{(locked is null ? "Compo conseillée" : "Compo verrouillée")} · {item.Lineup}";
    }

    private void ConcealHud()
    {
        hudWheel?.Stop();
        hudContinuity.ClearSurface();
        foreach (var window in hudWindows.Values) window.Conceal();
        cardTip?.Conceal();
        compositionHud?.Conceal();
        rivalTip?.Conceal();
        foreach (var window in heroBadges.Values) window.Conceal();
        HideTavernLayers();
    }

    private void SetGameWindow(nint target)
    {
        gameHandle = target;
        Win.GetWindowThreadProcessId(target, out uint pid);
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            var version = process.MainModule?.FileVersionInfo;
            var installed = StrategyLibrary.Patch(version?.ProductVersion) ?? StrategyLibrary.Patch(version?.FileVersion);
            if (installed == "37.2.0") installed = "37.2.1";
            if (installed is null || installed == prefs.StrategyPatch) return;
            prefs.StrategyPatch = installed;
            playState = null;
            tipState = null;
            compositionHudKey = null;
            SavePreferences();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private VisibleDuel? CurrentDuel() => !demo && actual.PresentedDuel is { } duel && duel.Fresh(DateTime.Now) ? duel : null;

    private LiveState StateForScreen(VisibleDuel? duel)
    {
        var state = State;
        if (duel is not null)
            return state with
            {
                Active = true, Fight = true, Place = null, Round = duel.Round, OpponentRound = duel.Round,
                Board = duel.Friendly, OpposingBoard = duel.Enemy, OpponentTier = duel.EnemyTier, Tier = duel.Tier,
                Life = duel.Life, Armor = duel.Armor, DamageCap = duel.Cap, Gold = null, Triples = null,
                Shop = [], Choices = [], Hand = [], UpgradeCost = null, RecruitmentStartedAt = null
            };
        if (!demo && state.MatchId is not null && state.InCombatAnimation && (!state.Fight || !state.Active))
            return state with { Active = true, Fight = true, Place = null, Board = [], Shop = [], Choices = [], Hand = [],
                Gold = null, UpgradeCost = null, RecruitmentStartedAt = null };
        return state;
    }

    private void ToggleDemo(object sender, RoutedEventArgs e)
    {
        demo = !demo;
        previewHud = false;
        Render();
        UpdateHud();
    }

    private void Navigate(int index, Partie? replay = null, int compositionSection = 0)
    {
        page = index;
        PageLabel.Text = Labels[index];
        Navigation.Children.Clear();
        for (int i = 0; i < Labels.Length; i++)
        {
            int destination = i;
            var item = Row();
            item.Children.Add(T(Glyphs[i], 15, i == index ? "Gold" : "Muted", right: 12, font: "Segoe MDL2 Assets"));
            item.Children.Add(T(Labels[i], 14, i == index ? "Gold" : "Ink", strong: i == index));
            var button = Btn(item, () => Navigate(destination));
            System.Windows.Automation.AutomationProperties.SetName(button, Labels[i]);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(12, 11, 6, 11);
            button.Background = i == index ? ColorBrush("#2B1D42") : Brushes.Transparent;
            button.BorderBrush = i == index ? ColorBrush("#60428A") : Brushes.Transparent;
            button.Margin = new Thickness(0, 0, 0, 5);
            Navigation.Children.Add(button);
        }
        Scroll.ScrollToTop();
        Render(replay, compositionSection);
        if (pageAnimations)
            PageBody.BeginAnimation(OpacityProperty, new DoubleAnimation(.72, 1, TimeSpan.FromMilliseconds(130))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void Render(Partie? replay = null, int compositionSection = 0)
    {
        PageBody.Children.Clear();
        UpdateStatus();
        switch (page)
        {
            case 0: Dashboard(); break;
            case 1: Catalogue(); break;
            case 2: Compositions(compositionSection); break;
            case 3: Simulator(); break;
            case 4: Planner(); break;
            case 5: Training(); break;
            case 6: History(replay); break;
            case 7: Settings(); break;
        }
    }

    private static TextBlock T(string content, double size = 14, string color = "Ink", bool strong = false,
        double top = 0, double right = 0, double bottom = 0, string font = "Segoe UI") => new()
    {
        Text = content, Foreground = B(color), FontSize = size, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        FontFamily = new FontFamily(font), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, right, bottom),
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Button Btn(object content, Action? click = null, bool main = false)
    {
        var button = new Button { Content = content, Margin = new Thickness(0, 0, 8, 0) };
        if (main)
        {
            button.Background = B("Gold");
            button.Foreground = ColorBrush("#1C1611");
            button.BorderBrush = B("Gold");
            button.FontWeight = FontWeights.SemiBold;
        }
        if (click is not null) button.Click += (_, _) => click();
        return button;
    }

    private static TextBox Input(string value, string name, bool lines = false)
    {
        var box = new TextBox { Text = value, MinHeight = 38, AcceptsReturn = lines, TextWrapping = lines ? TextWrapping.Wrap : TextWrapping.NoWrap };
        if (lines) box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        return box;
    }

    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal };
    private static WrapPanel Wrap() => new();
    private static Border Panel(UIElement child, double padding = 17) => new()
    {
        Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(10), Background = B("Panel"),
        BorderBrush = B("Line"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 13)
    };

    private static Grid Split(UIElement first, UIElement second, double firstWeight = 1, double secondWeight = 1)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(firstWeight, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(13) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(secondWeight, GridUnitType.Star) });
        grid.Children.Add(first);
        Grid.SetColumn(second, 2);
        grid.Children.Add(second);
        return grid;
    }

    private void Heading(string title, string? subtitle = null)
    {
        PageBody.Children.Add(T(title, 35, strong: true, font: "Georgia", bottom: subtitle is null ? 16 : 5));
        if (subtitle is not null) PageBody.Children.Add(T(subtitle, 14, "Muted", bottom: 17));
    }

    private static void Add(StackPanel panel, params UIElement[] elements)
    {
        foreach (var element in elements) panel.Children.Add(element);
    }

    private static Border Chip(string label, string tone = "Muted")
    {
        return new Border
        {
            Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(0, 0, 7, 6), CornerRadius = new CornerRadius(5),
            BorderBrush = B("Line"), BorderThickness = new Thickness(1), Background = ColorBrush("#241936"),
            Child = T(label, 11, tone, true)
        };
    }

    private static Border Divider() => new() { Height = 1, Background = B("Line"), Margin = new Thickness(0, 8, 0, 8) };
    private static string Val(int? n) => n?.ToString(CultureInfo.CurrentCulture) ?? "—";
    private string DisplayName(string id) => catalog.Find(id)?.Name ?? id;
    private string DisplayName(Observation card) => catalog.Find(card.Id)?.Name ?? card.Name;

    private void Dashboard()
    {
        var s = StateForScreen(CurrentDuel());
        var hero = new Grid { ClipToBounds = true };
        var linear = new LinearGradientBrush { StartPoint = new Point(0, .4), EndPoint = new Point(1, .6) };
        linear.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#20152E"), 0));
        linear.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#382453"), .62));
        linear.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#502F60"), 1));
        hero.Background = linear;
        hero.Children.Add(Emblem());
        var intro = new StackPanel { Margin = new Thickness(23, 18, 145, 18) };
        var state = Row();
        state.Children.Add(Chip(demo ? "DÉMONSTRATION" : s.Active ? "EN PARTIE" : "HORS PARTIE", "Violet"));
        if (s.Round > 0) state.Children.Add(Chip("TOUR " + s.Round, "Gold"));
        var heroText = T(s.Hero.Length > 0 ? DisplayName(s.Hero) : s.Active ? "Partie détectée" : "Prêt pour la taverne",
            34, strong: true, bottom: 5, font: "Georgia");
        var subtitle = s.Place is int rank ? $"Place finale · {rank}" : s.Active
            ? s.Phase + (s.HeroPower.Length > 0 ? $" · {DisplayName(s.HeroPower)}" : "")
            : "L’overlay s’affiche sur Hearthstone pendant une partie.";
        Add(intro, state, heroText, T(subtitle, 14, "Muted", bottom: 12));
        var actions = Wrap();
        actions.Children.Add(Btn(s.Active ? "Aperçu du HUD" : "Configurer les journaux", () =>
        {
            if (!StateForScreen(CurrentDuel()).Active) { Navigate(7); return; }
            previewHud = !previewHud;
            UpdateHud();
        }, true));
        actions.Children.Add(Btn("Ouvrir le catalogue", () => Navigate(1)));
        intro.Children.Add(actions);
        hero.Children.Add(intro);
        var heroPanel = Panel(hero, 0);
        heroPanel.ClipToBounds = true;
        PageBody.Children.Add(heroPanel);

        var metrics = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -9, 0) };
        foreach (var (title, value, color) in new[]
        {
            (s.Mode == "Duo" ? "VIE / ARMURE DE L’ÉQUIPE" : "VIE / ARMURE", s.Life is null ? "—" : $"{s.Life} / {Val(s.Armor)}", "Mint"),
            ("OR", Val(s.Gold), "Gold"),
            (s.UpgradeCost is int cost ? $"MONTÉE · {cost} OR" : "NIVEAU TAVERNE", Val(s.Tier), "Ink"),
            ("TRIPLES", Val(s.Triples), "Ink")
        })
        {
            var stack = new StackPanel();
            Add(stack, T(title, 11, "Muted", true, bottom: 3), T(value, 27, color, true));
            var tile = Panel(stack, 12);
            tile.Margin = new Thickness(0, 0, 9, 13);
            metrics.Children.Add(tile);
        }
        PageBody.Children.Add(metrics);
        visualHintPanel = new StackPanel();
        PageBody.Children.Add(visualHintPanel);
        DrawVisualHints(s);
        if (s.Deity is { } deity)
            PageBody.Children.Add(Panel(T($"Divinité observée · {deity.Name} {deity.Stats} · éveil après {deity.Required} Aberrations alliées mortes",
                14, "Violet", strong: true), 12));
        forecastCard = new StackPanel();
        PageBody.Children.Add(forecastCard);
        RenderForecast();

        var study = demo ? null : StudyFor(s);
        var recruitment = s is { Active: true, Round: > 0, Fight: false, Place: null }
            ? Advisor.Review(s, catalog, CompositionFamilies(s), prefs.StrategyPatch, prefs.RecruitmentExperience,
                study, locked: LockedShopTarget()) : null;
        var shopBox = BoardPanel("Taverne observée", s.Shop ?? [], s.Fight ? "Combat en cours" : "Aucune carte observée.", offers: true,
            advice: recruitment?.Scores);
        var boardBox = BoardPanel("Votre plateau", s.Board ?? [], "Aucun serviteur observé.");
        PageBody.Children.Add(Split(Panel(boardBox, 14), Panel(shopBox, 14), 1.12, 1));
        if (recruitment is { Options.Length: > 0 }) PageBody.Children.Add(Panel(RecruitmentPanel(s, recruitment, study), 14));
        if (s.Mode == "Duo")
            PageBody.Children.Add(Panel(PartnerPanel(s.Partner, s.Board ?? [], s.Fight ? [] : s.Hand ?? [],
                (s.Transfers ?? []).TakeLast(5), s.Deity, s.Fight ? null : s.Gold), 14));

        var rival = BoardPanel("Dernier adversaire observé", s.OpposingBoard ?? [], "Le plateau apparaît après le premier combat détecté.",
            s.OpponentRound > 0 ? $"Tour {s.OpponentRound} · observation passée" : null);
        if (s.OpposingBoard?.Length > 0)
            rival.Children.Add(Btn("Comparer les plateaux", () => { ImportBoards(); Navigate(3); }, true));
        var context = new StackPanel();
        Add(context, T("Types du lobby", 17, strong: true, bottom: 8));
        var tribes = Wrap();
        foreach (var tribe in demo && prefs.Tribes.Count == 0 ? new List<string> { "Méca", "Dragons", "Bêtes", "Pirates", "Nagas" } : prefs.Tribes)
            tribes.Children.Add(Chip(tribe, "Mint"));
        Add(context, tribes, T(prefs.Tribes.Count == 0 && !demo ? "Sélectionnez les types visibles au début de la partie." :
            "La sélection filtre le catalogue et les compositions.", 13, "Muted", bottom: 9),
            Btn("Modifier les types", () => Navigate(2, compositionSection: 1)));
        PageBody.Children.Add(Split(Panel(rival, 14), Panel(context, 14), 1.12, 1));
        if (s.Hand?.Length > 0)
            PageBody.Children.Add(Panel(BoardPanel("Votre main", s.Hand, ""), 14));
        if (s.Choices is { Length: > 0 } options)
        {
            var selection = new StackPanel();
            Add(selection, T("Choix observés", 17, strong: true, bottom: 8),
                T(string.Join("  ·  ", options.Select(DisplayName)), 14, "Violet"));
            PageBody.Children.Insert(2, Panel(selection, 14));
        }
    }

    private static FrameworkElement Emblem()
    {
        var grid = new Grid { Width = 157, Height = 157, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 13, 0), IsHitTestVisible = false };
        foreach (var diameter in new[] { 146, 115, 77 })
        {
            grid.Children.Add(new Ellipse { Width = diameter, Height = diameter, StrokeThickness = 1, Stroke = ColorBrush("#A78557"), Opacity = diameter == 115 ? .5 : .31 });
        }
        var compass = new Polygon
        {
            Points = new PointCollection([new(0, 44), new(34, 34), new(44, 0), new(54, 34), new(88, 44), new(54, 54),
                new(44, 88), new(34, 54)]), Fill = ColorBrush("#5D513C"), Stroke = B("Gold"), StrokeThickness = 1,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        grid.Children.Add(compass);
        grid.Children.Add(new Ellipse { Height = 11, Width = 11, Fill = B("Mint"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        return grid;
    }

    private StackPanel BoardPanel(string title, Observation[] cards, string empty, string? tag = null, bool offers = false,
        IReadOnlyDictionary<Observation, ShopAdvice>? advice = null)
    {
        var box = new StackPanel();
        var heading = new DockPanel();
        if (tag is not null)
        {
            var badge = Chip(tag, "Gold");
            DockPanel.SetDock(badge, Dock.Right);
            heading.Children.Add(badge);
        }
        heading.Children.Add(T(title, 17, strong: true, bottom: 8));
        box.Children.Add(heading);
        if (cards.Length == 0) box.Children.Add(T(empty, 13, "Muted", bottom: 5));
        var wanted = offers ? WishlistInShop(State) : [];
        bool showScores = false;
        foreach (var card in cards)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 3) };
            var stat = T(card.Summary, 12, "Gold", true);
            DockPanel.SetDock(stat, Dock.Right);
            row.Children.Add(stat);
            var slot = T(card.Tier > 0 ? "N" + card.Tier : "·", 11, "Mint", true, right: 8);
            DockPanel.SetDock(slot, Dock.Left);
            row.Children.Add(slot);
            var target = wanted.FirstOrDefault(x => x.Card.Slot == card.Slot);
            var name = target.Card is not null ? TargetLabel(card, target.Owned, target.Goal) : DisplayName(card);
            var text = T(name, 13, target.Card is not null ? "Gold" : "Ink", bottom: 1);
            if (advice?.TryGetValue(card, out var suggestion) == true)
            {
                var score = Chip(suggestion.Score.ToString() + "/100", "Violet");
                score.ToolTip = string.Join(Environment.NewLine, suggestion.Reasons);
                DockPanel.SetDock(score, Dock.Right);
                row.Children.Add(score);
                showScores = true;
            }
            row.Children.Add(text);
            box.Children.Add(row);
        }
        if (showScores)
        {
            box.Children.Add(T("Scores heuristiques · survolez pour voir le calcul", 11, "Muted", top: 4));
            if (wanted.Length > 0 && State.Gold is int gold)
                box.Children.Add(T(wanted.All(item => (item.Card.Price ?? 3) > gold) ? "Cible repérée · envisagez le gel si l’or manque." :
                    "Cible repérée · comparez l’achat au budget du tour.", 11, "Muted", top: 4));
        }
        return box;
    }

    private (Observation Card, int Owned, int Goal)[] WishlistInShop(LiveState state)
    {
        var owned = (state.Board ?? []).Concat(state.Hand ?? []).ToArray();
        return (state.Shop ?? []).Where(x => prefs.Favorites.Contains(x.Id)).
            OrderByDescending(x => prefs.TargetPriority.GetValueOrDefault(x.Id, 1))
            .Select(x => (Card: x, Owned: owned.Count(item => item.Id == x.Id),
                Goal: prefs.TargetCopies.GetValueOrDefault(x.Id, 3)))
            .Where(x => x.Owned < x.Goal).ToArray();
    }

    private string TargetLabel(Observation card, int owned, int goal)
    {
        var signals = prefs.WishlistSignals.GetValueOrDefault(card.Id);
        string prefix = signals == WishlistSignal.None ? (owned == 2 ? "Triple possible" : "★") :
            (signals.HasFlag(WishlistSignal.Buy) ? "🛒 " : "") + (signals.HasFlag(WishlistSignal.Freeze) ? "❄ " : "");
        return $"{prefix.TrimEnd()} · {DisplayName(card)} ({owned}/{goal})";
    }

    private void ImportBoards()
    {
        var duel = CurrentDuel();
        var s = StateForScreen(duel);
        UseObservedBoards(s.Board ?? [], s.OpposingBoard ?? [], s.Tier, s.OpponentTier, s.Life, s.Armor,
            $"Adversaire importé depuis le tour {s.OpponentRound}. Un plateau observé peut avoir changé.", s.DamageCap,
            (s.Board ?? []).Any(x => DeitySpec.IsCard(x.Id)) ? null : s.Deity, duel?.EnemyDeity, duel?.FriendlyHand, duel?.FriendlyHandState,
            duel?.UndeadAttack, duel?.BloodGems, duel?.Tentacles, duel?.Secrets, duel?.Beasts);
        var scenario = PlacementScenario.From(s)?.Duel ?? duel;
        if (scenario is not null && (s.Board ?? []).SequenceEqual(scenario.Friendly) &&
            (s.OpposingBoard ?? []).SequenceEqual(scenario.Enemy) &&
            ForecastInput.Prepare(scenario, catalog, out _) is { } input)
        {
            simulationSummonHands = input.SummonHands;
            simulationLeftHand = simulationSummonHands?.Friendly?.ToString() ?? simulationLeftHand;
            simulationRightHand = simulationSummonHands?.Enemy?.ToString() ?? "";
            if (input.Unmodelled.Length > 0) simulationCoverage = string.Join(" · ", input.Unmodelled);
        }
    }

    private void UseObservedBoards(Observation[] friendly, Observation[] enemy, int? tier, int? opponentTier,
        int? life, int? armor, string source, int? cap, DeitySpec? deity = null, DeitySpec? enemyDeity = null,
        int? hand = null, CombatHandState? handState = null, CombatUndeadBonuses? undeadAttack = null,
        CombatBloodGems? bloodGems = null, CombatTentacles? tentacles = null, CombatSecrets? secrets = null, CombatBeastBonuses? beasts = null)
    {
        simulateDuos = false;
        var first = CombatImport.Compile(friendly, catalog, deity, hand, handState, bloodGems?.Friendly);
        var second = CombatImport.Compile(enemy, catalog, enemyDeity, gems: bloodGems?.Enemy);
        simulationLeft = first.Lines;
        simulationRight = second.Lines;
        simulationLeftTier = tier?.ToString() ?? "";
        simulationRightTier = opponentTier?.ToString() ?? "";
        simulationHitPoints = life is > 0 ? life + (armor ?? 0) : null;
        simulationSource = source;
        simulationOpening = null;
        useSimulationOpening = false;
        simulationLeftDeity = deity?.Input ?? "";
        simulationRightDeity = enemyDeity?.Input ?? "";
        simulationEnemyDeityRemaining = enemyDeity?.Remaining;
        simulationLeftHand = hand?.ToString() ?? "";
        simulationLeftHandState = handState;
        simulationSummonHands = null;
        simulationUndeadAttack = undeadAttack;
        simulationBloodGems = bloodGems;
        simulationTentacles = tentacles;
        simulationSecrets = secrets;
        simulationBeasts = beasts;
        simulationRightHand = "";
        simulationCap = cap?.ToString() ?? "";
        var notes = new List<string>();
        int recipes = first.VerifiedEffects + second.VerifiedEffects;
        if (recipes > 0) notes.Add($"{recipes} serviteur(s) dont l’effet est pris en compte ou déjà reflété dans le plateau observé.");
        var unsupported = first.Unmodelled.Concat(second.Unmodelled).Distinct().ToArray();
        if (unsupported.Length > 0) notes.Add($"Texte indisponible ou effet hors modèle : {string.Join(" · ", unsupported)}.");
        if (first.UnknownTiers + second.UnknownTiers > 0)
            notes.Add($"{first.UnknownTiers + second.UnknownTiers} niveau(x) inconnu(s) saisi(s) à 1. Vous pouvez les corriger.");
        if (first.Omitted + second.Omitted > 0)
            notes.Add($"{first.Omitted + second.Omitted} serviteur(s) écarté(s) avec une vie nulle ou absente.");
        simulationCoverage = notes.Count > 0 ? string.Join(Environment.NewLine, notes) : null;
        lastOdds = null;
        simulationStatus = "";
    }

    private void SavePreferences()
    {
        playState = null;
        tipState = null;
        Persist(() => storage.Write("reglages.json", prefs));
    }
    private void SaveGames() => Persist(() => storage.Write("parties.json", games));
    private void Persist(Action save)
    {
        try { save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "Enregistrement local impossible", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    internal async Task VerifyPages(string directory)
    {
        storage.Write(TrainingFile, new SavedTraining("Taverne", new() { ["Taverne"] = MacroEngine.Default }));
        var lpFixture = new Partie(new DateTime(2026, 12, 14), "Héros test LP", "Solo", 6, null, "Importé depuis Power.log", new string('A', 64));
        games.RemoveAll(game => game.Source == lpFixture.Source || game.Hero is "Héros de vérification" or "Héros Duos de vérification");
        games.Add(lpFixture);
        Navigate(6);
        var lpButton = Descendants(PageBody).OfType<Button>().Single(button =>
            System.Windows.Automation.AutomationProperties.GetName(button).StartsWith("Saisir la variation de LP · Héros test LP", StringComparison.Ordinal));
        var fillPoints = Dispatcher.InvokeAsync(() =>
        {
            var dialog = Application.Current.Windows.OfType<Window>().Single(window => window.Owner == this && window.Title == "Variation de LP");
            try
            {
                var input = Descendants(dialog).OfType<TextBox>().Single();
                input.Text = "−42";
                Descendants(dialog).OfType<Button>().Single(button => button.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }, DispatcherPriority.ApplicationIdle);
        lpButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await fillPoints;
        if (storage.Read<Partie[]>("parties.json", []).Single(game => game.Source == lpFixture.Source) != lpFixture with { Mmr = -42 } ||
            !Descendants(PageBody).OfType<TextBlock>().Any(label => label.Text == "-42 LP") ||
            ParseHistoryPoints("+95") != 95 || ParseHistoryPoints("0") != 0 || ParseHistoryPoints(" ") is not null)
            throw new InvalidOperationException("Les LP de la partie importée doivent rester liés à son replay et actualiser la ligne.");
        games.Remove(lpFixture with { Mmr = -42 });
        SaveGames();
        for (int i = Labels.Length - 1; i >= 0; i--)
        {
            Navigate(i);
            var root = (FrameworkElement)Content;
            root.UpdateLayout();
            if (PageBody.Children.Count == 0) throw new InvalidOperationException($"Page vide : {Labels[i]}");
            if (i is 0 or 1 or 2 or 3) Diagnostics.Capture(root, System.IO.Path.Combine(directory, $"ecran-{i}.png"));
        }
        storage.Write("reference-battlebytes.json", new PublicReference(DateTimeOffset.UtcNow, "test", 40, [],
            [new(["BG_A"], 20, 4, .5, "BEAST")], Families: [new(["BG_A"], 20, 4, .5, "BEAST")],
            Archetypes: [new(["BG_A"], 20, 4, .5, "BEAST"), new(["BG_B"], 20, 4, .5, "DEMON")],
            PendingArchetypes: [new(["BG_C"], 0, 0, 0, "DRAGON")]));
        metaWatch = null;
        Navigate(2);
        var battleBytes = Descendants(PageBody).OfType<ListBox>().Single(item =>
            System.Windows.Automation.AutomationProperties.GetName(item) == "Liste des compositions BattleBytes");
        var detail = Descendants(PageBody).OfType<StackPanel>().Single(item =>
            System.Windows.Automation.AutomationProperties.GetName(item) == "Cartes de la composition BattleBytes");
        if (battleBytes.Items.Count != 2 || battleBytes.SelectedIndex != 0 ||
            !Descendants(detail).OfType<TextBlock>().Any(item => item.Text == "Cartes principales"))
            throw new InvalidOperationException("Les variantes BattleBytes et leurs cartes doivent s’afficher à l’ouverture.");
        string firstBattleBytes = detail.Children.OfType<TextBlock>().First().Text;
        battleBytes.SelectedIndex = 1;
        if (detail.Children.OfType<TextBlock>().First().Text == firstBattleBytes)
            throw new InvalidOperationException("La sélection BattleBytes doit actualiser les cartes.");
        var battleBytesGroups = Descendants(PageBody).OfType<ComboBox>().Single(item =>
            System.Windows.Automation.AutomationProperties.GetName(item) == "Catégorie BattleBytes");
        foreach (var (group, count) in new[] { ("Familles", 1), ("Références", 1), ("En observation", 1) })
        {
            battleBytesGroups.SelectedItem = group;
            if (battleBytes.Items.Count != count)
                throw new InvalidOperationException($"Catalogue BattleBytes incomplet pour {group}.");
        }
        var searchBattleBytes = Descendants(PageBody).OfType<TextBox>().Single(item =>
            System.Windows.Automation.AutomationProperties.GetName(item) == "Rechercher une carte BattleBytes");
        battleBytesGroups.SelectedItem = "Variantes";
        searchBattleBytes.Text = DisplayName(Meta.BattleBytesCompositions.Archetypes![0].Cards[0]);
        if (battleBytes.Items.Count is 0 or >= 2)
            throw new InvalidOperationException("La recherche BattleBytes doit filtrer les compositions par carte.");
        searchBattleBytes.Text = "xyz introuvable";
        if (battleBytes.Items.Count != 0 || !Descendants(detail).OfType<TextBlock>()
            .Any(item => item.Text == "Aucune composition pour ces filtres."))
            throw new InvalidOperationException("La recherche BattleBytes doit afficher son état vide.");
        var compactBattleBytes = BattleBytesPanel(compact: true, new LiveState { Active = true });
        var compactList = Descendants(compactBattleBytes).OfType<ComboBox>().Single(item =>
            System.Windows.Automation.AutomationProperties.GetName(item) == "Liste des compositions BattleBytes");
        if (compactList.Items.Count != 2 || compactList.SelectedIndex != 0)
            throw new InvalidOperationException("Le HUD BattleBytes doit afficher les variantes avant de connaître le lobby.");
        var lockButton = Descendants(compactBattleBytes).OfType<Button>().Single(button =>
            System.Windows.Automation.AutomationProperties.GetName(button) == "Verrouillage de la composition BattleBytes");
        if (!lockButton.IsEnabled) throw new InvalidOperationException("La carte fictive doit pouvoir être suivie.");
        lockButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var testMarket = new LiveState(Active: true, Round: 5, Gold: 3, Mode: "Solo", Hand: [],
            Shop: [new("BG_A", "", 4, 6, 2, 1, "", Price: 3)], ShopFrozen: false);
        var target = LockedShopTarget(testMarket);
        if (CompositionOfferAdvice.For(testMarket, catalog, target) is not [{ Action: CompositionOfferAction.Buy }] ||
            CompositionOfferAdvice.For(testMarket with { Gold = 0 }, catalog, target) is not [{ Action: CompositionOfferAction.Freeze }] ||
            PlanMarks(testMarket, target).GetValueOrDefault("BG_A") != true)
            throw new InvalidOperationException("Le verrou BattleBytes doit produire des conseils et marquer la pièce dans la boutique.");
        FollowComposition(null, []);
        prefs.Favorites.Remove("BG_B");
        prefs.WishlistSignals.Remove("BG_B");
        Navigate(1);
        var type = Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Catégorie");
        type.IsDropDownOpen = true;
        UpdateLayout();
        type.IsDropDownOpen = false;
        type.SelectedItem = "Sort";
        var catalogResults = PageBody.Children.OfType<StackPanel>().Last();
        if (Descendants(catalogResults).OfType<TextBlock>().Any(x => x.Text == "Garde de cuivre"))
            throw new InvalidOperationException("Le filtre Sort n’a pas masqué les serviteurs.");
        var wishlist = Descendants(PageBody).OfType<Button>().First(x =>
            System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Wishlist · ", StringComparison.Ordinal));
        var id = "BG_BONUS";
        bool favoriteBefore = prefs.Favorites.Contains(id);
        wishlist.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (prefs.Favorites.Contains(id) == favoriteBefore) throw new InvalidOperationException("La wishlist n’a pas été modifiée.");
        var catalogModeFilter = Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Exclusivité Duos");
        catalogModeFilter.SelectedItem = "Exclusivités Duos";
        var filtered = Descendants(catalogResults).OfType<TextBlock>().Select(x => x.Text).ToArray();
        if (!filtered.Contains("Portail de test") || filtered.Contains("Pièce du capitaine"))
            throw new InvalidOperationException("Le filtre Duos doit afficher les seules exclusivités signalées.");
        catalogModeFilter.SelectedItem = "Sans exclusivités Duos";
        if (Descendants(catalogResults).OfType<TextBlock>().Any(x => x.Text == "Portail de test"))
            throw new InvalidOperationException("Le filtre doit masquer les exclusivités Duos.");
        type.SelectedItem = "Toutes";
        var timewarp = Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Chronodistorsion");
        timewarp.SelectedItem = "Chronodistorsion mineure";
        var names = Descendants(catalogResults).OfType<TextBlock>().Select(x => x.Text).ToArray();
        if (!names.Contains("Carte mineure de test") || names.Contains("Carte majeure de test"))
            throw new InvalidOperationException("Le filtre mineur doit sélectionner le premier pool.");
        timewarp.SelectedItem = "Chronodistorsion majeure";
        names = Descendants(catalogResults).OfType<TextBlock>().Select(x => x.Text).ToArray();
        if (!names.Contains("Carte majeure de test") || names.Contains("Carte mineure de test"))
            throw new InvalidOperationException("Le filtre majeur doit sélectionner le second pool.");
        timewarp.SelectedItem = "Catalogue standard";
        type.SelectedItem = "Sort";
        var lastPatch = Descendants(PageBody).OfType<Expander>().Single(x => Equals(x.Header, "Derniers changements du catalogue"));
        lastPatch.IsExpanded = true;
        if (!Descendants(lastPatch).OfType<TextBlock>().Any(x => x.Text.Contains("PV · 7 → 6", StringComparison.Ordinal)))
            throw new InvalidOperationException("Le catalogue doit afficher les statistiques avant et après le changement.");
        var wishlistQuery = Descendants(PageBody).OfType<TextBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Rechercher une carte pour la wishlist");
        wishlistQuery.Text = "garde cuivre";
        var suggestion = Descendants(PageBody).OfType<Button>().Single(x =>
            x.Content is string label && label.StartsWith("+ Garde de cuivre", StringComparison.Ordinal));
        suggestion.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach (var toggle in new[] { "Alerte d’achat", "Alerte de gel" })
            Descendants(PageBody).OfType<Button>().Single(x => System.Windows.Automation.AutomationProperties.GetName(x) ==
                $"{toggle} · Garde de cuivre").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (prefs.WishlistSignals.GetValueOrDefault("BG_B") != (WishlistSignal.Buy | WishlistSignal.Freeze))
            throw new InvalidOperationException("Les options d’achat et de gel doivent fonctionner indépendamment.");
        prefs.Favorites.Remove("BG_B");
        prefs.WishlistSignals.Remove("BG_B");
        SavePreferences();
        var poolSearch = Descendants(PageBody).OfType<Expander>().Single(x => Equals(x.Header, "Pool partagé"));
        poolSearch.IsExpanded = true;
        Descendants(poolSearch).OfType<TextBox>().Single().Text = "mecano docks";
        if (!Descendants(poolSearch).OfType<TextBlock>().Any(x => x.Text.Contains("Mécano des docks · N2 · ~", StringComparison.Ordinal)))
            throw new InvalidOperationException("La recherche du pool doit afficher une estimation pour le serviteur trouvé.");
        Navigate(4);
        void SetInput(string label, string value) =>
            Descendants(PageBody).OfType<TextBox>().Single(x =>
                System.Windows.Automation.AutomationProperties.GetName(x) == label).Text = value;
        SetInput("Or disponible", "1");
        SetInput("Coût de montée de niveau", "1");
        SetInput("Exemplaires recherchés", "0");
        SetInput("Or du prochain tour", "3");
        SetInput("Coût de montée du prochain tour", "0");
        SetInput("Cartes restantes après la montée", "1");
        SetInput("Copies ciblées après la montée", "1");
        SetInput("Places par offre après la montée", "1");
        Click("Comparer les stratégies");
        var oracleResult = Descendants(PageBody).OfType<TextBlock>().Where(x =>
            x.Text.StartsWith("Cible atteinte", StringComparison.Ordinal)).ToArray();
        if (oracleResult.Length != 3 || !oracleResult[0].Text.Contains(1d.ToString("P1"), StringComparison.Ordinal))
            throw new InvalidOperationException("L’Oracle doit classer en premier la montée qui débloque la cible avant l’offre gratuite. " +
                string.Join(" | ", Descendants(PageBody).OfType<TextBlock>().Select(x => x.Text).TakeLast(12)));
        oracleResult[^1].BringIntoView();
        var oracleLayout = (FrameworkElement)Content;
        oracleLayout.UpdateLayout();
        Diagnostics.Capture(oracleLayout, System.IO.Path.Combine(directory, "ecran-oracle.png"));
        Navigate(6);
        var fields = Descendants(PageBody).OfType<TextBox>().ToArray();
        fields[0].Text = "Héros de vérification";
        fields[1].Text = "2";
        var total = games.Count;
        Descendants(PageBody).OfType<Button>().Single(x => Equals(x.Content, "Enregistrer la partie"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (games.Count != total + 1 || games[^1].Place != 2)
            throw new InvalidOperationException("L’historique n’a pas ajouté la partie.");
        void Click(string caption) => Descendants(PageBody).OfType<Button>().Single(x => Equals(x.Content, caption))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (games.FirstOrDefault(game => game.Source is not null) is { Source: { } source } &&
            storage.Read<Replay?>($"replay-{source}.json", null) is { } iaReplay)
        {
            var sample = new Storage(System.IO.Path.Combine(directory, "import-ia-ecran"));
            var sampleForecast = new HudForecastCapture(sample);
            var prediction = new ForecastDisplay(7, new Odds(2999, 0, 1, 0, 0, new Dictionary<int, int>()));
            var combatPanel = HudLayout.Panels(new(Active: true, Round: 7, Fight: true), false, false, false,
                [], [], card => card, card => card.Name, forecast: prediction).Single(item => item.Spec.Module == HudModule.Combat);
            sampleForecast.Record(iaReplay.Id, 14, combatPanel, prediction, requireCollection: false);
            LearningCapture.Export(sample, "partie-exemple.json", iaReplay, new(Mode: "Solo", Place: 2), sampleForecast);
            var inbox = new LearningInbox(storage);
            var batch = inbox.Import([System.IO.Path.Combine(sample.Folder, "partie-exemple.json")]);
            if (batch.Added + batch.Duplicates != 1) throw new InvalidOperationException("Import du replay IA de test manquant.");
            Click("Parties IA");
            var cohort = Descendants(PageBody).OfType<Expander>().Single(item => Equals(item.Header, "Bilan des prévisions IA"));
            cohort.IsExpanded = true;
            if (!Descendants(cohort).OfType<TextBlock>().Any(label => label.Text.Contains("combats comparés", StringComparison.Ordinal)))
                throw new InvalidOperationException("Le bilan IA doit afficher le nombre de combats comparés.");
            Descendants(PageBody).OfType<Button>().First(button => Equals(button.Content, "Analyser"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var predictions = Descendants(PageBody).OfType<Expander>().Single(item => item.Header is string title &&
                title.StartsWith("Prévisions du HUD", StringComparison.Ordinal));
            predictions.IsExpanded = true;
            if (!Descendants(predictions).OfType<TextBlock>().Any(label => label.Text.Contains("Défaite < 1 %", StringComparison.Ordinal)))
                throw new InvalidOperationException("La comparaison doit conserver le texte exact du pourcentage du HUD.");
            var observed = Descendants(PageBody).OfType<Expander>().First(item => item.Header is string title &&
                title.StartsWith("Actualisation", StringComparison.Ordinal));
            observed.IsExpanded = true;
            if (!Descendants(observed).OfType<TextBlock>().Any(label => label.Text.StartsWith("Or 2 ·", StringComparison.Ordinal)) ||
                !Descendants(observed).OfType<TextBlock>().Any(label => label.Text == "Boutique avant l’action"))
                throw new InvalidOperationException("La décision IA doit afficher le contexte avant l’action.");
            var iaLayout = (FrameworkElement)Content;
            iaLayout.UpdateLayout();
            Diagnostics.Capture(iaLayout, System.IO.Path.Combine(directory, "ecran-parties-ia.png"));
            Click("Retour aux parties IA");
            Click("Retour à l’historique");
        }
        var historyModeEntry = Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Mode de la partie");
        historyModeEntry.SelectedItem = "Duo";
        fields[0].Text = "Héros Duos de vérification";
        fields[1].Text = "2";
        fields[2].Text = "+24";
        Click("Enregistrer la partie");
        var summaries = Descendants(PageBody).OfType<TextBlock>().Select(x => x.Text).ToArray();
        if (!summaries.Any(x => x.StartsWith("Duos ·", StringComparison.Ordinal) && x.Contains("Top 2 100") && x.EndsWith("bilan LP +24 (1/1)")) ||
            !summaries.Any(x => x.StartsWith("Solo ·", StringComparison.Ordinal) && x.Contains("Top 4") && x.Contains("bilan LP — (0/")) ||
            !summaries.Contains("+24 LP"))
            throw new InvalidOperationException("L’historique doit distinguer les classements et les cotes Solo et Duos.");
        storage.Write(CommunityFile, new CommunityIdentity("http://127.0.0.1:8765/", CommunityVault.Protect(new string('A', 43)), 60));
        Click("Partage communautaire");
        SetInput("Patch Hearthstone à partager", "37.2.0");
        Click("Préparer l’aperçu");
        var consent = Descendants(PageBody).OfType<Button>().Single(x => Equals(x.Content, "Envoyer cette partie"));
        var payloadPreview = Descendants(PageBody).OfType<TextBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Aperçu JSON de la partie");
        if (!consent.IsEnabled || !payloadPreview.Text.Contains("BGX_HERO_01", StringComparison.Ordinal) ||
            payloadPreview.Text.Contains("Replay de test", StringComparison.Ordinal))
            throw new InvalidOperationException("L’envoi doit être précédé d’un aperçu des données partageables.");
        SetInput("Patch Hearthstone à partager", "37.2.1");
        if (consent.IsEnabled || payloadPreview.Text.Length > 0)
            throw new InvalidOperationException("Une modification après aperçu doit désactiver l’envoi.");
        var stronger = new CommunityOutcomes(40, 2.8, .25, .75, .6, .86);
        var comparison = new CommunityOutcomes(40, 5.2, .08, .3, .18, .45);
        var study = RenderAnalysis(new("37.2.0", "solo", 8, 4, 10, "observations",
            [new(4, ["BG_A", "BG_B"], stronger, comparison, "positive")],
            [new(4, 2, 1, ["BG_A", "BG_B"], stronger, comparison)],
            [new(4, 2, 1, [new("buy", stronger), new("roll", comparison)])]), _ => { });
        PageBody.Children.Add(Panel(study, 16));
        var communityLayout = (FrameworkElement)Content;
        communityLayout.UpdateLayout();
        Descendants(study).OfType<TextBlock>().First().BringIntoView();
        communityLayout.UpdateLayout();
        Diagnostics.Capture(communityLayout, System.IO.Path.Combine(directory, "ecran-analyse-communautaire.png"));
        var beforeCards = prefs.Favorites.Where(id => id is "BG_A" or "BG_B").ToHashSet();
        prefs.Favorites.RemoveAll(id => id is "BG_A" or "BG_B");
        Click("Suivre les pièces disponibles");
        if (!prefs.Favorites.Contains("BG_A") || !prefs.Favorites.Contains("BG_B"))
            throw new InvalidOperationException("Les cartes d’une association doivent pouvoir rejoindre la wishlist.");
        prefs.Favorites.RemoveAll(id => id is "BG_A" or "BG_B" && !beforeCards.Contains(id));
        SavePreferences();
        PageBody.Children.RemoveAt(PageBody.Children.Count - 1);
        Click("Retour à l’historique");
        Click("Bilan du simulateur");
        Click("Calculer le bilan");
        for (int attempt = 0; attempt < 200 &&
            !Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text.StartsWith("1 combat comparé", StringComparison.Ordinal));
            attempt++) await Task.Delay(10);
        if (!Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text == "Score de Brier · plus bas = meilleur"))
            throw new InvalidOperationException("Le bilan du simulateur n’a pas affiché le score calculé.");
        var layout = (FrameworkElement)Content;
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-bilan-simulateur.png"));
        Click("Retour à l’historique");
        Click("Revoir");
        var coachLabels = Descendants(PageBody).OfType<TextBlock>().Select(x => x.Text).ToArray();
        if (!coachLabels.Contains("Coach d’après-partie") ||
            !coachLabels.Contains("Achète Garde de cuivre  ·  1 or  ·  reste 1") ||
            !coachLabels.Contains("Achète Garde de cuivre  ·  3 or (estimation)  ·  reste 0"))
            throw new InvalidOperationException("Le coach doit afficher les deux alternatives et distinguer leurs coûts.");
        var savedGame = games.First(game => game.Source is not null);
        var finished = new LiveState(MatchId: savedGame.Source, Round: 7, Place: savedGame.Place);
        var active = finished with { Active = true, Place = null };
        const string testLog = "suivi-coach-test.log";
        Navigate(0);
        if (TryOpenLiveCoach(testLog, true, finished) || TryOpenLiveCoach(testLog, false, active) ||
            TryOpenLiveCoach(testLog, true, finished))
            throw new InvalidOperationException("Le coach ne doit pas ouvrir une partie historique au rattrapage.");
        TryOpenLiveCoach(testLog, true, active);
        if (TryOpenLiveCoach(testLog, true, finished with { Place = null }) ||
            !TryOpenLiveCoach(testLog, true, finished) ||
            !Descendants(PageBody).OfType<TextBlock>().Any(label => label.Text == "Coach d’après-partie") ||
            TryOpenLiveCoach(testLog, true, finished))
            throw new InvalidOperationException("Le replay d’une partie suivie doit s’ouvrir une seule fois après le résultat.");
        Scroll.ScrollToTop();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-coach-replay.png"));
        var matchReview = Descendants(PageBody).OfType<Expander>().Single(x => Equals(x.Header, "Bilan de la partie"));
        matchReview.IsExpanded = true;
        if (!Descendants(matchReview).OfType<TextBlock>().Any(x => x.Text == "Économie observée par tour"))
            throw new InvalidOperationException("Le bilan de la partie doit montrer les données économiques observées.");
        matchReview.IsExpanded = false;
        var classification = Descendants(PageBody).OfType<Expander>().Single(x => Equals(x.Header, "Estimation du classement"));
        classification.IsExpanded = true;
        SetInput("Patch de cette partie", "inconnu");
        Click("Consulter le modèle");
        if (!Descendants(classification).OfType<TextBlock>().Any(x => x.Text.Contains("Renseignez le patch", StringComparison.Ordinal)))
            throw new InvalidOperationException("L’estimation doit vérifier le patch avant de consulter le serveur.");
        SetInput("Patch de cette partie", "37.2.0");
        classification.BringIntoView();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-estimation-classement.png"));
        var moment = Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Choisir un moment du replay");
        moment.SelectedIndex = 1;
        if (Descendants(PageBody).OfType<Expander>().Any(x => Equals(x.Header, "Estimation du classement")))
            throw new InvalidOperationException("L’estimation de classement exige une observation de recrutement.");
        if (!Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text.Contains("Mécano des docks →", StringComparison.Ordinal)) &&
            !Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text.Contains("→ Garde de cuivre", StringComparison.Ordinal)))
            throw new InvalidOperationException("La première attaque est absente du replay rendu.");
        Click("Suivant ›");
        if (!Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text.Contains("Héros adverse après le coup · Vie 25", StringComparison.Ordinal)))
            throw new InvalidOperationException("La navigation n’affiche pas le coup au héros.");
        Click("‹ Précédent");
        Descendants(PageBody).OfType<TextBlock>().Single(x => x.Text == "Attaque par attaque").BringIntoView();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-replay.png"));
        Click("Tester le combat dans le simulateur");
        if (page != 3 || simulationHitPoints != 27 || simulationRightTier != "3" || simulationCap != "5" ||
            simulationOpening is not { Friendly: true, AttackerIndex: 0, DefenderIndex: 0 })
            throw new InvalidOperationException("Le simulateur n’a pas repris le contexte historique.");
        var seedBox = Descendants(PageBody).OfType<TextBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Graine de simulation");
        seedBox.Text = "414";
        Click("Simuler");
        for (int attempt = 0; simRunning && attempt < 200; attempt++) await Task.Delay(10);
        if (simRunning || lastOdds is not { Attempts: 3000 } || lastSeed != "414" || lastSimulationCap != 5)
            throw new InvalidOperationException("Les paramètres du simulateur historique n’ont pas été appliqués.");
        layout.UpdateLayout();
        Scroll.ScrollToEnd();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-simulation-resultats.png"));
        var fightInputs = Descendants(PageBody).OfType<TextBox>().Where(x =>
            System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Serviteurs de", StringComparison.Ordinal)).ToArray();
        foreach (var fightInput in fightInputs) fightInput.Text = "1/3000";
        Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Nombre d’essais").SelectedItem = "20000";
        Click("Simuler");
        Click("Annuler");
        for (int attempt = 0; simRunning && attempt < 200; attempt++) await Task.Delay(10);
        if (simRunning || lastOdds is not null || simulationStatus != "Simulation annulée.")
            throw new InvalidOperationException("L’annulation du simulateur n’a pas interrompu le calcul.");
        Navigate(5);
        SetInput("Nom du nouveau profil", "Chrono de vérification");
        Click("Créer");
        Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Événement").SelectedItem = "Temps restant";
        Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Action").SelectedItem = "Geler et arrêter le tour";
        SetInput("Seuil du chronomètre", "2");
        SetInput("Délai avant déclenchement", "1");
        Click("Ajouter la règle");
        Click("Simuler ce profil");
        for (int attempt = 0; trainingCancellation is not null && attempt < 200; attempt++) await Task.Delay(10);
        if (!trainingReport.Contains("Profil désactivé", StringComparison.Ordinal))
            throw new InvalidOperationException("Les profils créés restent en aperçu avant activation.");
        Click("Tester avant activation");
        for (int attempt = 0; trainingCancellation is not null && attempt < 200; attempt++) await Task.Delay(10);
        if (!trainingReport.Contains("Panique", StringComparison.Ordinal) || !trainingReport.Contains("· 1 s", StringComparison.Ordinal) ||
            training?.Profiles["Chrono de vérification"].Enabled != false)
            throw new InvalidOperationException("L’aperçu doit simuler le chronomètre sans activer le profil.");
        Scroll.ScrollToTop();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-macros.png"));
        Scroll.ScrollToEnd();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-macros-resultat.png"));
        Descendants(PageBody).OfType<CheckBox>().Single(x => Equals(x.Content, "Temps réel")).IsChecked = true;
        Click("Tester avant activation");
        var keys = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(this), 0, System.Windows.Input.Key.Escape)
        { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent };
        RaiseEvent(keys);
        for (int attempt = 0; trainingCancellation is not null && attempt < 200; attempt++) await Task.Delay(10);
        if (!keys.Handled || trainingReport != "Simulation arrêtée.")
            throw new InvalidOperationException("Échap doit arrêter un essai en temps réel.");
        Navigate(2);
        Click("Veille et notes");
        var strategy = Descendants(PageBody).OfType<Expander>().Single(x => Equals(x.Header, "Veille stratégique"));
        strategy.IsExpanded = true;
        SetInput("Patch pour la veille stratégique", "37.2.0");
        SetInput("Rechercher un sujet ou une source", "resilience");
        if (!Descendants(strategy).OfType<TextBlock>().Any(x => x.Text.Contains("Patch compatible", StringComparison.Ordinal)) ||
            !Descendants(strategy).OfType<Button>().Any(x => Equals(x.ToolTip, "https://hearthstone.blizzard.com/fr-fr/news/24316976")))
            throw new InvalidOperationException("La veille doit montrer le patch et la source de la règle filtrée.");
        SetInput("Patch pour la veille stratégique", "37.2.1");
        if (!Descendants(strategy).OfType<TextBlock>().Any(x => x.Text.Contains("Autre patch", StringComparison.Ordinal)))
            throw new InvalidOperationException("La veille doit identifier les résultats d’un ancien patch.");
        SetInput("Patch pour la veille stratégique", "37.2.0");
        strategy.BringIntoView();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-veille.png"));
        var savedState = actual;
        var wasDemo = demo;
        demo = false;
        actual = new(Hero: "Test recrutement", Active: true, Round: 5, Mode: "Solo", Gold: 2, Life: 14, Tier: 4, ShopFrozen: false,
            Board: [new("BG_A", "Mécano des docks", 4, 6, 2, 1, "")],
            Shop: [new("BG_B", "Garde de cuivre", 5, 8, 3, 1, "B", Price: 2)], UpgradeCost: 3, RollCost: 1);
        Navigate(0);
        var actions = Descendants(PageBody).OfType<Expander>().Single(x => Equals(x.Header, "Comparer les actions de taverne"));
        actions.IsExpanded = true;
        if (Descendants(actions).OfType<Expander>().Count(x => !ReferenceEquals(x, actions)) != 8 ||
            !Descendants(actions).OfType<Expander>().Any(x => x.Header is string header && header.StartsWith("Acheter · Garde de cuivre", StringComparison.Ordinal)))
            throw new InvalidOperationException("L’écran doit expliquer les huit choix de taverne.");
        actions.BringIntoView();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-choix-taverne.png"));
        actual = savedState;
        demo = wasDemo;
        Navigate(7);
        var visual = Descendants(PageBody).OfType<Expander>().Single(x => Equals(x.Header, "Lecture visuelle locale"));
        visual.IsExpanded = true;
        if (!Descendants(visual).OfType<Button>().Any(x => Equals(x.Content, "Ouvrir une capture d’écran")) ||
            Descendants(visual).OfType<CheckBox>().Single(x => Equals(x.Content, "Lire périodiquement les valeurs numériques manquantes en jeu")).IsChecked != false)
            throw new InvalidOperationException("La lecture visuelle continue doit rester désactivée par défaut.");
        visual.IsExpanded = false;
        Click("Disposition analyse");
        var picker = Descendants(PageBody).OfType<ComboBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Module du HUD à régler");
        picker.SelectedItem = "Taverne";
        var horizontal = Descendants(PageBody).OfType<Slider>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Position horizontale");
        horizontal.Value = .77;
        var placements = HudLayout.For(prefs);
        if (placements[HudModule.Shop] is not { Enabled: true, X: .77 } ||
            HudSample(false).Any(panel => panel.Spec.Module == HudModule.Scout))
            throw new InvalidOperationException("Le réglage individuel n’a pas déplacé le bon panneau.");
        horizontal.Value = 1;
        Slider PanelSize() => Descendants(PageBody).OfType<Slider>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Taille du panneau");
        PanelSize().Value = 1.35;
        picker.SelectedItem = "Plateau adverse au survol";
        PanelSize().Value = .8;
        picker.SelectedItem = "Compos et combos";
        PanelSize().Value = 1.25;
        if (HudLayout.RelativeScale(prefs, HudModule.Shop) != 1.35 || HudLayout.RelativeScale(prefs, HudModule.Scout) != .8 ||
            HudLayout.RelativeScale(prefs, HudModule.Compositions) != 1.25 || HudLayout.RelativeScale(prefs, HudModule.Combat) != 1)
            throw new InvalidOperationException("Les tailles des panneaux doivent être indépendantes.");
        Click("Taille par défaut");
        if (PanelSize().Value != 1 || HudLayout.RelativeScale(prefs, HudModule.Compositions) != 1 ||
            HudLayout.RelativeScale(prefs, HudModule.Scout) != .8)
            throw new InvalidOperationException("Le retour à la taille par défaut doit concerner uniquement le panneau sélectionné.");
        picker.SelectedItem = "Taverne";
        var check = Descendants(PageBody).OfType<CheckBox>().Single(x => Equals(x.Content, "Mode streamer"));
        check.IsChecked = true;
        if (!prefs.HudStreamer || HudSample(prefs.HudStreamer).Length != 1)
            throw new InvalidOperationException("Le bouton streamer n’a pas masqué les panneaux sensibles.");
        check.IsChecked = false;
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-hud-editeur.png"));
        Click("Disposition essentielle");
        if (HudLayout.For(prefs)[HudModule.Shop].Enabled)
            throw new InvalidOperationException("Le retour à la disposition essentielle a échoué.");

        var opening = new VisibleDuel("1234ABCD", 14, [new("BG_A", "Mécano des docks", 7, 8, 2, 1, "B")],
            [new("BG_B", "Garde de cuivre", 4, 6, 3, 1, "D")], 4, 3, 23, 4, 5, DateTime.Now, new(true, 0, 0));
        actual = new(Hero: "Duel de test · données fictives", Round: 7, Tier: 4, Active: true, PresentedDuel: opening, InCombatAnimation: true);
        demo = false;
        Navigate(0);
        var input = ForecastInput.Prepare(opening, catalog, out _) ??
            throw new InvalidOperationException("Les plateaux fictifs n’ont pas été trouvés.");
        forecastInput = input;
        forecastDuel = opening;
        forecastRequest = new();
        await RunForecast(input, forecastRequest);
        if (liveForecast is not { Result.Attempts: ForecastInput.Samples, ObservedExchange: true })
            throw new InvalidOperationException("L’estimation devait se terminer en tâche de fond.");
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-estimation-en-direct.png"));
        Click("Reprendre cette estimation");
        if (page != 3 || lastOdds != liveForecast.Result || simulationCap != "5" || simulationSeed != input.Seed.ToString() ||
            simulationOpening != opening.Exchange || !useSimulationOpening)
            throw new InvalidOperationException("L’estimation du HUD doit ouvrir les mêmes paramètres et résultats.");
        var exchangeOption = Descendants(PageBody).OfType<CheckBox>().Single(x =>
            Equals(x.Content, "Fixer l’attaquant et la cible du premier échange observé"));
        exchangeOption.IsChecked = false;
        if (useSimulationOpening || lastOdds is not null)
            throw new InvalidOperationException("L’ouverture libre doit demander un nouveau calcul après désactivation.");
        exchangeOption.IsChecked = true;
        var boardInput = Descendants(PageBody).OfType<TextBox>().First(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Serviteurs de votre plateau");
        boardInput.Text = "8/8 B";
        if (simulationOpening is not null || useSimulationOpening)
            throw new InvalidOperationException("Modifier le plateau doit rétablir un premier échange aléatoire.");

        var deityInput = Descendants(PageBody).OfType<TextBox>().Single(x =>
            System.Windows.Automation.AutomationProperties.GetName(x) == "Votre Divinité");
        deityInput.Text = "C’Thun 3/7";
        Click("Simuler");
        for (int attempt = 0; simRunning && attempt < 200; attempt++) await Task.Delay(10);
        if (simRunning || lastOdds is not { Attempts: ForecastInput.Samples } || simulationLeftDeity != "C’Thun 3/7")
            throw new InvalidOperationException("La Divinité saisie doit être reprise dans les simulations du formulaire.");
        SetInput("Niveau de taverne adverse", "");
        SetInput("Cartes dans votre main", "7");
        Click("Simuler");
        for (int attempt = 0; simRunning && attempt < 200; attempt++) await Task.Delay(10);
        if (simRunning || lastOdds is not { Attempts: ForecastInput.Samples, Distribution.Count: 0 } || simulationLeftHand != "7" ||
            !Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text.Contains("Dégâts et élimination indisponibles", StringComparison.Ordinal)))
            throw new InvalidOperationException("Le simulateur doit accepter la main observée et afficher les issues sans niveau adverse.");

        var card = new Observation("BG_A", "Mécano des docks", 7, 8, 2, 1, "", PartnerCopies: 2, PartnerPassable: true);
        actual = new(Hero: "Duos · scénario de vérification", Mode: "Duo", Round: 7, Active: true, Life: 20, Armor: 2,
            Board: [card], Hand: [card], Deity: new(DeityKind.NZoth, 3, 5),
            Partner: new("Partenaire de test", 4, [card], 7, true), Transfers: [new(6, "BG_B", false)]);
        Navigate(0);
        if (!Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text.Contains("Triple possible", StringComparison.Ordinal)))
            throw new InvalidOperationException("La vue d’ensemble Duos doit afficher les triples possibles.");
        if (!Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text.StartsWith("Divinité observée", StringComparison.Ordinal)) ||
            Descendants(PageBody).OfType<TextBlock>().Any(x => x.Text == "Estimation du combat observé"))
            throw new InvalidOperationException("La vue d’ensemble Duos doit rendre la Divinité, les candidats et les transferts.");
        Descendants(PageBody).OfType<TextBlock>().Single(x => x.Text.Contains("Reçu · Garde de cuivre", StringComparison.Ordinal)).BringIntoView();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-duos.png"));
        Click("Ouvrir le scénario de combat Duos");
        if (!simulateDuos || string.IsNullOrWhiteSpace(duoBoards[0]) || string.IsNullOrWhiteSpace(duoBoards[1]) ||
            duoBoards[2].Length != 0 || duoBoards[3].Length != 0)
            throw new InvalidOperationException("Seuls les plateaux alliés observés alimentent le scénario Duos.");
        SetInput("Premier adversaire", "1/1");
        SetInput("Second adversaire", "1/1");
        Click("Simuler les équipes");
        for (int attempt = 0; duoCancellation is not null && attempt < 200; attempt++) await Task.Delay(10);
        if (duoOdds is not { Wins: 3000, EnemyHandoffs: 3000 })
            throw new InvalidOperationException("L’écran Duos doit calculer la succession des plateaux.");
        Scroll.ScrollToEnd();
        layout.UpdateLayout();
        Diagnostics.Capture(layout, System.IO.Path.Combine(directory, "ecran-simulation-duos.png"));

        static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
    }
}
