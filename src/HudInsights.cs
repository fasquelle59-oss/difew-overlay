using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Vigie;

[Flags]
internal enum WishlistSignal { None = 0, Buy = 1, Freeze = 2 }

public partial class MainWindow
{
    private Window? wishlistWindow;
    private HudWindow? tavernTip;
    private HudWindow? nextGoldHud;
    private HudWindow? handCounterHud;
    private HudWindow? cardTip;
    private HudWindow? rivalTip;
    private (string? Match, HudBounds Game, HudBounds Portrait)? rivalHoverOrigin;
    private HudWindow? familyHud;
    private readonly Dictionary<int, HudWindow> heroBadges = [];
    private readonly Dictionary<int, HudWindow> positionHuds = [];
    private readonly List<(HudBounds Bounds, string Label, string Reason)> markerHints = [];
    private HudCardFace? previewedCard;
    private HudCardArt? hudArt;
    private nint gameHandle;
    private const int WishlistControlsHeight = 155;
    private LiveState? tipState;
    private int tipRound;
    private RecruitAction tipAction;
    private HudPanel? tipContent;
    private readonly Dictionary<int, HudAuraWindow> shopAuras = [];
    private static readonly (int Id, uint Key, string Anchor)[] TavernKeys =
        [(3, 0x55, "monter"), (4, 0x52, "relancer"), (7, 0x47, "or"),
        (8, 0x33, "classement-haut"), (9, 0x34, "classement-bas"), (10, 0x35, "plateau-debut"), (11, 0x36, "plateau-fin"),
        (12, 0x46, "familles"), (13, 0x48, "heros-debut"), (14, 0x4A, "heros-fin")];

    private Card[] FindTavernCards(string query, bool minionsOnly = false)
    {
        var terms = Catalog.SearchKey(query.Trim()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0) return [];
        return catalog.Cards.Where(c => c.IsBattlegroundsPoolMinion || !minionsOnly && c.IsBattlegroundsPoolSpell)
            .Select(c => (Card: c, Key: Catalog.SearchKey(c.Name)))
            .Where(item => terms.All(term => item.Key.Contains(term, StringComparison.Ordinal)))
            .OrderByDescending(item => item.Key.StartsWith(string.Join(" ", terms), StringComparison.Ordinal))
            .ThenBy(item => item.Card.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(10).Select(item => item.Card).ToArray();
    }

    private Border WishlistSearchPanel(bool focus = false, bool embedded = false)
    {
        var body = new StackPanel();
        var query = Input("", "Rechercher une carte pour la wishlist");
        var matches = new StackPanel();
        var saved = new StackPanel();
        if (embedded)
        {
            query.MinHeight = 25;
            query.Margin = new Thickness(0, 0, 0, 3);
            query.ToolTip = "Rechercher une carte";
            var content = new StackPanel();
            Add(content, matches, saved);
            Add(body, query, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 63, Content = content },
                Btn("Compos et combos jouables", () => SetCompositionHud(!compositionLobby.Open)));
        }
        else Add(body, T("Wishlist", 19, strong: true, bottom: 4),
            T("Tapez un nom, puis cliquez sur une suggestion. 🛒 Alerte d’achat · ❄ Alerte de gel", 12, "Muted", bottom: 6),
            query, matches, new ScrollViewer { MaxHeight = 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = saved });
        query.TextChanged += (_, _) => Draw();
        if (focus) query.Loaded += (_, _) => query.Focus();
        Draw();
        var panel = Panel(body, embedded ? 4 : 15);
        if (embedded) { panel.Height = WishlistControlsHeight; panel.Margin = new Thickness(0); }
        return panel;

        void Set(string id, WishlistSignal flag)
        {
            var value = prefs.WishlistSignals.GetValueOrDefault(id) ^ flag;
            if (value == WishlistSignal.None) prefs.WishlistSignals.Remove(id);
            else prefs.WishlistSignals[id] = value;
            SavePreferences();
            tipState = null;
            Draw();
            UpdateHud();
        }

        void Draw()
        {
            matches.Children.Clear();
            saved.Children.Clear();
            var results = FindTavernCards(query.Text);
            if (!string.IsNullOrWhiteSpace(query.Text) && results.Length == 0)
                matches.Children.Add(T("Aucune carte trouvée.", 12, "Muted", top: 4));
            foreach (var card in results.Where(c => !prefs.Favorites.Contains(c.Id)).Take(6))
            {
                var button = Btn($"+ {card.Name} · N{card.TechLevel}", () =>
                {
                    if (!prefs.Favorites.Contains(card.Id)) prefs.Favorites.Add(card.Id);
                    SavePreferences();
                    query.Clear();
                    Draw();
                    UpdateHud();
                });
                if (embedded && Face(card.Id) is { } face)
                {
                    var item = Wrap();
                    item.Children.Add(HudCardArt.Tile(face, hudArt, 26, 22));
                    item.Children.Add(T($"+ {card.Name}", 12));
                    button.Content = item;
                    button.Tag = face;
                }
                matches.Children.Add(button);
            }
            foreach (var id in prefs.Favorites.Distinct())
            {
                var name = DisplayName(id);
                var signals = prefs.WishlistSignals.GetValueOrDefault(id);
                var row = Wrap();
                var label = T(name, 13, strong: true, right: 8);
                if (embedded && Face(id) is { } face)
                {
                    row.Children.Add(HudCardArt.Tile(face, hudArt, 26, 22));
                    label.Tag = face;
                }
                row.Children.Add(label);
                Toggle("🛒", "Alerte d’achat", WishlistSignal.Buy);
                Toggle("❄", "Alerte de gel", WishlistSignal.Freeze);
                var remove = Btn("×", () =>
                {
                    prefs.Favorites.RemoveAll(key => key == id);
                    prefs.WishlistSignals.Remove(id);
                    SavePreferences();
                    Draw();
                    UpdateHud();
                });
                System.Windows.Automation.AutomationProperties.SetName(remove, $"Retirer {name}");
                row.Children.Add(remove);
                saved.Children.Add(row);

                void Toggle(string icon, string label, WishlistSignal flag)
                {
                    bool enabled = signals.HasFlag(flag);
                    var button = Btn(enabled ? icon + " ✓" : icon, () => Set(id, flag));
                    button.Foreground = B(enabled ? "Gold" : "Muted");
                    button.ToolTip = $"{label} · {(enabled ? "activée" : "désactivée")}\nAction manuelle en partie. Automatique dans l’entraînement.";
                    System.Windows.Automation.AutomationProperties.SetName(button, $"{label} · {name}");
                    row.Children.Add(button);
                }
            }
        }
    }

    private HudCardFace? Face(string id) => catalog.Find(id) is { } card ? new(id, card.Name, card.Rules,
        string.Join(" · ", new[] { card.TechLevel > 0 ? $"Taverne {card.TechLevel}" : card.Category, string.Join(" / ", card.Tribes) }
            .Where(s => s.Length > 0))) : null;

    private void PresentCardPreview(HudBounds area, double pixels, double scale)
    {
        if (!Win.GetCursorPos(out var cursor) || Win.ControlDown())
        {
            cardTip?.Conceal();
            return;
        }
        var face = compositionHud?.CardAt(cursor) ??
            heroBadges.Values.Concat(hudWindows.Values)
                .Select(w => w.CardAt(cursor)).OfType<HudCardFace>().FirstOrDefault();
        if (face is null)
        {
            cardTip?.Conceal();
            return;
        }
        if (previewedCard != face || cardTip is null)
        {
            cardTip?.Close();
            cardTip = new HudWindow();
            var body = new StackPanel();
            var rules = T(face.Rules.Length > 0 ? face.Rules : face.Details, 13, "Ink", top: 5);
            rules.TextWrapping = TextWrapping.Wrap;
            Add(body, T(face.Name, 13, "Ink", true, bottom: 3), HudCardArt.Tile(face, hudArt, 126, 145, full: true), rules);
            var content = Panel(body, 5);
            content.Height = 280;
            content.Margin = new Thickness(0);
            cardTip.AttachControls(content, interactive: false);
            previewedCard = face;
        }
        var spec = new HudSpec(HudModule.Shop, "Carte", "Gold", 274, 0);
        var panel = new HudPanel(spec, face.Name, face.Details, [], 280);
        scale = Math.Min(scale, area.Height / (pixels * panel.Height));
        int width = (int)Math.Round(spec.Width * pixels * scale), height = (int)Math.Round(panel.Height * pixels * scale);
        int x = cursor.X + 20 + width <= area.X + area.Width ? cursor.X + 20 : cursor.X - width - 18;
        int y = Math.Clamp(cursor.Y - 36, area.Y, area.Y + area.Height - height);
        cardTip.Present(panel, new(Math.Clamp(x, area.X, area.X + area.Width - width), y, width, height), scale, .98);
    }

    private void OpenWishlist()
    {
        if (wishlistWindow is not null) { wishlistWindow.Activate(); return; }
        var window = new Window
        {
            Title = "Difew Overlay · Wishlist", Topmost = true, ShowInTaskbar = false, Width = 430,
            MaxHeight = 720, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = B("Background"), Content = WishlistSearchPanel(focus: true)
        };
        wishlistWindow = window;
        window.PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) window.Close(); };
        EventHandler closeOnDeactivate = (_, _) => window.Close();
        window.Deactivated += closeOnDeactivate;
        window.Closing += (_, _) => window.Deactivated -= closeOnDeactivate;
        window.Closed += (_, _) => wishlistWindow = null;
        window.Show();
    }

    private static int? NextGold(LiveState state) => state is { Active: true, Round: > 0, Place: null }
        ? Math.Min(10, Math.Min(state.Round, 7) + 3) : null;

    private Card[] PoolCards(LiveState state, IReadOnlyCollection<string>? lobby = null) => catalog.Cards.Where(card =>
        card.IsBattlegroundsPoolMinion && card.TechLevel is >= 1 and <= 7 &&
        (!card.IsBattlegroundsDuosExclusive || state.Mode == "Duo") &&
        ((lobby ?? prefs.Tribes).Count == 0 || !card.Tribes.Any() || card.Tribes.Contains("Tous") ||
         card.Tribes.Intersect(lobby ?? prefs.Tribes).Any())).ToArray();

    private Dictionary<string, int> VisibleCopies(LiveState state, bool includeShop)
    {
        var known = (state.Rivals ?? []).Where(r => r.Board.Length > 0).ToArray();
        var rivals = known.Length > 0 ? known.SelectMany(r => r.Board) : state.OpposingBoard ?? [];
        var visible = (state.Board ?? []).Concat(state.Hand ?? []).Concat(state.Partner?.Board ?? []).Concat(rivals);
        if (includeShop) visible = visible.Concat((state.Shop ?? []).Where(card => !card.SpecialOffer));
        return visible.GroupBy(card => catalog.BaseId(card.Id)).ToDictionary(g => g.Key, g => g.Sum(card => card.Id == g.Key ? 1 : 3));
    }

    private static int CopiesLeft(Card card, Dictionary<string, int> observed)
    {
        int[] stock = [0, 15, 15, 13, 11, 9, 7, 5];
        return Math.Max(0, stock[card.TechLevel] - observed.GetValueOrDefault(card.Id));
    }

    private Border PoolSearchPanel() => PoolSearchPanel(out _);

    private Border PoolSearchPanel(out Action<LiveState> refresh, bool lobbyOnly = false)
    {
        var body = new StackPanel();
        var search = Input("", "Rechercher un serviteur dans le pool");
        var results = new StackPanel();
        var context = T("", 11, "Muted", top: 4, bottom: 4);
        Add(body, search, context, results);
        string? lastKey = null;
        LiveState? lastState = null;
        CatalogUpdate? lastCatalog = null;
        string? lastQuery = null;
        string? lastTribes = null;
        search.TextChanged += (_, _) => Draw(State);
        refresh = Draw;
        Draw(State);
        return Panel(body, 8);

        void Draw(LiveState state)
        {
            var families = lobbyOnly ? PlayableFamilies(state) : prefs.Tribes;
            string tribes = string.Join(',', families);
            if (ReferenceEquals(lastState, state) && lastCatalog == catalog.Update && lastQuery == search.Text &&
                lastTribes == tribes) return;
            lastState = state;
            lastCatalog = catalog.Update;
            lastQuery = search.Text;
            lastTribes = tribes;
            var ages = (state.Rivals ?? []).Where(r => r.Round > 0 && r.Board.Length > 0).Select(r => r.Round).ToArray();
            if (ages.Length == 0 && state.OpponentRound > 0 && state.OpposingBoard is { Length: > 0 })
                ages = [state.OpponentRound];
            var seen = VisibleCopies(state, includeShop: true);
            string key = string.Join('|', search.Text, state.Mode, catalog.Update?.CheckedAt, tribes,
                string.Join(',', ages), string.Join(',', seen.Select(pair => $"{pair.Key}:{pair.Value}")));
            if (lastKey == key) return;
            lastKey = key;
            results.Children.Clear();
            string observations = ages.Length == 0 ? "Aucun plateau adverse daté" :
                $"{ages.Length} plateau(x) adverse(s) · T{ages.Min()} à T{ages.Max()}";
            context.Text = $"Stock théorique · {observations}" + (families.Count == 0 ? "\nFamilles du lobby inconnues." : "");
            var eligible = PoolCards(state, families).Where(card => !lobbyOnly || CompositionLobby.Allows(card, state.Mode, families))
                .Select(card => card.Id).ToHashSet();
            foreach (var card in FindTavernCards(search.Text, minionsOnly: true))
            {
                if (lobbyOnly && !eligible.Contains(card.Id)) continue;
                var row = Wrap();
                var label = T($"{card.Name} · N{card.TechLevel} · " +
                    (eligible.Contains(card.Id) ? $"~{CopiesLeft(card, seen)} restantes" : "hors pool filtré"), 12, "Mint", top: 3);
                if (Face(card.Id) is { } face)
                {
                    row.Children.Add(HudCardArt.Tile(face, hudArt, 26, 22));
                    label.Tag = face;
                }
                row.Children.Add(label);
                results.Children.Add(row);
            }
        }
    }

    private void CaptureTavernAnchor(string key)
    {
        if (!(foregroundIsGame || previewHud && trackedForeground == hwnd) ||
            trackedForeground != Win.RootWindow(Win.GetForegroundWindow()) || !Win.GetCursorPos(out var cursor) ||
            !Win.GetClientRect(trackedForeground, out var rect) || rect.Right <= 0 || rect.Bottom <= 0) return;
        var origin = new Win.Point();
        if (!Win.ClientToScreen(trackedForeground, ref origin)) return;
        double x = (cursor.X - origin.X) / (double)rect.Right, y = (cursor.Y - origin.Y) / (double)rect.Bottom;
        if (x is < 0 or > 1 || y is < 0 or > 1) return;
        if (key is "plateau-debut" or "plateau-fin") key += ":" + (State.Board?.Length ?? 0);
        if (key is "heros-debut" or "heros-fin") key += ":" + (State.Choices?.Length ?? 0);
        prefs.TavernAnchors[key] = new(x, y);
        SavePreferences();
        UpdateHud();
    }

    private static Observation[] ShopSlots(LiveState state) => (state.Shop ?? []).Where(c => c.Slot > 0 && !c.SpecialOffer)
        .OrderBy(c => c.Slot).ThenBy(c => c.Id).ToArray();

    private ShopCompositionTarget? LockedShopTarget(LiveState? state = null)
    {
        if (prefs.TrackedComposition is not { } target) return null;
        var plan = CompositionPlanner.Definitions.FirstOrDefault(def => def.Name == target);
        var tracked = new ShopCompositionTarget(target, plan?.Core ?? prefs.TrackedCards.Select(catalog.BaseId).Distinct().ToArray(),
            plan?.Flex ?? prefs.TrackedBattleBytes?.Flex ?? []);
        return state is null ? tracked : ValidateLockedTarget(tracked, state, PlayableFamilies(state));
    }

    private Dictionary<string, bool> PlanMarks(LiveState state, ShopCompositionTarget? target)
    {
        return target is null ? [] : (state.Shop ?? []).Where(offer => !offer.SpecialOffer)
            .Select(card => (card.Id, Base: catalog.BaseId(card.Id))).Distinct()
            .Where(card => target.Includes(card.Base)).ToDictionary(card => card.Id, card => target.Core.Contains(card.Base));
    }

    internal HudPanel RivalBoardPanel(RivalBoard rival)
    {
        string? hero = rival.Hero is string id && catalog.Find(id) is { } card ? RivalIdentity.Label(card.Name, id) : null;
        string name = RivalIdentity.Label(rival.Name, "") ?? hero ??
            (rival.Player is int player ? $"Joueur {player}" : "Adversaire inconnu");
        var tribes = rival.Board.SelectMany(unit => catalog.Find(unit.Id)?.Tribes.Distinct() ?? [])
            .Where(tribe => tribe != "Tous").GroupBy(tribe => tribe).OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key).Select(group => $"{group.Count()} {(group.Key == "Méca" ? "Mécas" : group.Key)}")
            .Take(2).ToArray();
        string? status = rival.Round > 0 ? $"Vu au tour {rival.Round}" : null;
        if (tribes.Length > 0) status = $"{status} · {string.Join(" / ", tribes)}";
        var board = rival.Board.OrderBy(unit => unit.Slot).Select(unit => new HudBoardCard(
            Face(unit.Id) ?? new HudCardFace(unit.Id, DisplayName(unit), "", unit.Summary),
            unit.Attack, unit.Health, catalog.BaseId(unit.Id) != unit.Id)).ToArray();
        int width = Math.Max(324, board.Length * HudLayout.BoardCardWidth + 26);
        var spec = new HudSpec(HudModule.Scout, "Plateau observé", "Mint", width, 0);
        string title = name;
        return board.Length == 0 ? new(spec, title, status, [new("Plateau pas encore observé")]) :
            new(spec, title, status, [], HudLayout.BoardRowHeight, Board: board);
    }

    private void PresentRivalBoard(LiveState state, HudBounds game, double pixels, double scale, bool control)
    {
        if (prefs.HudStreamer || !prefs.RivalHover ||
            state is not { Mode: "Solo", Active: true, Round: > 0, Place: null } || !Win.GetCursorPos(out var cursor))
        {
            rivalTip?.Conceal();
            rivalHoverOrigin = null;
            return;
        }
        HudPanel panel;
        HudBounds portrait;
        if (HudLayout.RivalPortraitAt(game, cursor, 8, prefs.TavernAnchors.GetValueOrDefault("classement-haut"),
                prefs.TavernAnchors.GetValueOrDefault("classement-bas")) is { } target &&
            RivalIdentity.Ranked(state.Rivals ?? [], 8).TryGetValue(target.Rank, out var rival))
        {
            panel = RivalBoardPanel(rival);
            portrait = target.Portrait;
            rivalHoverOrigin = (state.MatchId, game, portrait);
        }
        else if (control && rivalHoverOrigin is { } origin && origin.Match == state.MatchId && origin.Game == game &&
            rivalTip is { DisplayedPanel: { } kept, Bounds: { } shown } && HudLayout.BetweenRivalAndBoard(origin.Portrait, shown, cursor))
        {
            panel = kept;
            portrait = origin.Portrait;
        }
        else
        {
            rivalTip?.Conceal();
            rivalHoverOrigin = null;
            return;
        }
        var placement = HudLayout.RivalBoardBounds(game, portrait, panel, pixels, scale);
        rivalTip ??= new HudWindow { Art = hudArt };
        rivalTip.Present(panel, placement.Bounds, placement.Scale, .98);
    }

    private void HideTavernLayers()
    {
        ResetShopPortraits();
        tavernTip?.Conceal();
        nextGoldHud?.Conceal();
        handCounterHud?.Conceal();
        familyHud?.Conceal();
        foreach (var window in positionHuds.Values) window.Conceal();
        markerHints.Clear();
        foreach (var aura in shopAuras.Values) aura.Hide();
    }

    private void PresentHeroBadges(HudLine[]? choices, HudBounds game, double pixels, double scale)
    {
        int shown = 0;
        if (!prefs.HudStreamer && choices is { Length: >= 2 and <= 4 })
        {
            var first = prefs.TavernAnchors.GetValueOrDefault($"heros-debut:{choices.Length}");
            var last = prefs.TavernAnchors.GetValueOrDefault($"heros-fin:{choices.Length}");
            var badges = HudLayout.HeroBadgePanels(choices);
            for (int i = 0; i < choices.Length; i++)
            {
                var (bounds, badgeScale) = HudLayout.HeroBadgeBounds(game, i, choices.Length, pixels, scale, first, last);
                if (!heroBadges.TryGetValue(i, out var window)) heroBadges[i] = window = new();
                window.Present(badges[i], bounds, badgeScale, .98);
                shown++;
            }
        }
        foreach (var (index, window) in heroBadges)
            if (index >= shown) window.Conceal();
    }

    private void PresentTavernLayers(LiveState state, HudBounds game, double pixels, double scale, Dictionary<string, bool> marks,
        IReadOnlyDictionary<int, CompositionOfferAdvice> compositionOffers)
    {
        if (prefs.HudStreamer || state.Fight || state.InCombatAnimation || state.Round <= 0 || state.Place is not null)
        {
            HideTavernLayers();
            return;
        }
        PresentBoardAndTribes(state, game, pixels, scale);
        if (HudLayout.HandCounter(state, game, pixels * scale) is { } hand)
        {
            handCounterHud ??= new();
            handCounterHud.Present(hand.Panel, hand.Bounds, scale, .88);
        }
        else handCounterHud?.Conceal();
        var shop = ShopSlots(state);
        var active = new HashSet<int>();
        var portraits = ShopPortraits(state, game, shop, marks);
        for (int i = 0; i < shop.Length; i++)
        {
            if (!portraits.TryGetValue(shop[i].Slot, out var bounds) || !marks.TryGetValue(shop[i].Id, out bool core)) continue;
            if (!shopAuras.TryGetValue(i, out var aura)) shopAuras[i] = aura = new();
            var suggestion = compositionOffers.GetValueOrDefault(shop[i].Slot);
            aura.Present(bounds with { X = game.X + bounds.X, Y = game.Y + bounds.Y }, core, suggestion);
            active.Add(i);
        }
        foreach (var (index, aura) in shopAuras)
            if (!active.Contains(index)) aura.Hide();

        if (prefs.TavernAnchors.TryGetValue("or", out var gold) && NextGold(state) is int next)
        {
            var goldSpec = new HudSpec(HudModule.Summary, "Or", "Gold", 37, 0);
            var goldPanel = new HudPanel(goldSpec, next.ToString(), null, [], Marker: "coin");
            double goldScale = pixels * scale;
            int width = (int)Math.Round(goldSpec.Width * goldScale), height = (int)Math.Round(goldPanel.Height * goldScale);
            int goldLeft = Math.Clamp(game.X + (int)(gold.X * game.Width) - width / 2, game.X, game.X + game.Width - width);
            int goldTop = Math.Clamp(game.Y + (int)(gold.Y * game.Height) - height - (int)(18 * pixels), game.Y, game.Y + game.Height - height);
            nextGoldHud ??= new();
            nextGoldHud.Present(goldPanel, new(goldLeft, goldTop, width, height), scale, .93);
        }
        else nextGoldHud?.Conceal();

        if (!Win.GetCursorPos(out var pointer) || Win.ControlDown())
        {
            tavernTip?.Conceal();
            return;
        }
        bool Hover(string key) => OverTavernButton(game, pointer.X, pointer.Y, key,
            prefs.TavernAnchors.TryGetValue(key, out var point) ? point : null);
        var action = prefs.TavernHoverAdvice && state.Active && state.Choices is not { Length: > 0 } &&
            !(state.Shop ?? []).Any(offer => offer.SpecialOffer)
            ? Hover("monter") ? RecruitAction.Monter : Hover("relancer") ? RecruitAction.Relancer : (RecruitAction?)null
            : null;
        bool onCoin = nextGoldHud?.Bounds is { } coin && pointer.X >= coin.X && pointer.X < coin.X + coin.Width &&
            pointer.Y >= coin.Y && pointer.Y < coin.Y + coin.Height;
        var marker = markerHints.FirstOrDefault(item => pointer.X >= item.Bounds.X && pointer.X < item.Bounds.X + item.Bounds.Width &&
            pointer.Y >= item.Bounds.Y && pointer.Y < item.Bounds.Y + item.Bounds.Height);
        if (action is null && !onCoin && marker.Label is null)
        {
            tavernTip?.Conceal();
            return;
        }
        var spec = new HudSpec(HudModule.Shop, "Aide taverne", "Gold", 350, 8);
        var panel = action is RecruitAction selected ? TavernAdvice(state, selected, spec) : onCoin ?
            new HudPanel(spec, "OR ESTIMÉ AU PROCHAIN TOUR", "Courbe de base · hors bonus", []) :
            new HudPanel(spec, marker.Label, marker.Reason, []);
        tavernTip ??= new HudWindow();
        double size = pixels * scale;
        int widthTip = Math.Min(game.Width, (int)Math.Round(spec.Width * size));
        int heightTip = Math.Min(game.Height, (int)Math.Round(panel.Height * size));
        int left = Math.Clamp(pointer.X + 24, game.X, game.X + game.Width - widthTip);
        int top = Math.Clamp(pointer.Y - heightTip - 28, game.Y, game.Y + game.Height - heightTip);
        tavernTip.Present(panel, new(left, top, widthTip, heightTip), scale, .98);
    }

    internal static bool OverTavernButton(HudBounds game, int x, int y, string key, HudPlacement? anchor = null)
    {
        if (game.Width <= 0 || game.Height <= 0 || key is not ("monter" or "relancer")) return false;
        double centerX = anchor is { } saved ? game.X + game.Width * saved.X :
            game.X + game.Width / 2d + game.Height * (key == "monter" ? -.156 : .156);
        double centerY = game.Y + game.Height * (anchor?.Y ?? .184);
        return Math.Abs(x - centerX) <= game.Height * .047 && Math.Abs(y - centerY) <= game.Height * .065;
    }

    internal static string TavernPlanLabel(string action) => action switch
    {
        "Montée" => "UP", "Relance" => "ROLL", "Mix" => "MIX", "Achat" => "ACHAT",
        "Attente" => "ATTENDS", "Serviteur" => "JOUE", "Gel" => "GÈLE", _ => action.ToUpperInvariant()
    };

    private void PresentBoardAndTribes(LiveState state, HudBounds game, double pixels, double scale)
    {
        markerHints.Clear();
        double nativeScale = pixels * scale;
        var board = (state.Board ?? []).OrderBy(card => card.Slot).ToArray();
        var visible = new HashSet<int>();
        if (board.Length > 0 && prefs.TavernAnchors.TryGetValue($"plateau-debut:{board.Length}", out var left) &&
            (board.Length == 1 || prefs.TavernAnchors.ContainsKey($"plateau-fin:{board.Length}")))
        {
            var right = board.Length == 1 ? left : prefs.TavernAnchors[$"plateau-fin:{board.Length}"];
            if (right.X >= left.X)
            {
                var ranks = PositionRanks(board);
                for (int index = 0; index < board.Length; index++)
                {
                    var card = board[index];
                    var rank = ranks[index];
                    double part = board.Length == 1 ? 0 : index / (double)(board.Length - 1);
                    var spec = new HudSpec(HudModule.Shop, "Position", "Violet", 37, 0);
                    var panel = new HudPanel(spec, rank.ToString(), null, [], Marker: "position");
                    var bounds = At(left.X + (right.X - left.X) * part, left.Y + (right.Y - left.Y) * part, panel);
                    if (!positionHuds.TryGetValue(index, out var window)) positionHuds[index] = window = new();
                    window.Present(panel, bounds, scale, .93);
                    visible.Add(index);
                    string reason = card.Flags.Contains('C') ? "Dégâts adjacents · attaquer tôt" :
                        card.Flags.IndexOfAny(['V', 'T']) >= 0 ? "Venin ou poison · réserver une cible" :
                        card.Flags.Contains('R') ? "Réincarnation · garder de la place" : "Conseil général · tempo du plateau";
                    markerHints.Add((bounds, $"{DisplayName(card)} · position {rank}", reason));
                }
            }
        }
        foreach (var (index, window) in positionHuds)
            if (!visible.Contains(index)) window.Conceal();
        if (!prefs.TavernAnchors.TryGetValue("familles", out var anchor))
        {
            familyHud?.Conceal();
            return;
        }
        string[] names = prefs.Tribes.Take(5).ToArray();
        string[] icons = names.Select(FamilyIcon).ToArray();
        var familySpec = new HudSpec(HudModule.Shop, "Familles", "Mint", 40, 5);
        var family = new HudPanel(familySpec, names.Length == 0 ? "?" : "◆", null, icons.Select(icon => new HudLine(icon)).ToArray());
        var strip = At(anchor.X, anchor.Y, family);
        familyHud ??= new();
        familyHud.Present(family, strip, scale, .94);
        for (int i = 0; i < names.Length; i++)
        {
            var row = strip with { Y = strip.Y + (int)((32 + i * 24) * nativeScale), Height = (int)(24 * nativeScale) };
            markerHints.Add((row, names[i], "Famille sélectionnée pour ce lobby"));
        }

        HudBounds At(double x, double y, HudPanel content)
        {
            int width = Math.Max(1, (int)Math.Round(content.Spec.Width * nativeScale));
            int height = Math.Max(1, (int)Math.Round(content.Height * nativeScale));
            return new(Math.Clamp(game.X + (int)(x * game.Width) - width / 2, game.X, game.X + game.Width - width),
                Math.Clamp(game.Y + (int)(y * game.Height) - height / 2, game.Y, game.Y + game.Height - height), width, height);
        }
    }

    internal static int[] PositionRanks(Observation[] board)
    {
        var ranks = new int[board.Length];
        var order = Enumerable.Range(0, board.Length)
            .OrderByDescending(i => board[i].Flags.Contains('C') ? 3 :
                board[i].Flags.IndexOfAny(['V', 'T']) >= 0 ? -1 : board[i].Flags.Contains('R') ? -2 : 0)
            .ThenByDescending(i => board[i].Attack).ThenBy(i => i).ToArray();
        for (int position = 0; position < order.Length; position++) ranks[order[position]] = position + 1;
        return ranks;
    }

    private static string FamilyIcon(string name) => name switch
    {
        "Dragons" => "🐉", "Méca" => "⚙", "Aberrations" => "✹", "Bêtes" => "🐾", "Pirates" => "⚓",
        "Murlocs" => "🐟", "Nagas" => "🐍", "Démons" => "♨", "Élémentaires" => "✦",
        "Morts-vivants" => "☠", "Huran" => "◆", _ => "◇"
    };

    private HudPanel TavernAdvice(LiveState state, RecruitAction action, HudSpec spec)
    {
        if (ReferenceEquals(tipState, state) && tipAction == action && tipRound == state.Round && tipContent is not null)
            return tipContent;
        tipState = state;
        tipAction = action;
        tipRound = state.Round;
        var pool = PoolCards(state);
        var locked = LockedShopTarget(state);
        var target = (locked?.Core.AsEnumerable() ?? prefs.Favorites).Select(id => pool.FirstOrDefault(c => c.Id == id)).OfType<Card>()
            .OrderByDescending(c => prefs.TargetPriority.GetValueOrDefault(c.Id, 1)).FirstOrDefault();
        var review = Advisor.Review(state, catalog, CompositionFamilies(state), prefs.StrategyPatch, prefs.RecruitmentExperience,
            StudyFor(state), locked: locked);
        var option = review.Options.FirstOrDefault(o => o.Action == action);
        RecruitmentPlay(state);
        var lines = new List<HudLine>();
        var best = tavernPlans.FirstOrDefault();
        if (best is not null)
        {
            lines.Add(new($"Conseil · {TavernPlanLabel(best.Action)}", $"{best.Score} %", "Gold", true));
            lines.Add(new(string.Join(" → ", best.Steps.Select(step => step.Kind == TurnStepKind.Play && best.Action == "Mix"
                ? "joue-le" : step.Label))));
        }
        var alternatives = new[] { (Plan: "Montée", Action: RecruitAction.Monter), (Plan: "Relance", Action: RecruitAction.Relancer),
            (Plan: "Mix", Action: (RecruitAction?)null) };
        foreach (var (plan, kind) in alternatives)
        {
            var candidate = tavernPlans.FirstOrDefault(item => item.Action == plan);
            string value = candidate is not null ? $"{candidate.Score} %" :
                kind is RecruitAction command && review.Options.FirstOrDefault(item => item.Action == command) is { } available
                    ? available.Availability == RecruitAvailability.Bloquee ? "Indisponible" : "À vérifier"
                    : "Pas de mix jouable";
            lines.Add(new(TavernPlanLabel(plan), value, candidate == best && best is not null ? "Mint" : null));
        }
        if (option?.Gold is int cost)
        {
            string available = state.Gold is int budget ? budget >= cost ? $" · reste {budget - cost} or" : " · budget insuffisant" : "";
            lines.Add(new("Bouton survolé", $"{cost} or{available}"));
        }
        else lines.Add(new("Coût du bouton", "Non observé"));
        if ((best?.Reason ?? option?.Reasons.FirstOrDefault()) is string reason) lines.Add(new(reason));
        if (action == RecruitAction.Monter && state.UpgradeCost is int upgrade && NextGold(state) is int next && state.Tier is < 6)
            lines.Add(new("Tour suivant · or de base", $"{next} or · montée ≈{Math.Max(0, upgrade - 1)} or"));
        if (target is not null && state.Tier is int level && prefs.Tribes.Count > 0)
        {
            var seen = VisibleCopies(state, includeShop: false);
            int slots = (state.Shop ?? []).Count(c => !c.SpecialOffer && catalog.Find(c.Id)?.IsBattlegroundsPoolMinion == true);
            if (slots > 0)
            {
                string Chance(int tier)
                {
                    var remaining = pool.Where(c => c.TechLevel <= tier).Sum(c => CopiesLeft(c, seen));
                    int copies = target.TechLevel <= tier ? CopiesLeft(target, seen) : 0;
                    return remaining >= slots ? $"{PoolEstimator.Estimate(remaining, copies, slots, 1, 1).HitPerOffer:P1}" : "—";
                }
                lines.Add(new(target.Name, action == RecruitAction.Monter && level < 6
                    ? $"Par offre {Chance(level)} → {Chance(level + 1)}" : $"Par offre {Chance(level)}", "Mint", Card: Face(target.Id)));
            }
        }
        return tipContent = new(spec, action == RecruitAction.Monter ? "MONTER LA TAVERNE" : "RAFRAÎCHIR LA TAVERNE",
            "Scores de décision · estimations", [.. lines]);
    }
}
