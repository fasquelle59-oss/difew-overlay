namespace Vigie;

internal sealed record OutcomeProbabilities(double Win, double Draw, double Loss)
{
    public double Brier(BattleOutcome outcome) =>
        Math.Pow(Win - (outcome == BattleOutcome.Win ? 1 : 0), 2) +
        Math.Pow(Draw - (outcome == BattleOutcome.Draw ? 1 : 0), 2) +
        Math.Pow(Loss - (outcome == BattleOutcome.Loss ? 1 : 0), 2);
}

internal sealed record ForecastCase(VisibleDuel Duel, BattleOutcome Outcome, OutcomeProbabilities Probabilities, int Unmodelled,
    OutcomeProbabilities? ObservedExchange = null, OutcomeProbabilities? RandomOpening = null)
{
    public double Score => Probabilities.Brier(Outcome);
}

internal sealed record WinBand(int FromPercent, int ToPercent, int Count, double? Predicted, double? Observed);
internal sealed record OpeningComparison(int Count, double Standard, double Fixed);

internal sealed record ForecastReview(int Replays, int MatchesScored, int MissingOpening, int UnknownOutcome,
    int IncompleteInput, int UnresolvedSimulation, ForecastCase[] Scored, string? CatalogBuild)
{
    public int Total => MissingOpening + UnknownOutcome + IncompleteInput + UnresolvedSimulation + Scored.Length;
    public double? Score => Scored.Length > 0 ? Scored.Average(x => x.Score) : null;
    public OpeningComparison? Opening
    {
        get
        {
            var paired = Scored.Where(x => x is { ObservedExchange: not null, RandomOpening: not null }).ToArray();
            return paired.Length == 0 ? null : new(paired.Length, paired.Average(x => x.RandomOpening!.Brier(x.Outcome)),
                paired.Average(x => x.ObservedExchange!.Brier(x.Outcome)));
        }
    }
    public OutcomeProbabilities? Observed => Scored.Length > 0 ? new(
        Scored.Count(s => s.Outcome == BattleOutcome.Win) / (double)Scored.Length,
        Scored.Count(s => s.Outcome == BattleOutcome.Draw) / (double)Scored.Length,
        Scored.Count(s => s.Outcome == BattleOutcome.Loss) / (double)Scored.Length) : null;

    public WinBand[] Bands => Enumerable.Range(0, 5).Select(i =>
    {
        var same = Scored.Where(x => Math.Min(4, (int)(x.Probabilities.Win * 5)) == i).ToArray();
        return new WinBand(i * 20, (i + 1) * 20, same.Length,
            same.Length > 0 ? same.Average(x => x.Probabilities.Win) : null,
            same.Length > 0 ? same.Count(x => x.Outcome == BattleOutcome.Win) / (double)same.Length : null);
    }).ToArray();

    public static ForecastReview Evaluate(IEnumerable<Replay> replays, Catalog catalog, CancellationToken token,
        IProgress<int>? progress = null)
    {
        var scored = new List<ForecastCase>();
        int replayCount = 0, matchedGames = 0, missing = 0, unknown = 0, incomplete = 0, unresolved = 0;
        foreach (var replay in replays)
        {
            token.ThrowIfCancellationRequested();
            int prior = scored.Count;
            var traces = (replay.Combats ?? []).ToLookup(x => x.Moment);
            for (int i = 0; i < replay.Timeline.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (replay.Timeline[i].Phase != "Combat") continue;
                var trace = traces[i].FirstOrDefault();
                if (trace?.Opening is not { } opening) { missing++; continue; }
                if (trace.Outcome == BattleOutcome.Unknown) { unknown++; continue; }
                ForecastInput? input;
                try { input = ForecastInput.Prepare(opening, catalog, out _, requireKnownUnitTiers: true); }
                catch (FormatException) { input = null; }
                if (input is null) { incomplete++; continue; }
                var random = input.Calculate(token);
                var conditional = input.CalculateObserved(token);
                var standard = random.Unresolved == 0 ? Probabilities(random) : null;
                var observed = conditional is not null ? Probabilities(conditional) : null;
                var displayed = observed ?? standard;
                if (displayed is null) { unresolved++; continue; }
                scored.Add(new(opening, trace.Outcome, displayed, input.Unmodelled.Length, observed, standard));
            }
            if (scored.Count > prior) matchedGames++;
            replayCount++;
            progress?.Report(replayCount);
        }
        return new(replayCount, matchedGames, missing, unknown, incomplete, unresolved, [.. scored], catalog.Update?.Build);

        static OutcomeProbabilities Probabilities(Odds odds) =>
            new(odds.Wins / (double)odds.Attempts, odds.Draws / (double)odds.Attempts, odds.Losses / (double)odds.Attempts);
    }
}
