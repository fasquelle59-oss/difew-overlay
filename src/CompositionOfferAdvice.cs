namespace Vigie;

internal enum CompositionOfferAction { Buy, Freeze, Frozen, CheckFreeze, Wait }

internal sealed record ShopCompositionTarget(string Name, string[] Core, string[] Flex)
{
    internal bool Includes(string id) => Core.Contains(id) || Flex.Contains(id);

    internal static ShopCompositionTarget From(CompositionPath path) =>
        new(path.Definition.Name, path.Core.Select(card => card.Id).ToArray(), path.Flex.Select(card => card.Id).ToArray());
}

internal sealed record CompositionOfferAdvice(Observation Offer, string Lineup, bool Core, CompositionOfferAction Action, string Reason)
{
    internal string Label => Action switch
    {
        CompositionOfferAction.Buy => "Achète",
        CompositionOfferAction.Freeze => "Gèle",
        CompositionOfferAction.Frozen => "Déjà gelée",
        CompositionOfferAction.CheckFreeze => "Vérifie le gel",
        _ => "Attends"
    };

    internal string Tone => Action switch
    {
        CompositionOfferAction.Buy => "Gold",
        CompositionOfferAction.Freeze or CompositionOfferAction.Frozen or CompositionOfferAction.CheckFreeze => "HudBlue",
        _ => "Muted"
    };

    internal static CompositionOfferAdvice[] ForWishlist(LiveState state, Catalog catalog,
        IEnumerable<(Observation Card, WishlistSignal Signal)> targets)
    {
        if (state is not { Active: true, Round: > 0, Fight: false, InCombatAnimation: false, Place: null } ||
            state.Choices is { Length: > 0 } || state.Shop is not { Length: > 0 } shop) return [];

        var slots = shop.ToLookup(card => card.Slot);
        int? gold = state.Gold;
        int? room = state.Hand is { } hand ? Math.Max(0, 10 - hand.Length) : null;
        var result = new List<CompositionOfferAdvice>();
        foreach (var (card, signal) in targets)
        {
            if (signal == WishlistSignal.None || card.Slot <= 0 || card.SpecialOffer ||
                slots[card.Slot].Take(2).ToArray() is not [var visible] || visible != card) continue;

            bool buy = signal.HasFlag(WishlistSignal.Buy);
            bool freeze = signal.HasFlag(WishlistSignal.Freeze);
            int? price = card.Price ?? (catalog.Find(card.Id)?.Type == "MINION" ? 3 : null);
            var (action, reason) = (buy, price, gold, room) switch
            {
                (true, >= 0 and var cost, >= 0 and var budget, > 0) when cost <= budget =>
                    (CompositionOfferAction.Buy, card.Price is null ? $"~{cost} or" : $"{cost} or"),
                _ when freeze && (state.ShopFrozen == true || card.Frozen == true) =>
                    (CompositionOfferAction.Frozen, "Conserve l’offre."),
                _ when freeze && (state.ShopFrozen == false || card.Frozen == false) =>
                    (CompositionOfferAction.Freeze, "Cible de ta wishlist."),
                _ when freeze => (CompositionOfferAction.CheckFreeze, "État du gel inconnu."),
                (_, _, _, 0) => (CompositionOfferAction.Wait, "Main pleine."),
                (_, null, _, _) => (CompositionOfferAction.Wait, "Prix non observé."),
                (_, _, null, _) => (CompositionOfferAction.Wait, "Or non observé."),
                (_, _, _, null) => (CompositionOfferAction.Wait, "Place en main inconnue."),
                _ => (CompositionOfferAction.Wait, "Or insuffisant.")
            };
            if (action == CompositionOfferAction.Buy)
            {
                gold -= price;
                room--;
            }
            result.Add(new(card, "Wishlist", true, action, reason));
        }
        return [.. result];
    }

    internal static CompositionOfferAdvice[] For(LiveState state, Catalog catalog, ShopCompositionTarget? lineup,
        IReadOnlySet<int>? wishlistSlots = null, int reservedGold = 0, int reservedHand = 0)
    {
        if (lineup is null || state is not { Active: true, Round: > 0, Fight: false, InCombatAnimation: false, Place: null } ||
            state.Choices is { Length: > 0 } || state.Shop is not { Length: > 0 } shop) return [];

        var owned = (state.Board ?? []).Concat(state.Hand ?? []).ToLookup(card => catalog.BaseId(card.Id));
        var offers = shop.Where(card => !card.SpecialOffer && card.Slot > 0 && wishlistSlots?.Contains(card.Slot) != true &&
                shop.Count(other => other.Slot == card.Slot) == 1)
            .Select(card => (Card: card, Base: catalog.BaseId(card.Id)))
            .Where(item => lineup.Includes(item.Base) && catalog.Find(item.Card.Id) is { Type: "MINION" })
            .OrderByDescending(item => lineup.Core.Contains(item.Base))
            .ThenByDescending(item => owned[item.Base].Count(card => card.Id == item.Base) == 2)
            .ThenBy(item => item.Card.Price ?? 3).ThenBy(item => item.Card.Slot);

        int? gold = state.Gold is int budget ? Math.Max(0, budget - reservedGold) : null;
        int? room = state.Hand is { } hand ? Math.Max(0, 10 - hand.Length - reservedHand) : null;
        var advised = new HashSet<string>();
        var result = new List<CompositionOfferAdvice>();
        foreach (var (card, id) in offers)
        {
            bool primary = lineup.Core.Contains(id);
            bool triple = owned[id].Count(card => card.Id == id) == 2 && card.Id == id;
            bool knownDuplicate = owned[id].Any() && !triple;
            int cost = card.Price ?? 3;
            var (action, reason) = (knownDuplicate || advised.Contains(id), gold, room) switch
            {
                (true, _, _) => (CompositionOfferAction.Wait, "Pièce déjà couverte."),
                (_, null, _) => (CompositionOfferAction.Wait, "Or non observé."),
                (_, _, null) => (CompositionOfferAction.Wait, "Place en main inconnue."),
                (_, >= 0, > 0) when cost >= 0 && cost <= gold =>
                    (CompositionOfferAction.Buy, (card.Price is null ? $"~{cost} or" : $"{cost} or") +
                        (triple ? " · triple" : state.Board is { Length: >= 7 } ? " · en réserve" : "")),
                _ when !primary && !triple => (CompositionOfferAction.Wait, "Renfort facultatif."),
                _ when cost is < 0 or > 10 => (CompositionOfferAction.Wait, "Vérifie le prix de l’offre."),
                _ when card.Frozen == true || state.ShopFrozen == true => (CompositionOfferAction.Frozen, "Conserve l’offre."),
                _ when state.ShopFrozen == false => (CompositionOfferAction.Freeze, room == 0 ? "Main pleine." : "Or à réserver."),
                _ => (CompositionOfferAction.CheckFreeze, "État du gel inconnu.")
            };
            if (action == CompositionOfferAction.Buy)
            {
                gold -= cost;
                room--;
            }
            if (action != CompositionOfferAction.Wait) advised.Add(id);
            result.Add(new(card, lineup.Name, primary, action, reason));
        }
        return [.. result];
    }
}
