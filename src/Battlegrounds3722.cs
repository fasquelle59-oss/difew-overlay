namespace Vigie;

internal static class Battlegrounds3722
{
    private static readonly Dictionary<string, int> DuoArmor = new(StringComparer.Ordinal)
    {
        ["BG36_HERO_000"] = 8, ["BG27_HERO_801"] = 12, ["BG23_HERO_306"] = 6, ["BG34_HERO_004"] = 5,
        ["BG37_HERO_301"] = 13, ["TB_BaconShop_HERO_02"] = 14, ["TB_BaconShop_HERO_16"] = 11,
        ["TB_BaconShop_HERO_29"] = 8, ["TB_BaconShop_HERO_41"] = 8, ["TB_BaconShop_HERO_39"] = 16,
        ["BG31_HERO_802"] = 18, ["BG31_HERO_801"] = 18, ["TB_BaconShop_HERO_56"] = 8,
        ["TB_BaconShop_HERO_25"] = 18, ["BG31_HERO_811"] = 16, ["BG20_HERO_100"] = 18,
        ["TB_BaconShop_HERO_01"] = 16, ["BG20_HERO_282"] = 13, ["TB_BaconShop_HERO_59"] = 14,
        ["BG22_HERO_305"] = 13, ["TB_BaconShop_HERO_95"] = 16, ["BG32_HERO_001"] = 15
    };

    internal static string? Armor(Card card, string? mode) => mode switch
    {
        "solo" when card.Armor > 0 => $"Armure de départ · {card.Armor}",
        "duo" when DuoArmor.TryGetValue(card.Id, out int armor) => $"Armure de départ · {armor}",
        _ => null
    };

    internal static string? TimewarpRule(string id) => id switch
    {
        "BG37_Giant_529" => "Indisponible en Duos.",
        "BG37_Giant_891" or "BG34_Giant_072" => "Offre exclue avec les pouvoirs de Voone, Reno, Zerek, Eternus, Morchie ou Sylvanas.",
        "BG37_Giant_402" => "Offre exclue avec les pouvoirs de Voone, Reno, Zerek, Sylvanas, Gallywix, Millhouse, Flurgl, Kael’thas ou Sindragosa.",
        "BG34_HERO_002p" => "Offre exclue si Double Tempo est déjà équipé.",
        _ => null
    };
}
