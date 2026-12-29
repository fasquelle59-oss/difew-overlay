using System.Globalization;
using System.Text.RegularExpressions;

namespace Vigie;

[Flags]
internal enum CombatTrait
{
    None = 0, Taunt = 1, Shield = 2, Reborn = 4, Venom = 8, Windfury = 16,
    Cleave = 32, Resilient = 64, Poison = 128, Stealth = 256, Aberration = 512, Pirate = 1024, Undead = 2048,
    Quilboar = 4096, Rally = 8192, Deathrattle = 16384
}

internal sealed record Summons(int Count, Fighter Token);
internal sealed record CombatAssemblers(int Normal, int Golden, int? InvokedAutomata = null, int? PriorTurn = null);
internal sealed record Fighter(int Attack, int Health, int Tier = 1, CombatTrait Traits = CombatTrait.None,
    Summons? OnDeath = null, int? RebornAttack = null, CombatTrait? NativeTraits = null,
    int AttackGiftOnDeath = 0, bool SummonsGainAttack = false, int ExtraDeathrattles = 0,
    int DeityAttackGift = 0, int DeityHealthGift = 0, CombatReaction? Reaction = null, int Rituals = 0,
    CombatTribes Tribes = CombatTribes.None, CombatEffectValues? AppliedGems = null, CombatAssemblers? Assemblers = null,
    int? RebornHealth = null, int? MaxHealth = null, bool Balance3722 = false, bool DamageTierUnknown = false,
    int ShieldHits = 1, bool Golden = false, CombatReaction? Battlecry = null);

internal enum CombatHandCard { Unknown, Other, Ooze, Protected, GoldrinnBlessing }
internal sealed record CombatHandState(CombatHandCard[] Cards, int? OozeDiscards)
{
    public bool CanResolveDiscards => OozeDiscards is >= 0 and <= 10000 && !Cards.Contains(CombatHandCard.Unknown);
}
internal sealed record VisibleCombatHand(Observation[] Minions, int Slots, bool Complete);
internal sealed record CombatHands(int? Friendly, int? Enemy, CombatHandState? FriendlyState = null,
    Fighter?[]? FriendlyMinions = null, Fighter?[]? EnemyMinions = null,
    bool FriendlyStartApplied = false, bool EnemyStartApplied = false, CombatHandState? EnemyState = null,
    bool EnemyOpeningDamagePending = false);
internal sealed record CombatUndeadBonuses(int Friendly, int Enemy, int FriendlyKnightDeaths = 0, int EnemyKnightDeaths = 0);
internal sealed record CombatBeastBonuses(CombatEffectValues? Friendly, CombatEffectValues? Enemy,
    CombatEffectValues? FriendlySpells = null, CombatEffectValues? EnemySpells = null);
internal sealed record CombatTentacles(int? Friendly, int? Enemy);
internal sealed record CombatDamageLevels(int? Friendly, int? Enemy);
internal readonly record struct DamageRange(int Low, int High)
{
    internal static DamageRange? Include(DamageRange? current, DamageRange? next) =>
        current is { } a && next is { } b ? new(Math.Min(a.Low, b.Low), Math.Max(a.High, b.High)) : current ?? next;
}

internal sealed record Odds(int Wins, int Draws, int Losses, double DamageFor, double DamageAgainst,
    IReadOnlyDictionary<int, int> Distribution, int Unresolved = 0, DamageRange? PartialInflicted = null,
    DamageRange? PartialReceived = null)
{
    public int Resolved => Wins + Draws + Losses;
    public int Attempts => Resolved + Unresolved;

    internal (int Low, int High, double Coverage)? DamageBand(bool incoming)
    {
        var values = Distribution.Where(item => (incoming ? item.Key < 0 : item.Key > 0) && item.Value > 0)
            .Select(item => (Damage: Math.Abs(item.Key), Count: item.Value)).OrderBy(item => item.Damage).ToArray();
        if (values.Length == 0) return null;
        int low = 0, high = 0, bestCount = 0;
        for (int first = 0, end = 0, count = 0; first < values.Length; first++)
        {
            while (end < values.Length && values[end].Damage - values[first].Damage <= 3)
                count += values[end++].Count;
            if (count > bestCount)
            {
                low = values[first].Damage;
                high = values[end - 1].Damage;
                bestCount = count;
            }
            count -= values[first].Count;
        }
        return (low, high, bestCount / (double)values.Sum(item => item.Count));
    }

    public string? LethalRisk(int? lifeWithArmor, int? cap)
    {
        if (lifeWithArmor is not > 0) return null;
        int lethal = Distribution.Where(x => x.Key <= -lifeWithArmor.Value).Sum(x => x.Value);
        double lower = lethal / (double)Attempts;
        double upper = (lethal + Unresolved) / (double)Attempts;
        return cap switch
        {
            null => $"au plus {upper:P1} avec les dégâts bruts",
            int limit when limit > 0 && limit < lifeWithArmor.Value => "0 % avec ce plafond",
            _ when Unresolved > 0 => $"de {lower:P1} à {upper:P1}",
            _ => lower.ToString("P1")
        };
    }
}

internal sealed record PositionCheck(int Left, int Right, int Baseline, int Candidate, int Trials);
internal sealed record FirstExchange(bool Friendly, int AttackerIndex, int DefenderIndex)
{
    public bool Fits(int friendlyCount, int enemyCount) =>
        AttackerIndex >= 0 && AttackerIndex < (Friendly ? friendlyCount : enemyCount) &&
        DefenderIndex >= 0 && DefenderIndex < (Friendly ? enemyCount : friendlyCount);
}

internal static partial class Combat
{
    internal const string Syntax = "Une ligne par serviteur, de gauche à droite. Ex. 8/12 4 P B. " +
        "P provocation · B bouclier · R réincarnation · V venin · F furie des vents · C dégâts adjacents · D résilience · T poison · S camouflage · " +
        "Q aberration · U pirate · M mort-vivant · H huran · Y ralliement · O râle d’agonie.";
    internal const string EffectSyntax = "Options après les mots-clés : I=2x0/1+P invoque deux 0/1 avec provocation. " +
        "A=4 fixe l’attaque de réincarnation et K=P les mots-clés d’origine. K=- indique aucun mot-clé. " +
        "B=1 donne +1 ATQ aux alliés à la mort, J transmet l’ATQ aux invocations, X=1 ajoute un déclenchement aux râles d’agonie alliés. " +
        "G=2/1 donne +2/+1 à la Divinité et L=1 ajoute un Rituel impie.";

    private static readonly (char Code, CombatTrait Trait, string MetadataTag)[] TraitMap =
    [
        ('P', CombatTrait.Taunt, "TAUNT"), ('B', CombatTrait.Shield, "DIVINE_SHIELD"),
        ('R', CombatTrait.Reborn, "REBORN"), ('V', CombatTrait.Venom, "VENOMOUS"),
        ('F', CombatTrait.Windfury, "WINDFURY"), ('C', CombatTrait.Cleave, "CLEAVE"),
        ('D', CombatTrait.Resilient, "KEYWORD_RESILIENT"), ('T', CombatTrait.Poison, "POISONOUS"),
        ('S', CombatTrait.Stealth, "STEALTH"), ('Q', CombatTrait.Aberration, "ABERRATION"), ('U', CombatTrait.Pirate, "PIRATE"),
        ('M', CombatTrait.Undead, "UNDEAD"), ('H', CombatTrait.Quilboar, "QUILBOAR"), ('Y', CombatTrait.Rally, "BACON_RALLY"),
        ('O', CombatTrait.Deathrattle, "DEATHRATTLE")
    ];

    [GeneratedRegex(@"^(\d+)\s*/\s*(\d+)(?:\s+([1-7]))?(?:\s+([PBRVFCDTSQUMHYO ]+))?(?:\s+I=([1-7])X(\d+)/(\d+)(?:\+([PBRVFCDTSQUMHYO]+))?(?::(\d+))?)?(?:\s+A=(\d+))?(?:\s+K=([PBRVFCDTSQUMHYO]+|-))?(?:\s+B=([12]))?(?:\s+(J))?(?:\s+X=([12]))?(?:\s+G=(\d+)/(\d+))?(?:\s+E=([A-Z-]+/\d+(?:/\d+)?))?(?:\s+L=([1-7]))?(?:\s+N=(\d+))?(?:\s+W=(\d+)/(\d+))?(?:\s+Q=([0-7])/([0-7])/(\d{1,4}))?(?:\s+H=(\d+))?(?:\s+M=(\d+))?(?:\s+S=(\d{1,4}))?(?:\s+(Z))?(?:\s+C=([1-4]|[A-Z-]+/\d+(?:/\d+)?))?$", RegexOptions.CultureInvariant)]
    private static partial Regex FighterInput();

    public static Fighter[] Parse(string input)
    {
        var units = new List<Fighter>(7);
        foreach (var line in input.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (units.Count == 7) throw new FormatException("Chaque plateau peut contenir jusqu’à sept serviteurs.");
            bool balance = line.EndsWith(" @37.2.2", StringComparison.Ordinal);
            var m = FighterInput().Match((balance ? line[..^8] : line).ToUpperInvariant());
            if (!m.Success) throw new FormatException($"Ligne invalide : {line}");
            int Read(int n, int min = 0, int fallback = 0)
            {
                if (!m.Groups[n].Success) return fallback;
                if (int.TryParse(m.Groups[n].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int x) && x >= min)
                    return x;
                throw new FormatException($"Valeur invalide : {line}");
            }
            var traits = ParseTraits(m.Groups[4].Value);
            int summonedTribes = Read(9);
            if (summonedTribes > (int)CombatTribes.All) throw new FormatException($"Types d’invocation invalides : {line}");
            Summons? summon = m.Groups[5].Success
                ? new(Read(5), new Fighter(Read(6), Read(7, 1), Traits: ParseTraits(m.Groups[8].Value),
                    Tribes: (CombatTribes)summonedTribes)) : null;
            int? rebornAttack = m.Groups[10].Success ? Read(10) : null;
            CombatTrait? native = m.Groups[11].Success ? ParseTraits(m.Groups[11].Value) : null;
            const CombatTrait rebornContext = CombatTrait.Reborn | CombatTrait.Undead;
            bool summonsGainAttack = m.Groups[13].Success;
            if (summonsGainAttack && summon is null)
                throw new FormatException($"J nécessite une invocation I= : {line}");
            int tribes = Read(19);
            if (tribes > (int)CombatTribes.All) throw new FormatException($"Types de serviteur invalides : {line}");
            var battlecry = m.Groups[29].Value.Length == 1 ? new CombatReaction(ReactionKind.DeathHand, Read(29)) :
                CombatReaction.Parse(m.Groups[29].Value);
            if (battlecry is not null && battlecry.Kind is not (ReactionKind.DeathHand or ReactionKind.RallyBlessing or
                ReactionKind.GemDeathUpgrade or ReactionKind.BonusKeywords))
                throw new FormatException($"Cri de guerre invalide : {line}");
            if (battlecry?.Kind != ReactionKind.BonusKeywords &&
                ((traits & rebornContext) == 0 && rebornAttack is not null ||
                    (traits & (rebornContext | CombatTrait.Aberration)) == 0 && native is not null))
                throw new FormatException($"A= ou K= hors contexte : {line}");
            units.Add(new(Read(1), Read(2, 1), Read(3, fallback: 1), traits, summon, rebornAttack, native,
                Read(12), summonsGainAttack, Read(14), Read(15), Read(16), CombatReaction.Parse(m.Groups[17].Value), Read(18),
                (CombatTribes)tribes, m.Groups[20].Success ? new(Read(20), Read(21)) : null,
                m.Groups[22].Success ? new(Read(22), Read(23), Read(24) is > 0 and <= 1001 and var encoded ? encoded - 1 : null) : null,
                m.Groups[25].Success ? Read(25, 1) : null, m.Groups[26].Success ? Read(26, Read(2, 1)) : null, balance,
                ShieldHits: Read(27, 1, 1), Golden: m.Groups[28].Success, Battlecry: battlecry));
        }
        return [.. units];
    }

    internal static CombatTrait ParseTraits(string flags)
    {
        CombatTrait result = CombatTrait.None;
        foreach (var (code, trait, _) in TraitMap)
            if (flags.Contains(code)) result |= trait;
        return result;
    }

    internal static CombatTrait MetadataTraits(IEnumerable<string> tags)
    {
        CombatTrait result = CombatTrait.None;
        foreach (var (_, trait, tag) in TraitMap)
            if (tags.Contains(tag, StringComparer.Ordinal)) result |= trait;
        return result;
    }

    internal static string Flags(CombatTrait traits) =>
        string.Concat(TraitMap.Where(x => traits.HasFlag(x.Trait)).Select(x => x.Code));

    internal static string Format(Fighter unit)
    {
        var parts = new List<string> { $"{unit.Attack}/{unit.Health}", unit.Tier.ToString(CultureInfo.InvariantCulture) };
        if (unit.Traits != CombatTrait.None) parts.Add(Flags(unit.Traits));
        if (unit.OnDeath is { Count: var count, Token: var token })
            parts.Add($"I={count}x{token.Attack}/{token.Health}" + (token.Traits == CombatTrait.None ? "" : "+" + Flags(token.Traits)) +
                (token.Tribes == CombatTribes.None ? "" : $":{(int)token.Tribes}"));
        if (unit.RebornAttack is int attack) parts.Add($"A={attack}");
        if (unit.NativeTraits is CombatTrait traits) parts.Add(traits == CombatTrait.None ? "K=-" : $"K={Flags(traits)}");
        if (unit.AttackGiftOnDeath > 0) parts.Add($"B={unit.AttackGiftOnDeath}");
        if (unit.SummonsGainAttack) parts.Add("J");
        if (unit.ExtraDeathrattles > 0) parts.Add($"X={unit.ExtraDeathrattles}");
        if (unit.DeityAttackGift > 0 || unit.DeityHealthGift > 0) parts.Add($"G={unit.DeityAttackGift}/{unit.DeityHealthGift}");
        if (unit.Reaction is { } reaction) parts.Add($"E={reaction.Syntax}");
        if (unit.Rituals > 0) parts.Add($"L={unit.Rituals}");
        if (unit.Tribes != CombatTribes.None) parts.Add($"N={(int)unit.Tribes}");
        if (unit.AppliedGems is { } gems) parts.Add($"W={gems.Attack}/{gems.Health}");
        if (unit.Assemblers is { } assemblers)
            parts.Add($"Q={assemblers.Normal}/{assemblers.Golden}/{(assemblers.InvokedAutomata is int countSeen ? countSeen + 1 : 0)}");
        if (unit.RebornHealth is int rebornHealth) parts.Add($"H={rebornHealth}");
        if (unit.MaxHealth is int maximum) parts.Add($"M={maximum}");
        if (unit.Traits.HasFlag(CombatTrait.Shield) && unit.ShieldHits > 1) parts.Add($"S={unit.ShieldHits}");
        if (unit.Golden) parts.Add("Z");
        if (unit.Battlecry is { } battlecry) parts.Add($"C={battlecry.Syntax}");
        if (unit.Balance3722) parts.Add("@37.2.2");
        return string.Join(' ', parts);
    }

    private sealed class Unit(Fighter template)
    {
        public readonly Fighter Template = template;
        public int Attack = template.Attack;
        public int Health = template.Health;
        public int MaxHealth = template.MaxHealth ?? template.Health;
        public int Avenge;
        public int GemDamageTriggers;
        public int SummonBonuses;
        public int GemAttack = template.AppliedGems?.Attack ?? 0;
        public int GemHealth = template.AppliedGems?.Health ?? 0;
        public bool PrototypeUsed = template.Reaction?.Kind == ReactionKind.SpentPrototype;
        public bool FromHand;
        public int ForagerRemaining = template.Reaction is { Kind: ReactionKind.MudForager } forager ? forager.Health : 0;
        public int MissionRemaining = template.Reaction is { Kind: ReactionKind.CryptStalker } mission ? mission.Health : 0;
        public int CloneRemaining = template.Reaction is { Kind: ReactionKind.DiscardClone } clone ? clone.Health : 0;
        public int RotRemaining = template.Reaction is { Kind: ReactionKind.RotOoze } rot ? rot.Health : 0;
        public int TimewarpRemaining = template.Reaction is { Kind: ReactionKind.SeaGlass or ReactionKind.PagleReward or
            ReactionKind.TimewarpBoar } timewarp ? timewarp.Health : 0;
        public Unit? Killer;
        public CombatTrait Effects = template.Traits;
        public int ShieldHits = template.Traits.HasFlag(CombatTrait.Shield) ? template.ShieldHits : 0;
        public CombatTribes Tribes => Template.Tribes |
            (Has(CombatTrait.Aberration) ? CombatTribes.Aberration : CombatTribes.None) |
            (Has(CombatTrait.Pirate) ? CombatTribes.Pirate : CombatTribes.None) |
            (Has(CombatTrait.Undead) ? CombatTribes.Undead : CombatTribes.None) |
            (Has(CombatTrait.Quilboar) ? CombatTribes.Quilboar : CombatTribes.None);
        public bool Has(CombatTrait trait) => (Effects & trait) != 0;
        public void Remove(CombatTrait trait) => Effects &= ~trait;
        public bool SpendShieldHit()
        {
            if (--ShieldHits > 0) return false;
            Remove(CombatTrait.Shield);
            return true;
        }
        public void GainAttack(int bonus) => Attack = (int)Math.Min(int.MaxValue, (long)Attack + bonus);
        public void GainHealth(int bonus)
        {
            bonus = Math.Min(bonus, int.MaxValue - MaxHealth);
            MaxHealth += bonus;
            Health += bonus;
        }
    }

    public static Odds Simulate(Fighter[] left, Fighter[] right, int? leftTier, int? rightTier, int count, Random random,
        int? cap = null, CancellationToken token = default, FirstExchange? opening = null,
        DeitySpec? leftDeity = null, DeitySpec? rightDeity = null, CombatHands? hands = null,
        CombatUndeadBonuses? undeadAttack = null, CombatBloodGems? bloodGems = null, CombatTentacles? tentacles = null,
        CombatSecrets? secrets = null, int[]? pairedSeeds = null, sbyte[]? trialOutcomes = null,
        CombatDamageLevels? partialDamage = null, CombatBeastBonuses? beasts = null)
    {
        if (opening is not null && !opening.Fits(left.Length, right.Length))
            throw new ArgumentOutOfRangeException(nameof(opening));
        int wins = 0, draws = 0, losses = 0, unresolved = 0;
        long damageFor = 0, damageAgainst = 0;
        DamageRange? inflicted = null, received = null;
        bool scoreDamage = leftTier is not null && rightTier is not null;
        var distribution = new SortedDictionary<int, int>();
        bool balance = left.Any(fighter => fighter.Balance3722) || right.Any(fighter => fighter.Balance3722);
        for (int trial = 0; trial < count; trial++)
        {
            token.ThrowIfCancellationRequested();
            var trialRandom = pairedSeeds is null ? random : new Random(pairedSeeds[trial]);
            List<Unit>[] boards = [left.Select(x => new Unit(x)).ToList(), right.Select(x => new Unit(x)).ToList()];
            var leftGod = leftDeity is null ? null : new DeityState(leftDeity);
            var rightGod = rightDeity is null ? null : new DeityState(rightDeity);
            var leftEffects = new Reactions(leftGod, hands?.Friendly, trialRandom, hands?.FriendlyState, AutomatonCount(left),
                undeadAttack?.Friendly ?? 0, undeadAttack?.FriendlyKnightDeaths ?? 0, bloodGems?.Friendly, bloodGems?.FriendlyTrinkets,
                tentacles?.Friendly, secrets?.Friendly, balance, beasts?.Friendly, beasts?.FriendlySpells,
                hands?.FriendlyMinions);
            var rightEffects = new Reactions(rightGod, hands?.Enemy, trialRandom, state: hands?.EnemyState, automata: AutomatonCount(right),
                undeadAttack: undeadAttack?.Enemy ?? 0, knights: undeadAttack?.EnemyKnightDeaths ?? 0, gems: bloodGems?.Enemy,
                gemTrinkets: bloodGems?.EnemyTrinkets, tentacle: tentacles?.Enemy, secrets: secrets?.Enemy, balance3722: balance,
                beasts: beasts?.Enemy, spells: beasts?.EnemySpells, handMinions: hands?.EnemyMinions);
            leftEffects.Warband = boards[0];
            rightEffects.Warband = boards[1];
            leftEffects.StartGemTrinkets(boards[0]);
            rightEffects.StartGemTrinkets(boards[1]);
            if (opening is null)
            {
                if (hands?.FriendlyStartApplied != true)
                {
                    leftEffects.StartBulotron(boards[0]);
                    leftEffects.StartHandEffects(boards[0]);
                    leftEffects.StartAdjacentStats(boards[0]);
                    leftEffects.StartDeityStats(boards[0]);
                }
                if (hands?.EnemyStartApplied != true)
                {
                    rightEffects.StartBulotron(boards[1]);
                    rightEffects.StartHandEffects(boards[1]);
                    rightEffects.StartAdjacentStats(boards[1]);
                    rightEffects.StartDeityStats(boards[1]);
                }
            }
            int side = opening is { } seen ? (seen.Friendly ? 0 : 1) :
                boards[0].Count == boards[1].Count ? trialRandom.Next(2) : boards[0].Count > boards[1].Count ? 0 : 1;
            int[] cursor = [0, 0];
            // An observed exchange already uses the plateaus after any start-of-combat summons.
            if (opening is null)
            {
                leftEffects.FillForagerSlots(boards[0], ref cursor[0]);
                rightEffects.FillForagerSlots(boards[1], ref cursor[1]);
                StartBlasts(boards, [leftEffects, rightEffects], cursor, side, hands, trialRandom);
            }
            if (!ExchangeWarbands(boards, leftEffects, rightEffects, cursor, ref side, trialRandom, token, opening))
            {
                if (trialOutcomes is not null) trialOutcomes[trial] = sbyte.MinValue;
                unresolved++;
                continue;
            }
            int damage = 0;
            sbyte outcome = 0;
            if (boards[0].Count > 0 && boards[1].Count == 0)
            {
                wins++;
                outcome = 1;
                if (scoreDamage) damage = Damage(leftTier!.Value, boards[0], cap);
                else if (partialDamage is not null)
                    inflicted = DamageRange.Include(inflicted, EstimateDamage(partialDamage.Friendly, boards[0], cap));
                damageFor += damage;
            }
            else if (boards[1].Count > 0 && boards[0].Count == 0)
            {
                losses++;
                outcome = -1;
                if (scoreDamage) damage = -Damage(rightTier!.Value, boards[1], cap);
                else if (partialDamage is not null)
                    received = DamageRange.Include(received, EstimateDamage(partialDamage.Enemy, boards[1], cap));
                damageAgainst -= damage;
            }
            else draws++;
            if (trialOutcomes is not null) trialOutcomes[trial] = outcome;
            if (scoreDamage) distribution[damage] = distribution.GetValueOrDefault(damage) + 1;
        }
        return new(wins, draws, losses, wins == 0 ? 0 : (double)damageFor / wins,
            losses == 0 ? 0 : (double)damageAgainst / losses, distribution, unresolved, inflicted, received);

        static int? AutomatonCount(Fighter[] fighters) => fighters.Select(f => f.Reaction)
            .FirstOrDefault(r => r?.Kind is ReactionKind.Automaton or ReactionKind.Prototype or ReactionKind.SpentPrototype)?.Health
            ?? fighters.Select(f => f.Assemblers?.InvokedAutomata).FirstOrDefault(count => count is not null);
    }

    private static bool ExchangeWarbands(List<Unit>[] boards, Reactions leftEffects, Reactions rightEffects,
        int[] cursor, ref int side, Random random, CancellationToken token, FirstExchange? opening = null)
    {
        int attacks = 0, skipped = 0;
        bool incomplete = false;
        var previousAttackers = new Unit?[2];
        while (boards[0].Count > 0 && boards[1].Count > 0 && leftEffects.GemChainComplete && rightEffects.GemChainComplete)
        {
            var own = boards[side];
            var other = boards[1 - side];
            var allyEffects = side == 0 ? leftEffects : rightEffects;
            var enemyEffects = side == 0 ? rightEffects : leftEffects;
            var first = attacks == 0 ? opening : null;
            int next = first?.AttackerIndex ?? Next(own, cursor[side]);
            int defender = first?.DefenderIndex ?? (next >= 0 ? Target(other, random) : -1);
            if (defender < 0)
            {
                if (++skipped == 2)
                {
                    // Un plateau entièrement camouflé peut nécessiter une règle de sortie spécifique au client.
                    incomplete = boards.Any(b => b.Any(x => x.Attack > 0));
                    break;
                }
            }
            else
            {
                token.ThrowIfCancellationRequested();
                if (++attacks > 1500) { incomplete = true; break; }
                skipped = 0;
                var attacker = own[next];
                previousAttackers[side] = attacker;
                cursor[side] = (next + 1) % own.Count;
                int strikes = attacker.Has(CombatTrait.Windfury) ? 2 : 1;
                for (int strike = 0; strike < strikes; strike++)
                {
                    enemyEffects.DefendingSecrets(other[defender], other, defender, ref cursor[1 - side]);
                    if (attacker.Template.Reaction?.Kind == ReactionKind.Sindorei)
                        other[defender].Remove(CombatTrait.Taunt | CombatTrait.Reborn | CombatTrait.Resilient);
                    if (attacker.Template.Reaction is { Kind: ReactionKind.RallyHand or ReactionKind.RallyOoze or ReactionKind.DragonFlood or ReactionKind.RallyDeathHand } rally)
                        allyEffects.AddCards(rally.Amount, own, rally.Kind == ReactionKind.RallyOoze ? CombatHandCard.Ooze : CombatHandCard.Other);
                    if (attacker.Template.Reaction is { Kind: ReactionKind.RallyBlessing } wolf)
                        allyEffects.AddCards(wolf.Amount, own, CombatHandCard.GoldrinnBlessing);
                    if (attacker.Template.Reaction?.Kind == ReactionKind.GoldenGuard &&
                        own.Any(ally => ally != attacker && ally.Health > 0 && ally.Template.Golden))
                        allyEffects.GrantKeyword(attacker, CombatTrait.Shield, own);
                    allyEffects.UpgradeRallySpells(attacker);
                    allyEffects.RallySeaGlass(attacker);
                    allyEffects.AttackSpells(attacker, own);
                    allyEffects.RallyGems(attacker, own);
                    if (own.Count < 7 && attacker.Template.Reaction is { Kind: ReactionKind.HandRallyMurloc } pull)
                        foreach (var copy in allyEffects.HandSummons(pull).Take(7 - own.Count))
                        {
                            own.Add(copy);
                            allyEffects.Summoned(copy, own);
                        }
                    int rallyBursts = RallyDeathrattle(attacker, own, ref cursor[side], allyEffects, random);
                    DamageWarband(own, allyEffects, rallyBursts);
                    bool exchanged = attacker.Health > 0;
                    var (alliedShields, enemyShields) = exchanged
                        ? Exchange(attacker, other, defender, allyEffects, enemyEffects, random) : (0, 0);
                    if (exchanged) allyEffects.RewardAttackKill(attacker, other, own);
                    ExecuteKillers(own);
                    ExecuteKillers(other);
                    allyEffects.ShieldLost(own, alliedShields);
                    enemyEffects.ShieldLost(other, enemyShields);
                    if (exchanged) allyEffects.AfterAttack(attacker, own);
                    ResolveDeaths(own, ref cursor[side], allyEffects, other, enemyEffects, random, attacker);
                    ResolveDeaths(other, ref cursor[1 - side], enemyEffects, own, allyEffects, random,
                        previousAttackers[1 - side], defending: true);
                    while (own.Any(unit => unit.Health <= 0))
                    {
                        ResolveDeaths(own, ref cursor[side], allyEffects, other, enemyEffects, random, attacker);
                        ResolveDeaths(other, ref cursor[1 - side], enemyEffects, own, allyEffects, random,
                            previousAttackers[1 - side], defending: true);
                    }
                    if (exchanged) allyEffects.GemTrinketsAfterAttack(attacker, own);
                    if (attacker.Health <= 0 || other.Count == 0 || strike + 1 >= strikes) break;
                    defender = Target(other, random);
                    if (defender < 0) break;
                }
            }
            side = 1 - side;
        }
        return !incomplete && leftEffects.GemChainComplete && rightEffects.GemChainComplete;
    }

    private static int Damage(int tier, List<Unit> board, int? cap)
    {
        int score = tier + board.Sum(x => x.Template.Tier);
        return cap is > 0 ? Math.Min(cap.Value, score) : score;
    }

    private static DamageRange EstimateDamage(int? tier, List<Unit> survivors, int? cap)
    {
        int minimum = tier ?? 1, maximum = tier ?? 7;
        foreach (var unit in survivors)
        {
            minimum += unit.Template.DamageTierUnknown ? 1 : unit.Template.Tier;
            maximum += unit.Template.DamageTierUnknown ? 7 : unit.Template.Tier;
        }
        return cap is > 0 ? new(Math.Min(minimum, cap.Value), Math.Min(maximum, cap.Value)) : new(minimum, maximum);
    }

    private static int Next(List<Unit> board, int start)
    {
        for (int n = 0; n < board.Count; n++)
        {
            int index = (n + start) % board.Count;
            if (board[index].Attack > 0) return index;
        }
        return -1;
    }

    private static int Target(List<Unit> board, Random random)
    {
        int visible = 0, guards = 0;
        foreach (var unit in board)
        {
            if (unit.Has(CombatTrait.Stealth)) continue;
            visible++;
            if (unit.Has(CombatTrait.Taunt)) guards++;
        }
        if (visible == 0) return -1;
        int pick = random.Next(guards > 0 ? guards : visible);
        for (int i = 0; i < board.Count; i++)
            if (!board[i].Has(CombatTrait.Stealth) && (guards == 0 || board[i].Has(CombatTrait.Taunt)) && pick-- == 0)
                return i;
        return -1;
    }

    private static (int AlliedShields, int EnemyShields) Exchange(Unit attacker, List<Unit> defending, int index,
        Reactions allyEffects, Reactions enemyEffects, Random random)
    {
        attacker.Remove(CombatTrait.Stealth);
        var defender = defending[index];
        enemyEffects.BeforeDefending(defender, defending);
        int excess = DirectDamage(attacker.Attack, defender) - defender.Health;
        int enemyShields = Hit(attacker, defender, true, enemyEffects);
        if (attacker.Has(CombatTrait.Cleave))
        {
            if (index > 0) enemyShields += Hit(attacker, defending[index - 1], false, enemyEffects);
            if (index + 1 < defending.Count) enemyShields += Hit(attacker, defending[index + 1], false, enemyEffects);
        }
        // La riposte d'un défenseur détruit pendant l'échange est tout de même appliquée.
        int alliedShields = Hit(defender, attacker, false, allyEffects);
        if (excess > 0 && defender.Health <= 0 && attacker.Template.Reaction is { Kind: ReactionKind.Wildfire } fire)
        {
            bool left = index > 0 && defending[index - 1].Health > 0;
            bool right = index + 1 < defending.Count && defending[index + 1].Health > 0;
            if (left && right && fire.Amount == 1) { left = random.Next(2) == 0; right = !left; }
            if (left) Splash(defending[index - 1]);
            if (right) Splash(defending[index + 1]);
        }
        return (alliedShields, enemyShields);

        void Splash(Unit adjacent)
        {
            if (adjacent.Has(CombatTrait.Shield)) { if (adjacent.SpendShieldHit()) enemyShields++; return; }
            adjacent.Health -= excess;
            if (adjacent.Health <= 0) adjacent.Killer = attacker;
            enemyEffects.OnBloodGemDamage(adjacent);
        }
    }

    private static int DirectDamage(int attack, Unit target) =>
        target.Has(CombatTrait.Resilient) ? attack / 2 + attack % 2 : attack;

    private static int Hit(Unit from, Unit to, bool directAttack, Reactions effects)
    {
        int attack = from.Attack;
        if (attack == 0) return 0;
        if (to.Has(CombatTrait.Shield)) return to.SpendShieldHit() ? 1 : 0;
        if (directAttack) attack = DirectDamage(attack, to);
        bool alive = to.Health > 0;
        to.Health = from.Has(CombatTrait.Venom | CombatTrait.Poison) ? 0 : to.Health - attack;
        if (alive && to.Health <= 0) to.Killer = from;
        if (alive) effects.OnBloodGemDamage(to);
        from.Remove(CombatTrait.Venom);
        return 0;
    }

    private static void ExecuteKillers(List<Unit> board)
    {
        foreach (var unit in board)
            if (unit.Health <= 0 && unit.Template.Reaction?.Kind == ReactionKind.ExecuteKiller &&
                unit.Killer is { Health: > 0 } killer)
                killer.Health = 0;
    }

    private static void ResolveDeaths(List<Unit> board, ref int cursor, Reactions effects, List<Unit> opponent,
        Reactions opponentEffects, Random random, Unit? attacker = null, bool defending = false)
    {
        while (board.Any(unit => unit.Health <= 0))
        {
            ExecuteKillers(board);
            ResolveDeathWave(board, ref cursor, effects, opponent, opponentEffects, random, attacker, defending);
        }
    }

    private static void ResolveDeathWave(List<Unit> board, ref int cursor, Reactions effects, List<Unit> opponent,
        Reactions opponentEffects, Random random, Unit? attacker, bool defending)
    {
        int survivors = board.Count(x => x.Health > 0);
        int deaths = board.Count - survivors;
        int fallenKnights = board.Count(unit => unit.Health <= 0 && unit.Template.Reaction?.Kind == ReactionKind.EternalKnight);
        effects.RewardTimewarpBoarDeaths(board);
        effects.OnDeaths(board, deaths, friendly: true, fallenKnights);
        opponentEffects.OnDeaths(opponent, deaths, friendly: false);
        int repeats = 1 + board.Where(x => x.Health > 0).Sum(x => x.Template.ExtraDeathrattles);
        int space = 7 - survivors, mapped = 0;
        var next = new List<Unit>(7);
        Unit? attackerCopy = null;
        int damageBursts = 0;
        for (int i = 0; i < board.Count; i++)
        {
            if (cursor == i) mapped = next.Count;
            var unit = board[i];
            if (unit.Health > 0) { next.Add(unit); continue; }
            int position = next.Count;
            IEnumerable<Unit> Allies() => next.Concat(board.Skip(i + 1).Where(x => x.Health > 0));
            void Summoned(Unit summon) => effects.Summoned(summon, Allies());
            if (HasDeathrattle(unit.Template))
                for (int repeat = 0; repeat < repeats; repeat++)
                    TriggerDeathrattle(unit, effects, Allies,
                        () => (next.LastOrDefault(), board.Skip(i + 1).FirstOrDefault(candidate => candidate.Health > 0)),
                        () => space > 0, Spawn, () => damageBursts++, random);

            void Spawn(Unit summon)
            {
                next.Add(summon);
                Summoned(summon);
                space--;
            }
            var spreading = effects.Deity?.ResolveDeath(unit, next, position, ref space, repeats,
                summon => effects.Summoned(summon, Allies(), applyUndeadAttack: false));
            if (spreading is not null) effects.Deity!.Spread(spreading, Allies().ToArray(), random, effects.Buff);
            if (space > 0 && unit.Has(CombatTrait.Reborn))
            {
                var fighter = unit.Template;
                int dukeBonus = fighter.Reaction is { Kind: ReactionKind.DiscardDuke } duke ? effects.DukeBonus(duke) : 0;
                var reborn = fighter.Reaction is { Kind: ReactionKind.Automaton } automaton
                    ? effects.BuildAutomaton(automaton.Amount, (fighter.NativeTraits ?? fighter.Traits) & ~CombatTrait.Reborn, reborn: true)
                    : new Unit(fighter with
                {
                    Health = 1 + dukeBonus, Attack = (fighter.RebornAttack ?? fighter.Attack) + dukeBonus,
                    MaxHealth = fighter.RebornHealth + dukeBonus,
                    Traits = (fighter.NativeTraits ?? fighter.Traits) & ~CombatTrait.Reborn,
                    ShieldHits = 1,
                    Rituals = 0,
                    AppliedGems = null,
                    Assemblers = null,
                    Reaction = fighter.Reaction is { Kind: ReactionKind.CryptStalker } mission
                        ? mission with { Health = Math.Max(0, unit.MissionRemaining) }
                        : fighter.Reaction is { Kind: ReactionKind.RotOoze } rot
                            ? rot with { Health = unit.RotRemaining } : fighter.Reaction?.AfterReborn()
                });
                next.Add(reborn);
                // A last attacker who dies while defending can take its next attack in the same slot.
                if (unit == attacker) attackerCopy ??= reborn;
                Summoned(reborn);
                effects.AfterReborn(reborn, Allies());
                space--;
            }
            int golems = effects.GolemsFor(unit);
            for (int n = 0; n < golems && space > 0; n++)
            {
                var golem = new Unit(new(unit.GemAttack, unit.GemHealth));
                next.Add(golem);
                Summoned(golem);
                space--;
            }
            // When the attacker dies during its own exchange, its summons take its place in attack order.
            if (!defending && unit == attacker && next.Count > position)
                attackerCopy = next[position];
        }
        effects.Avenge(board, board.Count - survivors, opponent, opponentEffects, rebuilt: next);
        board.Clear();
        board.AddRange(next);
        cursor = attackerCopy is not null ? board.IndexOf(attackerCopy) : board.Count == 0 ? 0 : mapped % board.Count;
        DamageWarband(board, effects, damageBursts);
        if (!board.Any(unit => unit.Health <= 0))
        {
            effects.FillPrototypeSlots(board, ref cursor);
            effects.FillTentacleSlot(board);
            effects.FillForagerSlots(board, ref cursor);
        }
    }

    private static void TriggerDeathrattle(Unit unit, Reactions effects, Func<IEnumerable<Unit>> allies,
        Func<(Unit? Left, Unit? Right)> neighbors, Func<bool> hasSpace, Action<Unit> summon,
        Action damageBoard, Random random)
    {
        var deathEffect = unit.Template.Reaction;
        effects.Deity?.Gift(unit.Template.DeityAttackGift, unit.Template.DeityHealthGift);
        if (deathEffect is { Kind: ReactionKind.DeathStats } stats)
            effects.Deity?.Gift(Reactions.Scale(unit.Attack, stats.Amount), Reactions.Scale(unit.MaxHealth, stats.Amount));
        if (deathEffect is { Kind: ReactionKind.DeathAttack } attack)
            effects.Deity?.Gift(Reactions.Scale(unit.Attack, attack.Amount), 0);
        if (deathEffect is { Kind: ReactionKind.DeathHand or ReactionKind.DeathOoze or ReactionKind.DragonFlood or ReactionKind.RallyDeathHand } hand)
            effects.AddCards(hand.Amount, allies(), hand.Kind == ReactionKind.DeathOoze ? CombatHandCard.Ooze : CombatHandCard.Other);
        if (deathEffect is { Kind: ReactionKind.Rylak } rylak)
        {
            var (left, right) = neighbors();
            if (left?.Template.Battlecry is not null || right?.Template.Battlecry is not null)
            {
                var living = allies().ToArray();
                for (int repeat = 0; repeat < rylak.Amount; repeat++)
                {
                    effects.TriggerBattlecry(left, living);
                    effects.TriggerBattlecry(right, living);
                }
            }
        }
        if (deathEffect is { Kind: ReactionKind.ScarletSkull or ReactionKind.Mummify } undead)
            effects.UndeadDeathrattle(undead, allies());
        if (deathEffect?.Kind == ReactionKind.DeathDamageAllies) damageBoard();
        if (deathEffect is { Kind: ReactionKind.GemDeathUpgrade } gemUpgrade)
            effects.UpgradeGems(gemUpgrade.Amount, gemUpgrade.Health);
        if (deathEffect is { Kind: ReactionKind.GemTransfer } transfer)
            effects.TransferGems(unit, transfer.Amount, allies());
        if (deathEffect is { Kind: ReactionKind.Goldrinn } goldrinn)
            effects.StrengthenBeasts(goldrinn.Amount, allies());
        if (deathEffect is { Kind: ReactionKind.DeathElementals } earth)
            for (int repeat = 0; repeat < (unit.Template.Golden ? 2 : 1); repeat++)
                foreach (var ally in allies())
                    if (ally.Health > 0 && ally.Tribes.HasFlag(CombatTribes.Elemental))
                        effects.Buff(ally, earth.Amount, earth.Health);
        if (deathEffect is { Kind: ReactionKind.DeathBlessing } blessing)
            effects.CastHeroCombatSpell(blessing, allies().ToArray());
        if (deathEffect is { Kind: ReactionKind.HandDeathRandom or ReactionKind.HandDeathMurloc or ReactionKind.HandDeathShield } fromHand &&
            hasSpace())
            foreach (var copy in effects.HandSummons(fromHand))
                TrySummon(copy);
        if (deathEffect is { Kind: ReactionKind.UndeadAttackOnDeath } undeadAttack)
            effects.StrengthenUndead(undeadAttack.Amount, allies());
        if (deathEffect is { Kind: ReactionKind.SewerLord } sewer)
        {
            var turtle = new Fighter(2 * sewer.Amount, 3 * sewer.Amount, Traits: CombatTrait.Taunt, Tribes: CombatTribes.Beast);
            var rat = new Fighter(3 * sewer.Amount, 2 * sewer.Amount, OnDeath: new(1, turtle), Tribes: CombatTribes.Beast,
                Golden: sewer.Amount == 2);
            for (int n = 0; n < 2; n++) TrySummon(new(rat));
        }
        if (deathEffect is { Kind: ReactionKind.QueensCommand } command)
            effects.CastHeroCombatSpell(command, allies().ToArray());
        if (deathEffect is { Kind: ReactionKind.DeathTide } tide)
        {
            var (left, right) = neighbors();
            if (left is not null && right is not null && tide.Amount == 1)
            {
                if (random.Next(2) == 0) right = null;
                else left = null;
            }
            if (left is not null || right is not null)
            {
                var living = allies().ToArray();
                if (left is not null) effects.CastShiftingTide(left, living);
                if (right is not null) effects.CastShiftingTide(right, living);
            }
        }
        if (deathEffect is { Kind: ReactionKind.GemDeathQuilboars } quilboars)
            effects.PlayGemsOnAll(quilboars.Amount, allies().ToArray(), quilboarsOnly: true);
        if (deathEffect is { Kind: ReactionKind.GemDeathAdjacent } adjacent)
        {
            var living = allies().ToArray();
            var (neighborLeft, neighborRight) = neighbors();
            if (neighborLeft is { } left) effects.PlayGems(left, adjacent.Amount, living);
            if (neighborRight is { } right)
                effects.PlayGems(right, adjacent.Amount, living);
        }
        if (deathEffect is { Kind: ReactionKind.SummonEternalKnight } knights)
            for (int n = 0; n < knights.Amount; n++) TrySummon(new(EternalKnight));
        if (deathEffect is { Kind: ReactionKind.UndeadCreation } creation)
            for (int n = 0; n < creation.Amount; n++)
            {
                if (hasSpace() || effects.Balance3722) TrySummon(new(RollCreation(random)));
                effects.AddCards(1, allies());
            }
        if (deathEffect is { Kind: ReactionKind.Replicate } replicate && effects.DiscardTwo(allies()))
            TrySummon(new(new(replicate.Amount, replicate.Health, unit.Template.Tier, CombatTrait.Aberration, Reaction: replicate)));
        if (unit.Template.OnDeath is { } effect)
            for (int n = 0; n < effect.Count; n++)
            {
                var spawned = new Unit(effect.Token);
                if (unit.Template.SummonsGainAttack) spawned.GainAttack(unit.Attack);
                TrySummon(spawned);
            }
        var assemblers = unit.Template.Assemblers;
        if (deathEffect is { Kind: ReactionKind.SummonAutomaton } native) SummonAutomata(1, native.Amount);
        SummonAutomata(assemblers?.Normal ?? 0, 1);
        SummonAutomata(assemblers?.Golden ?? 0, 2);
        for (int n = 0; n < (effects.Balance3722 ? 1 : 2) * unit.Template.Rituals; n++)
            TrySummon(new(new(1, 1, Traits: CombatTrait.Undead)));
        if (unit.Template.AttackGiftOnDeath > 0)
            foreach (var ally in allies()) effects.Buff(ally, unit.Template.AttackGiftOnDeath, 0);
        // After the rattle resolves, its summons also receive the buff, including on Macaw rallies.
        foreach (var source in allies())
            if (source.Health > 0 && source.Template.Reaction is { Kind: ReactionKind.GrowOnDeathrattle } growth)
                effects.Buff(source, 5 * growth.Amount, 4 * growth.Amount);
        foreach (var source in allies())
            if (source.Health > 0 && source.Template.Reaction is { Kind: ReactionKind.GhoulAcabra } ghoul)
                foreach (var survivor in allies())
                    if (survivor.Health > 0) effects.Buff(survivor, 4 * ghoul.Amount, 3 * ghoul.Amount);

        void SummonAutomata(int count, int multiplier)
        {
            for (int n = 0; n < count; n++)
                TrySummon(effects.BuildAutomaton(multiplier, CombatTrait.None));
        }

        void TrySummon(Unit token)
        {
            if (hasSpace()) summon(token);
            else if (effects.Balance3722) effects.ExcessSummon(token, allies());
        }
    }

    private static int RallyDeathrattle(Unit attacker, List<Unit> allies, ref int cursor, Reactions effects, Random random)
    {
        if (attacker.Template.Reaction is not { Kind: ReactionKind.RallyDeathrattle } rally) return 0;
        var source = allies.FirstOrDefault(unit => unit != attacker && unit.Health > 0 && HasDeathrattle(unit.Template));
        if (source is null) return 0;
        int sourceIndex = allies.IndexOf(source), insertAt = sourceIndex + 1, bursts = 0, nextAttacker = cursor;
        int repeats = rally.Amount * (1 + allies.Sum(unit => unit.Template.ExtraDeathrattles));
        for (int repeat = 0; repeat < repeats; repeat++)
            TriggerDeathrattle(source, effects, () => allies,
                () => (sourceIndex > 0 ? allies[sourceIndex - 1] : null, sourceIndex + 1 < allies.Count ? allies[sourceIndex + 1] : null),
                () => allies.Count < 7, Spawn, () => bursts++, random);
        cursor = nextAttacker;
        return bursts;

        void Spawn(Unit summon)
        {
            if (insertAt <= nextAttacker) nextAttacker++;
            allies.Insert(insertAt++, summon);
            effects.Summoned(summon, allies);
        }
    }

    private static void StartBlasts(List<Unit>[] boards, Reactions[] effects, int[] cursor, int first,
        CombatHands? hands, Random random)
    {
        var triggers = boards[first].Select(unit => (Side: first, Unit: unit))
            .Concat(boards[1 - first].Select(unit => (Side: 1 - first, Unit: unit)))
            .Where(item => item.Unit.Template.Reaction?.Kind is ReactionKind.OpeningBlast or ReactionKind.OpeningHighestDamage).ToArray();
        foreach (var (side, source) in triggers)
        {
            var effect = source.Template.Reaction!;
            bool startApplied = (side == 0 ? hands?.FriendlyStartApplied : hands?.EnemyStartApplied) == true;
            bool damagePending = side == 1 && hands?.EnemyOpeningDamagePending == true &&
                effect.Kind == ReactionKind.OpeningHighestDamage;
            if (source.Health <= 0 || startApplied && !damagePending) continue;
            int opposing = 1 - side;
            int bursts = effect.Kind == ReactionKind.OpeningBlast ? effect.Amount : 1;
            for (int burst = 0; burst < bursts; burst++)
            {
                if (effect.Kind == ReactionKind.OpeningHighestDamage)
                    effects[side].DamageHighestHealth(source, boards[opposing], effects[opposing], effect.Amount);
                else
                {
                    DamageWarband(boards[side], effects[side], 1, 3, source);
                    DamageWarband(boards[opposing], effects[opposing], 1, 3, source);
                }
                while (boards[side].Any(unit => unit.Health <= 0) || boards[opposing].Any(unit => unit.Health <= 0))
                {
                    if (boards[side].Any(unit => unit.Health <= 0))
                        ResolveDeaths(boards[side], ref cursor[side], effects[side], boards[opposing], effects[opposing], random, null);
                    if (boards[opposing].Any(unit => unit.Health <= 0))
                        ResolveDeaths(boards[opposing], ref cursor[opposing], effects[opposing], boards[side], effects[side], random, null);
                }
            }
        }
    }

    private static void DamageWarband(List<Unit> board, Reactions effects, int bursts, int damage = 5, Unit? source = null)
    {
        for (int burst = 0; burst < bursts; burst++)
        {
            int shields = 0;
            foreach (var target in board)
            {
                if (target.Health <= 0 || target == source) continue;
                if (target.Has(CombatTrait.Shield)) { if (target.SpendShieldHit()) shields++; }
                else
                {
                    target.Health -= damage;
                    if (target.Health <= 0 && source is not null) target.Killer = source;
                    effects.OnBloodGemDamage(target);
                }
            }
            effects.ShieldLost(board, shields);
        }
    }

    public static Odds ParallelSimulate(Fighter[] left, Fighter[] right, int? leftTier, int? rightTier, int count,
        int? cap = null, int? seed = null, CancellationToken token = default, FirstExchange? opening = null,
        DeitySpec? leftDeity = null, DeitySpec? rightDeity = null, CombatHands? hands = null,
        CombatUndeadBonuses? undeadAttack = null, CombatBloodGems? bloodGems = null, CombatTentacles? tentacles = null,
        CombatSecrets? secrets = null, CombatDamageLevels? partialDamage = null, CombatBeastBonuses? beasts = null)
    {
        int workers = Math.Clamp(count, 1, 4);
        var results = new Odds[workers];
        int rootSeed = seed ?? Random.Shared.Next();
        Parallel.For(0, workers, new ParallelOptions { CancellationToken = token }, worker =>
        {
            int trials = count / workers + (worker < count % workers ? 1 : 0);
            results[worker] = Simulate(left, right, leftTier, rightTier, trials,
                new Random(unchecked(rootSeed + worker * 486187739)), cap, token, opening, leftDeity, rightDeity, hands, undeadAttack, bloodGems, tentacles, secrets,
                partialDamage: partialDamage, beasts: beasts);
        });
        int wins = results.Sum(x => x.Wins), losses = results.Sum(x => x.Losses);
        var distribution = new SortedDictionary<int, int>();
        foreach (var item in results.SelectMany(x => x.Distribution))
            distribution[item.Key] = distribution.GetValueOrDefault(item.Key) + item.Value;
        return new(wins, results.Sum(x => x.Draws), losses, wins == 0 ? 0 : results.Sum(x => x.DamageFor * x.Wins) / wins,
            losses == 0 ? 0 : results.Sum(x => x.DamageAgainst * x.Losses) / losses, distribution, results.Sum(x => x.Unresolved),
            results.Aggregate((DamageRange?)null, (range, odds) => DamageRange.Include(range, odds.PartialInflicted)),
            results.Aggregate((DamageRange?)null, (range, odds) => DamageRange.Include(range, odds.PartialReceived)));
    }

    public static PositionCheck ImproveAdjacent(Fighter[] board, Fighter[] opponent, int? leftTier, int? rightTier,
        int trials = 600, int? cap = null, CancellationToken token = default, DeitySpec? leftDeity = null,
        DeitySpec? rightDeity = null, CombatHands? hands = null, CombatUndeadBonuses? undeadAttack = null,
        CombatBloodGems? bloodGems = null, CombatTentacles? tentacles = null, CombatSecrets? secrets = null, CombatBeastBonuses? beasts = null)
    {
        int Rating(Fighter[] units, int seed)
        {
            var odds = Simulate(units, opponent, leftTier, rightTier, trials, new Random(seed), cap, token,
                leftDeity: leftDeity, rightDeity: rightDeity, hands: hands, undeadAttack: undeadAttack, bloodGems: bloodGems,
                tentacles: tentacles, secrets: secrets, beasts: beasts);
            return odds.Wins * 2 + odds.Draws;
        }
        int baseline = Rating(board, 10819);
        int index = -1, best = baseline;
        for (int i = 0; i + 1 < board.Length; i++)
        {
            var copy = board.ToArray();
            (copy[i], copy[i + 1]) = (copy[i + 1], copy[i]);
            int score = Rating(copy, 10819);
            if (score <= best) continue;
            best = score;
            index = i;
        }
        int confirmation = Rating(board, 59174);
        if (index == -1) return new(0, 0, confirmation, confirmation, trials);
        var proposed = board.ToArray();
        (proposed[index], proposed[index + 1]) = (proposed[index + 1], proposed[index]);
        int change = Rating(proposed, 59174);
        return change > confirmation ? new(index + 1, index + 2, confirmation, change, trials) :
            new(0, 0, confirmation, confirmation, trials);
    }
}
