namespace Vigie;

internal sealed record DuoWarband(Fighter[] Units, DeitySpec? Deity = null, int? Hand = null);
internal sealed record DuoOdds(int Wins, int Draws, int Losses, int Unresolved, int YourHandoffs, int EnemyHandoffs)
{
    public int Attempts => Wins + Draws + Losses + Unresolved;
}

internal static partial class Combat
{
    internal static DuoOdds SimulateDuos(DuoWarband[] friendly, DuoWarband[] enemy, int count, int seed,
        CancellationToken token = default)
    {
        if (friendly.Length != 2 || enemy.Length != 2 || count is < 1 or > 20_000 ||
            friendly.Concat(enemy).Any(x => x.Units.Length > 7 || x.Hand is < 0 or > 10))
            throw new ArgumentOutOfRangeException(nameof(count));
        DuoWarband[][] team = [friendly, enemy];
        int wins = 0, draws = 0, losses = 0, unresolved = 0, yourHandoffs = 0, enemyHandoffs = 0;
        var random = new Random(seed);
        for (int attempt = 0; attempt < count; attempt++)
        {
            token.ThrowIfCancellationRequested();
            List<Unit>[] boards = [new(7), new(7)];
            var effects = new Reactions[2];
            int[] member = [0, 0], cursor = [0, 0];
            Enter(0);
            Enter(1);
            int side = First();
            while (true)
            {
                if (!ExchangeWarbands(boards, effects[0], effects[1], cursor, ref side, random, token))
                { unresolved++; break; }
                bool leftReady = boards[0].Count > 0, rightReady = boards[1].Count > 0;
                if (leftReady && rightReady) { draws++; break; }
                bool replaceLeft = !leftReady && member[0] == 0;
                bool replaceRight = !rightReady && member[1] == 0;
                bool leftAlive = leftReady || replaceLeft && friendly[1].Units.Length > 0;
                bool rightAlive = rightReady || replaceRight && enemy[1].Units.Length > 0;
                if (!leftAlive || !rightAlive)
                {
                    if (leftAlive) wins++;
                    else if (rightAlive) losses++;
                    else draws++;
                    break;
                }
                if (replaceLeft) { member[0]++; yourHandoffs++; Enter(0); }
                if (replaceRight) { member[1]++; enemyHandoffs++; Enter(1); }
                if (replaceLeft && replaceRight) side = First();
            }

            int First() => boards[0].Count == boards[1].Count ? random.Next(2) : boards[0].Count > boards[1].Count ? 0 : 1;

            void Enter(int teamIndex)
            {
                var input = team[teamIndex][member[teamIndex]];
                boards[teamIndex] = input.Units.Select(unit => new Unit(unit)).ToList();
                effects[teamIndex] = new Reactions(input.Deity is null ? null : new DeityState(input.Deity), input.Hand, random)
                { Warband = boards[teamIndex] };
                cursor[teamIndex] = 0;
            }
        }
        return new(wins, draws, losses, unresolved, yourHandoffs, enemyHandoffs);
    }
}
