namespace Vigie;

internal enum CatalogChange { Added, Removed, Modified }
internal sealed record CatalogDifference(string Id, string Name, CatalogChange Change, string[] Fields);

internal static class CatalogDiff
{
    public static CatalogDifference[] Compare(IReadOnlyDictionary<string, Card> previous,
        IReadOnlyDictionary<string, Card> current)
    {
        var changes = new List<CatalogDifference>();
        foreach (var (id, card) in current)
        {
            if (!previous.TryGetValue(id, out var old))
            {
                changes.Add(new(id, card.Name, CatalogChange.Added, []));
                continue;
            }
            var fields = Fields(old, card);
            if (fields.Count > 0) changes.Add(new(id, card.Name, CatalogChange.Modified, [.. fields]));
        }
        foreach (var (id, card) in previous)
            if (!current.ContainsKey(id)) changes.Add(new(id, card.Name, CatalogChange.Removed, []));
        return changes.OrderBy(c => c.Change).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.Id, StringComparer.Ordinal).ToArray();
    }

    private static List<string> Fields(Card old, Card card)
    {
        var fields = new List<string>();
        if (old.Name != card.Name) fields.Add($"Nom · {old.Name} → {card.Name}");
        if (old.TechLevel != card.TechLevel) fields.Add($"Niveau · {old.TechLevel} → {card.TechLevel}");
        if (old.Attack != card.Attack) fields.Add($"Attaque · {old.Attack} → {card.Attack}");
        if (old.Health != card.Health) fields.Add($"PV · {old.Health} → {card.Health}");
        if (old.Text != card.Text) fields.Add("Texte modifié");
        if (!SameValues(old.Tribes, card.Tribes)) fields.Add($"Types · {Join(old.Tribes)} → {Join(card.Tribes)}");
        if (!SameValues(old.Mechanics ?? [], card.Mechanics ?? [])) fields.Add("Mots-clés modifiés");
        if (old.IsBattlegroundsDuosExclusive != card.IsBattlegroundsDuosExclusive)
            fields.Add(card.IsBattlegroundsDuosExclusive ? "Devient exclusive aux Duos" : "Exclusivité Duos retirée");
        if (old.Category != card.Category || old.IsBattlegroundsPoolMinion != card.IsBattlegroundsPoolMinion ||
            old.IsBattlegroundsPoolSpell != card.IsBattlegroundsPoolSpell || old.BaconHeroCanBeDrafted != card.BaconHeroCanBeDrafted)
            fields.Add("Disponibilité ou catégorie modifiée");
        return fields;
    }

    private static bool SameValues(IEnumerable<string> left, IEnumerable<string> right) =>
        left.ToHashSet(StringComparer.Ordinal).SetEquals(right);

    private static string Join(IEnumerable<string> types) => string.Join("/", types.DefaultIfEmpty("—"));
}
