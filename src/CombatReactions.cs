using System.Globalization;

namespace Vigie;

internal enum ReactionKind
{
    RallyHand, DeathHand, HandDeity, HandPirates, DeathStats, SummonDeity, AvengeDeity, BuffDeity, ExecuteKiller,
    ShieldLossBuff, RallyOoze, DeathOoze, Replicate, DragonFlood, ScarletSkull, Mummify, Automaton, Prototype, SpentPrototype,
    UndeadCreation, ArmsDealer, GainOnReborn, GainOnFriendlyDeath, DestroyAfterAttack, GainOnFriendlyAttack,
    GainOnAnyDeath, DeathDamageAllies, EternalKnight, SummonEternalKnight,
    GemDeathQuilboars, GemDeathAdjacent, GemDeathUpgrade, GemRallySelf, GemRallyOthers, GemRallyUpgrade,
    GemOnRally, GemOnKeyword, GemMultiplier, GemAvengeHealth, GemAvengeUpgrade, GemOnDamage,
    GemOnDeathrattleDeath, GemRoogug, GemShield, GemAggem, GemTransfer,
    QueensCommand, MightyDragonbreath, ShinyRing, RepeatHeroSpell, SummonAutomaton, GuardShield, Deflect,
    HammerShieldLoss, GoldenHammerShieldLoss, AvengeHighestHealth, RallyDeathrattle, DiscardDuke,
    Goldrinn, SewerLord, BananaSlammer, LoyalKodo, DeathAttack, GemOnKeywordOthers,
    Sindorei, UndeadAttackOnDeath, UndeadAttackOnDeathrattleDeath, GainOnBeastDeath,
    ExcessWarband, ExcessHighestHealth, GainOnUndeadSummon, GhoulAcabra, Leviathan, RallyBlessing, AvengeTavernSpells,
    Tormentor, KeywordDjinn, Wildfire, HandDeathRandom, HandDeathMurloc, HandDeathShield, HandRallyMurloc, MudForager,
    HandScout, HandChorus, Bulotron, OpeningBlast, GoldenGuard, CryptStalker, RelentlessSentry,
    GrowOnDeathrattle, OpeningHighestDamage, OpeningAdjacentStats, HandMurlocNeighbors, DeathBlessing, AvengeBlessing,
    DiscardClone, HealthOnAttackGain, AvengeHand, TavernAttackOnDeathrattle, RallyTavern, RotOoze, DiscardGrowth, DeathTide,
    SeaGlass, OpeningDeityStats, PagleReward, TimewarpBoar, Rylak, BonusKeywords, RallyDeathHand, DeathElementals
}

internal sealed record CombatReaction(ReactionKind Kind, int Amount, int Health = 0)
{
    private static readonly string[] Names = ["RALLIEMENT", "MAIN-MORT", "MAIN-DIVINITE", "MAIN-PIRATE", "MORT-DIVINITE",
        "INVOCATION-DIVINITE", "VENGEANCE-DIVINITE", "GAIN-DIVINITE", "DETRUIT-TUEUR", "PERTE-BOUCLIER",
        "RALLIEMENT-LIMON", "MORT-LIMON", "REPLICATION", "DELUGE", "CRANE", "MOMIFICATION",
        "AUTOMATE", "PROTOTYPE", "PROTOTYPE-UTILISE", "CREATION-MORTE-VIVANTE", "HOMME-DE-MAINS",
        "GAIN-REINCARNATION", "GAIN-MORT-ALLIEE", "AUTODESTRUCTION-ATTAQUE", "GAIN-ATTAQUE-ALLIEE",
        "GAIN-MORT", "DEGATS-ALLIES-MORT", "CHEVALIER-ETERNEL", "INVOCATION-CHEVALIER-ETERNEL",
        "GEMMES-MORT-HURANS", "GEMMES-MORT-ADJACENTS", "GEMMES-MORT-AMELIORE", "GEMMES-RALLIEMENT-SOI",
        "GEMMES-RALLIEMENT-AUTRES", "GEMMES-RALLIEMENT-AMELIORE", "GEMMES-SUR-RALLIEMENT", "GEMMES-SUR-MOT-CLE",
        "GEMMES-MULTIPLICATEUR", "GEMMES-VENGEANCE-PV", "GEMMES-VENGEANCE-AMELIORE", "GEMMES-SUR-DEGATS",
        "GEMMES-SUR-MORT-RACLE", "GEMMES-ROOGUG", "GEMMES-BOUCLIER", "GEMMES-AGGEM", "GEMMES-TRANSFERT",
        "ORDRES-REINE", "SOUFFLE-DRAGON", "ANNEAU-BRILLANT", "SORT-REPETE", "INVOCATION-AUTOMATE",
        "BOUCLIER-SUR-ATTAQUE", "BOUCLIER-SUR-MECA", "MARTEAU-BOUCLIER", "MARTEAU-DORE-BOUCLIER", "VENGEANCE-PV-MAX",
        "RALLIEMENT-RACLE", "DUC-DEFAUSSE", "GOLDRINN", "SEIGNEUR-EGOUTS", "ATQ-BETE-INVOQUEE", "KODO-FIDELE",
        "MORT-ATQ-DIVINITE", "GEMMES-MOT-CLE-AUTRES", "SINDOREI", "MORT-ATQ-MORTS-VIVANTS",
        "MORT-RACLE-ATQ-MORTS-VIVANTS", "GAIN-MORT-BETE", "EXCEDENT-PLATEAU", "EXCEDENT-PV-MAX",
        "GAIN-INVOCATION-MORT-VIVANT", "GOULE-ACABRA", "LEVIATHAN", "RALLIEMENT-BENEDICTION", "VENGEANCE-SORTS",
        "TOURMENTEUR", "DJINN-MOT-CLE", "FEU-BROUSSE", "MAIN-RACLE-ALEATOIRE", "MAIN-RACLE-MURLOC",
        "MAIN-RACLE-BOUCLIER", "MAIN-RALLIEMENT-MURLOC", "FOURRAGEUR", "ECLAIREUR-MAIN", "CHORALE-MAIN", "BULOTRON",
        "BOUM-OUVERTURE", "GARDE-DOREE", "MISSION-CRYPTES", "SENTINELLE-IMPLACABLE",
        "SAUROLISQUE", "FEU-OUVERTURE", "STATS-VOISINS", "MAIN-VOISINS-MURLOCS", "BENEDICTION-RACLE", "BENEDICTION-VENGEANCE",
        "COPIE-DEFAUSSE", "PV-SUR-ATQ", "MAIN-VENGEANCE", "SORT-ATQ-MORT-RACLE", "SORT-RALLIEMENT",
        "POURRITURE-LIMON", "ATQ-PV-DEFAUSSE", "MAREE-RACLE",
        "VERRE-RALLIEMENT", "STATS-DIVINITE-OUVERTURE", "PAGLE-TRIPLE", "SANGLIER-CHRONODISTORDU", "RYLAK-RACLE",
        "MOTS-CLES-BONUS", "MAIN-RALLIEMENT-RACLE", "STATS-ELEMENTAIRES-RACLE"];

    public bool RequiresHand => Kind is ReactionKind.RallyHand or ReactionKind.DeathHand or ReactionKind.HandDeity or
        ReactionKind.HandPirates or ReactionKind.RallyOoze or ReactionKind.DeathOoze or ReactionKind.Replicate or ReactionKind.DragonFlood or
        ReactionKind.UndeadCreation or ReactionKind.AvengeHand or ReactionKind.DiscardClone or ReactionKind.RotOoze or
        ReactionKind.PagleReward or ReactionKind.TimewarpBoar or ReactionKind.RallyDeathHand;
    public bool RequiresDeity => Kind is ReactionKind.HandDeity or ReactionKind.DeathStats or ReactionKind.SummonDeity or
        ReactionKind.AvengeDeity or ReactionKind.BuffDeity or ReactionKind.DeathAttack;
    public bool RequiresGems => Kind is ReactionKind.GemDeathQuilboars or ReactionKind.GemDeathAdjacent or ReactionKind.GemRallySelf or
        ReactionKind.GemRallyOthers or ReactionKind.GemOnRally or ReactionKind.GemOnKeyword or ReactionKind.GemShield or
        ReactionKind.GemRoogug or ReactionKind.GemAggem or ReactionKind.GemOnKeywordOthers;
    private static bool UsesHealth(ReactionKind kind) => kind is ReactionKind.HandDeity or ReactionKind.SummonDeity or
        ReactionKind.AvengeDeity or ReactionKind.ShieldLossBuff or ReactionKind.Replicate or ReactionKind.ScarletSkull or
        ReactionKind.Automaton or ReactionKind.Prototype or ReactionKind.SpentPrototype or ReactionKind.GainOnReborn or
        ReactionKind.GainOnFriendlyDeath or ReactionKind.GemDeathUpgrade or ReactionKind.HammerShieldLoss or
        ReactionKind.GoldenHammerShieldLoss or ReactionKind.DiscardDuke or ReactionKind.GainOnBeastDeath or
        ReactionKind.ExcessWarband or ReactionKind.ExcessHighestHealth or ReactionKind.GainOnUndeadSummon or ReactionKind.Leviathan or
        ReactionKind.Tormentor or ReactionKind.MudForager or ReactionKind.CryptStalker or ReactionKind.DiscardClone or ReactionKind.RotOoze or
        ReactionKind.SeaGlass or ReactionKind.PagleReward or ReactionKind.TimewarpBoar or ReactionKind.DeathElementals;

    public CombatReaction AfterReborn() => Kind switch
    {
        ReactionKind.SpentPrototype => this with { Kind = ReactionKind.Prototype },
        ReactionKind.Leviathan => this with { Health = Amount },
        ReactionKind.HammerShieldLoss => this with { Amount = 1, Health = 1 },
        ReactionKind.GoldenHammerShieldLoss => this with { Amount = 2, Health = 2 },
        _ => this
    };

    public string Syntax => $"{Names[(int)Kind]}/{Amount}" + (UsesHealth(Kind) ? $"/{Health}" : "");

    internal static CombatReaction? Parse(string input)
    {
        if (input.Length == 0) return null;
        var terms = input.Split('/');
        int index = Array.IndexOf(Names, terms[0]);
        if (index >= 0)
        {
            var kind = (ReactionKind)index;
            if (terms.Length == (UsesHealth(kind) ? 3 : 2) &&
                int.TryParse(terms[1], NumberStyles.None, CultureInfo.InvariantCulture, out int amount) && amount is >= 0 and <= 1000 &&
                (kind != ReactionKind.Bulotron || amount is 2 or 3) &&
                (amount > 0 || kind == ReactionKind.GemDeathUpgrade) &&
                (UsesHealth(kind) || amount <= 2 || kind == ReactionKind.DeathHand && amount == 4 ||
                    kind == ReactionKind.DeathDamageAllies && amount == 5 ||
                    kind == ReactionKind.Goldrinn && amount is 5 or 6 or 10 or 12 ||
                    kind >= ReactionKind.GemDeathQuilboars && amount <= 8))
            {
                if (!UsesHealth(kind)) return new(kind, amount);
                if (int.TryParse(terms[2], NumberStyles.None, CultureInfo.InvariantCulture, out int health) && health is >= 0 and <= 1000 &&
                    (kind != ReactionKind.Tormentor || amount is 3 or 6) &&
                    (kind != ReactionKind.MudForager || amount is 1 or 2 && health <= amount) &&
                    (kind != ReactionKind.CryptStalker || amount is 10 or 20 && health <= 15) &&
                    (kind != ReactionKind.DiscardClone || amount is 3 or 6 && health <= amount) &&
                    (kind != ReactionKind.RotOoze || amount is 1 or 2 && health <= 2) &&
                    (kind != ReactionKind.SeaGlass || amount is 2 or 3 && health <= 2) &&
                    (kind != ReactionKind.PagleReward || amount is 1 or 2 && health <= 1) &&
                    (kind != ReactionKind.TimewarpBoar || amount is 1 or 2 && health <= 3) &&
                    (kind != ReactionKind.Leviathan || amount is 3 or 6 && health >= amount) &&
                    (kind != ReactionKind.Replicate || health > 0) && (amount > 0 || health > 0))
                    return new(kind, amount, health);
            }
        }
        throw new FormatException($"Réaction de combat invalide : {input}");
    }
}

internal static partial class Combat
{
    private sealed partial class Reactions(DeityState? deity, int? handCount, Random random, CombatHandState? state = null,
        int? automata = null, int undeadAttack = 0, int knights = 0, CombatEffectValues? gems = null, GemTrinkets? gemTrinkets = null,
        int? tentacle = null, string[]? secrets = null, bool balance3722 = false, CombatEffectValues? beasts = null,
        CombatEffectValues? spells = null, Fighter?[]? handMinions = null)
    {
        private static readonly CombatTrait[] BonusKeywords = [CombatTrait.Shield, CombatTrait.Reborn, CombatTrait.Resilient,
            CombatTrait.Taunt, CombatTrait.Venom, CombatTrait.Windfury];
        public bool Balance3722 => balance3722;
        private int? pendingTentacle = tentacle;
        private int? automatonCount = automata;
        private int knightDeaths = knights;
        private int? hand = handCount is >= 0 and <= 10 ? handCount : null;
        private readonly List<CombatHandCard>? cards = state is { CanResolveDiscards: true } ? [.. state.Cards] : null;
        private int oozeDiscards = state?.OozeDiscards ?? 0;
        private int combatDiscards;
        private int beastAttack, beastHealth;
        private int undeadAttackGained;
        private int spellAttack = spells?.Attack ?? 0;
        private int spellHealth = spells?.Health ?? 0;
        public IReadOnlyList<Unit>? Warband { private get; set; }
        private readonly List<Fighter?>? handFighters = handMinions is null ? null : [.. handMinions];
        public DeityState? Deity => deity;

        public void TriggerBattlecry(Unit? source, IReadOnlyList<Unit> allies)
        {
            if (source is not { Health: > 0, Template.Battlecry: { } effect }) return;
            switch (effect.Kind)
            {
                case ReactionKind.DeathHand:
                    AddCards(effect.Amount, allies);
                    break;
                case ReactionKind.RallyBlessing:
                    AddCards(effect.Amount, allies, CombatHandCard.GoldrinnBlessing);
                    break;
                case ReactionKind.GemDeathUpgrade:
                    UpgradeGems(effect.Amount, effect.Health);
                    break;
                case ReactionKind.BonusKeywords:
                    for (int i = 0; i < effect.Amount; i++)
                    {
                        var missing = BonusKeywords.Where(keyword => !source.Has(keyword)).ToArray();
                        if (missing.Length == 0) break;
                        GrantKeyword(source, missing[random.Next(missing.Length)], allies);
                    }
                    break;
            }
        }

        public void StartDeityStats(IReadOnlyList<Unit> board)
        {
            if (deity is null) return;
            foreach (var unit in board)
                if (unit.Health > 0 && unit.Template.Reaction is { Kind: ReactionKind.OpeningDeityStats } effect)
                    Buff(unit, Scale(deity.Attack, effect.Amount), Scale(deity.Health, effect.Amount));
        }

        public void RallySeaGlass(Unit attacker)
        {
            if (attacker.Template.Reaction is not { Kind: ReactionKind.SeaGlass } glass || attacker.TimewarpRemaining == 0) return;
            attacker.TimewarpRemaining--;
            Buff(attacker, Scale(attacker.Attack, glass.Amount - 1), Scale(attacker.MaxHealth, glass.Amount - 1));
        }

        public void RewardAttackKill(Unit attacker, IReadOnlyList<Unit> targets, IReadOnlyList<Unit> allies)
        {
            if (attacker.Template.Reaction is not { Kind: ReactionKind.PagleReward } pagle || attacker.TimewarpRemaining == 0 ||
                !targets.Any(unit => unit.Health <= 0 && ReferenceEquals(unit.Killer, attacker))) return;
            attacker.TimewarpRemaining = 0;
            AddCards(pagle.Amount, allies.Where(unit => unit.Health > 0));
        }

        public void RewardTimewarpBoarDeaths(IReadOnlyList<Unit> board)
        {
            int fallen = board.Count(unit => unit.Health <= 0 && unit.Template.Reaction?.Kind == ReactionKind.TimewarpBoar);
            if (fallen == 0) return;
            var survivors = board.Where(unit => unit.Health > 0);
            foreach (var unit in board)
            {
                if (unit.Template.Reaction is not { Kind: ReactionKind.TimewarpBoar } boar || unit.TimewarpRemaining == 0) continue;
                int progress = 3 - unit.TimewarpRemaining + fallen;
                unit.TimewarpRemaining = 3 - progress % 3;
                // The reward goes to hand. Its random identity and stats are unavailable.
                AddCards(boar.Amount * (progress / 3), survivors);
            }
        }

        public void StartBulotron(IReadOnlyList<Unit> board)
        {
            for (int i = 0; i < board.Count; i++)
            {
                if (board[i].Health <= 0 || board[i].Template.Reaction is not { Kind: ReactionKind.Bulotron } source) continue;
                Reinforce(i - 1, source.Amount);
                Reinforce(i + 1, source.Amount);
            }

            void Reinforce(int position, int extra)
            {
                if (position < 0 || position >= board.Count || board[position].Health <= 0) return;
                var target = board[position];
                if (target.Has(CombatTrait.Shield)) target.ShieldHits += extra;
                else GrantKeyword(target, CombatTrait.Shield, board);
            }
        }

        public void StartHandEffects(List<Unit> board)
        {
            if (handFighters is null) return;
            var minions = handFighters.OfType<Fighter>().ToArray();
            if (minions.Length == 0) return;
            int attack = (int)Math.Min(int.MaxValue, minions.Sum(card => (long)card.Attack));
            int health = (int)Math.Min(int.MaxValue, minions.Sum(card => (long)card.Health));
            for (int i = 0; i < board.Count; i++)
            {
                var ally = board[i];
                if (ally.Template.Reaction is { Kind: ReactionKind.HandChorus } chorus)
                    Buff(ally, Scale(attack, chorus.Amount), Scale(health, chorus.Amount));
                if (ally.Template.Reaction is { Kind: ReactionKind.HandMurlocNeighbors } gift)
                {
                    if (i > 0) BuffMurloc(board[i - 1], gift.Amount);
                    if (i + 1 < board.Count) BuffMurloc(board[i + 1], gift.Amount);
                }
            }
            foreach (var scout in minions)
            {
                if (board.Count >= 7) break;
                if (scout.Reaction is not { Kind: ReactionKind.HandScout } effect) continue;
                var copy = new Unit(scout with
                {
                    Attack = Scale(scout.Attack, effect.Amount),
                    Health = Scale(scout.Health, effect.Amount),
                    MaxHealth = null
                }) { FromHand = true };
                board.Add(copy);
                Summoned(copy, board);
            }

            void BuffMurloc(Unit target, int times)
            {
                if (target.Tribes.HasFlag(CombatTribes.Murloc)) Buff(target, Scale(attack, times), Scale(health, times));
            }
        }

        public void StartAdjacentStats(IReadOnlyList<Unit> board)
        {
            for (int i = 0; i < board.Count; i++)
            {
                if (board[i].Template.Reaction is not { Kind: ReactionKind.OpeningAdjacentStats } effect) continue;
                var left = i > 0 ? board[i - 1] : null;
                var right = i + 1 < board.Count ? board[i + 1] : null;
                int attack = (int)Math.Min(int.MaxValue, (long)(left?.Attack ?? 0) + (right?.Attack ?? 0));
                int health = (int)Math.Min(int.MaxValue, (long)(left?.Health ?? 0) + (right?.Health ?? 0));
                Buff(board[i], Scale(attack, effect.Amount), Scale(health, effect.Amount));
            }
        }

        public IEnumerable<Unit> HandSummons(CombatReaction effect)
        {
            if (handFighters is null) yield break;
            var choices = handFighters.OfType<Fighter>().Where(card =>
                effect.Kind is not (ReactionKind.HandDeathMurloc or ReactionKind.HandRallyMurloc or ReactionKind.MudForager) ||
                card.Tribes.HasFlag(CombatTribes.Murloc)).ToArray();
            if (choices.Length == 0) yield break;
            if (effect.Kind == ReactionKind.HandDeathRandom)
            {
                var chosen = choices[choices.Length == 1 ? 0 : random.Next(choices.Length)];
                int bonus = 10 * effect.Amount;
                var copy = new Unit(chosen) { FromHand = true };
                copy.GainAttack(bonus);
                copy.GainHealth(bonus);
                yield return copy;
                yield break;
            }
            bool byAttack = effect.Kind is ReactionKind.HandRallyMurloc or ReactionKind.MudForager;
            int priorSummons = effect.Kind == ReactionKind.MudForager ? effect.Amount - effect.Health : 0;
            foreach (var chosen in choices.OrderByDescending(card => byAttack ? card.Attack : card.Health)
                .Skip(priorSummons).Take(effect.Amount - priorSummons))
                yield return new Unit(chosen with { Traits = chosen.Traits |
                    (effect.Kind == ReactionKind.HandDeathShield ? CombatTrait.Shield : CombatTrait.None) }) { FromHand = true };
        }

        public void FillForagerSlots(List<Unit> board, ref int cursor)
        {
            if (handFighters is null || board.Count == 7) return;
            // New copies enter directly to the right of their summoner, one slot at a time.
            foreach (var source in board.ToArray())
            {
                if (board.Count >= 7) break;
                if (source.Health <= 0 || source.ForagerRemaining <= 0 ||
                    source.Template.Reaction is not { Kind: ReactionKind.MudForager } forager) continue;
                int position = board.IndexOf(source) + 1;
                foreach (var copy in HandSummons(forager with { Health = source.ForagerRemaining }).Take(7 - board.Count))
                {
                    source.ForagerRemaining--;
                    board.Insert(position, copy);
                    if (cursor >= position) cursor++;
                    Summoned(copy, board);
                }
            }
        }

        public int DukeBonus(CombatReaction duke) => Scale(duke.Amount, duke.Health + combatDiscards);

        public void UpgradeRallySpells(Unit attacker)
        {
            if (attacker.Template.Reaction is not { Kind: ReactionKind.RallyTavern } contortionist) return;
            spellAttack += contortionist.Amount;
            spellHealth += contortionist.Amount;
        }

        public static int Scale(int value, int factor) => (int)Math.Min(int.MaxValue, (long)value * factor);

        public void Buff(Unit unit, int attack, int health)
        {
            int previousAttack = unit.Attack, previousHealth = unit.MaxHealth;
            unit.GainAttack(attack);
            unit.GainHealth(health);
            if (unit.Attack > previousAttack && unit.Health > 0 && Warband is not null)
                foreach (var ally in Warband)
                    if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.HealthOnAttackGain } growth)
                        unit.GainHealth(3 * growth.Amount);
            if (unit.Template.Reaction is { Kind: ReactionKind.BuffDeity } copy)
                deity?.Gift(Scale(unit.Attack - previousAttack, copy.Amount), Scale(unit.MaxHealth - previousHealth, copy.Amount));
        }

        public void StrengthenBeasts(int amount, IEnumerable<Unit> allies)
        {
            StrengthenBeasts(amount, amount, allies);
        }

        private void StrengthenBeasts(int attack, int health, IEnumerable<Unit> allies)
        {
            beastAttack += attack;
            beastHealth += health;
            foreach (var ally in allies)
                if (ally.Health > 0 && ally.Tribes.HasFlag(CombatTribes.Beast)) Buff(ally, attack, health);
        }

        public void StrengthenUndead(int amount, IEnumerable<Unit> allies)
        {
            undeadAttack += amount;
            undeadAttackGained += amount;
            foreach (var ally in allies)
                if (ally.Health > 0 && ally.Has(CombatTrait.Undead)) Buff(ally, amount, 0);
        }

        public void ExcessSummon(Unit summon, IEnumerable<Unit> allies)
        {
            var living = allies.Where(unit => unit.Health > 0).ToArray();
            foreach (var ally in living)
                switch (ally.Template.Reaction)
                {
                    case { Kind: ReactionKind.ExcessWarband } bonus:
                        foreach (var target in living) Buff(target, bonus.Amount, bonus.Health);
                        break;
                    case { Kind: ReactionKind.ExcessHighestHealth } bonus:
                        int health = living.Max(unit => unit.Health);
                        var highest = living.Where(unit => unit.Health == health).ToArray();
                        Buff(highest[random.Next(highest.Length)], bonus.Amount, bonus.Health);
                        break;
                    case { Kind: ReactionKind.GainOnUndeadSummon } bonus when summon.Has(CombatTrait.Undead):
                        Buff(ally, 3 * bonus.Amount, 3 * bonus.Health);
                        break;
                }
        }

        public void AddCards(int amount, IEnumerable<Unit> allies, CombatHandCard card = CombatHandCard.Other, Fighter? fighter = null)
        {
            if (hand is not int count || count >= 10) return;
            int gained = Math.Min(10 - count, amount);
            hand = count + gained;
            for (int i = 0; i < gained; i++)
            {
                cards?.Add(card);
                handFighters?.Add(fighter ?? (card == CombatHandCard.Ooze
                    ? new Fighter(2, 1, Traits: CombatTrait.Aberration, Tribes: CombatTribes.Aberration) : null));
                foreach (var ally in allies)
                {
                    switch (ally.Template.Reaction)
                    {
                        case { Kind: ReactionKind.HandDeity } gift:
                            deity?.Gift(gift.Amount, gift.Health);
                            break;
                        case { Kind: ReactionKind.HandPirates } pirates:
                            var targets = allies.Where(unit => unit != ally && unit.Has(CombatTrait.Pirate)).ToArray();
                            if (targets.Length == 0) break;
                            for (int draw = 0; draw < pirates.Amount; draw++)
                                Buff(targets.Length == 1 ? targets[0] : targets[random.Next(targets.Length)], 2, 2);
                            break;
                    }
                }
            }
        }

        public bool DiscardTwo(IEnumerable<Unit> allies)
        {
            if (cards is null || cards.Count(card => card != CombatHandCard.Protected) < 2) return false;
            List<(CombatHandCard Card, Fighter? Fighter)>? returned = null;
            for (int i = 0; i < 2; i++)
            {
                int index = cards.FindLastIndex(card => card != CombatHandCard.Protected);
                var card = cards[index];
                var fighter = handFighters is not null && index < handFighters.Count ? handFighters[index] : null;
                cards.RemoveAt(index);
                if (handFighters is not null && index < handFighters.Count) handFighters.RemoveAt(index);
                combatDiscards++;
                foreach (var ally in allies)
                    if (ally.Template.Reaction is { Kind: ReactionKind.DiscardDuke } duke)
                        Buff(ally, duke.Amount, duke.Amount);
                if (fighter is not null)
                    foreach (var ally in allies)
                        if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.DiscardGrowth } growth)
                        {
                            const CombatTrait keywords = CombatTrait.Taunt | CombatTrait.Shield | CombatTrait.Reborn |
                                CombatTrait.Windfury | CombatTrait.Venom | CombatTrait.Poison | CombatTrait.Resilient | CombatTrait.Stealth;
                            var living = allies.ToArray();
                            foreach (var (_, trait, _) in TraitMap)
                                if (fighter.Traits.HasFlag(trait) && (keywords & trait) != 0)
                                    GrantKeyword(ally, trait, living);
                            Buff(ally, Scale(fighter.Attack, growth.Amount), Scale(fighter.Health, growth.Amount));
                        }
                if (card == CombatHandCard.Ooze)
                {
                    int health = ++oozeDiscards;
                    int attack = 2 * health;
                    foreach (var ally in allies) Buff(ally, attack, health);
                    deity?.Gift(attack, health);
                }
                GemTrinketsAfterDiscard(allies);
                foreach (var ally in allies)
                {
                    if (ally.Health <= 0 || ally.CloneRemaining <= 0) continue;
                    ally.CloneRemaining--;
                    (returned ??= []).Add((card, fighter));
                }
            }
            hand = cards.Count;
            if (returned is not null)
                foreach (var copy in returned) AddCards(1, allies, copy.Card, copy.Fighter);
            return true;
        }

        public void Summoned(Unit summon, IEnumerable<Unit> allies, bool applyUndeadAttack = true)
        {
            bool beast = summon.Tribes.HasFlag(CombatTribes.Beast);
            // Opening stats already include the persistent aura. Apply it only to new bodies.
            if (beast && (beastAttack > 0 || beastHealth > 0 || !summon.FromHand && beasts is not null))
                Buff(summon, beastAttack + (summon.FromHand ? 0 : beasts?.Attack ?? 0),
                    beastHealth + (summon.FromHand ? 0 : beasts?.Health ?? 0));
            // "Chaque fois" precedes Banana Slammer's "Une fois que", regardless of position.
            if (beast)
                foreach (var source in allies)
                    if (source != summon && source.Health > 0 &&
                        source.Template.Reaction is { Kind: ReactionKind.Leviathan } leviathan)
                        Buff(summon, leviathan.Health + leviathan.Amount * source.SummonBonuses++, 0);
            foreach (var ally in allies)
            {
                if (ally == summon || ally.Health <= 0) continue;
                switch (ally.Template.Reaction)
                {
                    case { Kind: ReactionKind.BananaSlammer } banana when beast:
                        Buff(summon, Scale(summon.Attack, banana.Amount), 0);
                        break;
                    case { Kind: ReactionKind.LoyalKodo } kodo when ally.SummonBonuses < 3:
                        ally.SummonBonuses++;
                        Buff(summon, Scale(ally.Attack, kodo.Amount), Scale(ally.MaxHealth, kodo.Amount));
                        break;
                }
            }
            if (summon.Has(CombatTrait.Undead))
            {
                if (applyUndeadAttack) summon.GainAttack(summon.FromHand ? undeadAttackGained : undeadAttack);
                if (summon.Template.Reaction is { Kind: ReactionKind.EternalKnight } knight)
                    Buff(summon, 4 * knightDeaths * knight.Amount, 2 * knightDeaths * knight.Amount);
                foreach (var ally in allies)
                {
                    if (ally != summon && ally.Template.Reaction is { Kind: ReactionKind.ArmsDealer } dealer)
                        Buff(summon, dealer.Amount, 0);
                    if (ally.Template.Reaction is { Kind: ReactionKind.GainOnUndeadSummon } bonus)
                        Buff(ally, bonus.Amount, bonus.Health);
                }
            }
            if (summon.Template.Reaction?.Kind == ReactionKind.Automaton && automatonCount is int count)
            {
                automatonCount = count + 1;
                foreach (var ally in allies)
                    if (ally != summon && ally.Template.Reaction is { Kind: ReactionKind.Automaton } automaton)
                        Buff(ally, (balance3722 ? 4 : 3) * automaton.Amount, 2 * automaton.Amount);
            }
            if (summon.Tribes.HasFlag(CombatTribes.Mech))
            {
                var board = allies.Where(ally => ally.Health > 0).ToArray();
                foreach (var ally in board)
                {
                    if (ally == summon || ally.Template.Reaction is not { Kind: ReactionKind.Deflect } deflect) continue;
                    Buff(ally, deflect.Amount, 0);
                    GrantKeyword(ally, CombatTrait.Shield, board);
                }
            }
            if (!summon.Has(CombatTrait.Aberration)) return;
            foreach (var ally in allies)
            {
                if (ally == summon || ally.Health <= 0) continue;
                if (ally.Template.Reaction is { Kind: ReactionKind.Tormentor } tormentor)
                    Buff(summon, Scale(tormentor.Amount, 1 + tormentor.Health + combatDiscards), 0);
                if (ally.Template.Reaction is not { Kind: ReactionKind.SummonDeity } effect) continue;
                Buff(ally, effect.Amount, effect.Health);
                deity?.Gift(effect.Amount, effect.Health);
            }
        }

        public void AfterReborn(Unit reborn, IEnumerable<Unit> allies)
        {
            foreach (var ally in allies)
                if (ally != reborn && ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.GainOnReborn } gift)
                    Buff(ally, gift.Amount, gift.Health);
        }

        public void AfterAttack(Unit attacker, List<Unit> allies)
        {
            foreach (var ally in allies)
                if (ally.Health > 0 && ally.Template.Reaction is { Kind: ReactionKind.GainOnFriendlyAttack } gift)
                    Buff(ally, gift.Amount, 0);
            if (attacker.Template.Reaction?.Kind == ReactionKind.DestroyAfterAttack) attacker.Health = 0;
        }

        public void OnDeaths(List<Unit> board, int deaths, bool friendly, int fallenKnights = 0)
        {
            knightDeaths += fallenKnights;
            foreach (var unit in board)
            {
                if (unit.Health <= 0) continue;
                switch (unit.Template.Reaction)
                {
                    case { Kind: ReactionKind.GainOnAnyDeath } all:
                        Buff(unit, Scale(all.Amount, deaths), 0);
                        break;
                    case { Kind: ReactionKind.GainOnFriendlyDeath } avenge when friendly:
                        Buff(unit, Scale(avenge.Amount, deaths), Scale(avenge.Health, deaths));
                        break;
                    case { Kind: ReactionKind.CryptStalker } stalker when friendly && unit.MissionRemaining > 0:
                        unit.MissionRemaining -= deaths;
                        if (unit.MissionRemaining <= 0) StrengthenUndead(stalker.Amount, board);
                        break;
                    case { Kind: ReactionKind.TavernAttackOnDeathrattle } tiger when friendly:
                        spellAttack += 2 * tiger.Amount * board.Count(dead => dead.Health <= 0 && HasDeathrattle(dead.Template));
                        break;
                    case { Kind: ReactionKind.EternalKnight } knight when fallenKnights > 0:
                        Buff(unit, 4 * fallenKnights * knight.Amount, 2 * fallenKnights * knight.Amount);
                        break;
                    case { Kind: ReactionKind.GemOnDeathrattleDeath } gift when friendly:
                        UpgradeGems(gift.Amount * board.Count(dead => dead.Health <= 0 && HasDeathrattle(dead.Template)), 0);
                        break;
                    case { Kind: ReactionKind.UndeadAttackOnDeathrattleDeath } shade when friendly:
                        StrengthenUndead(shade.Amount * board.Count(dead => dead.Health <= 0 && HasDeathrattle(dead.Template)), board);
                        break;
                    case { Kind: ReactionKind.GainOnBeastDeath } hyena when friendly:
                        int beastDeaths = board.Count(dead => dead.Health <= 0 && dead.Tribes.HasFlag(CombatTribes.Beast));
                        Buff(unit, hyena.Amount * beastDeaths, hyena.Health * beastDeaths);
                        break;
                }
            }
        }

        public Unit BuildAutomaton(int multiplier, CombatTrait traits, bool reborn = false)
        {
            int count = automatonCount ?? 0;
            var bot = new Unit(new Fighter(multiplier * (3 + (balance3722 ? 4 : 3) * count), 2 * multiplier * (count + 2), 2, traits,
                Reaction: new(ReactionKind.Automaton, multiplier, count), Tribes: CombatTribes.Mech, Golden: multiplier == 2));
            if (reborn) bot.Health -= 4 * multiplier - 1;
            return bot;
        }

        public void BeforeDefending(Unit defender, IReadOnlyList<Unit> allies)
        {
            if (defender.Template.Reaction is not { Kind: ReactionKind.GuardShield } guard) return;
            var targets = allies.Where(ally => ally != defender && ally.Health > 0 && !ally.Has(CombatTrait.Shield)).ToArray();
            if (targets.Length > guard.Amount) random.Shuffle(targets);
            foreach (var target in targets.Take(guard.Amount)) GrantKeyword(target, CombatTrait.Shield, allies);
        }

        public void FillTentacleSlot(List<Unit> board)
        {
            if (board.Count >= 7 || pendingTentacle is not int stats) return;
            pendingTentacle = null;
            var summoned = new Unit(new(stats, stats, Traits: CombatTrait.Taunt, Tribes: CombatTribes.Beast));
            board.Add(summoned);
            Summoned(summoned, board);
        }

        public void FillPrototypeSlots(List<Unit> board, ref int cursor)
        {
            if (automatonCount is null || board.Count == 7) return;
            const CombatTrait copyable = CombatTrait.Taunt | CombatTrait.Shield | CombatTrait.Reborn | CombatTrait.Venom |
                CombatTrait.Windfury | CombatTrait.Resilient | CombatTrait.Poison | CombatTrait.Stealth;
            for (int i = 0; i < board.Count && board.Count < 7; i++)
            {
                var source = board[i];
                if (source.PrototypeUsed || source.Template.Reaction is not { Kind: ReactionKind.Prototype } prototype) continue;
                source.PrototypeUsed = true;
                var bot = BuildAutomaton(prototype.Amount, source.Effects & copyable);
                board.Insert(i + 1, bot);
                if (cursor > i) cursor++;
                Summoned(bot, board);
            }
        }

        public void UndeadDeathrattle(CombatReaction effect, IEnumerable<Unit> allies)
        {
            var targets = allies.Where(unit => unit.Has(CombatTrait.Undead) &&
                (effect.Kind == ReactionKind.ScarletSkull || !unit.Has(CombatTrait.Reborn))).ToList();
            if (effect.Kind == ReactionKind.ScarletSkull)
            {
                if (targets.Count > 0) Buff(targets[targets.Count == 1 ? 0 : random.Next(targets.Count)], effect.Amount, effect.Health);
                return;
            }
            for (int i = 0; i < effect.Amount && targets.Count > 0; i++)
            {
                int index = targets.Count == 1 ? 0 : random.Next(targets.Count);
                GrantKeyword(targets[index], CombatTrait.Reborn, allies.ToArray());
                targets.RemoveAt(index);
            }
        }

        public void ShieldLost(List<Unit> allies, int count)
        {
            if (count == 0) return;
            foreach (var source in allies)
                if (source.Health > 0 && source.Template.Reaction is
                    { Kind: ReactionKind.ShieldLossBuff or ReactionKind.HammerShieldLoss or ReactionKind.GoldenHammerShieldLoss } buff)
                    foreach (var target in allies)
                        if (target.Health > 0) Buff(target, Scale(buff.Amount, count), Scale(buff.Health, count));
        }

        public void Avenge(List<Unit> previousBoard, int deaths, List<Unit> opponent, Reactions opponentEffects,
            IReadOnlyList<Unit>? rebuilt = null)
        {
            foreach (var ally in previousBoard)
            {
                if (ally.Health <= 0 || ally.Template.Reaction is not { Kind: ReactionKind.AvengeDeity or
                    ReactionKind.GemAvengeUpgrade or ReactionKind.GemAvengeHealth or ReactionKind.AvengeHighestHealth or
                    ReactionKind.AvengeTavernSpells or ReactionKind.RelentlessSentry or ReactionKind.AvengeBlessing or
                    ReactionKind.AvengeHand } effect) continue;
                int threshold = effect.Kind switch
                {
                    ReactionKind.GemAvengeUpgrade => 5,
                    ReactionKind.AvengeHighestHealth => 4,
                    ReactionKind.RelentlessSentry => 4,
                    _ => 3
                };
                ally.Avenge += deaths;
                int triggers = ally.Avenge / threshold;
                ally.Avenge %= threshold;
                if (triggers == 0) continue;
                int amount = Scale(effect.Amount, triggers);
                switch (effect.Kind)
                {
                    case ReactionKind.AvengeHand:
                        AddCards(amount, rebuilt ?? previousBoard);
                        break;
                    case ReactionKind.AvengeDeity: deity?.Gift(amount, Scale(effect.Health, triggers)); break;
                    case ReactionKind.AvengeBlessing:
                        CastHeroCombatSpell(effect with { Amount = amount }, rebuilt ?? previousBoard);
                        break;
                    case ReactionKind.RelentlessSentry:
                        GrantKeyword(ally, CombatTrait.Taunt, previousBoard);
                        GrantKeyword(ally, CombatTrait.Reborn, previousBoard);
                        break;
                    case ReactionKind.AvengeTavernSpells:
                        spellAttack += 2 * amount;
                        spellHealth += amount;
                        break;
                    case ReactionKind.GemAvengeHealth: UpgradeGems(0, amount); break;
                    case ReactionKind.GemAvengeUpgrade:
                        UpgradeGems(amount, amount);
                        AddCards(amount, previousBoard.Where(unit => unit.Health > 0));
                        break;
                    case ReactionKind.AvengeHighestHealth:
                        for (int hit = 0; hit < amount; hit++)
                            DamageHighestHealth(ally, opponent, opponentEffects);
                        break;
                }
            }
        }

        public void DamageHighestHealth(Unit source, List<Unit> opponent, Reactions opponentEffects, int multiplier = 1)
        {
            if (source.Attack <= 0 || !opponent.Any(unit => unit.Health > 0)) return;
            int health = opponent.Max(unit => unit.Health);
            var targets = opponent.Where(unit => unit.Health == health).ToArray();
            var target = targets[targets.Length == 1 ? 0 : random.Next(targets.Length)];
            if (target.Has(CombatTrait.Shield))
            {
                if (target.SpendShieldHit()) opponentEffects.ShieldLost(opponent, 1);
                return;
            }
            target.Health -= Scale(source.Attack, multiplier);
            if (target.Health <= 0) target.Killer = source;
            opponentEffects.OnBloodGemDamage(target);
        }
    }
}
