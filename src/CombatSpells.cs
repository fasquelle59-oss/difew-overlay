namespace Vigie;

internal static partial class Combat
{
    private sealed partial class Reactions
    {
        public void CastShiftingTide(Unit target, IReadOnlyList<Unit> allies)
        {
            int repeats = 1 + allies.Sum(unit => unit.Health > 0 &&
                unit.Template.Reaction is { Kind: ReactionKind.RepeatHeroSpell } aura ? aura.Amount : 0);
            for (int cast = 0; cast < repeats && target.Health > 0; cast++)
            {
                int applications = target.Tribes.HasFlag(CombatTribes.Naga) ? 4 : 2;
                Buff(target, applications * (1 + spellAttack), applications * (1 + spellHealth));
                if (target.RotRemaining > 0 && target.Template.Reaction is { Kind: ReactionKind.RotOoze } rot)
                {
                    target.RotRemaining--;
                    AddCards(rot.Amount, allies, CombatHandCard.Ooze);
                }
                HeroSpellCompleted(allies);
            }
        }

        public void AttackSpells(Unit attacker, IReadOnlyList<Unit> allies)
        {
            foreach (var ally in allies)
                if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.ShinyRing } ring)
                    CastHeroCombatSpell(ring, allies);

            if (attacker.Template.Reaction is { Kind: ReactionKind.QueensCommand or ReactionKind.MightyDragonbreath } rally)
                CastHeroCombatSpell(rally, allies);
        }

        public void CastHeroCombatSpell(CombatReaction spell, IReadOnlyList<Unit> allies)
        {
            int repeats = 1 + allies.Sum(unit => unit.Health > 0 &&
                unit.Template.Reaction is { Kind: ReactionKind.RepeatHeroSpell } aura ? aura.Amount : 0);
            for (int cast = 0; cast < spell.Amount * repeats; cast++)
            {
                if (spell.Kind is ReactionKind.DeathBlessing or ReactionKind.AvengeBlessing)
                {
                    StrengthenBeasts(2 + spellAttack, 2 + spellHealth, allies);
                    HeroSpellCompleted(allies);
                    continue;
                }
                foreach (var ally in allies)
                {
                    if (ally.Health <= 0) continue;
                    switch (spell.Kind)
                    {
                        case ReactionKind.QueensCommand:
                            int bonus = ally.Tribes.HasFlag(CombatTribes.Naga) ? 4 : 2;
                            Buff(ally, bonus + spellAttack, bonus + spellHealth);
                            break;
                        case ReactionKind.MightyDragonbreath:
                            int applications = 1 + (ally.Tribes.HasFlag(CombatTribes.Dragon) ? 1 : 0) +
                                (ally.Has(CombatTrait.Shield) ? 1 : 0);
                            Buff(ally, (3 + spellAttack) * applications, (2 + spellHealth) * applications);
                            break;
                        case ReactionKind.ShinyRing:
                            Buff(ally, 1 + spellAttack, 1 + spellHealth);
                            break;
                    }
                }
                HeroSpellCompleted(allies);
            }
        }
    }
}
