namespace Vigie;

internal sealed record CommunityOutcomes(int Samples, double AveragePlace, double FirstPlace, double Top, double Low, double High);
internal sealed record CommunityFormation(int Tier, string[] Pieces, CommunityOutcomes Observed, CommunityOutcomes Comparison, string Evidence);
internal sealed record CommunityPurchase(int Tier, int GoldBand, int LifeBand, string[] Options, CommunityOutcomes Left, CommunityOutcomes Right);
internal sealed record CommunityActionResult(string Action, CommunityOutcomes Observed);
internal sealed record CommunityActionGroup(int Tier, int GoldBand, int LifeBand, CommunityActionResult[] Outcomes);
internal sealed record CommunityAnalysis(string Patch, string Mode, int Round, int Top, int MinContributors, string Status,
    CommunityFormation[] Compositions, CommunityPurchase[] Purchases, CommunityActionGroup[] Actions)
{
    public bool IsValid(string patch, string mode, int round) => Patch == patch && Mode == mode && Round == round &&
        Top == (mode == "solo" ? 4 : 2) && MinContributors is >= 1 and <= 1000 &&
        Status is "insufficient" or "observations" &&
        Compositions is { Length: <= 20 } && Compositions.All(c => c is not null && ValidContext(c.Tier, 0, 0) &&
            c.Pieces is { Length: 2 or 3 } && c.Pieces.All(CommunityDraft.ValidCard) &&
            c.Evidence is "positive" or "negative" or "uncertain" && Valid(c.Observed) && Valid(c.Comparison)) &&
        Purchases is { Length: <= 20 } && Purchases.All(p => p is not null && ValidContext(p.Tier, p.GoldBand, p.LifeBand) &&
            p.Options is { Length: 2 } && p.Options.All(CommunityDraft.ValidCard) && Valid(p.Left) && Valid(p.Right)) &&
        Actions is { Length: <= 20 } && Actions.All(a => a is not null && ValidContext(a.Tier, a.GoldBand, a.LifeBand) &&
            a.Outcomes is { Length: >= 2 and <= 6 } && a.Outcomes.All(o => o is not null && Valid(o.Observed) &&
                o.Action is "buy" or "buySpell" or "sell" or "roll" or "freezeToggle" or "upgrade"));

    private bool Valid(CommunityOutcomes? outcomes) => outcomes is not null && outcomes.Samples >= MinContributors &&
        outcomes.AveragePlace >= 1 && outcomes.AveragePlace <= (Mode == "solo" ? 8 : 4) &&
        outcomes.FirstPlace >= 0 && outcomes.FirstPlace <= outcomes.Top &&
        outcomes.Low >= 0 && outcomes.Low <= outcomes.Top && outcomes.Top <= outcomes.High && outcomes.High <= 1;

    private static bool ValidContext(int tier, int gold, int life) => tier is >= 1 and <= 7 && gold is >= 0 and <= 3 && life is >= 0 and <= 2;
}
