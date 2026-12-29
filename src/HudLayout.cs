namespace Vigie;

internal enum HudModule { Summary, Shop, Scout, Wishlist, Choices, Combat, Compositions }

internal sealed record HudPlacement(double X, double Y, bool Enabled = true);
internal sealed record HudSpec(HudModule Module, string Label, string Accent, int Width, int Rows);
internal readonly record struct HudBounds(int X, int Y, int Width, int Height)
{
    public bool Contains(Win.Point point) =>
        point.X >= X && point.X < X + Width && point.Y >= Y && point.Y < Y + Height;
}
internal sealed record HudLine(string Label, string? Value = null, string? Tone = null, bool Highlight = false,
    HudCardFace? Card = null, HudDamageReadout? Damage = null, string? HeroTier = null);
internal sealed record HudBoardCard(HudCardFace Face, int Attack, int Health, bool Golden);
internal sealed record HudDamageReadout(string Value, string Detail);
internal sealed record HudPanel(HudSpec Spec, string Title, string? Caption, HudLine[] Lines, int ExtraHeight = 0,
    string? Marker = null, HudCardFace? MarkerCard = null, HudBoardCard[]? Board = null)
{
    public int Height => Marker switch
    {
        "hand-count" => 16,
        "hero" or "hero-best" => Spec.Width,
        _ => HudLayout.Height(Lines.Length, Caption is not null) + ExtraHeight +
            (Lines.Any(line => line.Damage is not null) ? HudLayout.DamageReadoutHeight : 0)
    };
}

internal static class HudLayout
{
    public static IReadOnlyList<HudSpec> Modules { get; } =
    [
        new(HudModule.Summary, "Partie", "Violet", 244, 5),
        new(HudModule.Shop, "Taverne", "Gold", 252, 8),
        new(HudModule.Wishlist, "Wishlist", "HudOrange", 245, 3),
        new(HudModule.Choices, "Choix en cours", "HudBlue", 257, 6),
        new(HudModule.Combat, "Estimation de combat", "Violet", 336, 6)
    ];

    public const int Gutter = 12;
    internal const int BoardCardWidth = 100;
    internal const int BoardRowHeight = 142;
    internal const int DamageReadoutHeight = 47;
    internal static readonly HudSpec HeroBadgeSpec = new(HudModule.Choices, "Note du héros", "HudBlue", 44, 0);

    internal static (HudBounds Bounds, double Scale) HeroBadgeBounds(HudBounds client, int index, int count,
        double pixels, double userScale, HudPlacement? first = null, HudPlacement? last = null)
    {
        double viewportHeight = Math.Min(client.Height, client.Width * 9.0 / 16);
        double start = client.X + client.Width / 2d;
        double x = start + (index - (count - 1) / 2d) * .318 * viewportHeight - .060 * viewportHeight;
        double y = client.Y + (client.Height - viewportHeight) / 2 + .375 * viewportHeight;
        if (count > 1 && first is not null && last is not null && last.X > first.X)
        {
            double fraction = index / (double)(count - 1);
            x = client.X + (first.X + (last.X - first.X) * fraction) * client.Width;
            y = client.Y + (first.Y + (last.Y - first.Y) * fraction) * client.Height;
        }
        double scale = Math.Min(userScale, .103 * viewportHeight / (pixels * HeroBadgeSpec.Width));
        int size = Math.Max(1, (int)Math.Round(HeroBadgeSpec.Width * scale * pixels));
        return (new(Math.Clamp((int)Math.Round(x - size / 2d), client.X, client.X + client.Width - size),
            Math.Clamp((int)Math.Round(y - size / 2d), client.Y, client.Y + client.Height - size), size, size),
            size / (pixels * HeroBadgeSpec.Width));
    }

    internal static HudPanel[] HeroBadgePanels(HudLine[] choices)
    {
        if (choices.Length == 0) return [];
        const string tiers = "SABCDE";
        int Rank(HudLine choice) => choice.HeroTier is { Length: 1 } tier && tiers.IndexOf(tier[0]) is >= 0 and var rank
            ? rank : tiers.Length;
        int best = choices.Min(Rank);
        return choices.Select(choice => new HudPanel(HeroBadgeSpec, Rank(choice) == tiers.Length ? "—" : choice.HeroTier!, null, [],
            Marker: best < tiers.Length && Rank(choice) == best ? "hero-best" : "hero", MarkerCard: choice.Card)).ToArray();
    }

    internal static (int Rank, HudBounds Portrait)? RivalPortraitAt(HudBounds client, Win.Point cursor,
        int slots, HudPlacement? first = null, HudPlacement? last = null)
    {
        double height = Math.Min(client.Height, client.Width * 9.0 / 16);
        double width = height * 16 / 9;
        double left = client.X + (client.Width - width) / 2;
        double top = client.Y + (client.Height - height) / 2;
        double x = left + .151 * width, endX = x;
        double y = top + .187 * height, endY = top + .814 * height;
        if (first is not null && last is not null && last.Y > first.Y)
        {
            x = client.X + first.X * client.Width;
            endX = client.X + last.X * client.Width;
            y = client.Y + first.Y * client.Height;
            endY = client.Y + last.Y * client.Height;
        }
        double step = (endY - y) / (slots - 1);
        if (step < 1) return null;
        int index = (int)Math.Round((cursor.Y - y) / step);
        if (index < 0 || index >= slots) return null;
        double centerX = x + (endX - x) * index / (slots - 1);
        double centerY = y + step * index;
        int radiusX = (int)Math.Round(.040 * height);
        int radiusY = (int)Math.Round(Math.Min(.038 * height, .47 * step));
        if (Math.Abs(cursor.X - centerX) > radiusX || Math.Abs(cursor.Y - centerY) > radiusY) return null;
        return (index + 1, new((int)Math.Round(centerX) - radiusX, (int)Math.Round(centerY) - radiusY,
            radiusX * 2, radiusY * 2));
    }

    internal static (HudBounds Bounds, double Scale) RivalBoardBounds(HudBounds game, HudBounds portrait, HudPanel panel,
        double pixels, double scale)
    {
        int left = game.X + 8, right = game.X + game.Width - 8;
        int afterPortrait = Math.Clamp(portrait.X + portrait.Width + 10, left, right);
        int beforePortrait = Math.Clamp(portrait.X - 10, left, right);
        bool showRight = right - afterPortrait >= beforePortrait - left;
        int availableWidth = showRight ? right - afterPortrait : beforePortrait - left;
        scale = Math.Min(scale, Math.Min(availableWidth / (pixels * panel.Spec.Width),
            (game.Height - 16) / (pixels * panel.Height)));
        int width = (int)Math.Round(panel.Spec.Width * scale * pixels);
        int height = (int)Math.Round(panel.Height * scale * pixels);
        int clearance = (int)Math.Round(.27 * Math.Min(game.Height, game.Width * 9.0 / 16));
        int x = showRight ? Math.Min(afterPortrait + clearance, right - width) : beforePortrait - width;
        int y = Math.Clamp(portrait.Y + portrait.Height / 2 - height / 2, game.Y + 8, game.Y + game.Height - height - 8);
        return (new(x, y, width, height), scale);
    }

    internal static bool BetweenRivalAndBoard(HudBounds portrait, HudBounds board, Win.Point point)
    {
        int left = Math.Min(portrait.X, board.X), right = Math.Max(portrait.X + portrait.Width, board.X + board.Width);
        int top = Math.Min(portrait.Y, board.Y), bottom = Math.Max(portrait.Y + portrait.Height, board.Y + board.Height);
        return new HudBounds(left, top, right - left, bottom - top).Contains(point);
    }

    internal static (HudPanel Panel, HudBounds Bounds)? HandCounter(LiveState state, HudBounds game, double pixelScale)
    {
        if (state is not { Active: true, Round: > 0, Fight: false, InCombatAnimation: false, Place: null,
                HandSize: >= 0 and var cards } || state.Choices is { Length: > 0 }) return null;
        var spec = new HudSpec(HudModule.Summary, "Cartes en main", "Ink", 22, 0);
        var panel = new HudPanel(spec, cards.ToString(), null, [], Marker: "hand-count");
        int width = Math.Max(1, (int)Math.Round(spec.Width * pixelScale));
        int height = Math.Max(1, (int)Math.Round(panel.Height * pixelScale));
        int x = game.X + (game.Width - width) / 2;
        int y = game.Y + (int)Math.Round(game.Height * .955) - height / 2;
        return (panel, new(x, Math.Clamp(y, game.Y, game.Y + game.Height - height), width, height));
    }

    public static int Height(int rows, bool caption = true) => 37 + (caption ? 21 : 0) + rows * 24;

    public static Dictionary<HudModule, HudPlacement> Defaults(bool right = true, double summaryY = .08) => new()
    {
        [HudModule.Summary] = new(right ? 1 : 0, summaryY),
        [HudModule.Shop] = new(1, .49),
        [HudModule.Wishlist] = new(right ? 1 : 0, .98),
        [HudModule.Choices] = new(.5, .99),
        [HudModule.Combat] = new(.5, 0)
    };

    public static Dictionary<HudModule, HudPlacement> For(Preferences prefs)
    {
        var defaults = Defaults(prefs.Right, Unit((prefs.HudVertical - Gutter) / (720 - Height(4) - 2 * Gutter)));
        prefs.HudPlacements ??= defaults;
        if (prefs.HudLayoutRevision < 1)
        {
            foreach (var spec in Modules)
                if (prefs.HudPlacements.TryGetValue(spec.Module, out var existing) && existing is not null)
                    prefs.HudPlacements[spec.Module] = spec.Module == HudModule.Combat ? defaults[spec.Module] : existing with { Enabled = true };
            prefs.HudLayoutRevision = 1;
        }
        foreach (var spec in Modules)
            if (!prefs.HudPlacements.TryGetValue(spec.Module, out var saved) || saved is null)
                prefs.HudPlacements[spec.Module] = defaults[spec.Module];
        return prefs.HudPlacements;
    }

    public static bool Visible(HudModule module, bool stream) => !stream || module == HudModule.Summary;

    public static double Unit(double value) => Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1);
    public static double UserScale(double value) => Math.Clamp(double.IsFinite(value) ? value : 1, .70, 1.30);
    internal const double MinimumPanelScale = .55;
    internal const double MaximumPanelScale = 1.60;
    internal static double RelativeScale(Preferences prefs, HudModule module)
    {
        double scale = prefs.HudPanelScales.GetValueOrDefault(module, 1);
        return Math.Clamp(double.IsFinite(scale) ? scale : 1, MinimumPanelScale, MaximumPanelScale);
    }

    internal static bool ResizeByWheel(Preferences prefs, HudModule module, int delta)
    {
        double current = RelativeScale(prefs, module);
        double next = Math.Clamp(Math.Round(current + delta / 120d * .05, 4), MinimumPanelScale, MaximumPanelScale);
        if (delta == 0 || current == next) return false;
        prefs.HudPanelScales[module] = next;
        return true;
    }

    internal static double InGameScale(double preferred, HudBounds game, double pixels) =>
        Math.Min(preferred, Math.Min(game.Width / (336 * pixels), game.Height / (255 * pixels)));

    internal static double FitScale(double preferred, HudPanel panel, HudBounds area, double pixels) =>
        Math.Min(preferred, Math.Min(area.Width / (pixels * (panel.Spec.Width + 2 * Gutter)),
            area.Height / (pixels * (panel.Height + 2 * Gutter))));
    public static double Opacity(double value) => Math.Clamp(double.IsFinite(value) ? value : .95, .50, 1);

    public static HudBounds Resolve(HudBounds area, HudPlacement placement, HudSpec spec, int height, double pixelScale)
    {
        int Round(double n) => (int)Math.Round(n);
        int gap = Math.Min(Round(Gutter * pixelScale), Math.Min(area.Width - 1, area.Height - 1) / 2);
        int width = Math.Clamp(Round(spec.Width * pixelScale), 1, area.Width - gap * 2);
        int actualHeight = Math.Clamp(Round(height * pixelScale), 1, area.Height - gap * 2);
        int reserved = Math.Max(actualHeight, Math.Min(area.Height - gap * 2, Round(Height(spec.Rows) * pixelScale)));
        int x = area.X + gap + Round((area.Width - width - gap * 2) * Unit(placement.X));
        int y = area.Y + gap + Round((area.Height - reserved - gap * 2) * Unit(placement.Y));
        return new(x, y, width, actualHeight);
    }

    public static HudPlacement Reposition(HudBounds area, HudPlacement placement, HudSpec spec, int height, double scale,
        double x, double y)
    {
        var min = Resolve(area, new HudPlacement(0, 0), spec, height, scale);
        var max = Resolve(area, new HudPlacement(1, 1), spec, height, scale);
        return placement with
        {
            X = Unit((x - min.X) / Math.Max(1, max.X - min.X)),
            Y = Unit((y - min.Y) / Math.Max(1, max.Y - min.Y))
        };
    }

    public static HudPanel[] Panels(LiveState state, bool demo, bool compact, bool streamer, IReadOnlyList<string> tribes,
        IReadOnlyList<string> targets, Func<string, string> name, Func<Observation, string> cardName, DateTime? now = null,
        ForecastDisplay? forecast = null, IReadOnlyList<string>? alerts = null, IReadOnlyDictionary<VisualField, int>? visual = null,
        IReadOnlyDictionary<string, bool>? planCards = null,
        bool persistent = true, Func<string, HudCardFace?>? face = null, HudLine[]? heroChoices = null, HudLine[]? play = null,
        HudLine? meta = null, HudLine[]? lineupAdvice = null)
    {
        var result = new List<HudPanel>();
        var notices = targets.Concat(alerts ?? []).Distinct(StringComparer.Ordinal).ToArray();
        static string Number(int? value) => value?.ToString() ?? "—";
        string Read(int? known, VisualField field, string prefix = "") => known is int value ? $"{prefix}{value}" :
            !streamer && visual is not null && visual.TryGetValue(field, out int seen) ? $"{prefix}{seen} OCR" : "—";
        string level = Read(state.Tier, VisualField.Niveau, "N");
        string? time = !state.Fight && !streamer ? Timer(state.RecruitmentStartedAt, now ?? DateTime.Now) : null;
        if (demo && !state.Fight && !streamer) time = "00:24";
        string phase = $"Tour {Number(state.Round > 0 ? state.Round : null)} · " +
            (time is null ? state.Phase : $"Écoulé {time}");
        var resources = new HudLine("Or / taverne", $"{Read(state.Gold, VisualField.Or)} / {level}");
        var life = new HudLine("Vie / armure", $"{Read(state.Life, VisualField.Vie)} + {Read(state.Armor, VisualField.Armure)}");
        HudLine[] bonuses = state is { Active: true, Round: > 0, Place: null, Fight: false, InCombatAnimation: false, Bonuses: { } observed }
            && !streamer ? BonusLines(observed) : [];
        HudLine[] Cards(Observation[]? cards) => (cards ?? []).Take(compact ? 4 : 7)
            .Select(c => planCards?.TryGetValue(c.Id, out bool core) == true ?
                new HudLine((core ? "✦ " : "◇ ") + cardName(c), c.Summary, core ? "Gold" : "Violet", true, face?.Invoke(c.Id)) :
                new HudLine(cardName(c), c.Summary == "—" ? null : c.Summary, Card: face?.Invoke(c.Id))).ToArray();
        foreach (var spec in Modules)
        {
            if (!Visible(spec.Module, streamer)) continue;
            HudPanel? item = spec.Module switch
            {
                HudModule.Summary => new(spec, demo ? "DÉMONSTRATION" : "PARTIE",
                    phase, streamer || compact ? [life, resources, .. bonuses]
                    : [new(state.Hero.Length > 0 ? name(state.Hero) : "Héros en attente"),
                        life, resources, new("Triples", Number(state.Triples)), .. bonuses]),
                HudModule.Shop when !state.Fight && state.Shop is { Length: > 0 } => new(spec, "TAVERNE",
                    compact && state.Shop.Length > 4 ? $"4 cartes sur {state.Shop.Length}" :
                    state.UpgradeCost is int cost ? $"Montée de niveau · {cost} or" :
                    tribes.Count > 0 ? string.Join(" · ", tribes) : null, ShopLines(spec.Rows)),
                HudModule.Shop when play is { Length: > 0 } => new(spec, "PLAN DU TOUR", "Conseil de recrutement", play),
                HudModule.Wishlist when !state.Fight && notices.Length > 0 =>
                    new(spec, alerts is { Count: > 0 } ? "ALERTES DE TAVERNE" : "WISHLIST",
                        notices.Length > 3 ? $"3 sur {notices.Length} · Ctrl + Alt + W" : "Ctrl + Alt + W · modifier",
                        notices.Take(3).Select(x => new HudLine(x)).ToArray()),
                HudModule.Choices when heroChoices is { Length: > 0 } => new(spec, "CHOIX DU HÉROS", "Tier list · survolez un choix", heroChoices.Take(spec.Rows).ToArray()),
                HudModule.Choices when !state.Fight && state.Choices is { Length: > 0 } =>
                    new(spec, "CHOIX EN COURS", state.Choices.Length > spec.Rows ? $"{spec.Rows} sur {state.Choices.Length} choix" : "Cartes proposées",
                        state.Choices.Take(spec.Rows).Select(x => new HudLine(name(x), Card: face?.Invoke(x))).ToArray()),
                HudModule.Combat when forecast is not null || persistent => ForecastPanel(spec, forecast, demo, compact),
                _ when persistent => new(spec, spec.Label.ToUpperInvariant(), null,
                    [new(spec.Module == HudModule.Wishlist ? "Ctrl + Alt + W · rechercher une carte" : "En attente de données")]),
                _ => null
            };
            if (item is not null) result.Add(item);
        }
        return [.. result];

        static HudLine[] BonusLines(RecruitmentBonuses values)
        {
            var lines = new List<HudLine>(3);
            if (values.BloodGems is { } gems)
                lines.Add(new("Par Gemme de sang", Stats(gems), "HudOrange"));
            if (values.Goldrinn is { } goldrinn && (goldrinn.Attack > 0 || goldrinn.Health > 0))
                lines.Add(new("Goldrinn · cumul Bêtes", Stats(goldrinn), "Mint"));
            if (values.TavernSpells is { } spells)
                lines.Add(new("Bonus sorts de taverne", Stats(spells), "Violet"));
            return [.. lines];

            static string Stats(CombatEffectValues bonus) => $"+{bonus.Attack}/+{bonus.Health}";
        }

        HudLine[] ShopLines(int rows)
        {
            var lines = play ?? [];
            var details = lines.Skip(1);
            if (meta is not null) details = details.Append(meta);
            return lines.Take(1).Concat(lineupAdvice ?? []).Concat(details).Concat(Cards(state.Shop)).Take(rows).ToArray();
        }
    }

    private static HudPanel ForecastPanel(HudSpec spec, ForecastDisplay? view, bool demo, bool compact)
    {
        var lines = new List<HudLine>(5);
        var odds = view?.Result;
        lines.Add(new("Victoire", odds is { Resolved: > 0 } ? view!.Probability(odds.Wins) : "—", "HudWin",
            Damage: view?.DamageReadout(incoming: false)));
        lines.Add(new("Égalité", odds is { Resolved: > 0 } ? view!.Probability(odds.Draws) : "—", "HudOrange"));
        lines.Add(new("Défaite", odds is { Resolved: > 0 } ? view!.Probability(odds.Losses) : "—", "HudLoss",
            Damage: view?.DamageReadout(incoming: true)));
        if (view is not null && odds is { Resolved: > 0 })
        {
            if (view.DamageKnown && view.RiskLabel is string risk)
                lines.Add(new("Élimination", risk.Replace(" avec ce plafond", "", StringComparison.Ordinal)));
            if (odds.Unresolved > 0)
                lines.Add(new("Essais non résolus", view.SampleFrequency(odds.Unresolved)));
            if (view.Unmodelled is { Length: > 0 } unsupported)
                lines.Add(new("Effets hors modèle", unsupported.Length.ToString()));
        }
        string? actual = view?.ConfirmedOutcome switch
        {
            BattleOutcome.Win => "Victoire",
            BattleOutcome.Draw => "Égalité",
            BattleOutcome.Loss => "Défaite",
            _ => null
        };
        return new(spec, demo ? "COMBAT FICTIF" : actual is null ? "ESTIMATION · COMBAT" : "RÉSULTAT · COMBAT",
            view is null ? "En attente du combat" : actual is not null ? $"Tour {view.Round} · {actual}" :
            view.Message ?? view.ConfidenceNote ?? $"{view.PhaseLabel} · {view.CapLabel}", [.. lines]);
    }

    internal static string? Timer(DateTime? start, DateTime now)
    {
        if (start is not DateTime observed) return null;
        var elapsed = now - observed;
        return elapsed.TotalSeconds is >= 0 and <= 360 ? elapsed.ToString(@"mm\:ss") : null;
    }
}
