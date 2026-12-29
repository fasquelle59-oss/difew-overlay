namespace Vigie;

internal static class TrainingAlerts
{
    internal static MacroRule[] Match(MacroProfile profile, LiveState state, DateTime now, Func<Observation, string> cardName)
    {
        if (!profile.Enabled || state is not { Active: true, Fight: false, Place: null, Round: > 0 }) return [];
        return profile.Rules.Where(r => r.Enabled && r.PassiveAlert && Meets(r)).OrderByDescending(r => r.Priority).ToArray();

        bool Meets(MacroRule rule)
        {
            if (rule.MinGold > 0 && !(state.Gold >= rule.MinGold) || rule.MinTier > 1 && !(state.Tier >= rule.MinTier) ||
                rule.MinSlots > 0 && !(7 - state.Board?.Length >= rule.MinSlots)) return false;
            string target = rule.EventCard.Length == 0 ? rule.Card : rule.EventCard;
            var cards = target.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            bool Found(Observation card) => cards.Any(item => string.Equals(item, card.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item, cardName(card), StringComparison.CurrentCultureIgnoreCase));
            bool inShop() => state.Shop?.Any(Found) == true;
            return rule.Trigger switch
            {
                Trigger.DebutTour => state.RecruitmentStartedAt is DateTime start && now - start is { TotalSeconds: >= 0 and <= 4 },
                Trigger.CarteCible => inShop(),
                Trigger.Triple => cards.Length == 1 && inShop() &&
                    (state.Board ?? []).Concat(state.Hand ?? []).Count(Found) >= 2,
                Trigger.Decouverte => state.Choices is { Length: > 0 },
                Trigger.OrDisponible => state.Gold >= rule.MinGold,
                Trigger.Niveau => state.Tier >= rule.MinTier,
                Trigger.Composition => state.Board?.Count(Found) >= rule.Count,
                Trigger.PlacesLibres => 7 - state.Board?.Length >= rule.Count,
                _ => false
            };
        }
    }
}
