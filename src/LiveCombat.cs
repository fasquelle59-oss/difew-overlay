namespace Vigie;

internal sealed record RivalBoard(int Round, Observation[] Board, int? Player = null, string? Hero = null,
    string? Name = null, int? Rank = null);

internal sealed record VisibleDuel(string Match, int Turn, Observation[] Friendly, Observation[] Enemy,
    int? Tier, int? EnemyTier, int? Life, int? Armor, int? Cap, DateTime ShownAt, FirstExchange? Exchange = null,
    DeitySpec? FriendlyDeity = null, DeitySpec? EnemyDeity = null, int? FriendlyHand = null,
    CombatHandState? FriendlyHandState = null, bool EnemyDeityUnknown = false, CombatUndeadBonuses? UndeadAttack = null,
    CombatBloodGems? BloodGems = null, CombatTentacles? Tentacles = null, CombatSecrets? Secrets = null,
    bool BeforeOpeningEffects = false, CombatBeastBonuses? Beasts = null, bool UnknownCombatSecret = false,
    VisibleCombatHand? FriendlySummons = null, VisibleCombatHand? EnemySummons = null, bool EnemyStartApplied = false,
    CombatHandState? EnemyHandState = null)
{
    public int Round => (Turn + 1) / 2;
    public bool Fresh(DateTime now) => now >= ShownAt && now - ShownAt <= TimeSpan.FromMinutes(3);
}

internal sealed partial class PowerParser
{
    private sealed record AwaitingDuel(VisibleDuel Duel, int Attacker, int Defender, int? Rival, string? Hero);

    private readonly Dictionary<int, AwaitingDuel> pendingDuels = [];
    private readonly Dictionary<int, VisibleDuel> presentedDuels = [];
    private readonly Dictionary<int, RivalBoard> observedRivals = [];
    private int visualTurn, lastRecordedDuelTurn;
    private bool? visualFight;
    private bool visualEnded;
    private int visibleAttacker, visibleDefender;
    private VisibleDuel? visibleDuel;
    public int DuelPresentations { get; private set; }

    private void ResetVisualFight()
    {
        visualTurn = visibleAttacker = visibleDefender = lastRecordedDuelTurn = 0;
        visualFight = null;
        visualEnded = false;
        visibleDuel = null;
        lastCombatResult = null;
        pendingDuels.Clear();
        earthOpening.Clear();
        learnedAssemblers.Clear();
        presentedDuels.Clear();
        observedRivals.Clear();
    }

    private void RecordDuel(int attackerId, Entity attacker, int defenderId, Entity defender, bool friendlyAttack, AwaitingDuel? opening)
    {
        if (lastRecordedDuelTurn >= turn) return;
        var confirmed = ReadDuel(attackerId, attacker, defenderId, defender, friendlyAttack);
        bool reuseOpening = opening is not null && opening.Attacker == attackerId && opening.Defender == defenderId &&
            (defender.Card is "BG37_182" or "BG37_182_G" || confirmed?.Duel is { Exchange: not null } current &&
                current.Friendly.Concat(current.Enemy).All(unit => unit.Health > 0) &&
                opening.Duel.Friendly.Concat(opening.Duel.Enemy).All(unit => unit.Health > 0));
        var captured = reuseOpening ? opening! with { Duel = opening!.Duel with { BeforeOpeningEffects = true } } : confirmed;
        if (captured is null) return;
        if (battleTrace is { } trace) CaptureAssemblerSources(trace);
        pendingDuels[turn] = captured;
        CaptureEarthOpening(captured.Duel);
        lastRecordedDuelTurn = turn;
        if (pendingDuels.Count > 4) pendingDuels.Remove(pendingDuels.Keys.Min());
    }

    private AwaitingDuel? ReadDuel(int attackerId, Entity attacker, int defenderId, Entity defender, bool friendlyAttack)
    {
        if (match is null || gameMode != "Solo" || lastRecordedDuelTurn >= turn || (turn & 1) != 0) return null;
        var (player, other) = Players();
        if (player is null || other is null) return null;
        var rituals = ReadRituals();
        var gems = ReadAppliedGems();
        var assemblers = ReadAssemblers();
        var left = Board(player, rituals: rituals, appliedGems: gems, assemblers: assemblers);
        var right = Board(other, rituals: rituals, appliedGems: gems, assemblers: assemblers);
        if (left.Length == 0 || right.Length == 0) return null;
        var hero = GetHero(player);
        int? life = hero?.Number("HEALTH") - (hero?.Number("DAMAGE") ?? 0);
        int from = FindPosition(friendlyAttack ? left : right, attacker);
        int to = FindPosition(friendlyAttack ? right : left, defender);
        var exchange = from >= 0 && to >= 0 ? new FirstExchange(friendlyAttack, from, to) : null;
        var hand = ReadCombatHand(player);
        var opposingHand = ReadSummonHand(other, right, false);
        bool enemyAwake = right.Any(x => DeitySpec.IsCard(x.Id));
        var enemyDeity = enemyAwake ? null : ReadEnemyDeity(other);
        int? rival = IdentifyRival(player, other, hero);
        var duel = new VisibleDuel(match, turn, left, right, player.Number("PLAYER_TECH_LEVEL"),
            opponentTier ?? CombatOpponentTier(other, rival), life,
            hero?.Number("ARMOR"), ReadDamageCap(), default, exchange,
            left.Any(x => DeitySpec.IsCard(x.Id)) ? null : ReadDeity(player),
            enemyDeity, hand?.Cards.Length, hand, !enemyAwake && enemyDeity is null && Get(gameEntity).Number("BACON_GLOBAL_OLD_GOD_DBID") is > 0,
            ReadUndeadAttack(player, other), ReadBloodGems(player, other), ReadTentacles(player, other, left, right),
            ReadCombatSecrets(player, other), Beasts: ReadBeastBonuses(player, other),
            UnknownCombatSecret: HasUnknownCombatSecret(player, other),
            FriendlySummons: ReadSummonHand(player, left, true), EnemySummons: opposingHand,
            EnemyHandState: opposingHand is { Complete: true } && right.Any(card => CombatImport.IsDiscardGrowth(card.Id))
                ? ReadCombatHand(other) : null);
        var enemyHero = rival is int owner ? RivalHero(owner) : null;
        return new(duel, attackerId, defenderId, rival, enemyHero?.Card);
    }

    private Entity? RivalHero(int player) => entities.Values.FirstOrDefault(e => e.Number("PLAYER_ID") == player &&
        e.Get("BACON_DUMMY_PLAYER") != "1") is { } seat ? GetHero(seat) : null;

    private int? CombatOpponentTier(Entity other, int? rival)
    {
        var avatar = GetHero(other);
        var actualHero = rival is int id ? RivalHero(id) : null;
        return new[] { avatar?.Number("TECH_LEVEL"), avatar?.Number("PLAYER_TECH_LEVEL"),
            actualHero?.Number("TECH_LEVEL"), actualHero?.Number("PLAYER_TECH_LEVEL") }
            .FirstOrDefault(tier => tier is >= 1 and <= 7);
    }

    private RivalBoard[] RivalRoster(Entity? player, Entity? tavern)
    {
        int? own = player?.Number("PLAYER_ID"), shop = tavern?.Number("PLAYER_ID");
        var named = playerNames.Where(item => item.Value is >= 1 and <= 8 && item.Value != own && item.Value != shop &&
            RivalIdentity.Label(item.Key, "") is not null).GroupBy(item => item.Value).ToDictionary(g => g.Key, g => g.First().Key);
        var seats = entities.Values.Where(e => e != player && e != tavern && e.Get("BACON_DUMMY_PLAYER") != "1" &&
            e.Number("PLAYER_ID") is >= 1 and <= 8).GroupBy(e => e.Number("PLAYER_ID")!.Value).ToDictionary(g => g.Key, g => g.First());
        return observedRivals.Keys.Concat(named.Keys).Concat(seats.Keys).Where(id => id is >= 1 and <= 8 && id != own && id != shop)
            .Distinct().Take(7).Select(id =>
        {
            var old = observedRivals.GetValueOrDefault(id) ?? new RivalBoard(0, [], id);
            var seat = seats.GetValueOrDefault(id);
            var hero = seat is null ? null : GetHero(seat);
            string? knownHero = hero is not null && RivalIdentity.Label(EntityName(hero), hero.Card) is not null && hero.Card.Length > 0
                ? hero.Card : old.Hero;
            int? rank = seat?.Number("PLAYER_LEADERBOARD_PLACE") ?? hero?.Number("PLAYER_LEADERBOARD_PLACE");
            return old with { Name = named.GetValueOrDefault(id), Hero = knownHero, Rank = rank is >= 1 and <= 8 ? rank : null };
        }).OrderBy(rival => rival.Rank ?? 9).ThenBy(rival => rival.Player).ToArray();
    }

    private VisibleCombatHand? ReadSummonHand(Entity side, Observation[] board, bool local)
    {
        if (side.Number("PLAYER_ID") is not int owner) return null;
        var hand = entities.Values.Where(e => e.Number("CONTROLLER") == owner && e.Get("ZONE") is "HAND" or "3")
            .OrderBy(e => e.Number("ZONE_POSITION")).ToArray();
        if (!board.Any(card => CombatImport.IsHandSummoner(card.Id)) && !hand.Any(card => CombatImport.IsHandScout(card.Card)))
            return null;
        if (hand.Length > 10 || !local && hand.Length == 0) return null;
        var known = Board(side, hand: true);
        var minions = hand.Where(e => e.Get("CARDTYPE") is "MINION" or "4" && e.Number("ATK") is >= 0 &&
            e.Number("HEALTH") is > 0).Select(e => e.Number("ZONE_POSITION")).ToHashSet();
        var candidates = known.Where(e => minions.Contains(e.Slot) && e.Health > 0).ToArray();
        bool complete = hand.Select((e, i) => e.Number("ZONE_POSITION") == i + 1).All(x => x) &&
            known.Length == hand.Length &&
            hand.Count(e => e.Get("CARDTYPE") is "MINION" or "4") == candidates.Length;
        return new(candidates, hand.Length, complete);
    }

    private CombatHandState? ReadCombatHand(Entity player)
    {
        if (player.Number("PLAYER_ID") is not int owner) return null;
        var controlled = entities.Values.Where(entity => entity.Number("CONTROLLER") == owner).ToArray();
        var hand = controlled.Where(entity => entity.Get("ZONE") is "HAND" or "3")
            .OrderBy(entity => entity.Number("ZONE_POSITION")).ToArray();
        if (hand.Length > 10 || hand.Where((entity, index) => entity.Number("ZONE_POSITION") != index + 1).Any()) return null;
        var enchantment = controlled.FirstOrDefault(e => e.Card == "BG36_305pe" && e.Get("ZONE") is "PLAY" or "1");
        int? discards = enchantment is null ? 0 : enchantment.Number("TAG_SCRIPT_DATA_NUM_1");
        return new(hand.Select(entity => entity.Get("CANT_DISCARD") == "1" ? CombatHandCard.Protected : entity.Card switch
        {
            "BG36_305" => CombatHandCard.Ooze,
            "BG37_320" => CombatHandCard.GoldrinnBlessing,
            "" => CombatHandCard.Unknown,
            _ => CombatHandCard.Other
        }).ToArray(), discards);
    }

    private int? IdentifyRival(Entity player, Entity other, Entity? hero)
    {
        var enemyHero = GetHero(other);
        string[] ghostTags = ["OPPONENT_SIDE_GHOSTLY", "1609", "BACON_IS_KEL_THUZAD", "1423"];
        if (ghostTags.Any(tag => Get(gameEntity).Get(tag) == "1" || player.Get(tag) == "1" ||
            hero?.Get(tag) == "1" || other.Get(tag) == "1" || enemyHero?.Get(tag) == "1")) return null;

        int? scheduled = hero?.Number("NEXT_OPPONENT_PLAYER_ID") ?? hero?.Number("1360") ??
            player.Number("NEXT_OPPONENT_PLAYER_ID") ?? player.Number("1360");
        int? current = other.Number("BACON_CURRENT_COMBAT_PLAYER_ID") ?? other.Number("2989");
        if (scheduled is not > 0 || current is > 0 && current != scheduled || scheduled == player.Number("PLAYER_ID"))
            return null;
        return scheduled;
    }

    private DeitySpec? ReadDeity(Entity? player)
    {
        var game = Get(gameEntity);
        if (player is null || game.Number("BACON_GLOBAL_OLD_GOD_DBID") is not > 0) return null;
        return DeitySpec.Observed(game.Number("BACON_GLOBAL_OLD_GOD_DBID"), game.Number("BACON_GLOBAL_OLD_GOD_SUMMON_REQ"),
            player.Number("BACON_OLD_GOD_ATTACK"), player.Number("BACON_OLD_GOD_HEALTH"));
    }

    private DeitySpec? ReadEnemyDeity(Entity player)
    {
        int? owner = player.Number("PLAYER_ID");
        var secrets = entities.Values.Where(e => e.Card == "BG_OldGod" && e.SecretTurn == turn &&
            e.Get("ZONE") == "SECRET" && e.Number("CONTROLLER") == owner).Take(2).ToArray();
        if (secrets is [var secret])
        {
            var observed = DeitySpec.Observed(secret.Number("BACON_EVOLUTION_CARD_ID") ?? secret.Number("TAG_SCRIPT_DATA_NUM_6"),
                secret.Number("QUEST_PROGRESS_TOTAL"),
                secret.Number("BACON_EVOLUTION_CARD_OVERWRITE_ATK") ?? secret.Number("TAG_SCRIPT_DATA_NUM_2"),
                secret.Number("BACON_EVOLUTION_CARD_OVERWRITE_HEALTH") ?? secret.Number("TAG_SCRIPT_DATA_NUM_3"));
            if (observed is not null)
            {
                int? remaining = secret.Number("TAG_SCRIPT_DATA_NUM_1");
                return remaining is > 0 && remaining < observed.Required ? observed with { Remaining = remaining } : observed;
            }
        }
        return player.DeityAttackTurn == turn && player.DeityHealthTurn == turn ? ReadDeity(player) : null;
    }

    private Dictionary<Entity, int> ReadRituals()
    {
        var rituals = new Dictionary<Entity, int>();
        foreach (var enchantment in entities.Values)
            if (enchantment.Card == "BG37_900e" && enchantment.Get("ZONE") is "PLAY" or "1" &&
                enchantment.Number("ATTACHED") is int attached && entities.TryGetValue(attached, out var minion) &&
                minion.Number("CONTROLLER") == enchantment.Number("CONTROLLER"))
                rituals[minion] = Math.Min(7, rituals.GetValueOrDefault(minion) + 1);
        return rituals;
    }

    private IEnumerable<(int Id, Entity Host, Entity Enchantment)> ActiveAssemblerEnchantments()
    {
        foreach (var enchantment in entities.Values)
        {
            if (enchantment.Card is not ("BG32_172e" or "BG32_172_Ge") || enchantment.Get("ZONE") is not ("PLAY" or "1") ||
                enchantment.Number("ATTACHED") is not int id || !entities.TryGetValue(id, out var minion) ||
                minion.Get("ZONE") is not ("PLAY" or "1") || minion.Number("CONTROLLER") != enchantment.Number("CONTROLLER")) continue;
            yield return (id, minion, enchantment);
        }
    }

    private Dictionary<Entity, CombatAssemblers> ReadAssemblers()
    {
        var attached = new Dictionary<Entity, CombatAssemblers>();
        var groups = ActiveAssemblerEnchantments().ToLookup(item => item.Host);
        foreach (var group in groups)
        {
            var enchantments = group.ToArray();
            if (enchantments is [var item] && GetAssemblerOrigin(item.Enchantment, item.Host, item.Id) is { } origin &&
                learnedAssemblers.TryGetValue(origin, out var observation) && observation.Turn < turn && observation.Count > 1)
            {
                attached[group.Key] = origin.Card == "BG32_172e" ? new(observation.Count, 0, PriorTurn: observation.Turn)
                    : new(0, observation.Count, PriorTurn: observation.Turn);
                continue;
            }
            int normal = enchantments.Count(item => item.Enchantment.Card == "BG32_172e");
            attached[group.Key] = new(Math.Min(7, normal), Math.Min(7, enchantments.Length - normal));
        }
        return attached;
    }

    private CombatSecrets? ReadCombatSecrets(Entity player, Entity opponent)
    {
        var friendly = Pending(player, requireCurrentTurn: false);
        var enemy = Pending(opponent, requireCurrentTurn: true);
        return friendly.Length == 0 && enemy.Length == 0 ? null : new(friendly, enemy);

        string[] Pending(Entity side, bool requireCurrentTurn)
        {
            if (side.Number("PLAYER_ID") is not int owner) return [];
            return entities.Where(pair => pair.Value.Number("CONTROLLER") == owner &&
                    pair.Value.Get("ZONE") is "SECRET" or "7" && (!requireCurrentTurn || pair.Value.SecretTurn == turn) &&
                    CombatSecrets.Supports(pair.Value.Card))
                .OrderBy(pair => pair.Key).Select(pair => pair.Value.Card).Distinct(StringComparer.Ordinal).ToArray();
        }
    }

    private bool HasUnknownCombatSecret(Entity player, Entity opponent)
    {
        int? self = player.Number("PLAYER_ID"), rival = opponent.Number("PLAYER_ID");
        return entities.Values.Any(entity => entity.Get("ZONE") is "SECRET" or "7" &&
            entity.Number("CONTROLLER") is int owner &&
            (owner == self || owner == rival && entity.SecretTurn == turn) &&
            (entity.Card.Length == 0 || entity.Card.StartsWith("TB_Bacon_Secrets_", StringComparison.Ordinal) ||
                entity.Number("SECRET") == 1) &&
            !CombatSecrets.Supports(entity.Card));
    }

    private CombatTentacles? ReadTentacles(Entity player, Entity opponent, Observation[] friendly, Observation[] enemy)
    {
        int? self = Pending(player, friendly), rival = Pending(opponent, enemy);
        return self is null && rival is null ? null : new(self, rival);

        int? Pending(Entity side, Observation[] board)
        {
            if (board.Length < 7 || board.Any(unit => unit.Id.StartsWith("BG23_HERO_201pt", StringComparison.Ordinal))) return null;
            int? owner = side.Number("PLAYER_ID");
            if (owner is null) return null;
            var active = entities.Where(pair => pair.Value.Card == "BG23_HERO_201p" && pair.Value.Number("CONTROLLER") == owner &&
                pair.Value.Get("ZONE") is "PLAY" or "1").Take(2).ToArray();
            if (active.Length != 1) return null;
            if (entities.Values.Any(entity => entity.CreatedTurn == turn && entity.EnteredPlayTurn == turn &&
                entity.Number("CONTROLLER") == owner && entity.Number("CREATOR") == active[0].Key &&
                entity.Card.StartsWith("BG23_HERO_201pt", StringComparison.Ordinal))) return null;
            return (active[0].Value.Number("TAG_SCRIPT_DATA_NUM_1") ?? 2) is >= 2 and <= 10000 and var stats ? stats : null;
        }
    }

    private CombatUndeadBonuses? ReadUndeadAttack(Entity player, Entity opponent)
    {
        int? local = player.Number("PLAYER_ID"), rival = opponent.Number("PLAYER_ID");
        int friendly = Bonus(local, "BG25_011pe"), enemy = Bonus(rival, "BG25_011pe");
        int friendlyKnights = Bonus(local, "BG25_008pe"), enemyKnights = Bonus(rival, "BG25_008pe");
        return (friendly, enemy, friendlyKnights, enemyKnights) == (0, 0, 0, 0)
            ? null : new(friendly, enemy, friendlyKnights, enemyKnights);

        int Bonus(int? owner, string card) => entities.Values.Where(entity => entity.Card == card &&
                entity.Number("CONTROLLER") == owner && entity.Get("ZONE") is "PLAY" or "1")
            .Select(entity => entity.Number("TAG_SCRIPT_DATA_NUM_1") ?? 0).Where(value => value is >= 0 and <= 10000)
            .DefaultIfEmpty().Max();
    }

    private CombatBeastBonuses? ReadBeastBonuses(Entity player, Entity opponent)
    {
        var friendly = ReadBeastBonus(player, false);
        var enemy = ReadBeastBonus(opponent, true);
        return CombinedBonuses(friendly, enemy, ReadSpellBonus(player, false), ReadSpellBonus(opponent, true));
    }

    private CombatEffectValues? ReadSpellBonus(Entity owner, bool current)
    {
        // The anonymous combat player may only expose the counters on the transfer enchantment.
        Entity? transfer = null;
        if (owner.Number("PLAYER_ID") is int id)
        {
            var matches = entities.Values.Where(e => e.Card == "Bacon_TagTransferPlayerE" &&
                e.Number("CONTROLLER") == id && e.Get("ZONE") is "PLAY" or "1" &&
                (!current || e.EnteredPlayTurn == turn)).Take(2).ToArray();
            if (matches.Length == 1) transfer = matches[0];
        }
        int Value(string tag, int observed) => observed == turn ? owner.Number(tag) ?? 0 :
            transfer?.Number(tag) ?? (current ? 0 : owner.Number(tag) ?? 0);
        int attack = Value("TAVERN_SPELL_ATTACK_INCREASE", owner.SpellAttackTurn);
        int health = Value("TAVERN_SPELL_HEALTH_INCREASE", owner.SpellHealthTurn);
        return attack is >= 0 and <= 10000 && health is >= 0 and <= 10000 && (attack > 0 || health > 0)
            ? new(attack, health) : null;
    }

    private static CombatBeastBonuses? CombinedBonuses(CombatEffectValues? friendly, CombatEffectValues? enemy,
        CombatEffectValues? friendlySpells, CombatEffectValues? enemySpells) =>
        friendly is null && enemy is null && friendlySpells is null && enemySpells is null
            ? null : new(friendly, enemy, friendlySpells, enemySpells);

    private CombatEffectValues? ReadBeastBonus(Entity owner, bool current)
    {
        if (owner.Number("PLAYER_ID") is not int id) return null;
        var values = entities.Values.Where(e => e.Card == "BG34_Giant_362pe" &&
                e.Number("CONTROLLER") == id && e.Get("ZONE") is "PLAY" or "1" &&
                (!current || e.EnteredPlayTurn == turn))
            .Select(e => (Attack: e.Number("TAG_SCRIPT_DATA_NUM_1"), Health: e.Number("TAG_SCRIPT_DATA_NUM_2")))
            .Distinct().Take(2).ToArray();
        return values is [{ Attack: >= 0 and <= 10000 and int attack, Health: >= 0 and <= 10000 and int health }]
            ? new(attack, health) : null;
    }

    private CombatBeastBonuses? PlacementBeasts(RecruitmentBonuses bonuses)
    {
        var previous = presentedDuels.GetValueOrDefault(2 * opponentRound);
        var known = previous is not null && previous.Enemy.Select(x => x.Id).SequenceEqual(opponent.Select(x => x.Id))
            ? previous.Beasts : null;
        return CombinedBonuses(bonuses.Goldrinn, known?.Enemy, bonuses.TavernSpells, known?.EnemySpells);
    }

    private CombatEffectValues? ReadBloodGemBonus(Entity side, bool requireCurrentTurn)
    {
        if (side.Number("PLAYER_ID") is not int owner) return null;
        var enchantments = entities.Values.Where(e => e.Card == "BG26_159pe" && e.Number("CONTROLLER") == owner &&
            e.Get("ZONE") is "PLAY" or "1" && (!requireCurrentTurn || e.GemEnchantTurn == turn));
        var sizes = enchantments.Select(e => (Attack: e.Number("TAG_SCRIPT_DATA_NUM_1") ?? 0,
                Health: e.Number("TAG_SCRIPT_DATA_NUM_2") ?? 0))
            .Distinct().Take(2).ToArray();
        return sizes is [{ Attack: >= 0 and <= 10000, Health: >= 0 and <= 10000 } size]
            ? new(size.Attack + 1, size.Health + 1) : null;
    }

    private CombatBloodGems? ReadBloodGems(Entity player, Entity opponent)
    {
        var friendly = ReadBloodGemBonus(player, requireCurrentTurn: false);
        var enemy = ReadBloodGemBonus(opponent, requireCurrentTurn: true);
        var friendlyTrinkets = Trinkets(player, requireCurrentTurn: false);
        var enemyTrinkets = Trinkets(opponent, requireCurrentTurn: true);
        return friendly is null && enemy is null && friendlyTrinkets is null && enemyTrinkets is null
            ? null : new(friendly, enemy, friendlyTrinkets, enemyTrinkets);

        GemTrinkets? Trinkets(Entity side, bool requireCurrentTurn)
        {
            int? owner = side.Number("PLAYER_ID");
            var cards = entities.Values.Where(e => e.Number("CONTROLLER") == owner && e.Get("ZONE") is "PLAY" or "1" &&
                e.Card is "BG30_MagicItem_546" or "BG30_MagicItem_402" or "BG32_MagicItem_904" or "BG30_MagicItem_442" or
                "BG32_MagicItem_808" or "BG32_MagicItem_808t").ToLookup(e => e.Card);
            var earrings = cards["BG32_MagicItem_808"].Select(e => new BloodEarring(4, 1, Remaining(e)))
                .Concat(cards["BG32_MagicItem_808t"].Select(e => new BloodEarring(5, 2, Remaining(e)))).ToArray();
            return cards.Count == 0 ? null : new(cards["BG30_MagicItem_546"].Count(), cards["BG30_MagicItem_402"].Count(),
                cards["BG32_MagicItem_904"].Count(), cards["BG30_MagicItem_442"].Count(), Earrings: earrings.Length == 0 ? null : earrings);

            int? Remaining(Entity e) => !requireCurrentTurn || e.EarringCounterTurn == turn
                ? e.Number("TAG_SCRIPT_DATA_NUM_1") : null;
        }
    }

    private Dictionary<Entity, CombatEffectValues> ReadAppliedGems()
    {
        var attached = entities.Where(pair => pair.Value.Card is "BG20_GEMe" or "BG20_GEMe2" &&
            pair.Value.Get("ZONE") is "PLAY" or "1" or "SETASIDE" or "6" && pair.Value.Number("ATTACHED") is > 0)
            .GroupBy(pair => pair.Value.Number("ATTACHED")!.Value);
        var result = new Dictionary<Entity, CombatEffectValues>();
        foreach (var group in attached)
        {
            if (!entities.TryGetValue(group.Key, out var minion) || minion.Get("ZONE") is not ("PLAY" or "1")) continue;
            var modifiers = group.Where(pair => pair.Value.Number("CONTROLLER") == minion.Number("CONTROLLER"))
                .OrderByDescending(pair => pair.Key).Select(pair => pair.Value).ToArray();
            var aggregate = modifiers.FirstOrDefault(e => e.Card == "BG20_GEMe2");
            if (aggregate is not null)
            {
                result[minion] = new(Extract(aggregate, "TAG_SCRIPT_DATA_NUM_1"), Extract(aggregate, "TAG_SCRIPT_DATA_NUM_2"));
                continue;
            }
            if (modifiers.Length > 0) result[minion] = new(Sum("TAG_SCRIPT_DATA_NUM_1"), Sum("TAG_SCRIPT_DATA_NUM_2"));

            int Sum(string tag) => (int)Math.Min(int.MaxValue, modifiers.Sum(entity => (long)Extract(entity, tag)));
        }
        return result;

        static int Extract(Entity entity, string tag) => entity.Number(tag) is >= 0 and <= 100000 and var value ? value : 0;
    }

    private static int FindPosition(Observation[] board, Entity entity)
    {
        if (entity.Number("ZONE_POSITION") is not int slot || slot <= 0) return -1;
        int found = Array.FindIndex(board, unit => unit.Slot == slot);
        return found >= 0 && board[found].Id == entity.Card && Array.FindLastIndex(board, unit => unit.Slot == slot) == found
            ? found : -1;
    }

    private VisibleDuel? DisplayedDuel => visualEnded ? null : visibleDuel;
    private bool VisualCombat => !visualEnded && (visualFight ?? (visualTurn > 0 && (visualTurn & 1) == 0));

    // PowerTaskList only gates presentation. Combat values always come from GameState.
    private void ReadVisualCombat(string line, int start)
    {
        if (match is null || !battlegrounds) return;
        var message = line.AsSpan(start).Trim();
        if (message.StartsWith("BLOCK_START BlockType=ATTACK ".AsSpan(), StringComparison.Ordinal))
        {
            visibleAttacker = visibleDefender = 0;
            return;
        }
        if (!message.StartsWith("TAG_CHANGE Entity=".AsSpan(), StringComparison.Ordinal)) return;
        if (message.StartsWith("TAG_CHANGE Entity=GameEntity tag=".AsSpan(), StringComparison.Ordinal))
        {
            var value = message["TAG_CHANGE Entity=GameEntity tag=".Length..];
            if (value.StartsWith("TURN value=".AsSpan(), StringComparison.Ordinal) &&
                int.TryParse(value["TURN value=".Length..], out int phase) && visualTurn != phase)
            {
                bool finishingAnimation = visualFight == true && (visualTurn & 1) == 0 && phase == visualTurn + 1;
                visualTurn = phase;
                if (!finishingAnimation)
                {
                    visualFight = null;
                    visibleAttacker = visibleDefender = 0;
                    visibleDuel = null;
                }
            }
            else if (value.SequenceEqual("BACON_IN_COMBAT_PHASE value=1")) visualFight = true;
            else if (value.SequenceEqual("BACON_IN_COMBAT_PHASE value=0"))
            {
                visualFight = false;
                visibleDuel = null;
                visibleAttacker = visibleDefender = 0;
            }
            else if (value.SequenceEqual("STATE value=COMPLETE"))
            {
                visualEnded = true;
                visibleDuel = null;
            }
            return;
        }
        int fightTurn = visualFight == true && (visualTurn & 1) != 0 ? visualTurn - 1 : visualTurn;
        if (!VisualCombat || visibleDuel is not null || !pendingDuels.TryGetValue(fightTurn, out var pending)) return;
        bool attack = message.EndsWith(" tag=ATTACKING value=1".AsSpan(), StringComparison.Ordinal);
        bool defend = message.EndsWith(" tag=DEFENDING value=1".AsSpan(), StringComparison.Ordinal);
        if (!attack && !defend) return;
        var change = TagChange().Match(message.ToString());
        int id = ParseId(change.Groups[1].Value);
        if (attack)
        {
            if (visibleAttacker != 0) visibleDefender = 0;
            visibleAttacker = id;
        }
        if (defend) visibleDefender = id;
        if (visibleAttacker != pending.Attacker || visibleDefender != pending.Defender ||
            LogTime(line, startedAt) is not DateTime shownAt) return;
        visibleDuel = pending.Duel with { ShownAt = shownAt };
        if (presentedDuels.Count < 120) presentedDuels[fightTurn] = visibleDuel;
        if (pending.Rival is int idAtCombat && (observedRivals.ContainsKey(idAtCombat) || observedRivals.Count < 7))
            observedRivals[idAtCombat] = new(visibleDuel.Round, visibleDuel.Enemy, idAtCombat, pending.Hero);
        pendingDuels.Remove(fightTurn);
        DuelPresentations++;
    }
}

internal static class RivalIdentity
{
    internal static string? Label(string? name, string? id)
    {
        if (id?.Contains("BaconShopBob", StringComparison.OrdinalIgnoreCase) == true ||
            id?.Contains("Bartender", StringComparison.OrdinalIgnoreCase) == true || string.IsNullOrWhiteSpace(name)) return null;
        var label = name.Split('#', 2)[0].Trim();
        return label.Length == 0 || label.Equals("Bob le barman", StringComparison.OrdinalIgnoreCase) ||
            label.Equals("Bartender Bob", StringComparison.OrdinalIgnoreCase) ? null : label;
    }


    internal static Dictionary<int, RivalBoard> Ranked(IEnumerable<RivalBoard> rivals, int slots) =>
        rivals.Where(rival => rival.Rank >= 1 && rival.Rank <= slots).GroupBy(rival => rival.Rank!.Value)
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());
}
