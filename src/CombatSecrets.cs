namespace Vigie;

internal sealed record CombatSecrets(string[] Friendly, string[] Enemy)
{
    internal const string VenomTrap = "TB_Bacon_Secrets_01";
    internal const string ImprovedVenomTrap = "TB_Bacon_Secrets_01b";
    internal const string SnakeTrap = "TB_Bacon_Secrets_02";
    internal const string Matrix = "TB_Bacon_Secrets_07";
    internal const string PackTactics = "TB_Bacon_Secrets_15";

    internal static bool Supports(string card) => card is Matrix or PackTactics or VenomTrap or ImprovedVenomTrap or SnakeTrap;
}

internal static partial class Combat
{
    private sealed partial class Reactions
    {
        private readonly List<string> pendingSecrets = secrets is null ? [] : [.. secrets];

        public void DefendingSecrets(Unit defender, List<Unit> allies, int index, ref int cursor)
        {
            for (int i = 0; i < pendingSecrets.Count;)
            {
                switch (pendingSecrets[i])
                {
                    // A full board leaves the trap armed until another attack frees a slot.
                    case CombatSecrets.VenomTrap or CombatSecrets.ImprovedVenomTrap when allies.Count < 7:
                        var reborn = pendingSecrets[i] == CombatSecrets.ImprovedVenomTrap ? CombatTrait.Reborn : CombatTrait.None;
                        Spawn(new(2, 3, Traits: CombatTrait.Poison | reborn, NativeTraits: CombatTrait.Poison,
                            Tribes: CombatTribes.Beast));
                        break;
                    case CombatSecrets.SnakeTrap when allies.Count < 7:
                        for (int n = 0; n < 3 && allies.Count < 7; n++)
                            Spawn(new(1, 1, Tribes: CombatTribes.Beast));
                        break;
                    case CombatSecrets.Matrix when !defender.Has(CombatTrait.Shield):
                        GrantKeyword(defender, CombatTrait.Shield, allies);
                        break;
                    case CombatSecrets.PackTactics when allies.Count < 7:
                        var copy = new Unit(defender.Template with
                        {
                            Attack = 3, Health = 3, MaxHealth = null, Traits = defender.Effects,
                            AppliedGems = null, ShieldHits = Math.Max(1, defender.ShieldHits)
                        }) { PrototypeUsed = defender.PrototypeUsed };
                        allies.Insert(index + 1, copy);
                        if (cursor > index) cursor++;
                        Summoned(copy, allies);
                        break;
                    default:
                        i++;
                        continue;
                }
                pendingSecrets.RemoveAt(i);
            }

            void Spawn(Fighter token)
            {
                var summon = new Unit(token);
                allies.Add(summon);
                Summoned(summon, allies);
            }
        }
    }
}
