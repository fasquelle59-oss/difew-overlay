namespace Vigie;

internal sealed record PlacementScenario(VisibleDuel Duel, int ObservedRound, string Opponent, bool AlAkir)
{
    internal static PlacementScenario? From(LiveState state)
    {
        if (!LineupComparison.Recruiting(state) || state.Mode != "Solo" || state.MatchId is not { Length: > 0 } match ||
            state.Board is not { Length: >= 2 and <= 7 } board || state.OpposingBoard is not { Length: > 0 } enemy ||
            state.OpponentRound <= 0 || state.OpponentRound >= state.Round || board.Any(card => card.Slot <= 0) ||
            board.Select(card => card.Slot).Distinct().Count() != board.Length) return null;
        var duel = new VisibleDuel(match, state.Round * 2 - 1, board.OrderBy(card => card.Slot).ToArray(), enemy,
            state.Tier, state.OpponentTier, state.Life, state.Armor, state.DamageCap, default,
            FriendlyDeity: state.Deity, FriendlyHand: state.Hand?.Length, EnemyDeityUnknown: true,
            Beasts: state.PlacementBonuses, FriendlySummons: state.PlacementHand, EnemyStartApplied: true);
        return new(duel, state.OpponentRound, state.Opponent, state.Power?.Id == "TB_BaconShop_HP_086");
    }

    internal bool SameBoard(PlacementScenario other) => AlAkir == other.AlAkir && ObservedRound == other.ObservedRound && Opponent == other.Opponent &&
        Duel.Friendly.AsSpan().SequenceEqual(other.Duel.Friendly) && Duel.Enemy.AsSpan().SequenceEqual(other.Duel.Enemy) &&
        SameHand(Duel.FriendlySummons, other.Duel.FriendlySummons) &&
        Duel == other.Duel with { Friendly = Duel.Friendly, Enemy = Duel.Enemy, FriendlySummons = Duel.FriendlySummons };

    private static bool SameHand(VisibleCombatHand? current, VisibleCombatHand? previous) =>
        current is null ? previous is null : previous is not null && current.Slots == previous.Slots &&
            current.Complete == previous.Complete && current.Minions.AsSpan().SequenceEqual(previous.Minions);

    internal bool Reorders(PlacementScenario previous)
    {
        if (Duel.Match != previous.Duel.Match || Duel.Turn != previous.Duel.Turn ||
            Duel.Friendly.Length != previous.Duel.Friendly.Length) return false;
        var current = Duel.Friendly.Select(card => card with { Slot = 0 }).ToArray();
        var before = previous.Duel.Friendly.Select(card => card with { Slot = 0 }).ToArray();
        if (current.SequenceEqual(before)) return false;
        var counts = before.GroupBy(card => card).ToDictionary(group => group.Key, group => group.Count());
        return current.GroupBy(card => card).All(group => counts.GetValueOrDefault(group.Key) == group.Count());
    }
}

internal sealed record PlacementComparison(int? First, int? Second, Odds Before, Odds After, double? Delta,
    bool ClearGain, int Paired, string[] Unmodelled);

internal static class PlacementTrial
{
    internal const int ConfirmationTrials = 1600;
    private const int SearchTrials = 192;

    internal static PlacementComparison Compare(ForecastInput input, (int First, int Second)? selected, CancellationToken token,
        bool alAkir = false)
    {
        if (input.Left.Length < 2) throw new ArgumentException("Deux serviteurs sont nécessaires.", nameof(input));
        if (selected is { } pair && (pair.First < 0 || pair.First >= input.Left.Length ||
            pair.Second < 0 || pair.Second >= input.Left.Length || pair.First == pair.Second))
            throw new ArgumentOutOfRangeException(nameof(selected));

        if (selected is null)
        {
            int[] searchSeeds = Seeds(SearchTrials, input.Seed ^ 45391);
            var baseline = Run(input.Left, searchSeeds);
            double best = 0;
            for (int first = 0; first < input.Left.Length; first++)
                for (int second = first + 1; second < input.Left.Length; second++)
                {
                    if (input.Left[first] == input.Left[second]) continue;
                    var candidate = Run(Swap(first, second), searchSeeds);
                    var (delta, _, _) = Measure(baseline.Outcome, candidate.Outcome);
                    if (delta is not double score || score <= best) continue;
                    best = score;
                    selected = (first, second);
                }
        }

        int[] confirmation = Seeds(ConfirmationTrials, input.Seed ^ 634031);
        var before = Run(input.Left, confirmation);
        if (selected is not { } swap) return new(null, null, before.Odds, before.Odds, null, false, 0, input.Unmodelled);
        var after = Run(Swap(swap.First, swap.Second), confirmation);
        var (mean, lower, count) = Measure(before.Outcome, after.Outcome);
        return new(swap.First, swap.Second, before.Odds, after.Odds, mean,
            count >= ConfirmationTrials * .90 && mean >= .01 && lower > 0, count, input.Unmodelled);

        Fighter[] Swap(int first, int second)
        {
            var board = (Fighter[])input.Left.Clone();
            (board[first], board[second]) = (board[second], board[first]);
            return board;
        }

        (Odds Odds, sbyte[] Outcome) Run(Fighter[] board, int[] seeds)
        {
            // Apply after the permutation. Actual combat snapshots already contain these keywords.
            if (alAkir)
            {
                board = (Fighter[])board.Clone();
                board[0] = board[0] with { Traits = board[0].Traits | CombatTrait.Taunt | CombatTrait.Shield | CombatTrait.Windfury };
            }
            var outcome = new sbyte[seeds.Length];
            var duel = input.Duel;
            var odds = Combat.Simulate(board, input.Right, null, null, seeds.Length, new Random(0), token: token,
                leftDeity: duel.FriendlyDeity, rightDeity: duel.EnemyDeity, hands: input.SummonHands,
                undeadAttack: duel.UndeadAttack, bloodGems: duel.BloodGems, tentacles: duel.Tentacles, secrets: duel.Secrets, beasts: duel.Beasts,
                pairedSeeds: seeds, trialOutcomes: outcome);
            return (odds, outcome);
        }

        static int[] Seeds(int length, int seed)
        {
            var random = new Random(seed);
            return Enumerable.Range(0, length).Select(_ => random.Next()).ToArray();
        }
    }

    private static (double? Delta, double Lower, int Count) Measure(sbyte[] before, sbyte[] after)
    {
        double sum = 0, sumSquared = 0;
        int count = 0;
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] == sbyte.MinValue || after[i] == sbyte.MinValue) continue;
            double difference = (after[i] - before[i]) / 2d;
            sum += difference;
            sumSquared += difference * difference;
            count++;
        }
        if (count < 2) return (null, 0, count);
        double mean = sum / count;
        double error = Math.Sqrt(Math.Max(0, (sumSquared - sum * mean) / (count - 1)) / count);
        return (mean, mean - 1.96 * error, count);
    }
}
