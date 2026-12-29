namespace Vigie;

internal static partial class Combat
{
    private sealed record CreationBase(Fighter Unit, bool ExcludeRebornAndPoison = false);

    private static readonly Fighter EternalKnight = new(4, 2, 2, CombatTrait.Undead, Reaction: new(ReactionKind.EternalKnight, 1));

    // Stat lines and eligible halves from the public 37.2 card metadata. All rolls include both halves.
    private static readonly CreationBase[] CreationBases =
    [
        new(new(2, 3, Reaction: new(ReactionKind.GainOnReborn, 2, 3))), // Jelly Belly
        new(new(6, 1, Reaction: new(ReactionKind.RelentlessSentry, 1))), // Relentless Sentry
        new(new(8, 1, Traits: CombatTrait.Reborn, Reaction: new(ReactionKind.SummonEternalKnight, 1)), true), // Eternal Summoner
        new(new(2, 1, OnDeath: new(1, new(2, 1, Traits: CombatTrait.Undead | CombatTrait.Reborn)))), // Handless Forsaken
        new(new(4, 5, Reaction: new(ReactionKind.GainOnFriendlyDeath, 1, 2))), // Hungering Abomination
        new(new(3, 4, Traits: CombatTrait.Aberration | CombatTrait.Pirate, Tribes: CombatTribes.All)), // Nightmare Amalgam
        new(new(0, 2, OnDeath: new(1, new(3, 3, Traits: CombatTrait.Undead)))), // Foul Egg
        new(new(2, 1, Reaction: new(ReactionKind.ScarletSkull, 2, 1))), // Wailing Banshee
        new(new(1, 2, Reaction: new(ReactionKind.ArmsDealer, 1))),
        new(new(1, 2)), // Skeletal Sidekick
        new(new(5, 5, Reaction: new(ReactionKind.DestroyAfterAttack, 1))), // Incorporeal Corporal
        new(new(1, 1, AttackGiftOnDeath: 1)), // Lost Spirit
        new(new(2, 7, Reaction: new(ReactionKind.GainOnFriendlyAttack, 1))), // Festeroot Hulk
        new(new(5, 4, Reaction: new(ReactionKind.DeathHand, 1))), // Tomb Pillager
        new(new(3, 3, Reaction: new(ReactionKind.GainOnAnyDeath, 1))), // Flesheating Ghoul
        new(new(2, 2, Reaction: new(ReactionKind.DeathHand, 1))), // Gilded Gargoyle
        new(new(5, 5, Reaction: new(ReactionKind.DeathHand, 2))), // Bone Baron
        new(new(6, 5, Reaction: new(ReactionKind.DeathHand, 1))), // Bone Drake
        new(new(5, 6, Reaction: new(ReactionKind.DeathDamageAllies, 5))) // Ticking Abomination
    ];

    private static readonly Fighter[] CreationAdditions =
    [
        new(7, 5, Traits: CombatTrait.Stealth), new(2, 1, Traits: CombatTrait.Reborn | CombatTrait.Taunt),
        new(9, 9, Traits: CombatTrait.Shield | CombatTrait.Reborn), new(3, 4), new(1, 5),
        new(2, 2, Traits: CombatTrait.Stealth), new(5, 4), new(5, 1, Traits: CombatTrait.Stealth), new(2, 4),
        new(2, 5, Traits: CombatTrait.Reborn | CombatTrait.Taunt), new(2, 5, Traits: CombatTrait.Poison),
        new(2, 1), new(3, 2, Traits: CombatTrait.Reborn), new(2, 1), new(11, 11), new(7, 5, Traits: CombatTrait.Stealth)
    ];

    private static readonly Fighter[] RestrictedAdditions = CreationAdditions.Where(half =>
        (half.Traits & (CombatTrait.Reborn | CombatTrait.Poison)) == 0).ToArray();

    private static Fighter RollCreation(Random random)
    {
        var first = CreationBases[random.Next(CreationBases.Length)];
        var additions = first.ExcludeRebornAndPoison ? RestrictedAdditions : CreationAdditions;
        var second = additions[random.Next(additions.Length)];
        int attack = first.Unit.Attack + second.Attack;
        var traits = first.Unit.Traits | second.Traits | CombatTrait.Undead;
        return first.Unit with
        {
            Attack = attack, Health = first.Unit.Health + second.Health, Tier = 3, Traits = traits,
            RebornAttack = attack, NativeTraits = traits
        };
    }
}
