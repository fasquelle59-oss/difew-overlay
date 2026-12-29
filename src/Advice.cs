namespace Vigie;

internal enum RecruitmentExperience { Debutant, Habitue, Confirme }
internal enum RecruitAction { Acheter, Vendre, Relancer, Geler, Monter, Sort, Pouvoir, Transition }
internal enum RecruitAvailability { Disponible, AVerifier, Bloquee }
internal sealed record ShopAdvice(int Score, string[] Reasons);
internal sealed record RecruitOption(RecruitAction Action, string Subject, int? Score, int? Gold, RecruitAvailability Availability,
    string[] Reasons);
internal sealed record RecruitmentReview(IReadOnlyDictionary<Observation, ShopAdvice> Scores, RecruitOption[] Options,
    CompositionPath[] Paths);

internal static class Advisor
{
    internal static double Tempo(Observation unit) => Math.Max(0, unit.Attack) + (double)Math.Max(0, unit.Health) +
        unit.Flags.Count(ch => ch is 'B' or 'R' or 'V' or 'D') * 3;

    internal static ShopAdvice Evaluate(Observation offer, Card metadata, LiveState state, Catalog catalog,
        IReadOnlyList<CompositionPath>? plans = null, RecruitmentExperience experience = RecruitmentExperience.Habitue,
        CommunityAnalysis? community = null)
    {
        var board = state.Board ?? [];
        var hand = state.Hand ?? [];
        var reasons = new List<string>();
        double strength = Tempo(offer);
        double benchmark = board.Length > 0 ? board.Average(Tempo) : 5;
        int stats = Math.Clamp((int)(24 * strength / Math.Max(3, benchmark)), 0, 43);
        int score = 17 + stats;
        reasons.Add($"Puissance immédiate +{stats} par rapport au plateau");
        var tribes = metadata.Tribes.Where(t => t != "Tous").ToHashSet();
        int affinity = board.Count(x => catalog.Find(x.Id)?.Tribes.Any(t => t == "Tous" || tribes.Contains(t)) == true);
        if (affinity > 0) Change(Math.Min(16, 5 * affinity), $"Type partagé avec {affinity} serviteur(s)");
        int copies = Copies(state, offer.Id, catalog);
        if (copies != 0) Change(copies >= 2 ? 26 : 9, copies >= 2 ? "Triple potentiel" : "Paire possible");
        if (offer.Flags.IndexOfAny(['B', 'R', 'V', 'D']) >= 0) Change(5, "Mot-clé de combat");
        if (state.Life is int life && life + (state.Armor ?? 0) <= 12)
            Change(stats >= 22 ? 11 : -14, stats >= 22 ? "Renfort immédiat à faible vie" : "Peu de renfort à faible vie");
        if (state.Round is >= 9 && stats < 14 && copies < 2)
            Change(-10, "Faible tempo à ce stade de la partie");
        int tier = offer.Tier > 0 ? offer.Tier : metadata.TechLevel;
        if (state.Tier is int tavern && tier >= tavern && tier >= 4) Change(4, "Offre de niveau élevé pour cette taverne");
        var plan = plans?.FirstOrDefault(p => p.PatchKnown && (p.Compatibility >= 35 || p.Difficulty == TransitionDifficulty.Legere) &&
            p.Core.Any(c => c.Id == catalog.BaseId(offer.Id)));
        if (plan is not null)
        {
            int growth = experience == RecruitmentExperience.Confirme ? 13 : experience == RecruitmentExperience.Debutant ? 7 : 10;
            Change(growth, "Moteur de croissance · " + plan.Definition.Name);
        }
        else if (IsScaling(metadata) && affinity > 0 && state.Round >= 4)
            Change(experience == RecruitmentExperience.Debutant ? 4 : 7, "Effet récurrent avec des alliés du même type");
        if (state.Power is { } power && catalog.Find(power.Id) is { } powerCard && tribes.Any(tribe =>
            Catalog.SearchKey(powerCard.Rules).Contains(Catalog.SearchKey(tribe).TrimEnd('S'), StringComparison.Ordinal)))
            Change(6, "Type mentionné par le pouvoir héroïque");
        int cost = offer.Price ?? 3;
        if (cost < 3) Change(4 * (3 - cost), $"Coût observé de {cost} or");
        if (state.Gold is int budget && budget < cost) Change(-22, $"Budget insuffisant pour {cost} or");
        if (board.Length >= 7 && copies < 2 && !(metadata.Mechanics?.Contains("MAGNETIC") == true && affinity > 0))
            Change(-9, "Plateau plein · place à libérer pour le jouer");
        if (hand.Length >= 10 && copies < 2) Change(-25, "Main pleine");
        if (PurchaseEvidence(offer, state, community) is { } evidence)
        {
            var (same, other, top) = evidence;
            bool separate = same.Low > other.High || same.High < other.Low;
            if (separate) Change((int)Math.Clamp(Math.Round((same.Top - other.Top) * 15), -8, 8),
                $"Observations comparables · Top {top} {same.Top:P0} ({same.Samples} parties) contre {other.Top:P0} ({other.Samples})");
            else reasons.Add($"Observations comparables · Top {top} {same.Top:P0} ({same.Samples} parties) · intervalle chevauchant");
        }
        return new(Math.Clamp(score, 0, 100), [.. reasons]);

        void Change(int points, string explanation)
        {
            score += points;
            reasons.Add($"{points:+0;-0;0} · {explanation}");
        }
    }

    private static bool IsScaling(Card metadata) =>
        (metadata.Mechanics ?? []).Any(tag => tag is "AURA" or "BACON_RALLY" or "BACON_AVENGE") ||
        Catalog.SearchKey(metadata.Rules) is var text && (text.Contains("DE MANIERE PERMANENTE") || text.Contains("A LA FIN DE VOTRE TOUR"));

    private static int Copies(LiveState state, string id, Catalog catalog) => (state.Board ?? []).Concat(state.Hand ?? [])
        .Count(x => x.Id == id && catalog.BaseId(x.Id) == x.Id);

    private static (CommunityOutcomes Same, CommunityOutcomes Other, int Top)? PurchaseEvidence(
        Observation offer, LiveState state, CommunityAnalysis? study)
    {
        if (study is null || state.Round != study.Round || state.Tier is not int tier || state.Gold is not int gold || state.Life is not int life)
            return null;
        int goldBand = gold <= 2 ? 0 : gold <= 5 ? 1 : gold <= 8 ? 2 : 3;
        int lifeBand = life <= 12 ? 0 : life <= 25 ? 1 : 2;
        var ids = (state.Shop ?? []).Where(x => !x.SpecialOffer).Select(x => x.Id).ToHashSet();
        var result = study.Purchases.Where(p => p.Tier == tier && p.GoldBand == goldBand && p.LifeBand == lifeBand &&
            p.Options.Contains(offer.Id) && p.Options.All(ids.Contains) && Math.Min(p.Left.Samples, p.Right.Samples) >= 20)
            .MaxBy(p => p.Left.Samples + p.Right.Samples);
        return result is null ? null : result.Options[0] == offer.Id ? (result.Left, result.Right, study.Top) : (result.Right, result.Left, study.Top);
    }

    internal static RecruitmentReview Review(LiveState state, Catalog catalog, IReadOnlyCollection<string> lobby, string patch,
        RecruitmentExperience experience, CommunityAnalysis? community = null, IEnumerable<CompositionDefinition>? definitions = null,
        ShopCompositionTarget? locked = null)
    {
        var expectedMode = state.Mode == "Solo" ? "solo" : state.Mode == "Duo" ? "duo" : null;
        if (community is not null && (community.Patch != patch || community.Mode != expectedMode || community.Round != state.Round))
            community = null;
        var paths = CompositionPlanner.Analyse(state, catalog, lobby, patch, community, definitions);
        if (locked is not null) paths = paths.Where(path => path.Definition.Name == locked.Name).ToArray();
        if (state is not { Active: true, Round: > 0, Fight: false, Place: null })
            return new(new Dictionary<Observation, ShopAdvice>(), [], paths);

        var shop = state.Shop ?? [];
        var board = state.Board ?? [];
        var hand = state.Hand ?? [];
        var scores = new Dictionary<Observation, ShopAdvice>();
        var options = new List<RecruitOption>();
        foreach (var offer in shop)
        {
            if (offer.SpecialOffer || catalog.Find(offer.Id) is not { Type: "MINION" } metadata || offer.Health <= 0 ||
                locked is not null && !locked.Includes(catalog.BaseId(offer.Id))) continue;
            var advice = Evaluate(offer, metadata, state, catalog, paths, experience, community);
            scores[offer] = advice;
            int price = offer.Price ?? 3;
            var status = hand.Length >= 10 && Copies(state, offer.Id, catalog) < 2 ? RecruitAvailability.Bloquee : CanAfford(price);
            string priceReason = offer.Price is null ? $"Coût de base estimé · {price} or" : $"Coût observé · {price} or";
            options.Add(new(RecruitAction.Acheter, metadata.Name, advice.Score, price, status, [priceReason, .. advice.Reasons]));
        }
        int best = scores.Values.Select(x => x.Score).DefaultIfEmpty(0).Max();
        var current = paths.FirstOrDefault(x => x.PatchKnown && x.Compatibility >= 40);
        var sell = board.Where(x => Copies(state, x.Id, catalog) < 2 &&
            locked?.Includes(catalog.BaseId(x.Id)) != true &&
            current?.Core.Any(card => card.Id == catalog.BaseId(x.Id)) != true).MinBy(Tempo);
        if (sell is not null)
        {
            int gain = 1;
            bool enablesPurchase = state.Gold is int coinsBefore && hand.Length < 10 && options.Any(option =>
                option is { Action: RecruitAction.Acheter, Score: >= 60, Availability: RecruitAvailability.Bloquee } &&
                option.Gold == coinsBefore + gain);
            int score = board.Length == 7 && best >= 60 ? 64 : enablesPurchase ? 61 : 30;
            if (state.Life is <= 12) score -= 15;
            options.Add(new(RecruitAction.Vendre, sell.Name, score, -gain, RecruitAvailability.AVerifier,
                ["Candidat de faible puissance relative, sans paire repérée.", enablesPurchase ?
                    "Le gain de base de 1 or rendrait un achat intéressant abordable." : "Gain de base estimé · 1 or. Vérifiez le plateau qui restera."]));
        }
        else options.Add(new(RecruitAction.Vendre, "", null, null, RecruitAvailability.AVerifier,
            ["Aucun candidat faible sans paire ou pièce centrale repérée."]));

        int? rollCost = state.RollCost is >= 0 and <= 100 ? state.RollCost : state.RecruitControlsObserved ? 1 : null;
        int floor = scores.Keys.Select(x => x.Price ?? 3).DefaultIfEmpty(3).Min();
        bool keepPurchase = state.Gold is int coins && rollCost is int roll && coins - roll >= floor;
        options.Add(new(RecruitAction.Relancer, "", best < 48 && keepPurchase ? 67 : keepPurchase ? 46 : 21, rollCost,
            shop.Any(x => x.SpecialOffer) ? RecruitAvailability.AVerifier : CanAfford(rollCost),
            [best >= 65 ? "Une offre forte est déjà visible." : "Cherchez une offre plus adaptée au plateau.",
             keepPurchase ? "Une relance laisse un budget d’achat au coût de base visible." : "Vérifiez l’or qui restera pour acheter."]));
        options.Add(new(RecruitAction.Geler, "", best >= 55 && options.Any(x => x.Action == RecruitAction.Acheter &&
            x.Score >= 55 && x.Availability == RecruitAvailability.Bloquee) ? 76 : best >= 60 ? 49 : 20, 0,
            state.ShopFrozen == true || shop.Length == 0 ? RecruitAvailability.Bloquee :
                shop.Any(x => x.SpecialOffer) || state.ShopFrozen is null ? RecruitAvailability.AVerifier : RecruitAvailability.Disponible,
            [state.ShopFrozen == true ? "Toutes les offres observées sont déjà gelées." : "Le gel conserve les offres pendant le prochain recrutement.",
             best >= 55 ? "Une offre intéressante peut justifier de conserver la boutique." : "Aucune offre forte repérée."]));

        bool needsLevel = paths.Any(x => x.PatchKnown && x.Compatibility >= 30 && x.NeedsLevel);
        bool lowLife = state.Life is int life && life + state.Armor.GetValueOrDefault() <= 12;
        bool shortBoard = state.Board is not null && board.Length < Math.Min(5, Math.Max(1, state.Round - 2));
        var bestBuy = options.Where(option => option is { Action: RecruitAction.Acheter, Availability: RecruitAvailability.Disponible })
            .MaxBy(option => option.Score);
        bool losesBuy = bestBuy is { Score: >= 65, Gold: int buy } && state.Gold is int budget &&
            state.UpgradeCost is int cost && budget - cost < buy;
        int levelScore = 56 + (needsLevel ? 12 : 0) + (state.Round == 2 && state.Tier == 1 ? 17 : 0)
            - (lowLife ? 23 : 0) - (shortBoard ? 9 : 0) - (losesBuy ? 13 : 0);
        options.Add(new(RecruitAction.Monter, "", state.Tier is >= 1 and < 6 ? Math.Clamp(levelScore, 0, 100) : null, state.UpgradeCost,
            state.Tier is >= 7 ? RecruitAvailability.Bloquee : CanAfford(state.UpgradeCost),
            [state.Tier is >= 6 ? "L’accès au niveau 7 dépend du format de partie observé." :
                needsLevel ? "Un niveau supérieur ouvre des pièces manquantes." : "La montée développe les offres futures.",
             lowLife ? "Vie et armure basses : priorité au renfort." : losesBuy ? "Monter te ferait manquer un bon achat." :
                shortBoard ? "Peu de serviteurs pour ce tour." : "Comparez le renfort immédiat disponible."]));

        var spell = hand.Where(x => catalog.Find(x.Id) is { Category: "Sort" }).
            OrderByDescending(x => SpellValue(catalog.Find(x.Id)!)).ThenBy(x => x.Price ?? int.MaxValue).FirstOrDefault();
        if (spell is not null && catalog.Find(spell.Id) is { } spellCard)
            options.Add(new(RecruitAction.Sort, spellCard.Name, SpellValue(spellCard), spell.Price, CanAfford(spell.Price),
                [spellCard.Rules, "Vérifiez les cibles et les prérequis visibles avant de jouer."]));
        else options.Add(new(RecruitAction.Sort, "", null, null, RecruitAvailability.Bloquee, ["Aucun sort observé en main."]));

        if (state.Power is { } power)
        {
            var powerCard = catalog.Find(power.Id);
            bool passive = powerCard?.Rules.StartsWith("Passif", StringComparison.CurrentCultureIgnoreCase) == true;
            options.Add(new(RecruitAction.Pouvoir, powerCard?.Name ?? state.HeroPower,
                passive || power.Ready != true ? null : power.Cost is 0 ? 59 : 47, power.Cost,
                passive || power.Ready == false ? RecruitAvailability.Bloquee :
                    power.Ready == null ? RecruitAvailability.AVerifier : CanAfford(power.Cost),
                [passive ? "Pouvoir passif." : power.Ready == false ? "Pouvoir signalé indisponible." : "Vérifiez la cible et l’effet du pouvoir.",
                 powerCard?.Rules ?? "Texte du pouvoir indisponible."]));
        }
        else options.Add(new(RecruitAction.Pouvoir, "", null, null, RecruitAvailability.AVerifier, ["Coût et disponibilité du pouvoir non observés."]));

        var alternate = paths.FirstOrDefault(x => x.PatchKnown && !x.Current && x.CanStart);
        options.Add(alternate is null
            ? new(RecruitAction.Transition, "", null, null, RecruitAvailability.AVerifier, ["Aucune transition immédiate confirmée."])
            : new(RecruitAction.Transition, alternate.Definition.Name, alternate.Difficulty == TransitionDifficulty.Legere ?
                (experience == RecruitmentExperience.Debutant ? 53 : 63) : (experience == RecruitmentExperience.Confirme ? 47 : 36),
                alternate.PurchaseBudget, RecruitAvailability.AVerifier,
                [$"{alternate.Missing.Length} pièce(s) clé(s) manquante(s) · achats seuls, hors relances.", alternate.Definition.Condition]));
        if (state.Choices is { Length: > 0 } || shop.Any(x => x.SpecialOffer))
        {
            string note = state.Choices is { Length: > 0 } ? "Un choix du jeu est en cours." : "La chronodistorsion utilise une monnaie distincte.";
            options = options.Select(option => option.Availability == RecruitAvailability.Bloquee ? option :
                option with { Availability = RecruitAvailability.AVerifier, Reasons = [note, .. option.Reasons] }).ToList();
        }
        return new(scores, options.OrderBy(x => x.Availability).ThenByDescending(x => x.Score ?? -1).ToArray(), paths);

        RecruitAvailability CanAfford(int? cost) => (state.Gold, cost) switch
        {
            (int budget, int required) => budget >= required ? RecruitAvailability.Disponible : RecruitAvailability.Bloquee,
            _ => RecruitAvailability.AVerifier
        };

        int SpellValue(Card card) => state.Life is <= 12 && card.Rules.Contains("donne", StringComparison.CurrentCultureIgnoreCase) ? 65 : 52;
    }
}
