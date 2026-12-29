using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vigie;

internal sealed record MetaHint(string Card, StrategyEvidence[] Sources, bool InShop, bool Owned);
internal sealed record DocumentedInteraction(string Url, string Patch, string Title, string[] Cards,
    string[] Tribes, string Condition, DeityKind? Deity = null);
internal sealed record MetaOpportunity(string Title, string[] Cards, string[] OnBoard, string[] InHand,
    string[] InShop, string[] Missing, string Condition, StrategyEvidence Source, bool Documented);

internal static partial class MetaCards
{
    private static readonly Lazy<Dictionary<string, string>> English = new(() =>
    {
        using var stream = typeof(MetaCards).Assembly.GetManifestResourceStream("Vigie.MetaCards.en.json");
        return stream is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    });

    internal static string[] Mentions(string text, Catalog catalog)
    {
        var source = " " + Words(text[..Math.Min(text.Length, 2000)]) + " ";
        return catalog.Cards.Where(card => card.IsBattlegroundsPoolMinion || card.IsBattlegroundsPoolSpell)
            .SelectMany(card => new[] { (card.Id, Name: Words(card.Name)),
                (card.Id, Name: Words(English.Value.GetValueOrDefault(card.Id) ?? "")) })
            .Where(item => item.Name.Length >= 7).GroupBy(item => item.Name)
            .Where(group => group.Select(item => item.Id).Distinct().Count() == 1 &&
                source.Contains(" " + group.Key + " ", StringComparison.Ordinal))
            .Select(group => group.First().Id).Distinct().Take(14).ToArray();
    }

    internal static MetaHint[] Relevant(LiveState state, Catalog catalog, string patch, IReadOnlyCollection<string> tribes,
        IEnumerable<StrategyEvidence> evidence, bool confirmedOnly = false)
    {
        var mode = state.Mode == "Duo" ? "duo" : state.Mode == "Solo" ? "solo" : null;
        var shop = (state.Shop ?? []).Where(offer => !offer.SpecialOffer).Select(offer => catalog.BaseId(offer.Id)).ToHashSet();
        var owned = (state.Board ?? []).Concat(state.Hand ?? []).Select(card => catalog.BaseId(card.Id)).ToHashSet();
        return evidence.Where(item => item.Patch == patch && (item.Mode == "tous" || item.Mode == mode))
            .DistinctBy(item => item.Url)
            .SelectMany(item => (item.Cards ?? []).Distinct().Select(id => (Id: id, Source: item)))
            .GroupBy(item => item.Id).Where(group => catalog.Find(group.Key) is { } card &&
                (card.IsBattlegroundsPoolMinion || card.IsBattlegroundsPoolSpell) &&
                (!confirmedOnly || CompositionLobby.Allows(card, state.Mode, tribes)) &&
                (!card.IsBattlegroundsDuosExclusive || mode == "duo") &&
                (shop.Contains(group.Key) || owned.Contains(group.Key) ||
                 state.Tier is int tier && card.TechLevel <= tier &&
                 (tribes.Count == 0 || !card.Tribes.Any() || card.Tribes.Any(tribe => tribe == "Tous" || tribes.Contains(tribe)))))
            .Select(group => new MetaHint(group.Key, group.Select(x => x.Source).OrderByDescending(x => x.Published).ToArray(),
                shop.Contains(group.Key), owned.Contains(group.Key)))
            .OrderByDescending(hint => hint.InShop).ThenByDescending(hint => hint.Owned)
            .ThenByDescending(hint => hint.Sources.Select(source => source.Dataset).Distinct().Count())
            .ThenByDescending(hint => hint.Sources[0].Published).ThenBy(hint => hint.Card).ToArray();
    }

    internal static MetaOpportunity[] Opportunities(LiveState state, Catalog catalog, string patch,
        IReadOnlyCollection<string> tribes, IEnumerable<StrategyEvidence> evidence, bool confirmedOnly = false)
    {
        if (!state.Active || state.Fight || state.InCombatAnimation || state.Place is not null || state.Round <= 0) return [];
        var records = evidence.ToArray();
        var board = Ids(state.Board);
        var hand = Ids(state.Hand);
        var shop = Ids((state.Shop ?? []).Where(offer => !offer.SpecialOffer));
        var mode = state.Mode == "Duo" ? "duo" : state.Mode == "Solo" ? "solo" : null;
        var mana = state.Gold;
        var documented = new List<MetaOpportunity>();
        foreach (var interaction in StrategyReferences.Interactions.Where(item => item.Patch == patch))
        {
            var source = records.FirstOrDefault(row => row.Url == interaction.Url && row.Patch == patch &&
                (row.Mode == "tous" || row.Mode == mode));
            if (source is null || interaction.Deity is { } deity && state.Deity?.Kind != deity ||
                interaction.Cards.Any(id => !Eligible(id)) ||
                (confirmedOnly || tribes.Count > 0) && interaction.Tribes.Any(tribe => !tribes.Contains(tribe))) continue;
            var idea = Build(interaction.Title, interaction.Cards, interaction.Condition, source, true);
            if (idea.OnBoard.Length + idea.InHand.Length + idea.InShop.Length > 0) documented.Add(idea);
        }
        var covered = documented.SelectMany(idea => idea.Cards).ToHashSet();
        var mentions = Relevant(state, catalog, patch, tribes, records, confirmedOnly)
            .Where(hint => (hint.InShop || hint.Owned) && !covered.Contains(hint.Card))
            .Select(hint =>
            {
                var source = hint.Sources[0];
                string condition = source.Origin == EvidenceOrigin.Editeur
                    ? source.Summary : "Carte citée dans la source. Vérifie son rôle avant de pivoter.";
                return Build(catalog.Find(hint.Card)!.Name, [hint.Card], condition, source, false);
            });
        return documented.Concat(mentions).OrderByDescending(idea => idea.Documented).ThenByDescending(idea => idea.InShop.Length > 0)
            .ThenBy(idea => idea.Missing.Length).ThenByDescending(idea => idea.OnBoard.Length + idea.InHand.Length)
            .ThenByDescending(idea => idea.Source.Published).Take(3).ToArray();

        HashSet<string> Ids(IEnumerable<Observation>? cards) =>
            (cards ?? []).Select(card => catalog.BaseId(card.Id)).ToHashSet();

        bool Eligible(string id) => catalog.Find(id) is { } card &&
            (card.IsBattlegroundsPoolMinion || card.IsBattlegroundsPoolSpell) &&
            (!confirmedOnly || CompositionLobby.Allows(card, state.Mode, tribes)) &&
            (!card.IsBattlegroundsDuosExclusive || mode == "duo");

        MetaOpportunity Build(string title, string[] cards, string condition, StrategyEvidence source, bool verified)
        {
            var offered = cards.Where(id => shop.Contains(id) && !board.Contains(id) && !hand.Contains(id)).ToArray();
            if (offered.Length > 0 && mana is int gold && (state.Shop ?? []).Any(offer =>
                offered.Contains(catalog.BaseId(offer.Id)) && offer.Price > gold))
                condition += " Vérifie le budget pour la pièce en boutique.";
            return new(title, cards, cards.Where(board.Contains).ToArray(), cards.Where(id => hand.Contains(id) && !board.Contains(id)).ToArray(),
                offered, cards.Where(id => !board.Contains(id) && !hand.Contains(id) && !shop.Contains(id)).ToArray(), condition, source, verified);
        }
    }

    private static string Words(string text) => WordSpace().Replace(Catalog.SearchKey(text), " ").Trim();
    [GeneratedRegex(@"[^\p{L}\p{Nd}]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordSpace();
}
