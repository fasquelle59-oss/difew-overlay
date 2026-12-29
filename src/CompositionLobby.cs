namespace Vigie;

internal sealed class CompositionLobby
{
    private readonly HashSet<string> spotted = new(StringComparer.Ordinal);
    internal string? Match { get; private set; }
    internal bool Open { get; set; }
    internal string[] Confirmed { get; private set; } = [];
    internal IReadOnlySet<string> Spotted => spotted;

    internal static bool Allows(Card card, string? mode, IReadOnlyCollection<string> families) =>
        (mode == "Duo" || !card.IsBattlegroundsDuosExclusive) &&
        (!card.Tribes.Any() || card.Tribes.Any(type => type == "Tous" || families.Contains(type)));

    internal bool Enter(LiveState state)
    {
        if (!state.Active || state.Place is not null || state.MatchId is not { Length: > 0 } match || Match == match)
            return false;
        Match = match;
        Open = true;
        Confirmed = [];
        spotted.Clear();
        return true;
    }

    internal void ObserveShop(IEnumerable<Observation> offers, Catalog catalog)
    {
        foreach (var offer in offers)
        {
            if (offer is { Slot: > 0, SpecialOffer: false } && catalog.Find(offer.Id) is { IsBattlegroundsPoolMinion: true } card)
            {
                var types = card.Tribes.Distinct().ToArray();
                if (types is [var type] && type != "Tous") spotted.Add(type);
            }
        }
    }

    internal void Confirm(string match, IReadOnlyCollection<string> families)
    {
        if (match == Match && families.Count == 5 && families.Distinct().Count() == 5 &&
            families.All(type => type != "Tous" && Catalog.TribeNames.ContainsValue(type)))
            Confirmed = families.Order(StringComparer.Ordinal).ToArray();
    }
}
