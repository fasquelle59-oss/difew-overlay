using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Vigie;

internal sealed record Observation(string Id, string Name, int Attack, int Health, int Tier, int Slot, string Flags,
    int PartnerCopies = 0, bool PartnerPassable = false, CombatEffectValues? EffectValues = null,
    int? Price = null, bool? Frozen = null, bool SpecialOffer = false, int Rituals = 0, CombatEffectValues? AppliedGems = null,
    CombatAssemblers? Assemblers = null, bool PrototypeSummonObserved = false, int? MaxHealth = null,
    int? ShieldHits = null)
{
    public string Summary => Attack > 0 || Health > 0 ? $"{Attack}/{Health}" : "—";
}

internal sealed record CombatEffectValues(int Attack, int Health);
internal sealed record RecruitPower(string Id, int? Cost, bool? Ready);

internal sealed record RecruitmentBonuses(CombatEffectValues? BloodGems, CombatEffectValues? Goldrinn,
    CombatEffectValues? TavernSpells);

internal sealed record LiveState(
    string Hero = "", string Opponent = "", int Round = 0, bool Fight = false, int? Tier = null,
    int? Gold = null, int? Life = null, int? Armor = null, int? Triples = null, int? Place = null,
    bool Active = false, string Mode = "Mode non précisé", Observation[]? Board = null,
    Observation[]? Shop = null, Observation[]? OpposingBoard = null, string? MatchId = null, int OpponentRound = 0,
    int? OpponentTier = null, string HeroPower = "", Observation[]? Hand = null, DateTime? ObservedAt = null,
    string[]? Choices = null, int? UpgradeCost = null, DateTime? RecruitmentStartedAt = null, int? DamageCap = null,
    VisibleDuel? PresentedDuel = null, bool InCombatAnimation = false, DeitySpec? Deity = null,
    DuoPartner? Partner = null, DuoTransfer[]? Transfers = null, RivalBoard[]? Rivals = null,
    RecruitPower? Power = null, int? RollCost = null, bool? ShopFrozen = null, bool RecruitControlsObserved = false,
    int? HandSize = null, CombatResult? LastCombatResult = null, CombatBeastBonuses? PlacementBonuses = null,
    VisibleCombatHand? PlacementHand = null, RecruitmentBonuses? Bonuses = null)
{
    public string Phase => Place is not null ? "Partie terminée" : !Active ? "En attente" :
        Round < 1 ? "Préparation" : Fight ? "Combat" : "Recrutement";
}

internal sealed record ReplayMoment(int Round, string Phase, int? Life, int? Armor, int? Gold, int? Level,
    Observation[] Board, Observation[] Shop, Observation[] Opponent, int? OpponentLevel = null,
    int? RecruitmentSeconds = null, int? DamageCap = null, DeitySpec? Deity = null, DuoPartner? Partner = null,
    ReplayRecruitment? Recruitment = null);
internal sealed record ReplayRecruitment(Observation[] Hand, RecruitPower? Power, int? RollCost, int? UpgradeCost, bool? Frozen);
internal sealed record DecisionContext(Observation[] Shop, Observation[] Board, ReplayRecruitment Recruitment,
    int? Armor, bool ChoicePending);
internal sealed record ShopDecision(int Round, string Action, string? Target, int? Gold, int? Life, int? Tier,
    string[] Shop, string[] Board, string[] Hand, DecisionContext? Context = null,
    string? PlayedCard = null, string[]? ChoiceOffers = null, int? TargetSlot = null);
internal sealed record Replay(string Id, ReplayMoment[] Timeline, ShopDecision[]? Decisions = null,
    CombatTrace[]? Combats = null, DuoTransfer[]? Transfers = null, string? HeroId = null)
{
    public bool Improves(Replay previous)
    {
        int decisions = Decisions?.Length ?? 0;
        int oldDecisions = previous.Decisions?.Length ?? 0;
        int decisionContexts = Decisions?.Count(x => x.Context is not null) ?? 0;
        int oldDecisionContexts = previous.Decisions?.Count(x => x.Context is not null) ?? 0;
        if (Timeline.Length < previous.Timeline.Length || decisions < oldDecisions || decisionContexts < oldDecisionContexts ||
            Combats is not { } current)
            return false;
        if (previous.Combats is not { } old) return true;
        int steps = current.Sum(x => x.Steps.Length), oldSteps = old.Sum(x => x.Steps.Length);
        int complete = current.Count(x => x.EndObserved), oldComplete = old.Count(x => x.EndObserved);
        int timed = Timeline.Count(x => x.RecruitmentSeconds is not null);
        int oldTimed = previous.Timeline.Count(x => x.RecruitmentSeconds is not null);
        int capped = Timeline.Count(x => x.DamageCap is not null), oldCapped = previous.Timeline.Count(x => x.DamageCap is not null);
        int samples = current.Count(x => x.Opening is not null), oldSamples = old.Count(x => x.Opening is not null);
        int known = current.Count(x => x.Outcome != BattleOutcome.Unknown), oldKnown = old.Count(x => x.Outcome != BattleOutcome.Unknown);
        int exchanges = current.Count(x => x.Opening?.Exchange is not null), oldExchanges = old.Count(x => x.Opening?.Exchange is not null);
        int contexts = Timeline.Count(x => x.Partner is not null || x.Deity is not null);
        int oldContexts = previous.Timeline.Count(x => x.Partner is not null || x.Deity is not null);
        int deityOpenings = current.Count(x => x.Opening?.FriendlyDeity is not null);
        int oldDeityOpenings = old.Count(x => x.Opening?.FriendlyDeity is not null);
        int hands = current.Count(x => x.Opening?.FriendlyHand is not null), oldHands = old.Count(x => x.Opening?.FriendlyHand is not null);
        int discards = current.Count(x => x.Opening?.FriendlyHandState?.CanResolveDiscards == true);
        int oldDiscards = old.Count(x => x.Opening?.FriendlyHandState?.CanResolveDiscards == true);
        int enemyGods = current.Count(x => x.Opening?.EnemyDeity is not null), oldEnemyGods = old.Count(x => x.Opening?.EnemyDeity is not null);
        int undeadBonuses = current.Count(x => x.Opening?.UndeadAttack is not null);
        int oldUndeadBonuses = old.Count(x => x.Opening?.UndeadAttack is not null);
        int rituals = Rituals(current), oldRituals = Rituals(old);
        int gems = GemObservations(current), oldGems = GemObservations(old);
        int gemDetails = GemDetails(current), oldGemDetails = GemDetails(old);
        int scriptValues = EffectValues(current), oldScriptValues = EffectValues(old);
        int earthBonuses = EarthBonuses(current), oldEarthBonuses = EarthBonuses(old);
        int learnedRattles = LearnedRattles(current), oldLearnedRattles = LearnedRattles(old);
        int prototypeSummons = PrototypeSummons(current), oldPrototypeSummons = PrototypeSummons(old);
        int maxima = Maxima(current), oldMaxima = Maxima(old);
        int stackedShields = StackedShields(current), oldStackedShields = StackedShields(old);
        int tentacles = current.Count(x => x.Opening?.Tentacles is not null), oldTentacles = old.Count(x => x.Opening?.Tentacles is not null);
        int secrets = current.Count(x => x.Opening?.Secrets is not null), oldSecrets = old.Count(x => x.Opening?.Secrets is not null);
        int summonHands = SummonHandEvidence(current), oldSummonHands = SummonHandEvidence(old);
        int corrected = current.Count(x => x.Opening?.BeforeOpeningEffects == true);
        int oldCorrected = old.Count(x => x.Opening?.BeforeOpeningEffects == true);
        int shops = Timeline.Count(x => x.Recruitment is not null), oldShops = previous.Timeline.Count(x => x.Recruitment is not null);
        int transfers = Transfers?.Length ?? 0, oldTransfers = previous.Transfers?.Length ?? 0;
        if (steps < oldSteps || complete < oldComplete || timed < oldTimed || capped < oldCapped || samples < oldSamples ||
            known < oldKnown || exchanges < oldExchanges || contexts < oldContexts || deityOpenings < oldDeityOpenings ||
            transfers < oldTransfers || hands < oldHands || discards < oldDiscards || enemyGods < oldEnemyGods || undeadBonuses < oldUndeadBonuses ||
            scriptValues < oldScriptValues || earthBonuses < oldEarthBonuses || learnedRattles < oldLearnedRattles || prototypeSummons < oldPrototypeSummons ||
            maxima < oldMaxima || tentacles < oldTentacles || stackedShields < oldStackedShields ||
            secrets < oldSecrets || corrected < oldCorrected || summonHands < oldSummonHands ||
            rituals < oldRituals || gems < oldGems || gemDetails < oldGemDetails || shops < oldShops ||
            previous.HeroId is not null && HeroId is null) return false;
        return Timeline.Length > previous.Timeline.Length || decisions > oldDecisions || decisionContexts > oldDecisionContexts ||
            steps > oldSteps || complete > oldComplete ||
            timed > oldTimed || capped > oldCapped || samples > oldSamples || known > oldKnown || exchanges > oldExchanges ||
            contexts > oldContexts || deityOpenings > oldDeityOpenings || transfers > oldTransfers ||
            hands > oldHands || discards > oldDiscards || enemyGods > oldEnemyGods || undeadBonuses > oldUndeadBonuses ||
            scriptValues > oldScriptValues || earthBonuses > oldEarthBonuses || learnedRattles > oldLearnedRattles || prototypeSummons > oldPrototypeSummons ||
            maxima > oldMaxima || tentacles > oldTentacles || stackedShields > oldStackedShields ||
            secrets > oldSecrets || corrected > oldCorrected || summonHands > oldSummonHands ||
            rituals > oldRituals || gems > oldGems || gemDetails > oldGemDetails || shops > oldShops ||
            HeroId is not null && previous.HeroId is null;

        static int EffectValues(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Count(card => card.EffectValues is not null));
        static int EarthBonuses(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Count(card => EarthRaiserEvidence.IsCard(card.Id) && EarthRaiserEvidence.IsScaled(card.EffectValues)));
        static int SummonHandEvidence(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => Evidence(t.FriendlySummons) + Evidence(t.EnemySummons));
        static int Evidence(VisibleCombatHand? hand) => hand is null ? 0 : hand.Minions.Length + (hand.Complete ? 1 : 0);
        static int LearnedRattles(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Count(card => card.Assemblers?.PriorTurn is not null));
        static int PrototypeSummons(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Count(card => card.PrototypeSummonObserved));
        static int Maxima(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Count(card => card.MaxHealth is not null));
        static int StackedShields(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Count(card => card.ShieldHits is > 1));
        static int Rituals(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Sum(card => card.Rituals));
        static int GemObservations(CombatTrace[] traces) => traces.Select(t => t.Opening?.BloodGems).OfType<CombatBloodGems>()
            .Sum(gems => (gems.Friendly is not null ? 1 : 0) + (gems.Enemy is not null ? 1 : 0));
        static int GemDetails(CombatTrace[] traces) => traces.Select(t => t.Opening).OfType<VisibleDuel>()
            .Sum(t => t.Friendly.Concat(t.Enemy).Count(card => card.AppliedGems is not null) +
                (t.BloodGems?.FriendlyTrinkets is not null ? 1 : 0) + (t.BloodGems?.EnemyTrinkets is not null ? 1 : 0));
    }
}

internal sealed partial class PowerParser
{
    private readonly string source;
    private readonly DateTime sessionDate;
    private readonly bool learning;

    public PowerParser(string source, DateTime sessionDate, bool learning = false)
    {
        this.source = source;
        this.sessionDate = sessionDate;
        this.learning = learning;
        startedAt = sessionDate;
    }

    private sealed class Entity
    {
        public string Card = "", Name = "";
        public int DeityAttackTurn, DeityHealthTurn, SecretTurn, GemEnchantTurn, EarringCounterTurn, CreatedTurn, EnteredPlayTurn;
        public int SpellAttackTurn = -1, SpellHealthTurn = -1;
        public int DiscardCountTurn;
        public readonly Dictionary<string, string> Tags = new(StringComparer.Ordinal);
        public string Get(string tag) => Tags.GetValueOrDefault(tag, "");
        public int? Number(string tag) => int.TryParse(Get(tag), out int n) ? n : null;
    }

    private const string BattlegroundsDiscardCountTag = "4768";

    [GeneratedRegex(@"^(?:\S+\s+\S+\s+)?GameState\.DebugPrintPower\(\)\s+-\s+(.*)$")]
    private static partial Regex PowerLine();
    [GeneratedRegex(@"(?:EntityID=|Creating ID=|Entity=|\bid=)(\d+)")]
    private static partial Regex IdPattern();
    [GeneratedRegex(@"(?:CardID=|cardId=)([\w-]+)")]
    private static partial Regex CardPattern();
    [GeneratedRegex(@"entityName=(.*?) id=")]
    private static partial Regex NamePattern();
    [GeneratedRegex(@"^TAG_CHANGE Entity=(.*) tag=(\S+) value=(\S+)")]
    private static partial Regex TagChange();
    [GeneratedRegex(@"^tag=(\S+) value=(\S+)")]
    private static partial Regex InlineTag();
    [GeneratedRegex(@"\bPlayerID=(\d+)")]
    private static partial Regex PlayerPattern();
    [GeneratedRegex(@"^\d+$")]
    private static partial Regex Digits();
    [GeneratedRegex(@"GameState\.DebugPrintGame\(\)\s+-\s+(?:GameType=(?<mode>\w+)|PlayerID=(?<id>\d+), PlayerName=(?<name>.+))")]
    private static partial Regex GameInfo();
    [GeneratedRegex(@"\bzone=(\w+) zonePos=(\d+) cardId=[\w-]* player=(\d+)")]
    private static partial Regex EntityFields();
    [GeneratedRegex(@"GameState\.DebugPrint(EntityChoices|EntitiesChosen)\(\)\s+-\s+(.*)$")]
    private static partial Regex ChoiceLine();
    [GeneratedRegex(@"^BLOCK_START BlockType=PLAY Entity=(\[.*?\]) .*?(?:Target=(\[.*?\])|Target=(\d+))")]
    private static partial Regex ActionLine();

    private readonly Dictionary<int, Entity> entities = [];
    private readonly Dictionary<string, int> playerNames = new(StringComparer.Ordinal);
    private Entity? current;
    private int currentId;
    private int turn, gameEntity = 1, opponentRound;
    private string? match;
    private bool battlegrounds;
    private string gameMode = "Mode non précisé";
    private int? opponentTier;
    private Observation[] opponent = [], friendly = [];
    private string opponentName = "";
    private bool capturedCombat;
    private bool? combatPhase;
    private bool IsCombat => combatPhase ?? (turn > 0 && turn % 2 == 0);
    private readonly List<ReplayMoment> timeline = [];
    private readonly List<ShopDecision> decisions = [];
    private readonly List<string> choices = [];
    private string[]? learningChoices;
    private bool pendingChoice;
    private DateTime startedAt;
    private DateTime? endedAt;
    private DateTime? recruitmentStartedAt;
    private int? recruitmentSeconds;
    public Replay? GetTimeline()
    {
        if (match is null || timeline.Count == 0) return null;
        var detailed = combatTraces.Select(AttachOpening);
        if (battleTrace is { Steps.Count: > 0 } open) detailed = detailed.Append(AttachOpening(open.Copy(false)));
        var (player, _) = Players();
        var hero = player is null ? null : GetHero(player);
        return new(match, [.. timeline], [.. decisions], [.. detailed],
            duoTransfers.Count == 0 ? null : [.. duoTransfers], hero is { Card.Length: > 0 } ? hero.Card : null);
    }

    private CombatTrace AttachOpening(CombatTrace trace) => trace with { Opening = presentedDuels.GetValueOrDefault(trace.Turn) };

    private Entity Get(int id)
    {
        if (!entities.TryGetValue(id, out var item)) entities[id] = item = new Entity();
        return item;
    }

    public void Read(string line, long offset)
    {
        const string videoMarker = "PowerTaskList.DebugPrintPower() -";
        int video = line.IndexOf(videoMarker, StringComparison.Ordinal);
        if (video >= 0)
        {
            ReadVisualCombat(line, video + videoMarker.Length);
            return;
        }
        if (line.Contains("GameState.DebugPrintEntit", StringComparison.Ordinal))
        {
            ReadChoices(line);
            return;
        }
        var info = GameInfo().Match(line);
        if (info.Success)
        {
            if (info.Groups["mode"].Success)
            {
                string mode = info.Groups["mode"].Value;
                battlegrounds = mode.StartsWith("GT_BATTLEGROUNDS", StringComparison.Ordinal);
                if (battlegrounds) gameMode = mode.Contains("DUO", StringComparison.Ordinal) ? "Duo" : "Solo";
            }
            if (int.TryParse(info.Groups["id"].Value, out var playerId))
                playerNames[info.Groups["name"].Value.Trim()] = playerId;
            return;
        }
        var parsed = PowerLine().Match(line);
        if (!parsed.Success) return;
        var message = parsed.Groups[1].Value.Trim();
        if (message == "CREATE_GAME")
        {
            ResetVisualFight();
            ResetDuos();
            entities.Clear();
            playerNames.Clear();
            current = null;
            turn = opponentRound = 0;
            gameEntity = 1;
            battlegrounds = capturedCombat = false;
            gameMode = "Mode non précisé";
            opponentTier = null;
            combatPhase = null;
            timeline.Clear();
            decisions.Clear();
            combatTraces.Clear();
            battleTrace = null;
            choices.Clear();
            learningChoices = null;
            pendingChoice = false;
            endedAt = null;
            recruitmentStartedAt = null;
            recruitmentSeconds = null;
            startedAt = LogTime(line, sessionDate) ?? sessionDate;
            friendly = opponent = [];
            opponentName = "";
            match = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{source}|{offset}")));
            return;
        }
        var change = TagChange().Match(message);
        if (change.Success)
        {
            current = null;
            var name = change.Groups[1].Value;
            var tag = change.Groups[2].Value;
            var value = change.Groups[3].Value;
            var id = name == "GameEntity" ? gameEntity : ParseId(name);
            if (id > 0)
            {
                var entity = Get(id);
                AssignCard(entity, name);
                if (id == gameEntity && tag == "TURN" && int.TryParse(value, out var n) && n != turn)
                {
                    EndTrace(true);
                    if (turn > 0 && turn % 2 == 1) Remember(Snapshot());
                    turn = n;
                    capturedCombat = false;
                    pendingPasses.Clear();
                    recruitmentStartedAt = null;
                    recruitmentSeconds = null;
                }
                Set(entity, tag, value);
                ReadPassTag(id, entity, tag, value);
                if (id == gameEntity && tag == "BACON_IN_COMBAT_PHASE")
                {
                    if (value == "0") EndTrace(true);
                    combatPhase = value == "1";
                    if (combatPhase.Value) recruitmentStartedAt = null;
                }
                if (battlegrounds && id == gameEntity && tag == "STEP" && value == "MAIN_ACTION" && turn > 0 && !IsCombat)
                    recruitmentStartedAt ??= LogTime(line, startedAt);
                if (id == gameEntity && tag == "STEP" && value == "MAIN_END" && !IsCombat &&
                    recruitmentStartedAt is DateTime begin && LogTime(line, begin) is DateTime end &&
                    (end - begin).TotalSeconds is >= 0 and <= 360)
                    recruitmentSeconds = (int)(end - begin).TotalSeconds;
                if (tag is "ZONE" or "CARDTYPE" or "CONTROLLER") RefreshCombatMinion(id, entity);
                if (id == gameEntity && tag == "PROPOSED_DEFENDER" && int.TryParse(value, out int proposedDefender))
                    ObserveProposedStrike(proposedDefender);
                ObserveStrike(id, tag, value);
                if (id == gameEntity && tag == "STATE" && value == "COMPLETE")
                {
                    EndTrace(true);
                    endedAt = LogTime(line, startedAt);
                }
            }
            else if (playerNames.TryGetValue(name, out int owner))
            {
                var entity = entities.Values.FirstOrDefault(e => e.Number("PLAYER_ID") == owner);
                if (entity is not null) Set(entity, tag, value);
            }
            return;
        }
        var inline = InlineTag().Match(message);
        if (inline.Success)
        {
            if (current is not null)
            {
                var tag = inline.Groups[1].Value;
                Set(current, tag, inline.Groups[2].Value);
                if (tag is "ZONE" or "CARDTYPE" or "CONTROLLER") RefreshCombatMinion(currentId, current);
            }
            return;
        }
        current = null;
        if (message.StartsWith("BLOCK_START BlockType=ATTACK", StringComparison.Ordinal) &&
            battlegrounds && turn >= 2 && IsCombat && !capturedCombat)
        {
            CaptureBattle();
        }
        ObserveCombatBlock(message);
        if (message.StartsWith("BLOCK_START BlockType=PLAY", StringComparison.Ordinal) && battlegrounds && !IsCombat && turn > 0)
        {
            ReadDecision(message);
            return;
        }
        if (!message.StartsWith("GameEntity ") && !message.StartsWith("Player ") &&
            !message.StartsWith("FULL_ENTITY") && !message.StartsWith("SHOW_ENTITY") && !message.StartsWith("CHANGE_ENTITY"))
            return;
        int entityId = ParseId(message);
        if (entityId == 0 && message.StartsWith("FULL_ENTITY", StringComparison.Ordinal))
        {
            var alternate = Regex.Match(message, @"\bID=(\d+)");
            int.TryParse(alternate.Groups[1].Value, out entityId);
        }
        if (entityId == 0 || entities.Count >= 100_000 && !entities.ContainsKey(entityId)) return;
        current = Get(entityId);
        currentId = entityId;
        if (message.StartsWith("FULL_ENTITY - Creating ", StringComparison.Ordinal)) current.CreatedTurn = turn;
        AssignCard(current, message);
        var fields = EntityFields().Match(message);
        if (fields.Success)
        {
            current.Tags["ZONE"] = fields.Groups[1].Value;
            current.Tags["ZONE_POSITION"] = fields.Groups[2].Value;
            current.Tags["CONTROLLER"] = fields.Groups[3].Value;
        }
        if (message.StartsWith("GameEntity ")) gameEntity = entityId;
        if (message.StartsWith("Player "))
        {
            var player = PlayerPattern().Match(message);
            if (player.Success) current.Tags["PLAYER_ID"] = player.Groups[1].Value;
            current.Tags["CARDTYPE"] = "PLAYER";
        }
        RefreshCombatMinion(entityId, current);
    }

    private static DateTime? LogTime(string line, DateTime day)
    {
        if (line.Length < 18 || !TimeSpan.TryParseExact(line.AsSpan(2, 16), @"hh\:mm\:ss\.fffffff",
                CultureInfo.InvariantCulture, out var time)) return null;
        var date = day.Date + time;
        return date < day.AddHours(-12) ? date.AddDays(1) : date;
    }

    private void Set(Entity entity, string tag, string value)
    {
        entity.Tags[tag] = value;
        if (tag is "TAG_SCRIPT_DATA_NUM_1" or "TAG_SCRIPT_DATA_NUM_2" && EarthRaiserEvidence.IsCard(entity.Card))
            ObserveEarthBonus(entity);
        if (tag == "ZONE" && value is "PLAY" or "1") entity.EnteredPlayTurn = turn;
        if (tag == "BACON_OLD_GOD_ATTACK") entity.DeityAttackTurn = turn;
        if (tag == "BACON_OLD_GOD_HEALTH") entity.DeityHealthTurn = turn;
        if (tag == "TAVERN_SPELL_ATTACK_INCREASE") entity.SpellAttackTurn = turn;
        if (tag == "TAVERN_SPELL_HEALTH_INCREASE") entity.SpellHealthTurn = turn;
        if (tag == BattlegroundsDiscardCountTag) entity.DiscardCountTurn = turn;
        if (tag == "ZONE" && value is "SECRET" or "7") entity.SecretTurn = turn;
        if (entity.Card == "BG26_159pe" && tag == "ZONE" && value is "PLAY" or "1") entity.GemEnchantTurn = turn;
        if (tag == "TAG_SCRIPT_DATA_NUM_1" && entity.Card is "BG32_MagicItem_808" or "BG32_MagicItem_808t")
            entity.EarringCounterTurn = turn;
        if (tag is "BACON_DUMMY_PLAYER" or "PLAYER_TECH_LEVEL" or "BACON_PLAYER_RESULTS_HERO_OVERRIDE" or "BACON_HERO_RANK")
            battlegrounds = true;
    }

    private void AssignCard(Entity entity, string raw)
    {
        var card = CardPattern().Matches(raw).LastOrDefault();
        if (card is not null)
        {
            entity.Card = card.Groups[1].Value;
            if (entity.Card.StartsWith("TB_BaconShop", StringComparison.Ordinal) ||
                entity.Card.StartsWith("BG", StringComparison.Ordinal) && entity.Card.Contains("_HERO_", StringComparison.Ordinal))
                battlegrounds = true;
        }
        var name = NamePattern().Match(raw);
        if (name.Success && name.Groups[1].Value is not ("UNKNOWN ENTITY" or "UNKNOWN"))
            entity.Name = name.Groups[1].Value;
    }

    private static int ParseId(string group)
    {
        var raw = Digits().IsMatch(group) ? group : IdPattern().Match(group).Groups[1].Value;
        return int.TryParse(raw, out int id) ? id : 0;
    }

    private (Entity? Player, Entity? Other) Players()
    {
        var players = entities.Values.Where(e => e.Number("PLAYER_ID") is > 0).ToArray();
        var shop = players.FirstOrDefault(e => e.Get("BACON_DUMMY_PLAYER") == "1");
        if (gameMode == "Duo")
        {
            if (duoOwner is null && shop is not null && players.Length == 2)
                duoOwner = players.First(e => e != shop);
            return (duoOwner, shop);
        }
        var local = shop is not null && players.Length == 2 ? players.First(e => e != shop) :
            players.FirstOrDefault(e => e != shop && GetHero(e) is not null);
        return (local, shop);
    }

    private void ReadDecision(string message)
    {
        if (decisions.Count >= 1000) return;
        var parsed = ActionLine().Match(message);
        if (!parsed.Success) return;
        var origin = parsed.Groups[1].Value;
        var id = CardPattern().Match(origin).Groups[1].Value;
        var fields = EntityFields().Match(origin);
        entities.TryGetValue(ParseId(origin), out var entity);
        string? kind = id switch
        {
            "TB_BaconShop_DragBuy" => "Achat",
            "TB_BaconShop_DragBuy_Spell" => "Achat de sort",
            "TB_BaconShop_DragSell" => "Vente",
            "TB_BaconShop_8p_Reroll_Button" => "Actualisation",
            "TB_BaconShopLockAll_Button" => "Bascule du gel",
            _ when id.StartsWith("TB_BaconShopTechUp", StringComparison.Ordinal) => "Montée de taverne",
            _ when learning && entity?.Get("CARDTYPE") is ("HERO_POWER" or "10") => "Pouvoir héroïque",
            _ when learning && fields.Groups[1].Value == "HAND" && entity?.Get("CARDTYPE") is ("MINION" or "4") => "Serviteur joué",
            _ when learning && fields.Groups[1].Value == "HAND" &&
                entity?.Get("CARDTYPE") is ("SPELL" or "5" or "BATTLEGROUND_SPELL") => "Sort joué",
            _ => null
        };
        if (kind is null) return;
        var (player, _) = Players();
        if (player?.Number("PLAYER_ID") is not int owner ||
            !int.TryParse(fields.Groups[3].Value, out var from) || owner != from) return;
        string? card = CardPattern().Match(parsed.Groups[2].Value).Groups[1].Value;
        int? slot = int.TryParse(EntityFields().Match(parsed.Groups[2].Value).Groups[2].Value, out int position) && position > 0
            ? position : null;
        RememberDecision(kind, card, learning && kind is ("Pouvoir héroïque" or "Serviteur joué" or "Sort joué") ? id : null,
            slot: slot);
    }

    private void RememberDecision(string kind, string? card, string? played = null, string[]? offers = null, int? slot = null)
    {
        if (decisions.Count >= 1000) return;
        var state = Snapshot();
        decisions.Add(new(state.Round, kind, string.IsNullOrEmpty(card) ? null : card, state.Gold, state.Life, state.Tier,
            (state.Shop ?? []).Select(x => x.Id).ToArray(), (state.Board ?? []).Select(x => x.Id).ToArray(),
            (state.Hand ?? []).Select(x => x.Id).ToArray(),
            new(state.Shop ?? [], state.Board ?? [],
                new(state.Hand ?? [], state.Power, state.RollCost, state.UpgradeCost, state.ShopFrozen),
                state.Armor, pendingChoice || state.Choices is { Length: > 0 }), played, offers, slot));
    }

    private void ReadChoices(string line)
    {
        if (!battlegrounds) return;
        var parsed = ChoiceLine().Match(line);
        if (!parsed.Success) return;
        var payload = parsed.Groups[2].Value.Trim();
        var chosen = parsed.Groups[1].Value == "EntitiesChosen";
        if (payload.StartsWith("id=", StringComparison.Ordinal))
        {
            if (learning) learningChoices = chosen && choices.Count > 0 ? [.. choices] : null;
            pendingChoice = !chosen && (payload.Contains("ChoiceType=GENERAL", StringComparison.Ordinal) ||
                payload.Contains("ChoiceType=MULLIGAN", StringComparison.Ordinal));
            if (chosen || pendingChoice) choices.Clear();
            return;
        }
        if (!payload.StartsWith("Entities[", StringComparison.Ordinal) || choices.Count >= 12) return;
        if (!pendingChoice && (!learning || !chosen || learningChoices is null)) return;
        var payloadOwner = EntityFields().Match(payload).Groups[3].Value;
        var (player, _) = Players();
        if (!int.TryParse(payloadOwner, out var owner) || player?.Number("PLAYER_ID") != owner) return;
        var card = CardPattern().Match(payload);
        if (!card.Success) return;
        if (chosen) RememberDecision(turn < 2 ? "Choix initial" : "Sélection", card.Groups[1].Value, offers: learningChoices);
        else choices.Add(card.Groups[1].Value);
    }

    private Entity? GetHero(Entity player)
    {
        if (player.Number("HERO_ENTITY") is int id && entities.TryGetValue(id, out var hero)) return hero;
        var owner = player.Number("PLAYER_ID");
        return entities.Values.FirstOrDefault(e => e.Get("CARDTYPE") is "HERO" or "3" &&
            e.Get("ZONE") is "PLAY" or "1" && e.Number("CONTROLLER") == owner);
    }

    private Observation[] Board(Entity? player, bool shop = false, bool hand = false, IReadOnlyDictionary<Entity, int>? rituals = null,
        IReadOnlyDictionary<Entity, CombatEffectValues>? appliedGems = null,
        IReadOnlyDictionary<Entity, CombatAssemblers>? assemblers = null)
    {
        if (player?.Number("PLAYER_ID") is not int owner) return [];
        return BoardFor(owner, shop, hand, rituals, appliedGems, assemblers);
    }

    private Observation[] BoardFor(int owner, bool shop = false, bool hand = false, IReadOnlyDictionary<Entity, int>? rituals = null,
        IReadOnlyDictionary<Entity, CombatEffectValues>? appliedGems = null,
        IReadOnlyDictionary<Entity, CombatAssemblers>? assemblers = null)
    {
        int? automata = null;
        bool readAutomata = false;
        HashSet<Entity>? spentPrototypes = null;
        return entities.Values.Where(e => e.Number("CONTROLLER") == owner && (hand ? e.Get("ZONE") is "HAND" or "3" : e.Get("ZONE") is "PLAY" or "1") &&
            (e.Get("CARDTYPE") is "MINION" or "4" || (shop || hand) && e.Get("CARDTYPE") is "SPELL" or "BATTLEGROUND_SPELL" or "5") &&
            e.Number("ZONE_POSITION") is > 0 && e.Card.Length > 0).OrderBy(e => e.Number("ZONE_POSITION")).Take(hand ? 10 : 7)
            .Select(Observe).ToArray();

        Observation Observe(Entity e)
        {
            bool prototypeSpent = PrototypeHasSummoned(e);
            return new Observation(e.Card, EntityName(e), e.Number("ATK") ?? 0,
                (e.Number("HEALTH") ?? 0) - (e.Number("DAMAGE") ?? 0), e.Number("TECH_LEVEL") ?? 0,
                e.Number("ZONE_POSITION") ?? 0, string.Concat(new (string Tag, string Flag)[]
                {
                    ("TAUNT", "P"), ("DIVINE_SHIELD", "B"), ("REBORN", "R"), ("VENOMOUS", "V"), ("WINDFURY", "F"),
                    ("CLEAVE", "C"), ("KEYWORD_RESILIENT", "D"), ("POISONOUS", "T"), ("STEALTH", "S"), ("DEATHRATTLE", "O")
                }.Where(f => f.Tag == "DIVINE_SHIELD" ? ShieldHitsRemaining(e) > 0 : e.Get(f.Tag) == "1").Select(f => f.Flag)),
                gameMode == "Duo" && hand ? PartnerCopies(e) : 0,
                gameMode == "Duo" && hand && (e.Get("BACON_DUO_PASSABLE") == "1" || e.Get("3178") == "1") &&
                    e.Get("BACON_DUO_NOTPASSABLE") != "1" && e.Get("3179") != "1",
                !shop && !hand && e.Card is "BG37_Giant_523" or "BG37_Giant_523_G" or "BG37_049" or "BG37_049_G"
                    ? ObserveDiscards(e) : ObserveCombatEffect(e, !shop && !hand &&
                        e.Card is "BG_TTN_401" or "BG_TTN_401_G" or "BG37_018" or "BG37_018_G"
                            ? Automata() : null, prototypeSpent),
                shop && e.Number("BACON_OVERRIDE_BG_COST") is >= 0 and <= 100 and var price ? price :
                    (shop || hand) && e.Get("CARDTYPE") is "SPELL" or "BATTLEGROUND_SPELL" or "5" &&
                    e.Number("COST") is >= 0 and <= 100 and var spellPrice ? spellPrice : null,
                shop ? ReadFlag(e, "FROZEN") : null,
                shop && (e.Get("BACON_TIMEWARPED") == "1" || e.Card.StartsWith("BG37_Giant_", StringComparison.Ordinal)),
                rituals?.GetValueOrDefault(e) ?? 0, appliedGems?.GetValueOrDefault(e), ObserveAssemblers(e), prototypeSpent,
                e.Number("DAMAGE") is > 0 ? e.Number("HEALTH") : null,
                ShieldHitsRemaining(e) is > 1 and var shields ? shields : null);
        }

        CombatEffectValues? ObserveDiscards(Entity source)
        {
            if (source.Card is "BG37_049" or "BG37_049_G")
            {
                int step = source.Card == "BG37_049" ? 3 : 6;
                if (source.Number("TAG_SCRIPT_DATA_NUM_1") is int bonus && bonus >= step &&
                    bonus % step == 0 && bonus / step <= 1001)
                    return new(bonus / step - 1, 0);
            }
            var ownerEntity = entities.Values.FirstOrDefault(e => e.Number("PLAYER_ID") == owner);
            if (ownerEntity is null || ownerEntity.Get("BACON_DUMMY_PLAYER") == "1" && ownerEntity.DiscardCountTurn != turn)
                return null;
            return ownerEntity.Number(BattlegroundsDiscardCountTag) is >= 0 and <= 1000 and var count
                ? new(count, 0) : null;
        }

        CombatAssemblers? ObserveAssemblers(Entity entity)
        {
            var attached = assemblers?.GetValueOrDefault(entity);
            if (attached is null && (shop || hand || entity.Card is not ("BG32_172" or "BG32_172_G"))) return null;
            return (attached ?? new(0, 0)) with { InvokedAutomata = Automata() is >= 0 and <= 1000 and var count ? count : null };
        }

        int? Automata()
        {
            if (readAutomata) return automata;
            readAutomata = true;
            return automata = entities.Values.FirstOrDefault(e => e.Card == "BG_TTN_401pe" &&
                e.Number("CONTROLLER") == owner && e.Get("ZONE") is "PLAY" or "1")?.Number("TAG_SCRIPT_DATA_NUM_1");
        }

        bool PrototypeHasSummoned(Entity source)
        {
            if (shop || hand || !IsCombat || source.Card is not ("BG37_018" or "BG37_018_G")) return false;
            // TRIGGER_VISUAL can stay set after this card has already filled a slot.
            spentPrototypes ??= entities.Values.Where(bot => bot.CreatedTurn == turn && bot.EnteredPlayTurn == turn &&
                    bot.Number("CONTROLLER") == owner &&
                    bot.Card is "BG_TTN_401" or "BG_TTN_401_G")
                .Select(bot => bot.Number("CREATOR") is int id ? entities.GetValueOrDefault(id) : null)
                .OfType<Entity>().ToHashSet();
            return spentPrototypes.Contains(source);
        }
    }

    private static CombatEffectValues? ObserveCombatEffect(Entity entity, int? automata, bool prototypeSpent)
    {
        if (entity.Card is "BG34_Giant_110" or "BG34_Giant_110_G" &&
            entity.Number("TAG_SCRIPT_DATA_NUM_1") is >= 0 and <= 2 and int rallies)
            return new(rallies, 0);
        if (entity.Card is "BG34_Giant_208" or "BG34_Giant_208_G" && ReadFlag(entity, "TRIGGER_VISUAL") is bool readyToReward)
            return new(readyToReward ? 1 : 0, 0);
        if (entity.Card is "BG34_Giant_201" or "BG34_Giant_201_G" &&
            entity.Number("TAG_SCRIPT_DATA_NUM_1") is >= 1 and <= 3 and int remainingBoars)
            return new(remainingBoars, 0);
        if (entity.Card is "BG37_Giant_524" or "BG37_Giant_524_G" &&
            entity.Number("TAG_SCRIPT_DATA_NUM_1") is >= 0 and <= 2 and int casts)
            return new(casts, 0);
        if (entity.Card is "BG37_Giant_529" or "BG37_Giant_529_G" &&
            entity.Number("TAG_SCRIPT_DATA_NUM_1") is >= 0 and <= 6 and int copies)
            return new(copies, 0);
        if (entity.Card is "BG37_042" or "BG37_042_G")
            return ReadFlag(entity, "TRIGGER_VISUAL") switch
            {
                false => new(0, 0),
                true when entity.Number("TAG_SCRIPT_DATA_NUM_1") is >= 0 and <= 15 and int deaths => new(deaths, 0),
                _ => null
            };
        if (entity.Card is "BG27_556" or "BG27_556_G" &&
            entity.Number("TAG_SCRIPT_DATA_NUM_1") is >= 0 and <= 2 and int remaining)
            return new(remaining, 0);
        // NUM_1 is the last grant. NUM_2 is the attack granted to the next Beast.
        if (entity.Card is "BG35_602" or "BG35_602_G" &&
            entity.Number("TAG_SCRIPT_DATA_NUM_2") is >= 1 and <= 1000 and var nextAttack)
            return new(nextAttack, 0);
        if (automata is >= 0 and <= 1000)
        {
            if (entity.Card is "BG_TTN_401" or "BG_TTN_401_G") return new(automata.Value, 0);
            if (entity.Card is "BG37_018" or "BG37_018_G")
            {
                if (prototypeSpent) return new(automata.Value, 0);
                if (ReadFlag(entity, "TRIGGER_VISUAL") is bool ready) return new(automata.Value, ready ? 1 : 0);
            }
        }
        return entity.Card is "BG37_Giant_528" or "BG37_Giant_528_G" or "BG37_019" or "BG37_019_G" or "BG37_330" or "BG37_330_G" or
            "BG37_014" or "BG37_014_G" &&
            entity.Number("TAG_SCRIPT_DATA_NUM_1") is >= 1 and var attack && entity.Number("TAG_SCRIPT_DATA_NUM_2") is >= 1 and var health
                ? new(attack, health) : null;
    }

    private void CaptureBattle()
    {
        var (player, other) = Players();
        if (player is null || other is null) return;
        capturedCombat = true;
        friendly = Board(player);
        opponent = Board(other);
        var hero = GetHero(other);
        opponentName = RivalIdentity.Label(hero?.Name, hero?.Card) ?? "";
        opponentTier = CombatOpponentTier(other, gameMode == "Solo" ? IdentifyRival(player, other, GetHero(player)) : null);
        opponentRound = (turn + 1) / 2;
        int index = timeline.Count;
        Remember(Snapshot());
        if (timeline.Count > index) StartTrace(index, player, other);
    }

    private void Remember(LiveState state)
    {
        if (timeline.Count < 120 && state.Round > 0 && state.Hero.Length > 0)
            timeline.Add(new(state.Round, state.Phase, state.Life, state.Armor, state.Gold, state.Tier,
                state.Board ?? [], state.Shop ?? [], state.Fight ? state.OpposingBoard ?? [] : [], state.Fight ? state.OpponentTier : null,
                state.Phase == "Recrutement" ? recruitmentSeconds : null, state.Fight ? state.DamageCap : null,
                state.Deity, state.Partner, state.Phase == "Recrutement" ?
                    new(state.Hand ?? [], state.Power, state.RollCost, state.UpgradeCost, state.ShopFrozen) : null));
    }

    private static string EntityName(Entity e) => e.Name.Length > 0 ? e.Name : e.Card;
    private static int ShieldHitsRemaining(Entity entity)
    {
        int shield = entity.Number("DIVINE_SHIELD") ?? 0;
        // A newly granted single shield has its own lifecycle. The hit counter is useful for stacked shields.
        return shield <= 1 ? Math.Max(0, shield) :
            Math.Max(0, shield - Math.Max(0, entity.Number("DIVINE_SHIELD_DAMAGE") ?? 0));
    }

    private static bool? ReadFlag(Entity entity, string tag) => entity.Get(tag) switch { "1" or "True" => true, "0" or "False" => false, _ => null };

    public LiveState Snapshot()
    {
        if (!battlegrounds) return new();
        var (player, other) = Players();
        var hero = player is null ? null : GetHero(player);
        var max = hero?.Number("HEALTH");
        var remaining = max is null ? null : max - (hero?.Number("DAMAGE") ?? 0);
        var fight = IsCombat;
        int? maxGold = player?.Number("RESOURCES");
        var place = new[] { player?.Number("BACON_HERO_RANK"), hero?.Number("BACON_HERO_RANK"),
            player?.Number("PLAYER_LEADERBOARD_PLACE"), hero?.Number("PLAYER_LEADERBOARD_PLACE") }
            .FirstOrDefault(n => n is >= 1 and <= 8);
        bool ended = Get(gameEntity).Get("STATE") == "COMPLETE" ||
            player?.Get("PLAYSTATE") is "WON" or "LOST" or "CONCEDED";
        if (player?.Get("PLAYSTATE") == "WON" && place is null) place = 1;
        var heroName = hero is null ? "" : EntityName(hero);
        var power = player is null ? null :
            hero?.Number("HERO_POWER_ENTITY") is int p && entities.TryGetValue(p, out var referenced) ? referenced :
            entities.Values.FirstOrDefault(e =>
            e.Get("CARDTYPE") is "HERO_POWER" or "10" && e.Get("ZONE") is "PLAY" or "1" &&
            e.Number("CONTROLLER") == player.Number("PLAYER_ID"));
        if (place is > 4 && gameMode == "Duo") place = null;
        var owned = player is null || fight || ended ? [] : entities.Values.Where(e => e.Get("ZONE") is "PLAY" or "1" &&
            e.Number("CONTROLLER") == player.Number("PLAYER_ID")).ToArray();
        var upgrade = owned.FirstOrDefault(e => e.Card.StartsWith("TB_BaconShopTechUp", StringComparison.Ordinal))?.Number("COST");
        var roll = owned.FirstOrDefault(e => e.Card == "TB_BaconShop_8p_Reroll_Button");
        var shop = fight ? [] : Board(other, true);
        bool? frozen = shop.Length > 0 && shop.All(card => card.Frozen == true) ? true :
            shop.Any(card => card.Frozen == false) ? false : null;
        int? cap = ReadDamageCap();
        int? handSize = player?.Number("PLAYER_ID") is int owner
            ? entities.Values.Count(entity => entity.Number("CONTROLLER") == owner && entity.Get("ZONE") is ("HAND" or "3") &&
                entity.Number("ZONE_POSITION") is > 0 && entity.Get("CARDTYPE") is ("" or "0" or "INVALID" or
                    "MINION" or "4" or "SPELL" or "5" or "BATTLEGROUND_SPELL"))
            : null;
        var localBoard = fight && capturedCombat ? friendly : Board(player);
        var bonuses = !fight && !ended && player is not null
            ? new RecruitmentBonuses(ReadBloodGemBonus(player, false), ReadBeastBonus(player, false),
                ReadSpellBonus(player, false)) : null;
        return new LiveState(heroName, opponentName, (turn + 1) / 2, fight, player?.Number("PLAYER_TECH_LEVEL"),
            maxGold is null ? null : Math.Max(0, maxGold.Value - (player?.Number("RESOURCES_USED") ?? 0) +
            (player?.Number("TEMP_RESOURCES") ?? 0)), remaining, hero?.Number("ARMOR"), player?.Number("PLAYER_TRIPLES"),
            ended ? place : null, !ended, gameMode, localBoard,
            shop, opponent, match, opponentRound, opponentTier, power is null ? "" : EntityName(power),
            Board(player, hand: true), endedAt, [..choices], upgrade, !fight && !ended ? recruitmentStartedAt : null, cap,
            DisplayedDuel, VisualCombat, ReadDeity(player), ReadPartner(player, fight),
            duoTransfers.Count == 0 ? null : [.. duoTransfers], RivalRoster(player, other),
            power is { Card.Length: > 0 } ? new(power.Card, power.Number("COST"), ReadFlag(power, "EXHAUSTED") is bool spent ? !spent : null) : null,
            roll?.Number("COST"), frozen, roll is not null, handSize, lastCombatResult,
            bonuses is not null && gameMode == "Solo" ? PlacementBeasts(bonuses) : null,
            !fight && !ended && player is not null && gameMode == "Solo" ? ReadSummonHand(player, localBoard, true) : null,
            bonuses);
    }

    private int? ReadDamageCap()
    {
        var game = Get(gameEntity);
        return game.Get("BACON_COMBAT_DAMAGE_CAP_ENABLED") == "0" ? 0 :
            game.Number("BACON_COMBAT_DAMAGE_CAP") is int observedCap && observedCap > 0 ? observedCap : null;
    }
}

internal sealed class LogReader(bool learning = false)
{
    internal Replay? CurrentReplayForAudit() => parser?.GetTimeline();
    private static readonly UTF8Encoding Utf8 = new(false);
    private PowerParser? parser;
    private string? source;
    private DateTime creation;
    private long position;
    private readonly List<byte> pending = [];
    public string Status { get; private set; } = "Recherche de Power.log…";
    public bool Found { get; private set; }
    public bool LiveSnapshotReady { get; private set; }
    public IReadOnlyList<LiveState> Completed { get; private set; } = [];
    public IReadOnlyList<Replay> Replays { get; private set; } = [];
    public int DuelPresentations => parser?.DuelPresentations ?? 0;

    public static IEnumerable<string> DefaultFolders()
    {
        foreach (var proc in Process.GetProcessesByName("Hearthstone"))
        using (proc)
        {
            string? directory = null;
            try { directory = Path.GetDirectoryName(proc.MainModule?.FileName); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            if (directory is not null) yield return Path.Combine(directory, "Logs");
        }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Hearthstone", "Logs");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Hearthstone", "Logs");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blizzard", "Hearthstone", "Logs");
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
            yield return Path.Combine(drive.RootDirectory.FullName, "Hearthstone", "Logs");
    }

    public static IEnumerable<FileInfo> LocateFiles(string? custom)
    {
        if (File.Exists(custom)) return [new(custom)];
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
        return (custom is null ? DefaultFolders() : [custom]).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(Directory.Exists).SelectMany(dir => Directory.EnumerateFiles(dir, "Power.log", options))
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => new FileInfo(path)).Where(x => x.Length > 0)
            .OrderByDescending(x => x.LastWriteTimeUtc);
    }

    public LiveState Read(string? custom)
    {
        LiveSnapshotReady = false;
        var completed = new List<LiveState>();
        var replays = new List<Replay>();
        Completed = completed;
        Replays = replays;
        try
        {
            var file = LocateFiles(custom).FirstOrDefault();
            Found = file is not null;
            if (file is null)
            {
                Status = "Power.log introuvable";
                return new();
            }
            var created = file.CreationTimeUtc;
            if (source != file.FullName || position > file.Length || creation != created)
            {
                source = file.FullName;
                creation = created;
                var session = file.CreationTime;
                if (DateTime.TryParseExact(file.Directory?.Name, "'Hearthstone_'yyyy_MM_dd_HH_mm_ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var directoryDate))
                    session = directoryDate;
                parser = new PowerParser($"{source}|{creation.Ticks}", session, learning);
                position = 0;
                pending.Clear();
            }
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Position = position;
            long startPosition = position;
            byte[] buffer = new byte[65536];
            long end = Math.Min(stream.Length, stream.Position + 8 * 1024 * 1024);
            while (stream.Position < end)
            {
                var start = stream.Position;
                var count = stream.Read(buffer, 0, (int)Math.Min(end - start, buffer.Length));
                if (count == 0) break;
                for (int i = 0; i < count; i++)
                {
                    if (buffer[i] != '\n')
                    {
                        if (pending.Count < 65536) pending.Add(buffer[i]);
                        continue;
                    }
                    string line = Utf8.GetString(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pending)).TrimEnd('\r');
                    var offset = start + i;
                    if (line.EndsWith(" - CREATE_GAME", StringComparison.Ordinal) && parser!.Snapshot() is { Place: not null } result)
                    {
                        completed.Add(result with { ObservedAt = result.ObservedAt ?? file.LastWriteTime });
                        if (parser.GetTimeline() is Replay replay) replays.Add(replay);
                    }
                    parser!.Read(line, offset);
                    pending.Clear();
                }
                position = stream.Position;
            }
            bool caughtUp = position >= stream.Length;
            Status = caughtUp ? "Journal connecté" : "Rattrapage du journal…";
            var snapshot = parser!.Snapshot();
            snapshot = snapshot with { ObservedAt = snapshot.ObservedAt ?? file.LastWriteTime };
            if (position != startPosition && snapshot.Place is not null && parser.GetTimeline() is Replay currentReplay)
                replays.Add(currentReplay);
            LiveSnapshotReady = caughtUp;
            return snapshot;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"Journal indisponible · {ex.Message}";
            return new();
        }
    }
}

internal static partial class Win
{
    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] internal static extern bool GetClientRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(nint hwnd, ref Point point);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")] internal static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] internal static extern int SetWindowLongW(nint hwnd, int index, int style);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    internal static bool ControlDown() => (GetAsyncKeyState(0x11) & 0x8000) != 0;
    internal static nint RootWindow(nint hwnd)
    {
        if (hwnd == 0) return 0;
        nint root = GetAncestor(hwnd, 2);
        return root == 0 ? hwnd : root;
    }
}
