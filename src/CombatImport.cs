using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Vigie;

internal sealed record ImportedBoard(string Lines, int VerifiedEffects, string[] Unmodelled, int[] UnknownTierIndices, int Omitted)
{
    public int UnknownTiers => UnknownTierIndices.Length;
}

internal static class CombatImport
{
    internal static bool IsHandSummoner(string id) => id is "BG34_Giant_017" or "BG34_Giant_017_G" or
        "BG26_350" or "BG26_350_G" or "BG34_Giant_071" or "BG34_Giant_071_G" or "BG21_HERO_030t" or "BG21_HERO_030t_G" or
        "BG34_140" or "BG34_140_G" or "BG27_556" or "BG27_556_G" or "BG26_354" or "BG26_354_G" or
        "BG34_Giant_321" or "BG34_Giant_321_G" or "BG37_Giant_525" or "BG37_Giant_525_G";
    internal static bool IsDiscardGrowth(string id) => id is "BG37_Giant_525" or "BG37_Giant_525_G";
    internal static bool IsHandScout(string id) => id is "BG32_330" or "BG32_330_G";
    private sealed record CardRule(string Fingerprint, CombatTrait Traits = CombatTrait.None, Summons? OnDeath = null,
        int AttackGiftOnDeath = 0, bool SummonsGainAttack = false, int ExtraDeathrattles = 0,
        int DeityAttackGift = 0, int DeityHealthGift = 0, CombatReaction? Reaction = null, bool ObservedDeathGift = false,
        bool ObservedShieldBuff = false, bool ObservedMonkey = false, CombatReaction? Battlecry = null);

    private static readonly Fighter Tentacle = new(1, 1, Traits: CombatTrait.Aberration);

    private static readonly Dictionary<string, CardRule> BalanceEffects = new(StringComparer.Ordinal)
    {
        ["BGS_018"] = new("F60BF32ECB10566C", Reaction: new(ReactionKind.Goldrinn, 6)),
        ["TB_BaconUps_085"] = new("23BFE97222ABCA6D", Reaction: new(ReactionKind.Goldrinn, 12)),
        ["BG_TTN_401"] = new("A4823F1541B604DC", Reaction: new(ReactionKind.Automaton, 1)),
        ["BG_TTN_401_G"] = new("D14E7F34FA8C343A", Reaction: new(ReactionKind.Automaton, 2)),
        ["BG36_109"] = new("6FCDA8DBFDA9DD34", Reaction: new(ReactionKind.HandDeity, 5, 5)),
        ["BG36_109_G"] = new("3010878704012362", Reaction: new(ReactionKind.HandDeity, 10, 10)),
        ["BG37_Giant_531"] = new("7802DA3C0D6DE652", Reaction: new(ReactionKind.DeathAttack, 1)),
        ["BG37_Giant_531_G"] = new("0FC789EF2E65F2CC", Reaction: new(ReactionKind.DeathAttack, 2)),
        ["BG37_Giant_528"] = new("6BDABD9B2DCF89E0", ObservedDeathGift: true),
        ["BG37_Giant_528_G"] = new("B4192ABE6AD99466", ObservedDeathGift: true),
        ["BG37_Giant_521"] = new("63F690430C97E581"),
        ["BG37_Giant_521_G"] = new("A05A176FC7DC449D"),
        ["BG37_Giant_523"] = new("FB39E8B4BFA99F01", Reaction: new(ReactionKind.DiscardDuke, 3)),
        ["BG37_Giant_523_G"] = new("1D51E3494820EE09", Reaction: new(ReactionKind.DiscardDuke, 6)),
        ["BG37_Giant_526"] = new("8EC38CA7687C7C89"),
        ["BG37_Giant_526_G"] = new("BFB22AF971E760E8"),
        ["BG37_034"] = new("12B264E57499E84A", Reaction: new(ReactionKind.GemOnKeywordOthers, 2)),
        ["BG37_034_G"] = new("8C9337C99CDA21FC", Reaction: new(ReactionKind.GemOnKeywordOthers, 4)),
        ["BG34_Giant_306"] = new("82B6AE65A0B1438D", Reaction: new(ReactionKind.GemDeathUpgrade, 0, 3)),
        ["BG34_Giant_306_G"] = new("711119F854C111C2", Reaction: new(ReactionKind.GemDeathUpgrade, 0, 6)),
        ["BG25_016"] = new("C90BFAC9F2F9F9EE", Reaction: new(ReactionKind.Sindorei, 1)),
        ["BG25_016_G"] = new("C90BFAC9F2F9F9EE", Reaction: new(ReactionKind.Sindorei, 1)),
        ["BG34_690"] = new("7326B7738432621F", Reaction: new(ReactionKind.UndeadAttackOnDeath, 3)),
        ["BG34_690_G"] = new("A480E040CDFB94DC", Reaction: new(ReactionKind.UndeadAttackOnDeath, 6)),
        ["BG37_876"] = new("EF252D79E6589D0C", Reaction: new(ReactionKind.UndeadAttackOnDeathrattleDeath, 3)),
        ["BG37_876_G"] = new("F031B7040FEA9492", Reaction: new(ReactionKind.UndeadAttackOnDeathrattleDeath, 6)),
        ["BG34_Giant_581"] = new("F1EDD67E7AD606E0", Reaction: new(ReactionKind.GainOnBeastDeath, 3, 4)),
        ["BG34_Giant_581_G"] = new("B05E8D57382AAD28", Reaction: new(ReactionKind.GainOnBeastDeath, 6, 8)),
        ["BG30_129"] = new("B4604861A198F9AE", Reaction: new(ReactionKind.ExcessWarband, 3, 2)),
        ["BG30_129_G"] = new("7F0EC23C3E675163", Reaction: new(ReactionKind.ExcessWarband, 6, 4)),
        ["BG37_039"] = new("15257098EC51403E", Reaction: new(ReactionKind.ExcessHighestHealth, 12, 12)),
        ["BG37_039_G"] = new("D046693FC701BD2D", Reaction: new(ReactionKind.ExcessHighestHealth, 24, 24)),
        ["BG30_124"] = new("8D1E72FEE0DCC468", Reaction: new(ReactionKind.GainOnUndeadSummon, 3, 3)),
        ["BG30_124_G"] = new("69F04F15AC0A3D4B", Reaction: new(ReactionKind.GainOnUndeadSummon, 6, 6)),
    };

    // Fingerprints are of the exact French HearthstoneJSON text. A text change disables that recipe.
    private static readonly Dictionary<string, CardRule> Effects = new(StringComparer.Ordinal)
    {
        ["BG37_330"] = new("205695D3E4B3E9D9", ObservedMonkey: true),
        ["BG37_330_G"] = new("E57760640AF57D66", ObservedMonkey: true),
        ["BG34_Giant_609"] = new("2789E9A2B5A87126", Reaction: new(ReactionKind.GhoulAcabra, 1)),
        ["BG34_Giant_609_G"] = new("6C0E4879017C51AD", Reaction: new(ReactionKind.GhoulAcabra, 2)),
        ["BG37_Giant_302"] = new("2B341152CDC0ED31", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG37_Giant_302_G"] = new("F80FDEADC1712B67", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG37_326"] = new("2B35B84B6EF95080", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG37_326_G"] = new("8C2AAE1E4322D7EE", Reaction: new(ReactionKind.DeathHand, 4)),
        ["BG37_327"] = new("48AF0D6A121ABACC", Reaction: new(ReactionKind.RallyBlessing, 1)),
        ["BG37_049"] = new("3A4B1181A0BD79F3", Reaction: new(ReactionKind.Tormentor, 3)),
        ["BG37_049_G"] = new("A5E757E6A775BA45", Reaction: new(ReactionKind.Tormentor, 6)),
        ["BG37_887"] = new("A488865923FF07AD", Reaction: new(ReactionKind.KeywordDjinn, 1)),
        ["BG37_887_G"] = new("7ABE3E56C7C67593", Reaction: new(ReactionKind.KeywordDjinn, 2)),
        ["BGS_121"] = new("0EBA22BB633A9775", Reaction: new(ReactionKind.DeathHand, 1)),
        ["TB_BaconUps_165"] = new("038628551C346789", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG37_016"] = new("177B23FC3C2B7DB5", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG37_016_G"] = new("22E47C5B323239FF", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG35_881"] = new("41F5F7D20C661B5D", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG35_881_G"] = new("1E3427537949382B", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG35_143"] = new("0807323A4B75295E", Reaction: new(ReactionKind.DeathHand, 1), Battlecry: new(ReactionKind.DeathHand, 1)),
        ["BG35_143_G"] = new("139425218FD8EDE1", Reaction: new(ReactionKind.DeathHand, 2), Battlecry: new(ReactionKind.DeathHand, 2)),
        ["BG36_731"] = new("BFC8D3B9BE5A332F", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG36_731_G"] = new("5283A9FE4406C056", Reaction: new(ReactionKind.DeathHand, 2)),
        // These effects change the shop or run during recruitment. They leave the current board intact.
        ["BG34_856"] = new("43803CCCE1BC235A"),
        ["BG34_856_G"] = new("C8713D2F0AAD2480"),
        ["BG37_312"] = new("314466ED97BF3D26"),
        ["BG37_312_G"] = new("907054A352C9A3D3"),
        ["BG37_015"] = new("85D75ABC02A3B5EC"),
        ["BG37_015_G"] = new("1E79FDFF7B6689A3"),
        ["BG34_Giant_602"] = new("9D066FE26C6DE400"),
        ["BG34_Giant_602_G"] = new("3C390FCA6CF36768"),
        ["BG20_HERO_102_Buddy"] = new("F328FF9476131F85"),
        ["BG20_HERO_102_Buddy_G"] = new("3C76BA6551DDCE9E"),
        ["BG31_815"] = new("EBBEA3F729B48CBF"),
        ["BG31_815_G"] = new("27087E30DFB36266"),
        ["BG34_Giant_017"] = new("98C2DE483643F5E0", Reaction: new(ReactionKind.HandDeathRandom, 1)),
        ["BG34_Giant_017_G"] = new("00604DA9B38A740F", Reaction: new(ReactionKind.HandDeathRandom, 2)),
        ["BG26_350"] = new("0A3BD970B3DDF62A", Reaction: new(ReactionKind.HandDeathMurloc, 1)),
        ["BG26_350_G"] = new("57C423F233883F6B", Reaction: new(ReactionKind.HandDeathMurloc, 2)),
        ["BG34_Giant_071"] = new("659A3C4425E87207", Reaction: new(ReactionKind.HandDeathShield, 1)),
        ["BG34_Giant_071_G"] = new("0FFAFF126B871780", Reaction: new(ReactionKind.HandDeathShield, 2)),
        ["BG21_HERO_030t"] = new("4D322125F80A4D1D", Reaction: new(ReactionKind.HandDeathShield, 1)),
        ["BG21_HERO_030t_G"] = new("CA20F600303E34C6", Reaction: new(ReactionKind.HandDeathShield, 2)),
        ["BG34_140"] = new("6891FD76416D5E29", Reaction: new(ReactionKind.HandRallyMurloc, 1)),
        ["BG34_140_G"] = new("23C8B4061ACD761F", Reaction: new(ReactionKind.HandRallyMurloc, 2)),
        ["BG27_556"] = new("8C8AAE4D536E6D64", Reaction: new(ReactionKind.MudForager, 1, 0)),
        ["BG27_556_G"] = new("0B1FFC140C4880B8", Reaction: new(ReactionKind.MudForager, 2, 0)),
        ["BG32_330"] = new("216FBCF43F7B5BEB", Reaction: new(ReactionKind.HandScout, 1)),
        ["BG32_330_G"] = new("BC5A46B5C629CA8D", Reaction: new(ReactionKind.HandScout, 2)),
        ["BG26_354"] = new("CEA43DD77542C1E4", Reaction: new(ReactionKind.HandChorus, 1)),
        ["BG26_354_G"] = new("1408851DB691752F", Reaction: new(ReactionKind.HandChorus, 2)),
        ["BG37_Giant_172"] = new("28E3E8EFB15E75BC", Reaction: new(ReactionKind.Bulotron, 2)),
        ["BG37_Giant_172_G"] = new("EA25E8301F229B5C", Reaction: new(ReactionKind.Bulotron, 3)),
        ["BG36_620"] = new("4A682ED18EC3510D", Reaction: new(ReactionKind.OpeningBlast, 1)),
        ["BG36_620_G"] = new("B2C3A2FE8FD4F49D", Reaction: new(ReactionKind.OpeningBlast, 2)),
        ["BG34_Giant_202"] = new("80EEBFAB60FAD9B7", Reaction: new(ReactionKind.GrowOnDeathrattle, 1)),
        ["BG34_Giant_202_G"] = new("9D1AE5B61AA47E94", Reaction: new(ReactionKind.GrowOnDeathrattle, 2)),
        ["BG34_Giant_204"] = new("61D0D065B511FBC9", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG34_Giant_204_G"] = new("64F4A30619AB0D4F", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG34_Giant_584"] = new("DB78B65F7E3245FC", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG34_Giant_584_G"] = new("D29ECA6F00F701FC", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG37_Giant_816"] = new("2830178EC2AC55CE", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG37_Giant_816_G"] = new("844F6BE455FF3665", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG34_Giant_580"] = new("4232FA5EC67FE3B8", Reaction: new(ReactionKind.OpeningHighestDamage, 1)),
        ["BG34_Giant_580_G"] = new("C20A29396F74E69C", Reaction: new(ReactionKind.OpeningHighestDamage, 2)),
        ["BG37_014"] = new("37EC798236D882F5", Reaction: new(ReactionKind.DeathElementals, 3, 2)),
        ["BG37_014_G"] = new("8BFA6405561B8C85", Reaction: new(ReactionKind.DeathElementals, 3, 2)),
        ["BG34_Giant_597"] = new("C81F21825A5F78A1", Reaction: new(ReactionKind.OpeningAdjacentStats, 1)),
        ["BG34_Giant_597_G"] = new("26A68D99E0085FDB", Reaction: new(ReactionKind.OpeningAdjacentStats, 2)),
        ["BG34_Giant_321"] = new("E4F2732F0705BE54", Reaction: new(ReactionKind.HandMurlocNeighbors, 1)),
        ["BG34_Giant_321_G"] = new("CDA1C241DDF7115D", Reaction: new(ReactionKind.HandMurlocNeighbors, 2)),
        ["BG34_Giant_362"] = new("A42B2A8869EAF3D5", Reaction: new(ReactionKind.DeathBlessing, 2)),
        ["BG34_Giant_362_G"] = new("C7E45235095520E9", Reaction: new(ReactionKind.DeathBlessing, 4)),
        ["BG37_Giant_303"] = new("B2B5857A891F5234", Reaction: new(ReactionKind.AvengeBlessing, 1)),
        ["BG37_Giant_303_G"] = new("CA00D18E29830D08", Reaction: new(ReactionKind.AvengeBlessing, 2)),
        ["BG37_Giant_529"] = new("F54B1D7997E079C9", Reaction: new(ReactionKind.DiscardClone, 3)),
        ["BG37_Giant_529_G"] = new("BA216D1440BADCD1", Reaction: new(ReactionKind.DiscardClone, 6)),
        ["BG37_Giant_524"] = new("E611F0043B6C2088", Reaction: new(ReactionKind.RotOoze, 1)),
        ["BG37_Giant_524_G"] = new("EBFED342AFCE9FDD", Reaction: new(ReactionKind.RotOoze, 2)),
        ["BG37_Giant_525"] = new("10CCE891B2F56D42", Reaction: new(ReactionKind.DiscardGrowth, 1)),
        ["BG37_Giant_525_G"] = new("5A5D4622F61B130E", Reaction: new(ReactionKind.DiscardGrowth, 2)),
        ["BG34_Giant_110"] = new("4E19ACF4F052A985", Reaction: new(ReactionKind.SeaGlass, 2)),
        ["BG34_Giant_110_G"] = new("BECCFDC7B3104442", Reaction: new(ReactionKind.SeaGlass, 3)),
        ["BG34_Giant_208"] = new("1C3DC2125150679D", Reaction: new(ReactionKind.PagleReward, 1)),
        ["BG34_Giant_208_G"] = new("D69C302A7C001C5F", Reaction: new(ReactionKind.PagleReward, 2)),
        ["BG34_Giant_201"] = new("0A5AFBD11E3B2489", Reaction: new(ReactionKind.TimewarpBoar, 1)),
        ["BG34_Giant_201_G"] = new("B9DB46C0E92CD038", Reaction: new(ReactionKind.TimewarpBoar, 2)),
        ["BG34_Giant_585"] = new("5B03BE59BD354476", Reaction: new(ReactionKind.RallyHand, 1)),
        ["BG34_Giant_585_G"] = new("9DBFB5CFFEE5CD68", Reaction: new(ReactionKind.RallyHand, 2)),
        ["BG37_Giant_534"] = new("27ABBFA9F9CD05E1", Reaction: new(ReactionKind.OpeningDeityStats, 1)),
        ["BG37_Giant_534_G"] = new("1E9E0EB8E86107F6", Reaction: new(ReactionKind.OpeningDeityStats, 2)),
        ["BG37_Giant_300"] = new("8CCE14CA007AE8DD", CombatTrait.Deathrattle, Reaction: new(ReactionKind.Rylak, 1)),
        ["BG37_Giant_300_G"] = new("7B6D8CACA2971E69", CombatTrait.Deathrattle, Reaction: new(ReactionKind.Rylak, 2)),
        ["BG32_336"] = new("57A121E52E211B1F", Reaction: new(ReactionKind.DeathHand, 1), Battlecry: new(ReactionKind.DeathHand, 1)),
        ["BG32_336_G"] = new("A4008C63EC6BD4E2", Reaction: new(ReactionKind.DeathHand, 2), Battlecry: new(ReactionKind.DeathHand, 2)),
        ["BG37_325"] = new("118E14169830AD77", Battlecry: new(ReactionKind.DeathHand, 2)),
        ["BG37_325_G"] = new("D802549706A13080", Battlecry: new(ReactionKind.DeathHand, 4)),
        ["BG34_319"] = new("D312C8D6F86DD664", CombatTrait.Deathrattle, Reaction: new(ReactionKind.RallyDeathHand, 1),
            Battlecry: new(ReactionKind.DeathHand, 1)),
        ["BG34_319_G"] = new("BD2E7F905D21CE1B", CombatTrait.Deathrattle, Reaction: new(ReactionKind.RallyDeathHand, 2),
            Battlecry: new(ReactionKind.DeathHand, 2)),
        ["BG31_149"] = new("87CBB66CB49C05AB", Battlecry: new(ReactionKind.BonusKeywords, 1)),
        ["BG31_149_G"] = new("EA603023E10505BD", Battlecry: new(ReactionKind.BonusKeywords, 2)),
        ["BG37_Giant_171"] = new("DAF21CEB99274CB0"),
        ["BG37_Giant_171_G"] = new("9B377242C9D380A4"),
        ["BG34_Giant_001"] = new("9CFC98AEBD745E5C"),
        ["BG34_Giant_001_G"] = new("28B756348699B387"),
        ["BG34_PreMadeChamp_022"] = new("606024ADD9FB2738"),
        ["BG34_PreMadeChamp_022_G"] = new("83A78672A4FD6FCA"),
        ["BG37_Giant_401"] = new("1E73EDD53C8A2B4B"),
        ["BG37_Giant_401_G"] = new("FFFCF2439576B17D"),
        ["BG37_Giant_502"] = new("046DE66290D52718"),
        ["BG37_Giant_502_G"] = new("44B87B05B96225F4"),
        ["BG37_Giant_533"] = new("A5A25767A2A91620"),
        ["BG37_Giant_533_G"] = new("ECC1DC7131143F6B"),
        ["BG37_Giant_835"] = new("A16FCDDF2110B5F0"),
        ["BG37_Giant_835_G"] = new("51E550672F4174B8"),
        ["BG37_Giant_895"] = new("59BF4299AB38698C"),
        ["BG37_Giant_895_G"] = new("D0920FD582BA4892"),
        ["BG37_Giant_899"] = new("3CC9D01F51EEFC25"),
        ["BG37_Giant_899_G"] = new("DFD6B1FA33095DB1"),
        ["BG34_920"] = new("4A3E5E767FC578D9", Reaction: new(ReactionKind.DeathTide, 1)),
        ["BG34_920_G"] = new("07529510238DFE59", Reaction: new(ReactionKind.DeathTide, 2)),
        ["BG34_Giant_064"] = new("676E592E4A00C35E", Reaction: new(ReactionKind.HealthOnAttackGain, 1)),
        ["BG34_Giant_064_G"] = new("099E1DA2F1B4C7B4", Reaction: new(ReactionKind.HealthOnAttackGain, 2)),
        ["BG34_Giant_302"] = new("F880F438D48CED35", Reaction: new(ReactionKind.AvengeHand, 1)),
        ["BG34_Giant_302_G"] = new("817F03C5055D695D", Reaction: new(ReactionKind.AvengeHand, 2)),
        ["BG37_Giant_823"] = new("E82A82D6E0637729", Reaction: new(ReactionKind.TavernAttackOnDeathrattle, 1)),
        ["BG37_Giant_823_G"] = new("E94EEC8A57042E52", Reaction: new(ReactionKind.TavernAttackOnDeathrattle, 2)),
        ["BG37_Giant_806"] = new("1FAD57ACC19C4A4C", Reaction: new(ReactionKind.RallyTavern, 1)),
        ["BG37_Giant_806_G"] = new("5D8839E9FF9889F5", Reaction: new(ReactionKind.RallyTavern, 2)),
        ["BG37_Giant_830"] = new("8A0DEB64B4039046", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG37_Giant_830_G"] = new("873696563F115747", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG37_Giant_891"] = new("F673841E8562B297"),
        ["BG37_Giant_891_G"] = new("A02953C6E36A6AB3"),
        ["BG37_Giant_306"] = new("DDAADD168634F345"),
        ["BG37_Giant_306_G"] = new("5F85FBAEADD3A5D6"),
        ["BG37_Giant_307"] = new("83F71C9396DD75EF"),
        ["BG37_Giant_307_G"] = new("7570314EB754D232"),
        ["BG37_Giant_836"] = new("2A0474B58322C14A"),
        ["BG37_Giant_836_G"] = new("A1A300E2A874F252"),
        ["BG34_Giant_038"] = new("8DA24FE7DBCF4234"),
        ["BG34_Giant_038_G"] = new("CF5A61F7B96F5C8C"),
        ["BG34_Giant_039"] = new("99B5385C790B4C15"),
        ["BG34_Giant_039_G"] = new("568AE33A057CF84B"),
        ["BG34_Giant_589"] = new("DEA25E30C5670BF6"),
        ["BG34_Giant_589_G"] = new("57828D3DFB7B7789"),
        ["BG37_042"] = new("6CED4DC5B392D95A", Reaction: new(ReactionKind.CryptStalker, 10)),
        ["BG37_042_G"] = new("7956B4273B863E77", Reaction: new(ReactionKind.CryptStalker, 20)),
        ["BG25_003"] = new("CDCAC9B908352E04", Reaction: new(ReactionKind.RelentlessSentry, 1)),
        ["BG25_003_G"] = new("CDCAC9B908352E04", Reaction: new(ReactionKind.RelentlessSentry, 1)),
        ["BG26_RLK_833"] = new("62A16FD3274B7B23", OnDeath: new(1, new(3, 3,
            Traits: CombatTrait.Undead, Tribes: CombatTribes.Undead))),
        ["BG37_041"] = new("2EAC3028450C2337"),
        ["BG37_041_G"] = new("FB392C40A046488D"),
        ["BG36_204"] = new("EBE5E68A9C87BEF8", Reaction: new(ReactionKind.RallyHand, 1)),
        ["BG36_204_G"] = new("409D06B33BB4B13F", Reaction: new(ReactionKind.RallyHand, 2)),
        ["BG34_Giant_680"] = new("3A4E4AC4B2928C52", CombatTrait.Cleave, Reaction: new(ReactionKind.GoldenGuard, 1)),
        ["BG34_Giant_680_G"] = new("3A4E4AC4B2928C52", CombatTrait.Cleave, Reaction: new(ReactionKind.GoldenGuard, 1)),
        ["BGS_004"] = new("FE88D3A7A3951378"),
        ["TB_BaconUps_079"] = new("E9B07E200B15CD2C"),
        ["BG26_174"] = new("C1B4DC6DCC3151FD"),
        ["BG26_174_G"] = new("3EE16A1598923467"),
        ["BG35_150"] = new("6494F366E4E5FFA0"),
        ["BG35_150_G"] = new("DBBCB2877B2BF132"),
        ["BG31_330"] = new("C683B17538E49AF4"),
        ["BG31_330_G"] = new("270DD7512E26060A"),
        ["BG37_001"] = new("93715137AABF3931"),
        ["BG37_001_G"] = new("85229E66BE6CF7B6"),
        ["BG34_500"] = new("55634AE78BDEC2C0"),
        ["BG34_500_G"] = new("059376902C00DEA3"),
        ["BG34_Giant_206"] = new("356A153EC8C200F8"),
        ["BG34_Giant_206_G"] = new("88484C50481DAFC7"),
        ["BG37_023"] = new("E24A18EE1877AC1C"),
        ["BG37_023_G"] = new("5E4D7E5471A87133"),
        ["BG37_862"] = new("58921E9979D7EC85"),
        ["BG37_862_G"] = new("7821E50131F1FFC7"),
        ["BGS_126"] = new("AC5039624A079BA7", Reaction: new(ReactionKind.Wildfire, 1)),
        ["TB_BaconUps_166"] = new("592CE595833618B8", Reaction: new(ReactionKind.Wildfire, 2)),
        ["BG37_327_G"] = new("B9F7483886AD0DCB", Reaction: new(ReactionKind.RallyBlessing, 2)),
        ["BG37_323"] = new("6CEA206B3AF5C120", Reaction: new(ReactionKind.AvengeTavernSpells, 1)),
        ["BG37_323_G"] = new("F0258F3C38163425", Reaction: new(ReactionKind.AvengeTavernSpells, 2)),
        ["BG19_010"] = new("05EA22E64C60369B", OnDeath: new(1, new(2, 3, Traits: CombatTrait.Taunt, Tribes: CombatTribes.Beast))),
        ["BG19_010_G"] = new("22D4FDFA63E4F2C1", OnDeath: new(1, new(4, 6, Traits: CombatTrait.Taunt, Tribes: CombatTribes.Beast))),
        ["BGS_018"] = new("D94FB0100E0381FC", Reaction: new(ReactionKind.Goldrinn, 5)),
        ["TB_BaconUps_085"] = new("5F8DA4B433985A35", Reaction: new(ReactionKind.Goldrinn, 10)),
        ["BG35_602"] = new("7E8DA5463559838E", Reaction: new(ReactionKind.Leviathan, 3, 3)),
        ["BG35_602_G"] = new("052497D7154A6642", Reaction: new(ReactionKind.Leviathan, 6, 6)),
        // Played or activated in the tavern only. Summoning in combat does not play a card.
        ["BG37_322"] = new("0791CB9822D3DE70", Battlecry: new(ReactionKind.RallyBlessing, 1)),
        ["BG37_322_G"] = new("9DA917CDEBA7C698", Battlecry: new(ReactionKind.RallyBlessing, 2)),
        ["BG37_Giant_500"] = new("B723241C62BD242C"),
        ["BG37_Giant_500_G"] = new("0C92E3A9BC5AD57F"),
        ["BG37_Giant_911"] = new("2961812B5AE00414"),
        ["BG37_Giant_911_G"] = new("7173C60B9FFA1D2A"),
        ["BG35_604"] = new("6CC10018281C2DDD", Reaction: new(ReactionKind.SewerLord, 1)),
        ["BG35_604_G"] = new("6F246BBDCF118617", Reaction: new(ReactionKind.SewerLord, 2)),
        ["BG26_802"] = new("261DBEC5115366B5", Reaction: new(ReactionKind.BananaSlammer, 1)),
        ["BG26_802_G"] = new("4CD92FA7F475B5C3", Reaction: new(ReactionKind.BananaSlammer, 2)),
        ["BG34_322"] = new("A214991AE48F7655", Reaction: new(ReactionKind.LoyalKodo, 2)),
        ["BG34_322_G"] = new("C8835BEDB7E1C39B", Reaction: new(ReactionKind.LoyalKodo, 3)),
        ["BG37_Giant_305"] = new("5CCE20C7B0384B42"),
        ["BG37_Giant_305_G"] = new("752A1C5A2BD24504"),
        ["BG25_010"] = new("1B5FA55982B6335F", OnDeath: new(1, new(2, 1, Traits: CombatTrait.Reborn | CombatTrait.Undead))),
        ["BG25_010_G"] = new("127C1EB63926FD19", OnDeath: new(2, new(2, 1, Traits: CombatTrait.Reborn | CombatTrait.Undead))),
        ["BG26_800"] = new("3F2D33894C01CCB6", OnDeath: new(2, new(0, 1, Traits: CombatTrait.Taunt, Tribes: CombatTribes.Beast))),
        ["BG26_800_G"] = new("3755C4DB16A95B8B", OnDeath: new(4, new(0, 1, Traits: CombatTrait.Taunt, Tribes: CombatTribes.Beast))),
        ["BG31_HERO_811t7"] = new("1D314D9799CB8024", Reaction: new(ReactionKind.GainOnFriendlyDeath, 1, 1)),
        ["BG31_HERO_811t7_G"] = new("5B68D918CBCB7A22", Reaction: new(ReactionKind.GainOnFriendlyDeath, 2, 2)),
        ["BG28_300"] = new("7C0B376095F43733", OnDeath: new(2, new(1, 1, Traits: CombatTrait.Undead))),
        ["BG28_300_G"] = new("AC78C4CD42FAA496", OnDeath: new(4, new(1, 1, Traits: CombatTrait.Undead))),
        ["BG25_022"] = new("E49CC24B1789FEF5", Reaction: new(ReactionKind.ScarletSkull, 1, 2)),
        ["BG25_022_G"] = new("B2174AA64EF2C7EB", Reaction: new(ReactionKind.ScarletSkull, 2, 4)),
        ["BG28_309"] = new("B6E48144591EED05", Reaction: new(ReactionKind.Mummify, 1)),
        ["BG28_309_G"] = new("742D68141EB7081C", Reaction: new(ReactionKind.Mummify, 2)),
        ["BG34_Giant_590"] = new("CA325B2CC5F008A6", Reaction: new(ReactionKind.UndeadCreation, 1)),
        ["BG34_Giant_590_G"] = new("7852CC28CD7261EC", Reaction: new(ReactionKind.UndeadCreation, 2)),
        ["BG26_RLK_824"] = new("6604F6C18672C7BB", Reaction: new(ReactionKind.ArmsDealer, 1)),
        ["BG25_008"] = new("C24DC89B8AD6AB5D", Reaction: new(ReactionKind.EternalKnight, 1)),
        ["BG25_008_G"] = new("EFAD8308852F4190", Reaction: new(ReactionKind.EternalKnight, 2)),
        ["BG25_009"] = new("50F5BDBBA41D8188", Reaction: new(ReactionKind.SummonEternalKnight, 1)),
        ["BG25_009_G"] = new("5A40F88895E12A19", Reaction: new(ReactionKind.SummonEternalKnight, 2)),
        ["BG37_018"] = new("6DDFF28BC73290DD", Reaction: new(ReactionKind.Prototype, 1)),
        ["BG37_018_G"] = new("3C2B1C2A094047BF", Reaction: new(ReactionKind.Prototype, 2)),
        ["BG_TTN_401"] = new("B106D3E288F9BCCC", Reaction: new(ReactionKind.Automaton, 1)),
        ["BG_TTN_401_G"] = new("BA9EDA233796FEEF", Reaction: new(ReactionKind.Automaton, 2)),
        ["BG29_611"] = new("FF7CBC45FBEAC688", OnDeath: new(1, new(1, 1, Tribes: CombatTribes.Mech))),
        ["BG29_611_G"] = new("1102ABD6F3208049", OnDeath: new(1, new(2, 2, Tribes: CombatTribes.Mech))),
        ["BG32_172"] = new("E6208EF1EBFAD857", Reaction: new(ReactionKind.SummonAutomaton, 1)),
        ["BG32_172_G"] = new("2ABAF93D698AF695", Reaction: new(ReactionKind.SummonAutomaton, 2)),
        ["BG37_182"] = new("CA3880F2CECE3944", Reaction: new(ReactionKind.GuardShield, 1)),
        ["BG37_182_G"] = new("FE79849DFA975EA1", Reaction: new(ReactionKind.GuardShield, 2)),
        ["BG37_510"] = new("0EF19B920AE0BA0D", Reaction: new(ReactionKind.AvengeHighestHealth, 1)),
        ["BG37_510_G"] = new("B5C55CAF3C83664E", Reaction: new(ReactionKind.AvengeHighestHealth, 2)),
        ["BGS_078"] = new("A11B6C4F20AB6588", Reaction: new(ReactionKind.RallyDeathrattle, 1)),
        ["TB_BaconUps_135"] = new("E5A2B2C2F6048AF0", Reaction: new(ReactionKind.RallyDeathrattle, 2)),
        ["BGS_071"] = new("EF5BC0D27664AF5D", Reaction: new(ReactionKind.Deflect, 2)),
        ["TB_BaconUps_123"] = new("F15F3A24339801D7", Reaction: new(ReactionKind.Deflect, 4)),
        ["BG26_817"] = new("95DA92140DF3700A", CombatTrait.Cleave),
        ["BG26_817_G"] = new("95DA92140DF3700A", CombatTrait.Cleave),
        ["BG_LOOT_078"] = new("F5A3E30311E5B545", CombatTrait.Cleave),
        ["TB_BaconUps_151"] = new("F5A3E30311E5B545", CombatTrait.Cleave),
        ["BG36_116"] = new("1F81EE2F12786203", OnDeath: new(1, Tentacle), AttackGiftOnDeath: 1),
        ["BG36_116_G"] = new("8FA5A601F0997EEA", OnDeath: new(2, Tentacle), AttackGiftOnDeath: 2),
        ["BG37_051"] = new("5645DD78AF5F9526", OnDeath: new(2, Tentacle), SummonsGainAttack: true),
        ["BG37_051_G"] = new("E9A83C342F6CA187", OnDeath: new(4, Tentacle), SummonsGainAttack: true),
        ["BG25_354"] = new("4444F4305B5FB120", ExtraDeathrattles: 1),
        ["BG25_354_G"] = new("93D88B46624F66FE", ExtraDeathrattles: 2),
        ["BG36_113"] = new("F47AC41FE365C4A2", DeityAttackGift: 2, DeityHealthGift: 1),
        ["BG36_113_G"] = new("2753FB31601D2B1B", DeityAttackGift: 4, DeityHealthGift: 2),
        ["BG37_521"] = new("B30AB95FA646B34F", Reaction: new(ReactionKind.RallyOoze, 1)),
        ["BG37_521_G"] = new("473A1D9499D95ABA", Reaction: new(ReactionKind.RallyOoze, 2)),
        ["BG37_514"] = new("9D81A834E14201E0", Reaction: new(ReactionKind.DeathOoze, 1)),
        ["BG37_514_G"] = new("0EA856C16EF670CF", Reaction: new(ReactionKind.DeathOoze, 2)),
        ["BG37_515"] = new("20AAD364ABEF7755", Reaction: new(ReactionKind.Replicate, 12, 4)),
        ["BG37_515_G"] = new("00F97F8E23CA8C30", Reaction: new(ReactionKind.Replicate, 24, 8)),
        ["BG37_Giant_400"] = new("9FD486D1F6B640AD", Reaction: new(ReactionKind.DragonFlood, 1)),
        ["BG37_Giant_400_G"] = new("3434D9164DC3B16F", Reaction: new(ReactionKind.DragonFlood, 2)),
        ["BG36_109"] = new("F9E53C24632E881B", Reaction: new(ReactionKind.HandDeity, 4, 5)),
        ["BG36_109_G"] = new("AFB12543B7F97F55", Reaction: new(ReactionKind.HandDeity, 8, 10)),
        ["BG25_032"] = new("94FFB2BA7FEB92F1", Reaction: new(ReactionKind.HandPirates, 1)),
        ["BG25_032_G"] = new("545363C07E6C6455", Reaction: new(ReactionKind.HandPirates, 2)),
        ["BG37_Giant_531"] = new("F8C5B3B2A8DEE0AB", Reaction: new(ReactionKind.DeathStats, 1)),
        ["BG37_Giant_531_G"] = new("EF0B017DB789FBE6", Reaction: new(ReactionKind.DeathStats, 2)),
        ["BG37_Giant_528"] = new("3127018095AF6289", ObservedDeathGift: true),
        ["BG37_Giant_528_G"] = new("14DC5168EDF229C0", ObservedDeathGift: true),
        ["BG37_050"] = new("C3954FEE376A002E", Reaction: new(ReactionKind.SummonDeity, 2, 1)),
        ["BG37_050_G"] = new("68B5FE1ACDF17391", Reaction: new(ReactionKind.SummonDeity, 4, 2)),
        ["BG37_054"] = new("5EA71756C74DF2BE", Reaction: new(ReactionKind.AvengeDeity, 7, 7)),
        ["BG37_054_G"] = new("CC46221706FA36AA", Reaction: new(ReactionKind.AvengeDeity, 14, 14)),
        ["BG37_Giant_521"] = new("D91DC53FB4266DE1", Reaction: new(ReactionKind.BuffDeity, 1)),
        ["BG37_Giant_521_G"] = new("84C20397631E8654", Reaction: new(ReactionKind.BuffDeity, 2)),

        ["BG37_Giant_523"] = new("A3EB045918FFFA9B", Reaction: new(ReactionKind.DiscardDuke, 4)),
        ["BG37_Giant_523_G"] = new("B6BCCBA99A0DE317", Reaction: new(ReactionKind.DiscardDuke, 8)),

        // Ces textes influent sur le recrutement ou la persistance des valeurs déjà présentes à l’ouverture.
        ["BG37_512"] = new("55E6194897ADDEBA"),
        ["BG37_512_G"] = new("B73AE97E4A6D9752"),
        ["BG37_Giant_520"] = new("F73B71884D811460"),
        ["BG37_Giant_520_G"] = new("8708B7AA13C0E0DF"),
        ["BG36_110"] = new("0B79E42FC1C05A28"),
        ["BG36_110_G"] = new("F7B830BB7C465AD6"),
        ["BG36_106"] = new("A454859D611C8B46"),
        ["BG36_106_G"] = new("4E078CF489580360"),
        ["BG21_015"] = new("C9C99A9ACCE0A5E3"),
        ["BG21_015_G"] = new("70DF2EA39F14BD70"),
        ["BG26_ICC_901"] = new("DBCBCE30E4DB0C2F"),
        ["BG26_ICC_901_G"] = new("FCAB8C4CEA098017"),
        ["BG37_012"] = new("4AC8EE8609EA9DDC"),
        ["BG37_012_G"] = new("E7B037DFED483EC5"),
        ["BG37_011"] = new("8E7FCB4FA0DC5117"),
        ["BG37_011_G"] = new("5A7634FD3559B039"),
        ["BG36_099"] = new("6793E3BF75DD3490"),
        ["BG36_099_G"] = new("8F2AA56D4FC67FF3"),
        ["BG37_Giant_522"] = new("E9894E9762F90F7C"),
        ["BG37_238"] = new("C90C0A538B32BD30"),
        ["BG37_238_G"] = new("C90C0A538B32BD30"),
        ["BG23_318"] = new("3E2230CD50FE5ABD", Reaction: new(ReactionKind.ExecuteKiller, 1)),
        ["BG23_318_G"] = new("3E2230CD50FE5ABD", Reaction: new(ReactionKind.ExecuteKiller, 1)),
        ["BG20_101"] = new("823140A8A22DFD69", Reaction: new(ReactionKind.RallyHand, 1)),
        ["BG20_101_G"] = new("23A6C8ED9EE4FF10", Reaction: new(ReactionKind.RallyHand, 2)),
        ["BG33_822"] = new("262E6555D3415D73", Reaction: new(ReactionKind.RallyHand, 1)),
        ["BG33_822_G"] = new("4668D4F7DCF9AFB8", Reaction: new(ReactionKind.RallyHand, 2)),
        ["BG32_891"] = new("8D82037D8BFF6F5F", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG32_891_G"] = new("3DC9C6484F63F157", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG33_809"] = new("199004FED34D2C55", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG33_809_G"] = new("0AA46E083CE8AE8D", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG35_432"] = new("599276246B287EFA", Reaction: new(ReactionKind.DeathHand, 1)),
        ["BG35_432_G"] = new("D2F3441465BD8D5F", Reaction: new(ReactionKind.DeathHand, 2)),
        ["BG31_177"] = new("BB7990BFB4C5415C"),
        ["BG31_177_G"] = new("A798689828C58FB3"),
        ["BG36_098"] = new("5B73B6F11BCEEA43"),
        ["BG36_098_G"] = new("2B40359922B7B4D4"),
        ["BG37_052"] = new("6FCCBAC83F8A265D"),
        ["BG37_052_G"] = new("5317D469A56FE4F4"),
        ["BG37_Giant_526"] = new("19D4477EDF4EDBEE"),
        ["BG37_Giant_526_G"] = new("7B83103942489316"),
        ["BG37_019"] = new("C5B9554975942A57", ObservedShieldBuff: true),
        ["BG37_019_G"] = new("2193C738104580B8", ObservedShieldBuff: true),

        ["BG26_867"] = new("FC4DB8825523DFBD", Reaction: new(ReactionKind.GemDeathQuilboars, 3)),
        ["BG26_867_G"] = new("F2C167514EB7E9A7", Reaction: new(ReactionKind.GemDeathQuilboars, 6)),
        ["BG34_Giant_608"] = new("19C29D455D28F3FF", Reaction: new(ReactionKind.GemDeathQuilboars, 3)),
        ["BG34_Giant_608_G"] = new("AE0A1E376052B78F", Reaction: new(ReactionKind.GemDeathQuilboars, 6)),
        ["BG37_034"] = new("7D5591F865B05135", Reaction: new(ReactionKind.GemOnKeyword, 2)),
        ["BG37_034_G"] = new("AB681F2359CDD851", Reaction: new(ReactionKind.GemOnKeyword, 4)),
        ["BG23_017"] = new("67CD907E26F41BB6", Reaction: new(ReactionKind.GemDeathUpgrade, 1, 1),
            Battlecry: new(ReactionKind.GemDeathUpgrade, 1, 1)),
        ["BG23_017_G"] = new("E3095FCFC3229525", Reaction: new(ReactionKind.GemDeathUpgrade, 2, 2),
            Battlecry: new(ReactionKind.GemDeathUpgrade, 2, 2)),
        ["BG26_160"] = new("95400DA47EFF047D", Reaction: new(ReactionKind.GemDeathUpgrade, 1, 0)),
        ["BG26_160_G"] = new("73105A1E7C4EABEA", Reaction: new(ReactionKind.GemDeathUpgrade, 2, 0)),
        ["BG34_Giant_306"] = new("2051C03A824463D4", Reaction: new(ReactionKind.GemDeathUpgrade, 0, 2)),
        ["BG34_Giant_306_G"] = new("59439FCCAA3E4CEC", Reaction: new(ReactionKind.GemDeathUpgrade, 0, 4)),
        ["BG32_432"] = new("6B1AF67B410408D1", Reaction: new(ReactionKind.GemMultiplier, 2)),
        ["BG32_432_G"] = new("4B48169979BA9330", Reaction: new(ReactionKind.GemMultiplier, 3)),
        ["BG32_433"] = new("FF2A4B02B8B13900", Reaction: new(ReactionKind.GemAvengeHealth, 1)),
        ["BG32_433_G"] = new("AD8FC4337BF43526", Reaction: new(ReactionKind.GemAvengeHealth, 2)),
        ["BG32_434"] = new("961FB43416FBE4BF", Reaction: new(ReactionKind.GemDeathAdjacent, 1)),
        ["BG32_434_G"] = new("D1206905BAEF5C26", Reaction: new(ReactionKind.GemDeathAdjacent, 2)),
        ["BG20_104"] = new("301D4C53AF818295", Reaction: new(ReactionKind.GemRallyOthers, 1)),
        ["BG20_104_G"] = new("D0EFFCFBA87DEA11", Reaction: new(ReactionKind.GemRallyOthers, 2)),
        ["BG34_Giant_102"] = new("6515D68A5A434F7C", Reaction: new(ReactionKind.GemRallyOthers, 2)),
        ["BG34_Giant_102_G"] = new("57748726EAA33AC8", Reaction: new(ReactionKind.GemRallyOthers, 4)),
        ["BG33_883"] = new("79FACA507E9D619F", Reaction: new(ReactionKind.GemRallySelf, 4)),
        ["BG33_883_G"] = new("7E2298805EECE9C6", Reaction: new(ReactionKind.GemRallySelf, 8)),
        ["BG33_884"] = new("C47772FCC9445D67", Reaction: new(ReactionKind.GemOnRally, 3)),
        ["BG33_884_G"] = new("F5B2EF55098B574C", Reaction: new(ReactionKind.GemOnRally, 6)),
        ["BG33_885"] = new("661DCF15B1A49FCC", Reaction: new(ReactionKind.GemRallyUpgrade, 1)),
        ["BG33_885_G"] = new("8565BD2511F2EDAA", Reaction: new(ReactionKind.GemRallyUpgrade, 2)),
        ["BG33_886"] = new("FA3FA95D1C408344", Reaction: new(ReactionKind.GemRallySelf, 1)),
        ["BG33_886_G"] = new("30368D1605D8718E", Reaction: new(ReactionKind.GemRallySelf, 2)),
        ["BG35_437"] = new("0E652C2D6824AD1E", Reaction: new(ReactionKind.GemOnDeathrattleDeath, 2)),
        ["BG35_437_G"] = new("5A9C5E1BDBF1B4D7", Reaction: new(ReactionKind.GemOnDeathrattleDeath, 4)),
        ["BG28_583"] = new("92089DA1CA84476E", Reaction: new(ReactionKind.GemRoogug, 1)),
        ["BG28_583_G"] = new("86973BF0BA8842B5", Reaction: new(ReactionKind.GemRoogug, 2)),
        ["BG34_Giant_069"] = new("6EA3DC7A2F5F51E8", Reaction: new(ReactionKind.GemOnDamage, 1)),
        ["BG34_Giant_069_G"] = new("D3C4660077CB509B", Reaction: new(ReactionKind.GemOnDamage, 2)),
        ["BG34_Giant_305"] = new("FB20D5FF66F675B4", Reaction: new(ReactionKind.GemAvengeUpgrade, 1)),
        ["BG34_Giant_305_G"] = new("8DF211F9BC30AA8F", Reaction: new(ReactionKind.GemAvengeUpgrade, 2)),
        ["BG20_102"] = new("85BE5C4FEF777188", Reaction: new(ReactionKind.GemShield, 1)),
        ["BG20_102_G"] = new("8AE7EF2718669A0C", Reaction: new(ReactionKind.GemShield, 1)),
        ["BG20_302"] = new("F4D0FA50D35518E3", Reaction: new(ReactionKind.GemAggem, 1)),
        ["BG20_302_G"] = new("D786063A07118130", Reaction: new(ReactionKind.GemAggem, 2)),
        ["BG34_Giant_104"] = new("A525B9F34807AA40", Reaction: new(ReactionKind.GemTransfer, 1)),
        ["BG34_Giant_104_G"] = new("D7CB295022C414EF", Reaction: new(ReactionKind.GemTransfer, 2)),
        ["BG34_926"] = new("E7399D88C9879BFB", Reaction: new(ReactionKind.QueensCommand, 1)),
        ["BG34_926_G"] = new("6A824CA4DA6D9FF8", Reaction: new(ReactionKind.QueensCommand, 2)),
        ["BG36_241"] = new("15CCF54FFEE98921", Reaction: new(ReactionKind.MightyDragonbreath, 1)),
        ["BG36_241_G"] = new("9F83026DBEA1D88E", Reaction: new(ReactionKind.MightyDragonbreath, 2)),
        ["BG34_921"] = new("D5376EF91EE3BE09", Reaction: new(ReactionKind.ShinyRing, 1)),
        ["BG34_921_G"] = new("72F5814987E81F19", Reaction: new(ReactionKind.ShinyRing, 2)),
        ["BG34_922"] = new("85963D9AB577BA4A", Reaction: new(ReactionKind.RepeatHeroSpell, 1)),
        ["BG34_922_G"] = new("CA9AE5E75404D30D", Reaction: new(ReactionKind.RepeatHeroSpell, 2))
    };

    internal static ImportedBoard Compile(IEnumerable<Observation> observations, Catalog catalog, DeitySpec? deity = null,
        int? hand = null, CombatHandState? handState = null, CombatEffectValues? gems = null)
    {
        var units = new List<string>(7);
        var unknown = new HashSet<string>();
        bool balancePatch = Rule(catalog.Find("BG_TTN_401")) == BalanceEffects["BG_TTN_401"];
        var unknownTiers = new List<int>();
        int verified = 0, omitted = 0;
        foreach (var observation in observations)
        {
            if (observation.Health <= 0) { omitted++; continue; }
            Card? card = catalog.Find(observation.Id);
            var rule = Rule(card);
            bool missingData = (rule is not null && MissingContext(rule, observation, deity, hand, handState, gems)) ||
                MissingAssemblerCount(observation, rule);
            if (rule is not null && !missingData) verified++;
            else if (missingData || HasAdditionalText(card)) unknown.Add(card?.Name ?? observation.Name);
            int tier = observation.Tier > 0 ? observation.Tier : card?.TechLevel ?? 0;
            if (tier is < 1 or > 7) unknownTiers.Add(units.Count);
            var traits = Combat.ParseTraits(observation.Flags) | (rule?.Traits ?? CombatTrait.None);
            var species = CombatTrait.None;
            if (HasType("ABERRATION")) species |= CombatTrait.Aberration;
            if (HasType("PIRATE")) species |= CombatTrait.Pirate;
            if (HasType("UNDEAD")) species |= CombatTrait.Undead;
            if (HasType("QUILBOAR")) species |= CombatTrait.Quilboar;
            if (card?.Mechanics?.Contains("BACON_RALLY") == true) species |= CombatTrait.Rally;
            if (card?.Mechanics?.Contains("DEATHRATTLE") == true) traits |= CombatTrait.Deathrattle;
            traits |= species;
            bool useRebornBase = card is not null && ((traits & (CombatTrait.Reborn | CombatTrait.Undead)) != 0 ||
                rule?.Battlecry?.Kind == ReactionKind.BonusKeywords);
            var nativeTraits = card is not null && (useRebornBase || traits.HasFlag(CombatTrait.Aberration))
                ? (CombatTrait?)(Combat.MetadataTraits(card.Mechanics ?? []) | (rule?.Traits ?? CombatTrait.None) | species)
                : null;
            var dynamicGift = rule?.ObservedDeathGift == true ? observation.EffectValues : null;
            var reaction = rule?.ObservedShieldBuff == true && ObservedStats(observation) is { } shield
                ? new CombatReaction(observation.Id == "BG37_019_G" ? ReactionKind.GoldenHammerShieldLoss : ReactionKind.HammerShieldLoss,
                    shield.Attack, shield.Health) : rule?.Reaction;
            if (reaction is { Kind: ReactionKind.Tormentor } tormentor &&
                observation.EffectValues is { Attack: >= 0 and <= 1000 } counter)
                reaction = tormentor with { Health = counter.Attack };
            if (reaction is { Kind: ReactionKind.MudForager } forager &&
                observation.EffectValues is { Attack: >= 0 } uses && uses.Attack <= forager.Amount)
                reaction = forager with { Health = uses.Attack };
            if (reaction is { Kind: ReactionKind.DiscardClone } cloner &&
                observation.EffectValues is { Attack: >= 0 } copies && copies.Attack <= cloner.Amount)
                reaction = cloner with { Health = copies.Attack };
            if (reaction is { Kind: ReactionKind.RotOoze } rot &&
                observation.EffectValues is { Attack: >= 0 and <= 2 } casts)
                reaction = rot with { Health = casts.Attack };
            if (reaction is { } timewarp && TimewarpCounterKnown(timewarp.Kind, observation.EffectValues))
                reaction = timewarp with { Health = observation.EffectValues!.Attack };
            if (reaction?.Kind == ReactionKind.DeathElementals && ObservedStats(observation) is { } elementals)
                reaction = new(ReactionKind.DeathElementals, elementals.Attack, elementals.Health);
            if (reaction is { Kind: ReactionKind.CryptStalker } stalker &&
                observation.EffectValues is { Attack: >= 0 and <= 15 } mission)
                reaction = stalker with { Health = mission.Attack };
            if (reaction is { Kind: ReactionKind.Leviathan } leviathan &&
                observation.EffectValues is { Attack: <= 1000 } next && next.Attack >= leviathan.Amount)
                reaction = leviathan with { Health = next.Attack };
            if (reaction is { Kind: ReactionKind.Automaton or ReactionKind.Prototype })
                reaction = observation.EffectValues is { Attack: >= 0 and <= 1000 } automata
                    ? reaction with { Health = automata.Attack,
                        Kind = reaction.Kind == ReactionKind.Prototype && automata.Health == 0 ? ReactionKind.SpentPrototype : reaction.Kind }
                    : null;
            if (reaction is { Kind: ReactionKind.DiscardDuke })
                reaction = observation.EffectValues is { Attack: >= 0 and <= 1000 } discards
                    ? reaction with { Health = discards.Attack } : null;
            units.Add(Combat.Format(new(Math.Max(0, observation.Attack), observation.Health, Math.Clamp(tier, 1, 7),
                traits, rule?.ObservedMonkey == true && ObservedStats(observation) is { } monkey
                    ? new Summons(1, new(monkey.Attack, monkey.Health, Tribes: CombatTribes.Beast)) : rule?.OnDeath,
                useRebornBase ? card!.Attack : null, nativeTraits,
                rule?.AttackGiftOnDeath ?? 0, rule?.SummonsGainAttack ?? false, rule?.ExtraDeathrattles ?? 0,
                dynamicGift?.Attack ?? rule?.DeityAttackGift ?? 0, dynamicGift?.Health ?? rule?.DeityHealthGift ?? 0, reaction,
                Math.Clamp(observation.Rituals, 0, 7), ReadTribes(card), observation.AppliedGems, observation.Assemblers,
                useRebornBase && card!.Health > 0 ? card.Health : null,
                observation.MaxHealth > observation.Health ? observation.MaxHealth : null, balancePatch,
                ShieldHits: observation.ShieldHits is > 1 and <= 1000 and int hits ? hits : 1,
                Golden: card is { BattlegroundsNormalDbfId: > 0 } || observation.Id is "BG32_236" or "BG32_236_G",
                Battlecry: rule?.Battlecry)));

            bool HasType(string type) => card?.Race == type || card?.Races?.Contains(type) == true ||
                card?.Race == "ALL" || card?.Races?.Contains("ALL") == true;
        }
        return new(string.Join(Environment.NewLine, units), verified, [.. unknown.Order()], [.. unknownTiers], omitted);
    }

    internal static int CountRecipes(Catalog catalog) => Effects.Keys.Union(BalanceEffects.Keys).Count(id => Rule(catalog.Find(id)) is not null);
    internal static bool HasKnownCombatRules(Card card) => Rule(card) is not null || !HasAdditionalText(card);
    internal static bool HasUnmodelledBattlecry(Card? card) => card is not null && Rule(card)?.Battlecry is null &&
        (card.Mechanics?.Contains("BATTLECRY") == true || card.Rules.Contains("Cri de guerre", StringComparison.OrdinalIgnoreCase));

    internal static bool IsUnmodelled(Observation observation, Catalog catalog, DeitySpec? deity, int? hand,
        CombatHandState? handState = null, CombatEffectValues? gems = null)
    {
        var card = catalog.Find(observation.Id);
        var rule = Rule(card);
        return MissingAssemblerCount(observation, rule) ||
            (rule is not null ? MissingContext(rule, observation, deity, hand, handState, gems) : HasAdditionalText(card));
    }

    private static bool MissingAssemblerCount(Observation observation, CardRule? rule) =>
        (observation.Assemblers is { Normal: > 0 } or { Golden: > 0 } || rule?.Reaction?.Kind == ReactionKind.SummonAutomaton) &&
        observation.Assemblers?.InvokedAutomata is not (>= 0 and <= 1000);

    private static bool MissingContext(CardRule rule, Observation observation, DeitySpec? deity, int? hand,
        CombatHandState? handState, CombatEffectValues? gems) =>
        deity is null && (rule.DeityAttackGift > 0 || rule.ObservedDeathGift || rule.Reaction?.RequiresDeity == true) ||
        hand is null && rule.Reaction?.RequiresHand == true || rule.ObservedDeathGift && observation.EffectValues is null ||
        rule.Reaction is { Kind: ReactionKind.Leviathan } leviathan &&
            (observation.EffectValues is not { Attack: <= 1000 } next || next.Attack < leviathan.Amount) ||
        rule.Reaction is { Kind: ReactionKind.MudForager } forager &&
            (observation.EffectValues is not { Attack: >= 0 } uses || uses.Attack > forager.Amount) ||
        rule.Reaction is { Kind: ReactionKind.DiscardClone } cloner &&
            (observation.EffectValues is not { Attack: >= 0 } copies || copies.Attack > cloner.Amount) ||
        rule.Reaction?.Kind == ReactionKind.RotOoze && observation.EffectValues is not { Attack: >= 0 and <= 2 } ||
        rule.Reaction?.Kind == ReactionKind.DeathElementals && ObservedStats(observation) is null ||
        rule.Reaction is { Kind: ReactionKind.SeaGlass or ReactionKind.PagleReward or ReactionKind.TimewarpBoar } timewarp &&
            !TimewarpCounterKnown(timewarp.Kind, observation.EffectValues) ||
        rule.Reaction?.Kind == ReactionKind.CryptStalker && observation.EffectValues is not { Attack: >= 0 and <= 15 } ||
        rule.Reaction?.Kind == ReactionKind.Tormentor && observation.EffectValues is not { Attack: >= 0 and <= 1000 } ||
        rule.Reaction?.Kind == ReactionKind.Replicate && handState?.CanResolveDiscards != true ||
        rule.Reaction?.RequiresGems == true && gems is null ||
        rule.Reaction?.Kind == ReactionKind.GemTransfer && observation.AppliedGems is null ||
        rule.Reaction?.Kind is ReactionKind.Automaton or ReactionKind.Prototype && observation.EffectValues is null ||
        rule.Reaction?.Kind == ReactionKind.DiscardDuke && observation.Flags.Contains('R') && observation.EffectValues is null ||
        (rule.ObservedShieldBuff || rule.ObservedMonkey) && ObservedStats(observation) is null;

    private static bool TimewarpCounterKnown(ReactionKind kind, CombatEffectValues? values) => kind switch
    {
        ReactionKind.SeaGlass => values is { Attack: >= 0 and <= 2 },
        ReactionKind.PagleReward => values is { Attack: >= 0 and <= 1 },
        ReactionKind.TimewarpBoar => values is { Attack: >= 1 and <= 3 },
        _ => false
    };

    private static CombatEffectValues? ObservedStats(Observation observation) =>
        observation.EffectValues is { Attack: >= 1 and <= 1000, Health: >= 1 and <= 1000 } values ? values : null;

    private static CombatTribes ReadTribes(Card? card)
    {
        var types = CombatTribes.None;
        if (card?.Race is { } primary && Parse(primary, out var tribe)) types |= tribe;
        foreach (var race in card?.Races ?? [])
            if (Parse(race, out tribe)) types |= tribe;
        return types;

        static bool Parse(string name, out CombatTribes tribe) => Enum.TryParse(name, true, out tribe) && Enum.IsDefined(tribe);
    }

    private static CardRule? Rule(Card? card)
    {
        if (card?.Text is not string text ||
            !BalanceEffects.ContainsKey(card.Id) && !Effects.ContainsKey(card.Id)) return null;
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
        if (BalanceEffects.TryGetValue(card.Id, out var balance) && fingerprint == balance.Fingerprint) return balance;
        return Effects.TryGetValue(card.Id, out var rule) && fingerprint == rule.Fingerprint ? rule : null;
    }

    private static bool HasAdditionalText(Card? card)
    {
        if (card is null) return true;
        var rules = Regex.Replace(card.Rules, @"\b(?:Provocation|Bouclier divin|Réincarnation|Venin|Furie des vents|Résilience|Poison|Camouflage)\b",
            "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return rules.Any(char.IsLetterOrDigit);
    }
}
