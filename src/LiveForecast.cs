using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Vigie;

internal sealed record ForecastDisplay(int Round, Odds? Result = null, string? Message = null,
    string[]? Unmodelled = null, int? DamageCap = null, int? LifeWithArmor = null, bool DamageKnown = true,
    bool ObservedExchange = false, BattleOutcome ConfirmedOutcome = BattleOutcome.Unknown, int? ConfirmedDamage = null)
{
    public string PhaseLabel => $"Tour {Round} · {(ObservedExchange ? "première attaque observée" : "ouverture simulée")}";
    public string CapLabel => DamageCap switch { null => "Plafond inconnu", 0 => "Sans plafond", int cap => $"Plafond {cap}" };
    public bool Inconclusive => Unmodelled is { Length: > 0 } && Result is { Resolved: > 0 } odds &&
        Math.Max(odds.Wins, Math.Max(odds.Draws, odds.Losses)) >= odds.Resolved * .995;
    public string? ConfidenceNote => Inconclusive ? "Simulation partielle · estimation incertaine" :
        Unmodelled is { Length: > 0 } || Result?.Unresolved > 0 ? "Simulation partielle" : null;
    public string Probability(int value) => Percent(value, Result?.Resolved ?? 0);
    public string SampleFrequency(int value) => Percent(value, Result?.Attempts ?? 0);

    public HudDamageReadout? DamageReadout(bool incoming)
    {
        if (ConfirmedOutcome != BattleOutcome.Unknown)
        {
            if (ConfirmedOutcome != (incoming ? BattleOutcome.Loss : BattleOutcome.Win)) return new("0", "Observés");
            if (ConfirmedDamage is int actual) return new(actual.ToString(), "Observés");
        }
        if (Result is not { Resolved: > 0 } odds)
            return ConfirmedOutcome == BattleOutcome.Unknown ? null : new("—", "Non observés");
        if (DamageKnown && odds.DamageBand(incoming) is { } band)
        {
            string value = FormatRange(band.Low, band.High);
            return new(value, DamageCap is null ? "Estimés · bruts" : "Estimés");
        }
        var partial = incoming ? odds.PartialReceived : odds.PartialInflicted;
        if (partial is { } range)
            return new(FormatRange(range.Low, range.High), DamageCap is null ? "Estimés · bruts" : "Niveaux partiels");
        int samples = incoming ? odds.Losses : odds.Wins;
        if (ConfirmedOutcome == BattleOutcome.Unknown && samples == 0 && odds.Unresolved == 0 && !Inconclusive)
            return new("0", "Estimés");
        return new("—", samples == 0 ? "Aucun cas simulé" : "Dégâts incertains");

        static string FormatRange(int low, int high) => low == high ? low.ToString() : $"{low}–{high}";
    }

    private static string Percent(int value, int count)
    {
        if (count <= 0) return "—";
        double rate = value / (double)count;
        return rate < .005 ? "< 1 %" : rate >= .995 ? "> 99 %" : rate.ToString("P0");
    }
    public string? RiskLabel => DamageKnown && !Inconclusive ? Result?.LethalRisk(LifeWithArmor, DamageCap) : null;
}

internal sealed record ForecastInput(VisibleDuel Duel, Fighter[] Left, Fighter[] Right, int Seed, string[] Unmodelled,
    bool UnitTiersKnown = true, CombatHands? SummonHands = null)
{
    public const int Samples = 3000;
    public bool DamageKnown => UnitTiersKnown && ValidTier(Duel.Tier) is not null && ValidTier(Duel.EnemyTier) is not null;

    private static int? ValidTier(int? tier) => tier is >= 1 and <= 7 ? tier : null;

    public static ForecastInput? Prepare(VisibleDuel duel, Catalog catalog, out string? issue, bool requireKnownUnitTiers = false)
    {
        issue = null;
        var left = CombatImport.Compile(EarthRaiserEvidence.RecoverBoard(duel.Friendly), catalog, duel.FriendlyDeity, duel.FriendlyHand, duel.FriendlyHandState,
            duel.BloodGems?.Friendly);
        var right = CombatImport.Compile(EarthRaiserEvidence.RecoverBoard(duel.Enemy), catalog, duel.EnemyDeity, gems: duel.BloodGems?.Enemy);
        bool unitTiersKnown = left.UnknownTiers == 0 && right.UnknownTiers == 0;
        if (duel.Friendly.Length == 0 || duel.Enemy.Length == 0 || left.Omitted > 0 || right.Omitted > 0 ||
            requireKnownUnitTiers && !unitTiersKnown)
        {
            issue = "Plateaux ou niveaux des serviteurs incomplets.";
            return null;
        }
        int seed = int.TryParse(duel.Match.AsSpan(0, Math.Min(8, duel.Match.Length)), NumberStyles.HexNumber,
            CultureInfo.InvariantCulture, out int hashed) ? (hashed ^ duel.Turn) & int.MaxValue : duel.Turn;
        var friendly = Combat.Parse(left.Lines);
        var opposing = Combat.Parse(right.Lines);
        foreach (int index in left.UnknownTierIndices)
            friendly[index] = friendly[index] with { DamageTierUnknown = true };
        foreach (int index in right.UnknownTierIndices)
            opposing[index] = opposing[index] with { DamageTierUnknown = true };
        var limitations = left.Unmodelled.Concat(right.Unmodelled);
        if (duel.UnknownCombatSecret)
            limitations = limitations.Append("Secret actif non identifié ou hors modèle");
        if (duel.EnemyDeityUnknown && opposing.Any(unit => unit.Traits.HasFlag(CombatTrait.Aberration)))
            limitations = limitations.Append("Divinité adverse non observée");
        if (duel.BloodGems is { Friendly: null, FriendlyTrinkets.PlaysGems: true } or { Enemy: null, EnemyTrinkets.PlaysGems: true })
            limitations = limitations.Append("Gemmes jouées par un bibelot · taille non observée");
        if (duel.BloodGems is { FriendlyTrinkets.EarringCountdownUnknown: true } or { EnemyTrinkets.EarringCountdownUnknown: true })
            limitations = limitations.Append("Boucles d’oreille sanguines · compteur de sorts non observé");
        if (duel.Beasts?.Friendly is null && MissingBeastBonus(friendly) ||
            duel.Beasts?.Enemy is null && MissingBeastBonus(opposing))
            limitations = limitations.Append("Invocations de Bêtes · bonus cumulés avant le combat non observés");
        // A displayed snapshot is captured after start-of-combat triggers even when attack indices are missing.
        bool observed = duel.Exchange is not null || duel.ShownAt != default;
        bool enemyStartApplied = observed || duel.EnemyStartApplied;
        if (!enemyStartApplied && duel.EnemyDeityUnknown &&
            opposing.Any(unit => unit.Reaction?.Kind == ReactionKind.OpeningDeityStats))
            limitations = limitations.Append("Œil de Go’rath · statistiques de la Divinité adverse non observées");
        if (RandomHandRewardAffectsMinions(friendly, duel.Friendly) || RandomHandRewardAffectsMinions(opposing, duel.Enemy))
            limitations = limitations.Append("Chronodistorsion · identité et statistiques des serviteurs générés en main inconnues");
        if (RylakHasMissingContext(friendly, duel.Friendly, duel.FriendlyHand, duel.BloodGems?.Friendly) ||
            RylakHasMissingContext(opposing, duel.Enemy, duel.EnemyHandState?.Cards.Length, duel.BloodGems?.Enemy))
            limitations = limitations.Append("Rylak chronodistordu · cri de guerre, gemmes ou main partiellement observés");
        var friendlyHand = CompileHand(duel.FriendlySummons, friendly, "alliée", observed);
        var enemyHand = CompileHand(duel.EnemySummons, opposing, "adverse", enemyStartApplied);
        var hands = new CombatHands(friendlyHand?.Length ?? duel.FriendlyHand, enemyHand?.Length ?? duel.EnemyHandState?.Cards.Length,
            duel.FriendlyHandState, friendlyHand, enemyHand,
            FriendlyStartApplied: observed, EnemyStartApplied: enemyStartApplied, EnemyState: duel.EnemyHandState,
            // The opponent from a previous round has its opening buffs. Its damage has yet to hit the new friendly board.
            EnemyOpeningDamagePending: !observed && duel.EnemyStartApplied);
        return new(duel, friendly, opposing, seed, limitations.Distinct().Order().ToArray(), unitTiersKnown, hands);

        static bool RandomHandRewardAffectsMinions(Fighter[] fighters, Observation[] board) =>
            (fighters.Any(unit => unit.Reaction is { Kind: ReactionKind.TimewarpBoar, Health: > 0 } or { Kind: ReactionKind.RallyDeathHand }) ||
                board.Any(unit => unit.Id is "BG34_Giant_585" or "BG34_Giant_585_G")) &&
            fighters.Any(unit => unit.Reaction?.Kind is ReactionKind.HandDeathRandom or ReactionKind.HandDeathShield or ReactionKind.DiscardGrowth);

        bool RylakHasMissingContext(Fighter[] fighters, Observation[] board, int? hand, CombatEffectValues? gems) =>
            fighters.Any(unit => unit.Reaction?.Kind == ReactionKind.Rylak) &&
            (board.Any(unit => CombatImport.HasUnmodelledBattlecry(catalog.Find(unit.Id))) ||
                hand is null && fighters.Any(unit => unit.Battlecry?.Kind is ReactionKind.DeathHand or ReactionKind.RallyBlessing) ||
                gems is null && fighters.Any(unit => unit.Battlecry?.Kind == ReactionKind.GemDeathUpgrade));

        Fighter?[]? CompileHand(VisibleCombatHand? hand, Fighter[] board, string side, bool startApplied)
        {
            bool needsHand = board.Any(unit => unit.Reaction is
                { Kind: ReactionKind.HandDeathRandom or ReactionKind.HandDeathMurloc or ReactionKind.HandDeathShield or ReactionKind.HandRallyMurloc } or
                { Kind: ReactionKind.MudForager, Health: > 0 } or { Kind: ReactionKind.DiscardGrowth });
            bool needsStart = !startApplied && (board.Any(unit => unit.Reaction?.Kind is ReactionKind.HandChorus or ReactionKind.HandMurlocNeighbors) ||
                hand?.Minions.Any(card => CombatImport.IsHandScout(card.Id)) == true);
            if (!needsHand && !needsStart) return null;
            if (hand is not { Complete: true })
                limitations = limitations.Append($"Main {side} incomplète · effets de main incertains");
            if (hand is not { Slots: >= 0 and <= 10 }) return null;
            var slots = new Fighter?[hand.Slots];
            foreach (var group in hand.Minions.Where(card => card.Slot > 0 && card.Slot <= slots.Length).GroupBy(card => card.Slot))
            {
                if (group.Count() != 1) continue;
                var imported = CombatImport.Compile(group, catalog);
                limitations = limitations.Concat(imported.Unmodelled);
                if (imported.Omitted == 0)
                    slots[group.Key - 1] = Combat.Parse(imported.Lines).Single() with
                    { DamageTierUnknown = imported.UnknownTiers != 0 };
            }
            return slots;
        }

        static bool MissingBeastBonus(Fighter[] board) =>
            board.Any(unit => unit.Reaction?.Kind is ReactionKind.Goldrinn or ReactionKind.DeathBlessing or ReactionKind.AvengeBlessing) &&
            board.Any(unit => unit.Reaction?.Kind == ReactionKind.SewerLord ||
                unit.OnDeath?.Token.Tribes.HasFlag(CombatTribes.Beast) == true);
    }

    public FirstExchange? ConfirmedExchange => Duel.Exchange is { } exchange && exchange.Fits(Left.Length, Right.Length)
        ? exchange : null;

    public Odds Calculate(CancellationToken token, bool observedExchange = false) => Combat.ParallelSimulate(Left, Right,
        DamageKnown ? Duel.Tier : null,
        DamageKnown ? Duel.EnemyTier : null, Samples, Duel.Cap, Seed, token, observedExchange ? ConfirmedExchange : null,
        leftDeity: Duel.FriendlyDeity, rightDeity: Duel.EnemyDeity, hands: SummonHands ?? new(Duel.FriendlyHand, null, Duel.FriendlyHandState),
        undeadAttack: Duel.UndeadAttack, bloodGems: Duel.BloodGems, tentacles: Duel.Tentacles, secrets: Duel.Secrets, beasts: Duel.Beasts,
        partialDamage: DamageKnown ? null : new(ValidTier(Duel.Tier), ValidTier(Duel.EnemyTier)));

    public Odds? CalculateObserved(CancellationToken token) => ConfirmedExchange is not null &&
        Calculate(token, observedExchange: true) is { Unresolved: 0 } odds ? odds : null;

    public ForecastDisplay View(Odds? odds = null, bool observedExchange = false) => new(Duel.Round, odds,
        odds is null ? "Calcul local…" : null, Unmodelled, Duel.Cap,
        Duel.Life is > 0 && Duel.Armor is not null ? Duel.Life + Duel.Armor : null, DamageKnown, observedExchange);
}

public partial class MainWindow
{
    private VisibleDuel? forecastDuel;
    private ForecastInput? forecastInput;
    private ForecastDisplay? liveForecast;
    private CancellationTokenSource? forecastRequest;
    private (VisibleDuel Duel, ForecastDisplay? Estimate, long Until)? completedHudCombat;

    private void RefreshLiveForecast()
    {
        bool dashboard = page == 0 && IsActive;
        bool module = prefs.Hud && !prefs.HudStreamer && HudLayout.For(prefs)[HudModule.Combat].Enabled;
        var candidate = !closed && (dashboard || module) ? CurrentDuel() : null;
        if (ReferenceEquals(candidate, forecastDuel)) return;
        completedHudCombat = candidate is null && forecastDuel is { } finished && actual.MatchId == finished.Match
            ? (finished, liveForecast, Environment.TickCount64 + 4500) : null;
        forecastRequest?.Cancel();
        forecastRequest = null;
        forecastDuel = candidate;
        forecastInput = null;
        liveForecast = null;
        if (candidate is null)
        {
            if (!closed && page == 0 && forecastCard is not null) RenderForecast();
            return;
        }
        try
        {
            var input = ForecastInput.Prepare(candidate, catalog, out var issue);
            if (input is null)
            {
                liveForecast = new(candidate.Round, Message: issue, DamageCap: candidate.Cap);
                RenderForecast();
                return;
            }
            forecastInput = input;
            liveForecast = input.View();
            var request = new CancellationTokenSource();
            forecastRequest = request;
            RenderForecast();
            _ = RunForecast(input, request);
        }
        catch (FormatException)
        {
            liveForecast = new(candidate.Round, Message: "Plateau non interprétable dans le simulateur.");
            RenderForecast();
        }
    }

    private ForecastDisplay? CombatForecastForHud(VisibleDuel? duel)
    {
        if (duel is not null) return ReferenceEquals(forecastDuel, duel) ? liveForecast : null;
        if (demo || actual.InCombatAnimation || completedHudCombat is not { } last || actual.MatchId != last.Duel.Match ||
            Environment.TickCount64 > last.Until) return null;
        if (actual.LastCombatResult is not { } result || result.Turn != last.Duel.Turn) return null;
        return (last.Estimate ?? new(last.Duel.Round)) with
        {
            ConfirmedOutcome = result.Outcome,
            ConfirmedDamage = result.Damage
        };
    }

    private async Task RunForecast(ForecastInput input, CancellationTokenSource request)
    {
        try
        {
            var result = await Task.Run(() =>
            {
                var observed = input.CalculateObserved(request.Token);
                return input.View(observed ?? input.Calculate(request.Token), observedExchange: observed is not null);
            }, request.Token);
            if (!ReferenceEquals(forecastRequest, request) || closed || !input.Duel.Fresh(DateTime.Now)) return;
            liveForecast = result;
            RenderForecast();
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(forecastRequest, request)) forecastRequest = null;
            request.Dispose();
        }
    }

    private StackPanel? forecastCard;

    private void RenderForecast()
    {
        if (page != 0 || forecastCard is not { } box) return;
        box.Children.Clear();
        if (demo || State.Mode == "Duo" || liveForecast is not { } view)
        {
            box.Visibility = Visibility.Collapsed;
            return;
        }
        box.Visibility = Visibility.Visible;
        var content = new StackPanel();
        Add(content, T("Estimation du combat observé", 20, strong: true, bottom: 4),
            T($"{view.PhaseLabel} · {view.CapLabel}", 12, "Muted", bottom: 8));
        if (view.Message is string message) content.Children.Add(T(message, 13, "Muted"));
        if (view.ConfidenceNote is string confidence)
            content.Children.Add(T(confidence, 12, "Gold", bottom: 4));
        if (view.Result is { Resolved: 0 })
            content.Children.Add(T("Aucun essai résolu pour ces plateaux.", 13, "Muted"));
        if (view.Result is { Resolved: > 0 } result)
        {
            var columns = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
            foreach (var (title, value, tone) in new[] { ("VICTOIRE", result.Wins, "Mint"), ("ÉGALITÉ", result.Draws, "Violet"), ("DÉFAITE", result.Losses, "Gold") })
            {
                var cell = new StackPanel();
                Add(cell, T(title, 11, "Muted", true), T(view.Probability(value), 24, tone, true));
                columns.Children.Add(cell);
            }
            content.Children.Add(columns);
            if (result.Unresolved > 0)
                content.Children.Add(T($"{result.Unresolved:N0} essais non résolus.", 12, "Muted", top: 4));
            if (view.RiskLabel is string risk)
                content.Children.Add(T("Élimination · " + risk, 13, "Gold", top: 5));
            if (!view.DamageKnown)
                content.Children.Add(T("Dégâts approximatifs dans le HUD · niveaux incomplets", 12, "Muted", top: 5));
            if (view.Unmodelled is { Length: > 0 } omitted)
                content.Children.Add(T("Effets hors modèle · " + string.Join(" · ", omitted), 12, "Muted", top: 4));
            if (forecastInput is { } input)
            {
                if (input.Duel.FriendlyDeity is { } deity)
                    content.Children.Add(T($"Votre Divinité · {deity.Name} {deity.Stats} · éveil après {deity.Required} morts", 12, "Violet", top: 4));
                var row = Wrap();
                row.Margin = new Thickness(0, 9, 0, 0);
                row.Children.Add(Btn(input.DamageKnown ? "Reprendre cette estimation" : "Importer les plateaux", () =>
                {
                    if (simRunning) return;
                    simulateDuos = false;
                    simulationLeft = string.Join(Environment.NewLine, input.Left.Select(Combat.Format));
                    simulationRight = string.Join(Environment.NewLine, input.Right.Select(Combat.Format));
                    simulationLeftTier = ValidLevel(input.Duel.Tier);
                    simulationRightTier = input.UnitTiersKnown ? ValidLevel(input.Duel.EnemyTier) : "";
                    simulationCap = input.Duel.Cap?.ToString() ?? "";
                    simulationSeed = input.Seed.ToString();
                    simulationSamples = ForecastInput.Samples.ToString();
                    simulationOpening = input.ConfirmedExchange;
                    useSimulationOpening = view.ObservedExchange;
                    simulationLeftDeity = input.Duel.FriendlyDeity?.Input ?? "";
                    simulationRightDeity = input.Duel.EnemyDeity?.Input ?? "";
                    simulationEnemyDeityRemaining = input.Duel.EnemyDeity?.Remaining;
                    simulationLeftHand = input.Duel.FriendlyHand?.ToString() ?? "";
                    simulationLeftHandState = input.Duel.FriendlyHandState;
                    simulationSummonHands = input.SummonHands;
                    simulationUndeadAttack = input.Duel.UndeadAttack;
                    simulationBloodGems = input.Duel.BloodGems;
                    simulationTentacles = input.Duel.Tentacles;
                    simulationSecrets = input.Duel.Secrets;
                    simulationBeasts = input.Duel.Beasts;
                    simulationRightHand = input.SummonHands?.Enemy?.ToString() ?? "";
                    simulationHitPoints = view.LifeWithArmor;
                    simulationCoverage = view.Unmodelled is { Length: > 0 } names
                        ? "Effets hors modèle · " + string.Join(" · ", names) : null;
                    simulationSource = $"Plateaux au premier échange visible · tour {view.Round}";
                    simulationStatus = "";
                    lastOdds = input.DamageKnown ? result : null;
                    lastSeed = input.DamageKnown ? simulationSeed : "";
                    lastSimulationCap = input.DamageKnown ? input.Duel.Cap : null;
                    Navigate(3);
                }));
                content.Children.Add(row);
            }
        }
        box.Children.Add(Panel(content, 14));

        static string ValidLevel(int? tier) => tier is >= 1 and <= 7 ? tier.Value.ToString() : "";
    }
}
