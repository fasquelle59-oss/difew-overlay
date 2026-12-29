namespace Vigie;

internal enum TurnStepKind { Other, Buy, Sell, Play }
internal sealed record TurnStep(string Label, int Gold, string? Card = null, int? Slot = null,
    TurnStepKind Kind = TurnStepKind.Other, bool Estimated = false);
internal sealed record TurnPlan(string Action, int Score, TurnStep[] Steps, string Reason,
    string? Review = null, RecruitOption? Advice = null);
internal sealed record TurnRecommendation(string Title, TurnPlan Plan);

internal static class TurnPlanner
{
    internal static TurnPlan[] Compare(LiveState state, Catalog catalog, RecruitmentReview review, IReadOnlySet<string> focus,
        IReadOnlySet<string>? freezeTargets = null)
    {
        if (state.Gold is not int gold || gold < 0 || state.Fight || !state.Active || state.Place is not null) return [];
        if (state.Choices is { Length: > 0 } || (state.Shop ?? []).Any(offer => offer.SpecialOffer))
            return [new("Choix", 100, [new("Termine le choix en cours", gold)], "Les offres et la monnaie peuvent changer.")];

        var plans = new List<TurnPlan>();
        var board = state.Board ?? [];
        var hand = state.Hand ?? [];
        var shop = state.Shop ?? [];
        bool lowLife = state.Life is int life && life + state.Armor.GetValueOrDefault() <= 12;
        plans.Add(new("Attente", 37, [new("Attends", gold)], "Préserve les options du tour quand aucun gain immédiat n’est établi."));
        var offers = review.Scores.Where(entry => entry.Key.Slot > 0 && shop.Contains(entry.Key) &&
            shop.Count(other => other.Slot == entry.Key.Slot) == 1).ToArray();

        var sell = board.Where(unit => unit.Slot > 0 && !focus.Contains(catalog.BaseId(unit.Id)) &&
                catalog.Find(unit.Id) is { } known && !known.Rules.Contains("vendez", StringComparison.CurrentCultureIgnoreCase) &&
                board.Concat(hand).Count(card => catalog.BaseId(card.Id) == catalog.BaseId(unit.Id)) == 1)
            .MinBy(Advisor.Tempo);
        foreach (var (offer, advice) in offers)
        {
            if (catalog.Find(offer.Id) is not { Type: "MINION" } card) continue;
            int cost = offer.Price ?? 3;
            if (cost < 0 || state.Hand is null || hand.Length >= 10) continue;
            int score = advice.Score + (focus.Contains(catalog.BaseId(offer.Id)) ? 6 : 0);
            var steps = new List<TurnStep>();
            int remainder = gold;
            bool canPlay = state.Board is not null && SimpleMinion(card) && CountCopies(offer.Id) < 2;
            if (canPlay && sell is not null && board.Length == 7 && score >= 65 &&
                Advisor.Tempo(offer) >= Advisor.Tempo(sell) * 1.25 && gold + 1 >= cost)
            {
                if (gold < cost)
                {
                    steps.Add(Sale(sell, ++remainder));
                    steps.Add(Buy(offer, remainder -= cost));
                }
                else
                {
                    steps.Add(Buy(offer, remainder -= cost));
                    steps.Add(Sale(sell, ++remainder));
                }
                steps.Add(Play(offer, remainder));
            }
            else if (cost <= gold)
            {
                steps.Add(Buy(offer, remainder -= cost));
                if (canPlay && board.Length < 7) steps.Add(Play(offer, remainder));
            }
            if (steps.Count == 0) continue;
            var option = review.Options.FirstOrDefault(item => item.Action == RecruitAction.Acheter && item.Subject == card.Name);
            string reason = cost == 3 && offer.Price is null ? "Achat à 3 or estimés. " : "";
            if (steps.Any(step => step.Label.StartsWith("Vends", StringComparison.Ordinal)))
                reason += "Vente estimée à 1 or. Le nouveau serviteur renforce le plateau.";
            else reason += advice.Reasons.LastOrDefault() ?? "Renfort visible en taverne.";
            var purchasedSlots = new HashSet<int> { offer.Slot };
            if (canPlay && board.Length <= 5 && offer.Price is not null)
            {
                var follow = offers.Where(entry => entry.Key.Slot != offer.Slot && entry.Key.Price is >= 0 &&
                    entry.Key.Price <= remainder && entry.Value.Score >= 60 && CountCopies(entry.Key.Id) < 2 &&
                    catalog.BaseId(entry.Key.Id) != catalog.BaseId(offer.Id) &&
                    catalog.Find(entry.Key.Id) is { Type: "MINION" } followCard && SimpleMinion(followCard))
                    .OrderByDescending(entry => entry.Value.Score).ThenBy(entry => entry.Key.Slot).FirstOrDefault().Key;
                if (follow is not null)
                {
                    steps.Add(Buy(follow, remainder -= follow.Price!.Value));
                    steps.Add(Play(follow, remainder));
                    purchasedSlots.Add(follow.Slot);
                    score += 5;
                    reason += " Deux renforts jouables avec l’or et les places observés.";
                }
            }
            bool offBoardPurchase = steps.Count == 1 && board.Length >= 7;
            if (state.ShopFrozen == false && freezeTargets is { Count: > 0 })
            {
                var keep = shop.FirstOrDefault(card => card.Slot > 0 && !purchasedSlots.Contains(card.Slot) &&
                    freezeTargets.Contains(catalog.BaseId(card.Id)) && shop.Count(other => other.Slot == card.Slot) == 1 &&
                    card.Price is int price && price > remainder);
                if (keep is not null)
                    steps.Add(new($"Gèle pour garder {Name(keep)}", remainder, keep.Id, keep.Slot));
            }
            plans.Add(new("Achat", Math.Clamp(score - (offBoardPurchase ? 8 : 0), 0, 100),
                [..steps], reason, "Recalcul après chaque action observée.", option));
        }

        foreach (var unit in hand.Where(unit => catalog.Find(unit.Id) is { Type: "MINION" } card && SimpleMinion(card) &&
            state.Board is not null && board.Length < 7))
            plans.Add(new("Serviteur", lowLife ? 80 : 65, [Play(unit, gold)], "Renfort de la main sans achat ni vente."));

        foreach (var option in review.Options.Where(o => o.Availability == RecruitAvailability.Disponible &&
            o.Score is not null && o.Gold is >= 0 && o.Gold <= gold))
        {
            int left = gold - option.Gold!.Value;
            int score = option.Score!.Value;
            string reason = option.Reasons.FirstOrDefault() ?? "Conseil de recrutement.";
            TurnPlan? plan = option.Action switch
            {
                RecruitAction.Monter when state.Tier is >= 1 and < 6 =>
                    new("Montée", score, [new("Monte la taverne", left)], reason, "Les offres futures changent avec le niveau.", option),
                RecruitAction.Relancer when shop.Length > 0 =>
                    new("Relance", score, [new("Rafraîchis la taverne", left)], reason, "Le plan sera recalculé après la relance.", option),
                RecruitAction.Geler when state.ShopFrozen == false && shop.Length > 0 =>
                    new("Gel", score, [new("Gèle les offres", left)], reason, "À conserver pour le prochain tour.", option),
                RecruitAction.Sort when hand.FirstOrDefault(c => catalog.Find(c.Id)?.Name == option.Subject) is { } spell =>
                    new("Sort", score - 5, [new($"Évalue {option.Subject}", left, spell.Id, spell.Slot)], reason,
                        "Vérifie la cible et les prérequis du sort avant de le lancer.", option),
                RecruitAction.Pouvoir when state.Power is { Ready: true } power && catalog.Find(power.Id) is not null =>
                    new("Pouvoir", score - 5, [new("Évalue ton pouvoir", left, power.Id)], reason,
                        "Vérifie la cible et les prérequis du pouvoir.", option),
                _ => null
            };
            if (plan is not null) plans.Add(plan);
        }
        var up = plans.FirstOrDefault(plan => plan.Action == "Montée");
        var rollPlan = plans.FirstOrDefault(plan => plan.Action == "Relance");
        if (up is not null)
        {
            int afterUp = up.Steps[^1].Gold;
            var purchase = plans.Where(plan => plan.Action == "Achat" &&
                    plan.Steps is [{ Kind: TurnStepKind.Buy }, { Kind: TurnStepKind.Play }, ..] &&
                    plan.Steps.All(step => step.Kind != TurnStepKind.Sell))
                .Where(plan => gold - plan.Steps[0].Gold <= afterUp).MaxBy(plan => plan.Score);
            if (purchase is not null)
            {
                int upgradePrice = gold - afterUp;
                var buy = purchase.Steps[0];
                int buyScore = purchase.Score - (purchase.Steps.Count(step => step.Kind == TurnStepKind.Buy) > 1 ? 5 : 0);
                int combinedScore = buyScore >= 60 ? Math.Max(up.Score, buyScore) + 5 :
                    Math.Min(up.Score, buyScore) - 5;
                int score = Math.Clamp(combinedScore - (lowLife ? 13 : 0) - (buy.Estimated ? 3 : 0), 0, 100);
                string reason = buyScore < 60 ? "Le renfort est abordable, mais apporte peu à ton plateau." :
                    "Tu peux jouer le renfort visible, puis monter avec l’or restant.";
                plans.Add(new("Mix", score, [buy, purchase.Steps[1], up.Steps[0] with { Gold = buy.Gold - upgradePrice }],
                    buy.Estimated ? reason + " Prix estimé à 3 or." : reason));
            }
            if (rollPlan?.Advice?.Gold is int rollPrice && afterUp - rollPrice >= 3 &&
                state.Hand is { Length: < 10 } && state.ShopFrozen != true)
            {
                string reason = state.ShopFrozen is null ? "Vérifie que la boutique n’est pas gelée avant de relancer." :
                    "Il reste au moins 3 or pour acheter une offre après la relance.";
                int score = Math.Clamp(up.Score + (state.ShopFrozen == false ? 6 : 2) - (lowLife ? 8 : 0) -
                    (plans.Any(plan => plan.Action == "Achat" && plan.Score >= 65) ? 10 : 0), 0, 100);
                plans.Add(new("Mix", score,
                    [up.Steps[0], new("Rafraîchis au nouveau niveau", afterUp - rollPrice)],
                    reason));
            }
        }
        return plans.OrderByDescending(plan => plan.Score).ThenBy(plan => plan.Steps.Length).ToArray();

        int CountCopies(string id) => board.Concat(hand).Count(unit => catalog.BaseId(unit.Id) == catalog.BaseId(id));
        TurnStep Sale(Observation unit, int remaining) => new($"Vends {Name(unit)}", remaining, unit.Id, unit.Slot, TurnStepKind.Sell, true);
        TurnStep Buy(Observation unit, int remaining) => new($"Achète {Name(unit)}", remaining, unit.Id, unit.Slot, TurnStepKind.Buy, unit.Price is null);
        TurnStep Play(Observation unit, int remaining) => new($"Joue {Name(unit)}", remaining, unit.Id, unit.Slot, TurnStepKind.Play);
        string Name(Observation unit) => catalog.Find(unit.Id)?.Name ?? unit.Name;
    }

    internal static TurnRecommendation[] Recommend(LiveState state, Catalog catalog, TurnPlan[] options,
        IReadOnlySet<string> focus, LineupPivot? pivot)
    {
        if (!LineupComparison.Recruiting(state) || state.Gold is not int gold || gold < 0 ||
            options.Length == 0 || (state.Shop ?? []).Any(offer => offer.SpecialOffer)) return [];

        var survival = options.Where(candidate => candidate.Steps.Any(step => step.Kind == TurnStepKind.Play))
            .Select(candidate => (Plan: candidate, Delta: BoardDelta(candidate)))
            .Where(item => item.Delta > 0).OrderByDescending(item => item.Delta)
            .ThenByDescending(item => item.Plan.Score).ThenByDescending(item => item.Plan.Steps[^1].Gold)
            .Select(item => item.Plan).FirstOrDefault() ?? options.FirstOrDefault(plan => plan.Action is "Gel" or "Attente");
        int waitingScore = options.FirstOrDefault(candidate => candidate.Action == "Attente")?.Score ?? 0;
        var progress = PivotPlan() ?? options.Where(candidate => candidate.Action is "Montée" or "Gel" or "Mix" ||
                candidate.Action == "Relance" && candidate.Score > waitingScore ||
                candidate.Steps.Any(TowardLineup))
            .OrderByDescending(candidate => candidate.Score + 15 * candidate.Steps.Count(TowardLineup))
            .FirstOrDefault() ?? survival;
        if (survival is null) return progress is null ? [] : [new("Progression", progress)];
        if (progress is null || survival.Steps.SequenceEqual(progress.Steps))
            return [new("Survie et progression", survival)];
        return state.Life is int life && life + state.Armor.GetValueOrDefault() <= 12
            ? [new("Survie", survival), new("Progression", progress)]
            : [new("Progression", progress), new("Survie", survival)];

        bool TowardLineup(TurnStep step) => step.Kind == TurnStepKind.Buy && step.Card is string id && focus.Contains(catalog.BaseId(id));

        double BoardDelta(TurnPlan plan)
        {
            double gain = 0;
            var buys = plan.Steps.Where(step => step.Kind == TurnStepKind.Buy).ToArray();
            foreach (var step in plan.Steps.Where(step => step.Kind is TurnStepKind.Play or TurnStepKind.Sell))
            {
                var zone = step.Kind == TurnStepKind.Sell ? state.Board :
                    buys.Any(buy => buy.Card == step.Card && buy.Slot == step.Slot) ? state.Shop : state.Hand;
                if (zone?.FirstOrDefault(card => card.Id == step.Card && card.Slot == step.Slot) is { } unit)
                    gain += Advisor.Tempo(unit) * (step.Kind == TurnStepKind.Sell ? -1 : 1);
            }
            return gain;
        }

        TurnPlan? PivotPlan()
        {
            if (pivot is null || state.Hand is not { } hand) return null;
            var offers = pivot.Bridge is { } bridge ? [bridge.Offer] : pivot.To.Purchases;
            if (offers.Length == 0 || offers.Length + hand.Length > 10 || offers.Sum(offer => offer.Price ?? 3) > gold)
                return null;
            int remaining = gold;
            var steps = offers.Select(offer => new TurnStep($"Achète {catalog.Find(offer.Id)?.Name ?? offer.Name}",
                remaining -= offer.Price ?? 3, offer.Id, offer.Slot, TurnStepKind.Buy, offer.Price is null)).ToList();
            if (pivot.Bridge is { } transition)
            {
                var card = catalog.Find(transition.Offer.Id);
                if (transition.InReserve || transition.Swaps > 0)
                    steps.Add(new("Garde le renfort en main", remaining, transition.Offer.Id));
                else if (card is not null && SimpleMinion(card) && state.Board is { Length: < 7 })
                    steps.Add(new($"Joue {card.Name}", remaining, transition.Offer.Id, transition.Offer.Slot, TurnStepKind.Play));
            }
            string reason = pivot.Bridge?.Reason ?? $"Accède à {pivot.To.Ready}/{pivot.To.Total} pièces de cette compo.";
            return new("Pivot", 0, [.. steps], reason);
        }
    }

    private static bool SimpleMinion(Card card) =>
        !card.Rules.Contains("Cri de guerre", StringComparison.CurrentCultureIgnoreCase) &&
        !card.Rules.Contains("Choix des armes", StringComparison.CurrentCultureIgnoreCase) &&
        card.Mechanics?.Contains("BATTLECRY") != true;
}
