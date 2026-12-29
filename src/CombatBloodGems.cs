namespace Vigie;

[Flags]
internal enum CombatTribes
{
    None = 0, Beast = 1, Demon = 2, Dragon = 4, Elemental = 8, Mech = 16, Murloc = 32, Naga = 64,
    Pirate = 128, Quilboar = 256, Undead = 512, Aberration = 1024, All = 2047
}

internal sealed record BloodEarring(int Threshold, int GemCount, int? Remaining)
{
    internal bool CountdownKnown => Remaining is > 0 && Remaining <= Threshold;
}

internal sealed record GemTrinkets(int Jars = 0, int DiscardPortraits = 0, int Basins = 0, int GolemStickers = 0,
    bool StartEffectsApplied = true, BloodEarring[]? Earrings = null)
{
    internal bool PlaysGems => Jars > 0 || DiscardPortraits > 0 || Basins > 0 && !StartEffectsApplied ||
        Earrings?.Any(earring => earring.CountdownKnown) == true;
    internal bool EarringCountdownUnknown => Earrings?.Any(earring => !earring.CountdownKnown) == true;
}

internal sealed record CombatBloodGems(CombatEffectValues? Friendly, CombatEffectValues? Enemy,
    GemTrinkets? FriendlyTrinkets = null, GemTrinkets? EnemyTrinkets = null);

internal static partial class Combat
{
    private static bool HasDeathrattle(Fighter unit) => unit.Traits.HasFlag(CombatTrait.Deathrattle) ||
        unit.OnDeath is not null || unit.Rituals > 0 ||
        unit.AttackGiftOnDeath > 0 || unit.DeityAttackGift > 0 || unit.DeityHealthGift > 0 ||
        unit.Assemblers is { Normal: > 0 } or { Golden: > 0 } || unit.Reaction?.Kind is
        ReactionKind.DeathHand or ReactionKind.DeathStats or ReactionKind.DeathAttack or ReactionKind.DeathOoze or ReactionKind.Replicate or
        ReactionKind.DragonFlood or ReactionKind.ScarletSkull or ReactionKind.Mummify or ReactionKind.UndeadCreation or
        ReactionKind.DeathDamageAllies or ReactionKind.SummonEternalKnight or ReactionKind.ExecuteKiller or
        ReactionKind.GemDeathQuilboars or ReactionKind.GemDeathAdjacent or ReactionKind.GemDeathUpgrade or ReactionKind.GemTransfer or
        ReactionKind.QueensCommand or ReactionKind.SummonAutomaton or ReactionKind.Goldrinn or ReactionKind.SewerLord or
        ReactionKind.UndeadAttackOnDeath or ReactionKind.HandDeathRandom or ReactionKind.HandDeathMurloc or ReactionKind.HandDeathShield or
        ReactionKind.DeathBlessing or ReactionKind.DeathTide or ReactionKind.RallyDeathHand or ReactionKind.DeathElementals;

    private sealed partial class Reactions
    {
        private int gemAttack = gems?.Attack ?? 0;
        private int gemHealth = gems?.Health ?? 0;
        private int pendingJars = gemTrinkets?.Jars ?? 0;
        private readonly (BloodEarring Rule, int Remaining)[] earrings = gemTrinkets?.Earrings?
            .Where(earring => earring.CountdownKnown).Select(earring => (earring, earring.Remaining!.Value)).ToArray() ?? [];
        private int gemDepth, gemBudget;
        public bool GemChainComplete { get; private set; } = true;

        public void StartGemTrinkets(List<Unit> allies)
        {
            if (gemTrinkets is { Basins: > 0, StartEffectsApplied: false } trinkets)
                PlayGemsOnAll(3 * trinkets.Basins, allies);
        }

        public void GemTrinketsAfterAttack(Unit attacker, List<Unit> allies)
        {
            if (pendingJars <= 0 || !attacker.Has(CombatTrait.Quilboar)) return;
            int count = pendingJars;
            pendingJars = 0;
            PlayGemsOnAll(count, allies, quilboarsOnly: true);
        }

        public void GemTrinketsAfterDiscard(IEnumerable<Unit> allies)
        {
            if (gemTrinkets?.DiscardPortraits is > 0 and var portraits) PlayGemsOnAll(portraits, allies.ToArray());
        }

        public int GolemsFor(Unit dead) => dead.Has(CombatTrait.Quilboar) && dead.GemHealth > 0 ? gemTrinkets?.GolemStickers ?? 0 : 0;

        private void HeroSpellCompleted(IReadOnlyList<Unit> allies)
        {
            for (int i = 0; i < earrings.Length; i++)
            {
                ref var earring = ref earrings[i];
                if (--earring.Remaining > 0) continue;
                earring.Remaining = earring.Rule.Threshold;
                PlayGemsOnAll(earring.Rule.GemCount, allies);
            }
        }

        public void UpgradeGems(int attack, int health)
        {
            if (gems is null) return;
            gemAttack += attack;
            gemHealth += health;
        }

        public void OnBloodGemDamage(Unit unit)
        {
            if (unit.Template.Reaction is not { Kind: ReactionKind.GemOnDamage } effect || unit.GemDamageTriggers >= 3) return;
            unit.GemDamageTriggers++;
            UpgradeGems(effect.Amount, 0);
        }

        public void RallyGems(Unit attacker, List<Unit> allies)
        {
            switch (attacker.Template.Reaction)
            {
                case { Kind: ReactionKind.GemRallySelf } self: PlayGems(attacker, self.Amount, allies); break;
                case { Kind: ReactionKind.GemRallyOthers } others:
                    PlayGemsOnAll(others.Amount, allies, except: attacker);
                    break;
                case { Kind: ReactionKind.GemRallyUpgrade } upgrade: UpgradeGems(upgrade.Amount, upgrade.Amount); break;
            }
            if (!attacker.Has(CombatTrait.Rally)) return;
            foreach (var ally in allies)
                if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.GemOnRally } effect)
                    PlayGemsOnAll(effect.Amount, allies);
        }

        public void GrantKeyword(Unit target, CombatTrait trait, IReadOnlyList<Unit> allies)
        {
            if (target.Has(trait)) return;
            target.Effects |= trait;
            if (trait == CombatTrait.Shield) target.ShieldHits = 1;
            foreach (var ally in allies)
            {
                if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.KeywordDjinn } djinn)
                    for (int i = 0; i < djinn.Amount; i++) Buff(ally, 3, 4);
                if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.GemOnKeyword or ReactionKind.GemOnKeywordOthers } effect)
                    PlayGemsOnAll(effect.Amount, allies, except: effect.Kind == ReactionKind.GemOnKeywordOthers ? ally : null);
            }
        }

        public void PlayGemsOnAll(int count, IReadOnlyList<Unit> allies, bool quilboarsOnly = false, Unit? except = null)
        {
            if (gems is null) return;
            foreach (var ally in allies)
                if (ally != except && (!quilboarsOnly || ally.Has(CombatTrait.Quilboar))) PlayGems(ally, count, allies);
        }

        public void PlayGems(Unit target, int count, IReadOnlyList<Unit> allies)
        {
            if (gems is null || target.Health <= 0 || !GemChainComplete) return;
            if (gemDepth == 0) gemBudget = 128;
            if (--gemBudget < 0) { GemChainComplete = false; return; }
            gemDepth++;
            try { ApplyGems(target, count, allies); }
            finally { gemDepth--; }
        }

        private void ApplyGems(Unit target, int count, IReadOnlyList<Unit> allies)
        {
            int multiplier = 1;
            foreach (var ally in allies)
                if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.GemMultiplier } effect)
                    multiplier = Math.Max(multiplier, effect.Amount);
            AddGemStats(target, Scale(gemAttack, multiplier * count), Scale(gemHealth, multiplier * count));
            if (target.Template.Reaction?.Kind == ReactionKind.GemShield)
                GrantKeyword(target, CombatTrait.Shield, allies);
            if (target.Template.Reaction is { Kind: ReactionKind.GemAggem } aggem)
            {
                for (int i = 0; i < count && GemChainComplete; i++)
                    foreach (var ally in OnePerTribe(allies)) PlayGems(ally, aggem.Amount, allies);
            }
            if (target.Template.Reaction is not { Kind: ReactionKind.GemRoogug } roogug) return;
            var targets = allies.Where(ally => ally.Health > 0 && ally.Template.Reaction?.Kind != ReactionKind.GemRoogug).ToArray();
            if (targets.Length == 0) return;
            for (int i = 0; i < count; i++)
                PlayGems(targets[targets.Length == 1 ? 0 : random.Next(targets.Length)], roogug.Amount, allies);
        }

        public void TransferGems(Unit source, int factor, IEnumerable<Unit> allies)
        {
            if (source.GemAttack == 0 && source.GemHealth == 0) return;
            var targets = allies.Where(ally => ally.Health > 0 && ally.Has(CombatTrait.Quilboar)).ToArray();
            if (targets.Length > 2) random.Shuffle(targets);
            foreach (var target in targets.Take(2)) AddGemStats(target, Scale(source.GemAttack, factor), Scale(source.GemHealth, factor));
        }

        private void AddGemStats(Unit target, int attack, int health)
        {
            target.GemAttack = (int)Math.Min(int.MaxValue, (long)target.GemAttack + attack);
            target.GemHealth = (int)Math.Min(int.MaxValue, (long)target.GemHealth + health);
            Buff(target, attack, health);
        }

        private IEnumerable<Unit> OnePerTribe(IReadOnlyList<Unit> allies)
        {
            var candidates = allies.Where(ally => ally.Health > 0 && ally.Template.Reaction?.Kind != ReactionKind.GemAggem &&
                ally.Tribes != CombatTribes.None).ToArray();
            random.Shuffle(candidates);
            var assigned = new Unit?[11];
            foreach (var candidate in candidates)
            {
                int visited = 0;
                Assign(candidate, ref visited);
            }
            return assigned.OfType<Unit>();

            bool Assign(Unit candidate, ref int visited)
            {
                for (int tribe = 0; tribe < assigned.Length; tribe++)
                {
                    int bit = 1 << tribe;
                    if (((int)candidate.Tribes & bit) == 0 || (visited & bit) != 0) continue;
                    visited |= bit;
                    if (assigned[tribe] is { } previous && !Assign(previous, ref visited)) continue;
                    assigned[tribe] = candidate;
                    return true;
                }
                return false;
            }
        }
    }
}
