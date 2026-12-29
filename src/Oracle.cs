namespace Vigie;

internal enum UpgradeTiming { Stay, Now, Next }
internal sealed record OraclePool(int Cards, int Targets, int Slots);
internal sealed record OracleScenario(int GoldNow, int GoldNext, int UpgradeNow, int UpgradeNext,
    int BuyCost, int RollCost, int Wanted, int VisibleTargets, OraclePool Current, OraclePool Upgraded)
{
    public int Affordable(int gold) => BuyCost == 0 ? Wanted : gold / BuyCost;
}
internal sealed record OracleResult(UpgradeTiming Timing, int MissingGold, double Today, double ByNext,
    double ExpectedRolls, int GuaranteedPurchases);

internal static class Oracle
{
    public static OracleResult[] Compare(OracleScenario scenario)
    {
        if (scenario.Wanted is < 1 or > 3 || scenario.BuyCost is < 0 or > 500 || scenario.RollCost is < 1 or > 500 ||
            scenario.GoldNow is < 0 or > 500 || scenario.GoldNext is < 0 or > 500 ||
            scenario.UpgradeNow < 0 || scenario.UpgradeNext < 0 || scenario.VisibleTargets < 0 ||
            scenario.VisibleTargets > scenario.Current.Targets ||
            !Valid(scenario.Current) || !Valid(scenario.Upgraded))
            throw new ArgumentOutOfRangeException(nameof(scenario));

        return [Calculate(UpgradeTiming.Stay), Calculate(UpgradeTiming.Now), Calculate(UpgradeTiming.Next)];

        OracleResult Calculate(UpgradeTiming timing)
        {
            int now = scenario.GoldNow - (timing == UpgradeTiming.Now ? scenario.UpgradeNow : 0);
            int next = scenario.GoldNext - (timing == UpgradeTiming.Next ? scenario.UpgradeNext : 0);
            int missing = Math.Max(0, -Math.Min(now, next));
            if (missing > 0) return new(timing, missing, 0, 0, 0, 0);
            var firstPool = timing == UpgradeTiming.Now ? scenario.Upgraded : scenario.Current;
            var nextPool = timing == UpgradeTiming.Stay ? scenario.Current : scenario.Upgraded;
            var freePool = timing == UpgradeTiming.Now ? scenario.Upgraded : scenario.Current;
            int immediate = Math.Min(scenario.Wanted, Math.Min(scenario.VisibleTargets, scenario.Affordable(now)));
            var today = new Search(scenario, firstPool).Run(now - immediate * scenario.BuyCost, immediate);
            var tomorrow = new Search(scenario, nextPool);
            double success = 0, rolls = today.Rolls;
            for (int bought = 0; bought <= scenario.Wanted; bought++)
            {
                double weight = today.Copies[bought];
                if (weight <= 0) continue;
                var result = tomorrow.FirstOffer(next, bought, freePool);
                success += weight * result.Copies[scenario.Wanted];
                rolls += weight * result.Rolls;
            }
            return new(timing, 0, Math.Clamp(today.Copies[scenario.Wanted], 0, 1), Math.Clamp(success, 0, 1),
                rolls, immediate);
        }
    }

    private static bool Valid(OraclePool pool) => pool.Cards > 0 && pool.Targets >= 0 &&
        pool.Targets <= pool.Cards && pool.Slots >= 1 && pool.Slots <= pool.Cards;

    private sealed record SearchResult(double[] Copies, double Rolls);

    private sealed class Search(OracleScenario scenario, OraclePool pool)
    {
        private readonly Dictionary<(int Gold, int Bought), SearchResult> memo = [];
        private readonly Dictionary<(OraclePool Pool, int Bought), double[]> offers = [];

        public SearchResult Run(int gold, int bought)
        {
            if (memo.TryGetValue((gold, bought), out var cached)) return cached;
            var distribution = new double[scenario.Wanted + 1];
            int remaining = Math.Max(0, pool.Targets - bought);
            if (bought == scenario.Wanted || remaining == 0 || gold < scenario.BuyCost + scenario.RollCost)
            {
                distribution[bought] = 1;
                return memo[(gold, bought)] = new(distribution, 0);
            }

            return memo[(gold, bought)] = BuyFromOffer(gold - scenario.RollCost, bought, 1, pool);
        }

        public SearchResult FirstOffer(int gold, int bought, OraclePool freePool) =>
            bought == scenario.Wanted || freePool.Targets <= bought || gold < scenario.BuyCost
                ? Run(gold, bought) : BuyFromOffer(gold, bought, 0, freePool);

        private SearchResult BuyFromOffer(int gold, int bought, int roll, OraclePool offerPool)
        {
            if (!offers.TryGetValue((offerPool, bought), out var offer))
            {
                int population = offerPool.Cards - bought;
                offers[(offerPool, bought)] = offer = PoolEstimator.Offer(population, offerPool.Targets - bought, Math.Min(offerPool.Slots, population));
            }
            var distribution = new double[scenario.Wanted + 1];
            double rolls = roll;
            for (int drawn = 0; drawn < offer.Length; drawn++)
            {
                double weight = offer[drawn];
                if (weight <= 0) continue;
                int acquired = Math.Min(scenario.Wanted - bought, Math.Min(drawn, scenario.Affordable(gold)));
                var result = Run(gold - acquired * scenario.BuyCost, bought + acquired);
                for (int i = bought; i < distribution.Length; i++)
                    distribution[i] += weight * result.Copies[i];
                rolls += weight * result.Rolls;
            }
            return new(distribution, rolls);
        }
    }
}
