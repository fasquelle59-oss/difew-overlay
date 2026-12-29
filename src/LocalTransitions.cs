namespace Vigie;

internal sealed record TransitionSample(DateTime Played, string Match, int Place, string[] Before, string[] After);
internal sealed record LocalTransition(string[] Before, string[] After, int Earlier, int Recent, int RecentTop);

internal static class LocalTransitions
{
    internal static TransitionSample? Extract(Partie game, Replay replay, Catalog catalog)
    {
        if (game.Source != replay.Id || game.Mode is not ("Solo" or "Duo") ||
            game.Place < 1 || game.Place > (game.Mode == "Duo" ? 4 : 8)) return null;
        var turns = replay.Timeline.Where(moment => moment.Round >= 4 && moment.Board.Length >= 2 && moment.Phase == "Recrutement")
            .GroupBy(moment => moment.Round).OrderBy(group => group.Key).Select(group => group.Last()).ToArray();
        if (turns.LastOrDefault() is not { Round: >= 8 } late ||
            turns.LastOrDefault(moment => moment.Round <= late.Round - 2 && moment.Round <= 7) is not { } early)
            return null;
        var before = Core(early.Board, catalog);
        var after = Core(late.Board, catalog);
        return before.Length == 2 && after.Length == 2 && !before.SequenceEqual(after)
            ? new(game.Date, replay.Id, game.Place, before, after) : null;
    }

    internal static LocalTransition[] Summarize(IEnumerable<TransitionSample> input, string mode)
    {
        var ordered = input.OrderBy(sample => sample.Played).ThenBy(sample => sample.Match)
            .DistinctBy(sample => sample.Match).ToArray();
        if (ordered.Length < 10) return [];
        var boundary = ordered[ordered.Length * 2 / 3].Played;
        var earlier = ordered.Where(sample => sample.Played < boundary).ToLookup(Key);
        int top = mode == "Duo" ? 2 : 4;
        return ordered.Where(sample => sample.Played >= boundary).GroupBy(Key)
            .Select(group => (First: group.First(), Earlier: earlier[group.Key].Count(),
                Recent: group.Count(), RecentTop: group.Count(sample => sample.Place <= top)))
            .Where(item => item.Earlier >= 3 && item.Recent >= 2)
            .OrderByDescending(item => item.Recent).ThenByDescending(item => item.Earlier)
            .Select(item => new LocalTransition(item.First.Before, item.First.After, item.Earlier, item.Recent, item.RecentTop)).ToArray();

        static string Key(TransitionSample sample) => string.Join(',', sample.Before) + ">" + string.Join(',', sample.After);
    }

    private static string[] Core(Observation[] board, Catalog catalog) => board
        .OrderByDescending(Advisor.Tempo).ThenBy(unit => unit.Id, StringComparer.Ordinal)
        .Select(unit => catalog.BaseId(unit.Id)).Distinct()
        .Where(id => catalog.Find(id) is { IsBattlegroundsPoolMinion: true })
        .Take(2).Order(StringComparer.Ordinal).ToArray();
}
