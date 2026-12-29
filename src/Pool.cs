namespace Vigie;

internal sealed record PoolOdds(double HitPerOffer, double EnoughCopies, double ExpectedOffersToFirst);

internal static class PoolEstimator
{
    internal static PoolOdds Estimate(int n, int copies, int slots, int offers, int wanted)
    {
        if (n <= 0 || copies < 0 || copies > n || slots < 1 || slots > n || offers < 1 || wanted is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(n));
        var events = Offer(n, copies, slots);

        double[] distribution = new double[wanted + 1];
        distribution[0] = 1;
        for (int i = 0; i < offers; i++)
        {
            var next = new double[wanted + 1];
            for (int current = 0; current <= wanted; current++)
                for (int k = 0; k < events.Length; k++)
                    next[Math.Min(wanted, current + k)] += distribution[current] * events[k];
            distribution = next;
        }
        double chance = Math.Clamp(1 - events[0], 0, 1);
        return new PoolOdds(chance, Math.Clamp(distribution[wanted], 0, 1), chance > 0 ? 1 / chance : double.PositiveInfinity);
    }

    internal static double[] Offer(int population, int copies, int slots)
    {
        var events = new double[slots + 1];
        events[0] = 1;
        for (int draw = 0; draw < slots; draw++)
        {
            for (int success = draw + 1; success >= 0; success--)
            {
                double old = events[success];
                double hit = Math.Clamp((copies - success) / (double)(population - draw), 0, 1);
                double reached = success == 0 ? 0 : events[success - 1] *
                    Math.Clamp((copies - success + 1) / (double)(population - draw), 0, 1);
                events[success] = old * (1 - hit) + reached;
            }
        }
        return events;
    }
}
