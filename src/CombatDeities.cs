namespace Vigie;

internal enum DeityKind { CThun, YShaarj, NZoth }

internal sealed record DeitySpec(DeityKind Kind, int Attack, int Health, bool Golden = false, int? Remaining = null)
{
    public string Name => Kind switch { DeityKind.CThun => "C’Thun", DeityKind.YShaarj => "Y’Shaarj", _ => "N’Zoth" };
    public int Required => Kind == DeityKind.NZoth ? 3 : 4;
    public string Stats => $"{Attack}/{Health}";
    public string Input => $"{Name} {Stats}" + (Golden ? " dorée" : "");

    public static bool IsCard(string id) => id is "BGFYM_000" or "BGFYM_000_G" or "BGFYM_011" or "BGFYM_011_G"
        or "BGFYM_009" or "BGFYM_009_G";

    public static DeitySpec? Observed(int? dbf, int? required, int? attack, int? health)
    {
        DeityKind? kind = dbf switch
        {
            130610 or 134633 => DeityKind.CThun,
            132532 or 134634 => DeityKind.YShaarj,
            132510 or 135991 => DeityKind.NZoth,
            _ => null
        };
        if (kind is null || attack is not >= 0 || health is not > 0) return null;
        var deity = new DeitySpec(kind.Value, attack.Value, health.Value, dbf is 134633 or 134634 or 135991);
        return required == deity.Required ? deity : null;
    }

    public static DeitySpec? Parse(string text)
    {
        var words = text.Replace('’', '\'').Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return null;
        DeityKind? kind = words[0].Replace("'", "").ToUpperInvariant() switch
        {
            "CTHUN" => DeityKind.CThun,
            "YSHAARJ" => DeityKind.YShaarj,
            "NZOTH" => DeityKind.NZoth,
            _ => null
        };
        if (kind is not null && words.Length is 2 or 3)
        {
            var pair = words[1].Split('/');
            bool golden = words.Length == 3 && Catalog.SearchKey(words[2]) == "DOREE";
            if (pair.Length == 2 && int.TryParse(pair[0], out int atk) && atk >= 0 &&
                int.TryParse(pair[1], out int hp) && hp > 0 && (words.Length == 2 || golden))
                return new(kind.Value, atk, hp, golden);
        }
        throw new FormatException("Saisissez par exemple C’Thun 3/5, Y’Shaarj 2/2 dorée ou N’Zoth 1/1.");
    }
}

internal static partial class Combat
{
    private sealed class DeityState(DeitySpec spec)
    {
        private readonly List<Fighter> fallen = new(4);
        private Unit? awakened;
        private int remaining = spec.Remaining is > 0 && spec.Remaining < spec.Required ? spec.Remaining.Value : spec.Required;
        private int attack = spec.Attack;
        private int health = spec.Health;
        private bool resting = true;
        public int Attack => attack;
        public int Health => health;

        public void Gift(int atk, int hp)
        {
            attack = (int)Math.Min(int.MaxValue, (long)attack + atk);
            health = (int)Math.Min(int.MaxValue, (long)health + hp);
            if (awakened is { Health: > 0 } active)
            {
                active.GainAttack(atk);
                active.GainHealth(hp);
            }
        }

        public Unit? ResolveDeath(Unit dead, List<Unit> result, int position, ref int space, int repeats, Action<Unit> summoned)
        {
            if (ReferenceEquals(dead, awakened))
            {
                awakened = null;
                if (spec.Kind == DeityKind.NZoth)
                {
                    resting = true;
                    remaining = spec.Required;
                }
                else if (spec.Kind == DeityKind.YShaarj)
                {
                    for (int repeat = 0; repeat < repeats && space > 0; repeat++)
                    {
                        foreach (var template in fallen)
                        {
                            if (space == 0) break;
                            var recalled = new Unit(template);
                            result.Add(recalled);
                            summoned(recalled);
                            space--;
                        }
                    }
                }
                return null;
            }
            if (!dead.Has(CombatTrait.Aberration)) return null;
            if (spec.Kind == DeityKind.YShaarj && fallen.Count < (spec.Golden ? 4 : 2))
                fallen.Add(dead.Template with { Attack = dead.Attack, Health = dead.MaxHealth,
                    Traits = dead.Template.NativeTraits ?? dead.Template.Traits,
                    MaxHealth = null, AppliedGems = null, Rituals = 0, Assemblers = null });
            if (!resting || --remaining > 0 || space == 0) return null;
            resting = false;
            var traits = CombatTrait.Aberration | (spec.Kind == DeityKind.NZoth ? CombatTrait.Taunt : CombatTrait.None);
            awakened = new(new(attack, health, Traits: traits));
            result.Insert(spec.Kind == DeityKind.NZoth ? result.Count : position, awakened);
            summoned(awakened);
            space--;
            return spec.Kind == DeityKind.CThun ? awakened : null;
        }

        public void Spread(Unit source, IReadOnlyList<Unit> board, Random random, Action<Unit, int, int> buff)
        {
            int allies = board.Count - 1;
            if (allies <= 0) return;
            long totalAttack = (long)source.Attack * (spec.Golden ? 2 : 1);
            long totalHealth = (long)source.MaxHealth * (spec.Golden ? 2 : 1);
            int attackOffset = totalAttack % allies == 0 ? 0 : random.Next(allies);
            int healthOffset = totalHealth % allies == 0 ? 0 : random.Next(allies);
            int position = 0;
            foreach (var ally in board)
            {
                if (ReferenceEquals(source, ally)) continue;
                buff(ally, Share(totalAttack, attackOffset), Share(totalHealth, healthOffset));
                position++;
            }

            int Share(long total, int offset) =>
                (int)Math.Min(int.MaxValue, total / allies + ((position + offset) % allies < total % allies ? 1 : 0));
        }
    }
}
