namespace Vigie;

internal sealed record ReviewedTurn(int Moment, ReplayMoment Snapshot, int Purchases, int Rolls, int Upgrades, string[] OfferedTriples);
internal sealed record ReviewedCombat(int Moment, BattleOutcome Outcome, int? HeroDamage);
internal sealed record ReplayReview(ReviewedTurn[] Turns, ReviewedCombat[] Combats)
{
    public static ReplayReview Summarize(Replay replay, Catalog catalog)
    {
        var actions = (replay.Decisions ?? []).ToLookup(d => d.Round);
        var turns = replay.Timeline.Select((snapshot, index) => (snapshot, index))
            .Where(item => item.snapshot.Phase == "Recrutement")
            .GroupBy(item => item.snapshot.Round)
            .Select(group => group.Last())
            .Select(item =>
            {
                var observed = actions[item.snapshot.Round];
                var triples = observed.Where(d => d.Action == "Actualisation" && d.Gold is >= 3)
                    .SelectMany(d =>
                    {
                        var owned = d.Board.Concat(d.Hand).ToLookup(id => id);
                        return d.Shop.Where(id => owned[id].Count() >= 2 && catalog.Find(id) is { Type: "MINION" } &&
                            !id.EndsWith("_G", StringComparison.Ordinal) && catalog.BaseId(id) == id);
                    })
                    .Distinct(StringComparer.Ordinal).ToArray();
                return new ReviewedTurn(item.index, item.snapshot, observed.Count(d => d.Action.StartsWith("Achat", StringComparison.Ordinal)),
                    observed.Count(d => d.Action == "Actualisation"), observed.Count(d => d.Action == "Montée de taverne"), triples);
            }).ToArray();

        var combats = (replay.Combats ?? [])
            .Where(c => c.Moment >= 0 && c.Moment < replay.Timeline.Length && replay.Timeline[c.Moment].Phase == "Combat")
            .Select(c =>
            {
                var strike = c.Steps.LastOrDefault(s => s.HeroStrike && !s.FriendlyAttack);
                int? damage = strike is { Defender.Life: int before, HeroArmorBefore: int armorBefore,
                    HeroLifeAfter: int after, HeroArmorAfter: int armorAfter }
                    ? (int)Math.Clamp((long)before - after + armorBefore - armorAfter, 0, int.MaxValue) : null;
                return new ReviewedCombat(c.Moment, c.Outcome, damage);
            }).ToArray();
        return new(turns, combats);
    }
}
