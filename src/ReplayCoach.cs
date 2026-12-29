namespace Vigie;

internal sealed record CoachedDecision(int Round, string Played, int Gold, int Tier, Observation[] Shop,
    TurnStep Next, string[] Reasons, bool Historical, bool ConfirmsChoice, int Priority);

internal static class ReplayCoach
{
    private static readonly IReadOnlySet<string> NoTarget = new HashSet<string>();

    internal static CoachedDecision[] Analyse(Replay replay, Catalog catalog, string mode)
    {
        return (replay.Decisions ?? []).Select(Review).OfType<CoachedDecision>()
            .OrderByDescending(entry => entry.Priority)
            .DistinctBy(entry => entry.Round).Take(3).OrderBy(entry => entry.Round).ToArray();

        CoachedDecision? Review(ShopDecision decision)
        {
            if (decision is not { Round: > 0, Gold: >= 0 and var gold, Tier: >= 1 and <= 7 and var tier } ||
                decision.Action is not ("Achat" or "Actualisation" or "Montée de taverne"))
                return null;

            var context = decision.Context;
            var shop = context?.Shop ?? Restore(decision.Shop);
            var board = context?.Board ?? Restore(decision.Board);
            var hand = context?.Recruitment.Hand ?? Restore(decision.Hand);
            if (context?.ChoicePending == true || shop.Length == 0 || shop.Any(x => x.SpecialOffer ||
                context is null && (catalog.Find(x.Id) is null || x.Id.StartsWith("BG37_Giant_", StringComparison.Ordinal))) ||
                decision.Action == "Achat" && !shop.Any(offer => offer.Id == decision.Target))
                return null;

            var state = new LiveState(Round: decision.Round, Tier: tier, Gold: gold, Life: decision.Life,
                Armor: context?.Armor, Active: true, Mode: mode, Board: board, Shop: shop, Hand: hand,
                Power: context?.Recruitment.Power, RollCost: context?.Recruitment.RollCost,
                UpgradeCost: context?.Recruitment.UpgradeCost);
            var review = Advisor.Review(state, catalog, [], "", RecruitmentExperience.Habitue, definitions: []);
            var options = TurnPlanner.Compare(state, catalog, review, NoTarget)
                .Where(plan => plan.Action is "Montée" or "Relance" || plan is { Action: "Achat", Steps: [{ Kind: TurnStepKind.Buy }, ..] } &&
                    plan.Steps.All(step => step.Kind != TurnStepKind.Sell))
                .ToArray();
            var played = options.Where(IsPlayed).MaxBy(plan => Score(plan));
            if (decision.Action == "Achat" && played is null) return null;
            int baseline = played is null ? 56 : Score(played);
            // A concrete alternative uses a visible offer. A future shop after a refresh is unknown.
            var alternative = options.Where(plan => plan.Action == "Achat" && !IsPlayed(plan) &&
                    Score(plan) >= Math.Max(60, baseline + 8))
                .MaxBy(Score);
            bool confirmsChoice = alternative is null;
            var best = alternative ?? (played is { Action: "Achat" } && Score(played) >= 55 &&
                options.All(plan => Score(plan) <= Score(played)) ? played : null);
            if (best is null) return null;

            var step = best.Steps[0];
            var reasons = step is { Kind: TurnStepKind.Buy, Slot: int slot } &&
                shop.FirstOrDefault(offer => offer.Slot == slot) is { } offered && review.Scores.TryGetValue(offered, out var advice)
                ? advice.Reasons.Where(reason => !reason.Contains("Coût observé", StringComparison.Ordinal)).Take(3).ToArray()
                : best.Advice?.Reasons ?? [best.Reason];
            string action = decision.Action;
            if (decision.Target is { Length: > 0 } id)
                action += " · " + (catalog.Find(id)?.Name ?? shop.FirstOrDefault(offer => offer.Id == id)?.Name ?? id);
            return new(decision.Round, action, gold, tier, shop, step, reasons, context is null, confirmsChoice,
                confirmsChoice ? Score(best) - 100 : Score(best) - baseline);

            bool IsPlayed(TurnPlan plan) => decision.Action switch
            {
                "Achat" => plan.Action == "Achat" && plan.Steps[0].Card == decision.Target &&
                    (decision.TargetSlot is null || plan.Steps[0].Slot == decision.TargetSlot),
                "Actualisation" => plan.Action == "Relance",
                "Montée de taverne" => plan.Action == "Montée",
                _ => false
            };

            // Compare the first action only. Buying a second card can depend on effects from the first.
            static int Score(TurnPlan plan) => plan.Score -
                (plan.Steps.Count(step => step.Kind == TurnStepKind.Buy) > 1 ? 5 : 0);
        }

        Observation[] Restore(string[] ids) => ids.Select((id, index) =>
        {
            var card = catalog.Find(id);
            string flags = string.Concat((card?.Mechanics ?? []).Select(keyword => keyword switch
            {
                "DIVINE_SHIELD" => "B", "REBORN" => "R", "VENOMOUS" => "V", "KEYWORD_RESILIENT" => "D", _ => ""
            }));
            return new Observation(id, card?.Name ?? id, card?.Attack ?? 0, card?.Health ?? 0, card?.TechLevel ?? 0,
                index + 1, flags);
        }).ToArray();
    }
}
