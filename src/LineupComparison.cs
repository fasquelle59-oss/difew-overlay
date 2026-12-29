namespace Vigie;

internal sealed record LineupFit(CompositionPath Path, int OnBoard, int Kept, Observation[] ShopPieces,
    Observation[] Purchases, int? PurchaseCost, bool EstimatedCost, int? Replacements, int FamilyOnBoard, LineupBridge? Bridge)
{
    internal string Name => Path.Definition.Name;
    internal int InHand => Path.HeldCore.Length;
    internal int Total => Path.Core.Length;
    internal int Ready => OnBoard + InHand + Purchases.Length;
    internal int Missing => Total - Ready;
}

internal sealed record LineupBridge(Observation Offer, string Reason, int Cost, int Swaps, bool InReserve = false);

internal sealed record LineupPivot(LineupFit From, LineupFit To, LineupBridge? Bridge = null)
{
    internal Observation FirstOffer => Bridge?.Offer ?? To.Purchases[0];
}

internal static class LineupComparison
{
    internal static bool Recruiting(LiveState state) => state is
        { Active: true, Round: > 0, Fight: false, InCombatAnimation: false, Place: null } &&
        state.Choices is not { Length: > 0 };

    internal static LineupFit[] Measure(LiveState state, Catalog catalog, IEnumerable<CompositionPath> paths)
    {
        var units = state.Board ?? [];
        var board = units.Select(card => catalog.BaseId(card.Id)).ToArray();
        var tribes = units.Select(card => card.Id).Distinct().ToDictionary(id => id,
            id => catalog.Find(catalog.BaseId(id))?.Tribes.ToArray() ?? []);
        bool recruiting = Recruiting(state);
        bool budgetKnown = recruiting && state.Gold is >= 0 && state.Hand is not null;
        var offersByCard = recruiting ? (state.Shop ?? []).Where(offer => offer.Slot > 0 && !offer.SpecialOffer)
            .GroupBy(offer => offer.Slot).Where(group => group.Count() == 1).Select(group => group.Single())
            .Where(offer => Price(offer) >= 0).ToLookup(offer => catalog.BaseId(offer.Id)) : null;
        return paths.Select(MeasurePath).ToArray();

        LineupFit MeasurePath(CompositionPath path)
        {
            var core = path.Core.Select(card => card.Id).ToHashSet();
            var useful = path.Flex.Select(card => card.Id).Concat(core).ToHashSet();
            int onBoard = core.Count(board.Contains);
            int kept = board.Count(useful.Contains);
            int familyOnBoard = units.Count(InFamily);
            var offers = offersByCard is null ? [] : path.Missing.Select(card => offersByCard[card.Id].MinBy(Price))
                .OfType<Observation>().ToArray();
            var purchases = new List<Observation>();
            int remainingGold = state.Gold ?? 0;
            int room = Math.Max(0, 10 - (state.Hand?.Length ?? 10));
            if (budgetKnown)
                foreach (var offer in offers.OrderBy(Price).ThenBy(offer => offer.Slot))
                {
                    if (room == 0 || Price(offer) > remainingGold) break;
                    purchases.Add(offer);
                    remainingGold -= Price(offer);
                    room--;
                }
            int? replacements = state.Board is null ? null :
                Math.Max(0, path.HeldCore.Length + purchases.Count - Math.Max(0, 7 - board.Length));
            return new(path, onBoard, kept, offers, [.. purchases], budgetKnown ? purchases.Sum(Price) : null,
                purchases.Any(offer => offer.Price is null), replacements, familyOnBoard, FindBridge());

            bool InFamily(Observation card) => tribes[card.Id].Any(path.Definition.Types.Contains);

            LineupBridge? FindBridge()
            {
                if (!budgetKnown || state.Board is null || state.Hand!.Length >= 10 || offersByCard is null || familyOnBoard < 3)
                    return null;
                foreach (var (id, flag, partner, reason) in BridgeRules)
                {
                    if (!(core.Contains(id) || path.Flex.Any(card => card.Id == id)) || board.Contains(id) ||
                        state.Hand.Any(card => catalog.BaseId(card.Id) == id)) continue;
                    var offer = offersByCard[id].MinBy(Price);
                    if (offer is null || Price(offer) > state.Gold) continue;
                    if (units.Length < 7 && Fits(units)) return new(offer, reason, Price(offer), 0);
                    if ((state.Life ?? 0) + (state.Armor ?? 0) <= 12) continue;
                    if (path.Replaceable.Any(unit => Advisor.Tempo(unit) <= Advisor.Tempo(offer) &&
                        Fits(units.Where(card => !ReferenceEquals(card, unit)))))
                        return new(offer, reason, Price(offer), 1);
                    if (units.Length == 7 && partner is not null && state.Hand.Length <= 8 && state.Gold >= Price(offer) + 2 &&
                        Fits(units))
                        return new(offer, reason, Price(offer), 0, InReserve: true);

                    bool Fits(IEnumerable<Observation> slots)
                    {
                        var supporting = slots.Where(InFamily).ToArray();
                        if (supporting.Length < 3) return false;
                        return partner is not null ? supporting.Any(unit => catalog.BaseId(unit.Id) == partner) :
                            supporting.Count(unit => flag is char keyword ? unit.Flags.Contains(keyword) :
                                catalog.Find(catalog.BaseId(unit.Id))?.Rules.Contains("invoque", StringComparison.OrdinalIgnoreCase) == true) >= 2;
                    }
                }
                return null;
            }
        }

        static int Price(Observation offer) => offer.Price ?? 3;
    }

    private static readonly (string Card, char? Flag, string? Partner, string Reason)[] BridgeRules =
    [
        ("BGS_078", 'O', null, "L’Ara peut déclencher un Râle d’agonie que tu as déjà."),
        ("BG35_604", null, "BGS_078", "Ton Ara peut déclencher le Râle d’agonie du Seigneur des égouts."),
        ("BG37_330", null, "BGS_078", "Ton Ara peut déclencher le Râle d’agonie d’U’cha."),
        ("BG35_602", null, null, "Tes invocations de Bêtes peuvent profiter du Léviathan."),
        ("BG37_180", 'B', null, "Tes Boucliers divins peuvent avancer la mission de Magnétisme."),
        ("BG37_042", 'O', null, "Tes Morts-vivants avec Râle d’agonie peuvent avancer la mission.")
    ];

    internal static LineupFit? Baseline(LineupFit[] fits, string? tracked) => tracked is null
        ? fits.OrderByDescending(fit => fit.OnBoard).ThenByDescending(fit => fit.InHand)
            .ThenByDescending(fit => fit.Kept).FirstOrDefault()
        : fits.FirstOrDefault(fit => fit.Name == tracked);

    internal static LineupPivot? FindPivot(LiveState state, LineupFit[] fits, string? tracked)
    {
        if (!Recruiting(state) || state is not { Gold: >= 0, Shop.Length: > 0, Board: not null, Hand: not null } ||
            Baseline(fits, tracked) is not { } current || current.Missing == 0 ||
            tracked is null && current.OnBoard == 0) return null;

        var alternative = fits.Where(fit => fit.Name != current.Name && fit.Purchases.Length > 0 &&
                fit.Ready >= 2 && fit.Missing < current.Missing && fit.Ready * current.Total > current.Ready * fit.Total &&
                fit.Replacements is int swaps && swaps <= fit.Path.Replaceable.Length &&
                (swaps == 0 || state.Life is > 12))
            .OrderBy(fit => fit.Missing).ThenBy(fit => fit.Replacements)
            .ThenByDescending(fit => fit.Kept).ThenBy(fit => fit.PurchaseCost).FirstOrDefault();
        if (alternative is not null) return new(current, alternative);

        var bridge = fits.Where(fit => fit.Name != current.Name && fit.Bridge is not null &&
                fit.FamilyOnBoard >= current.FamilyOnBoard + 2 && fit.Ready >= current.Ready)
            .OrderBy(fit => fit.Bridge!.InReserve).ThenBy(fit => fit.Bridge!.Swaps).ThenByDescending(fit => fit.FamilyOnBoard)
            .ThenBy(fit => fit.Bridge!.Cost)
            .FirstOrDefault();
        return bridge is null ? null : new(current, bridge, bridge.Bridge);
    }
}
