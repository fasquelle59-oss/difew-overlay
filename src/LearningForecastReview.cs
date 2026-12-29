namespace Vigie;

internal sealed record LearningForecastCase(HudForecastSnapshot Snapshot, BattleOutcome Outcome, OutcomeProbabilities Odds)
{
    internal double Score => Odds.Brier(Outcome);
    internal double ActualChance => Outcome switch
    {
        BattleOutcome.Win => Odds.Win,
        BattleOutcome.Draw => Odds.Draw,
        _ => Odds.Loss
    };
}

internal sealed record LearningForecastPhase(LearningForecastCase[] Cases, int Unknown)
{
    internal double? Score => Cases.Length > 0 ? Cases.Average(item => item.Score) : null;
    internal int Surprises => Cases.Count(item => item.ActualChance < .2);
}

internal sealed record LearningForecastCohort(string Mode, string Version, LearningForecastPhase Opening,
    LearningForecastPhase FirstAttack, (double Opening, double FirstAttack)[] Paired);

internal static class LearningForecastReview
{
    internal const string Opening = "Ouverture simulée";
    internal const string FirstAttack = "Première attaque observée";

    internal static LearningForecastCohort[] Build(IEnumerable<LearningEntry> entries) =>
        entries.SelectMany(entry => entry.Combats.SelectMany(combat => (combat.PrevisionsHud ?? [])
                .GroupBy(snapshot => snapshot.Version, StringComparer.Ordinal).Select(group => new
                {
                    entry.Mode, Version = group.Key, combat.Issue,
                    Opening = group.FirstOrDefault(snapshot => snapshot.Phase == Opening),
                    Attack = group.FirstOrDefault(snapshot => snapshot.Phase == FirstAttack)
                })))
            .GroupBy(row => (row.Mode, row.Version))
            .Select(group =>
            {
                var rounds = group.Select(row => (row.Opening, row.Attack,
                    Before: Score(row.Opening, row.Issue), After: Score(row.Attack, row.Issue))).ToArray();
                return new LearningForecastCohort(group.Key.Mode, group.Key.Version,
                    new(rounds.Select(row => row.Before).OfType<LearningForecastCase>().ToArray(),
                        rounds.Count(row => row.Opening is not null && row.Before is null)),
                    new(rounds.Select(row => row.After).OfType<LearningForecastCase>().ToArray(),
                        rounds.Count(row => row.Attack is not null && row.After is null)),
                    rounds.Where(row => row.Before is not null && row.After is not null)
                        .Select(row => (row.Before!.Score, row.After!.Score)).ToArray());
            })
            .OrderByDescending(group => Version.TryParse(group.Version, out var version) ? version : null)
            .ThenBy(group => group.Mode, StringComparer.Ordinal).ToArray();

    internal static LearningForecastCase? Score(HudForecastSnapshot? snapshot, string? issue)
    {
        if (snapshot?.Chance("Victoire") is not double win || snapshot.Chance("Égalité") is not double draw ||
            snapshot.Chance("Défaite") is not double loss) return null;
        var outcome = issue switch
        {
            "Victoire" => BattleOutcome.Win,
            "Égalité" => BattleOutcome.Draw,
            "Défaite" => BattleOutcome.Loss,
            _ => BattleOutcome.Unknown
        };
        return outcome == BattleOutcome.Unknown ? null : new(snapshot, outcome, new(win, draw, loss));
    }

    internal static WinBand[] Bands(LearningForecastPhase phase, BattleOutcome outcome) =>
        phase.Cases.GroupBy(item => Math.Min(4, (int)(Probability(item, outcome) * 5)))
            .OrderBy(group => group.Key).Select(group => new WinBand(group.Key * 20, (group.Key + 1) * 20, group.Count(),
                group.Average(item => Probability(item, outcome)), group.Average(item => item.Outcome == outcome ? 1d : 0d))).ToArray();

    private static double Probability(LearningForecastCase item, BattleOutcome outcome) => outcome switch
    {
        BattleOutcome.Win => item.Odds.Win,
        BattleOutcome.Draw => item.Odds.Draw,
        _ => item.Odds.Loss
    };
}
