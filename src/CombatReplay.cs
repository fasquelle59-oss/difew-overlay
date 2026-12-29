namespace Vigie;

internal sealed record CombatPiece(int Instance, string Card, int? Attack, int? Life, bool Shield);
internal sealed record CombatField(CombatPiece[] Friendly, CombatPiece[] Opposing);

internal sealed record CombatStep(CombatPiece Attacker, CombatPiece Defender, CombatField Field,
    bool FriendlyAttack, bool HeroStrike, int? HeroLifeAfter = null, int? HeroArmorAfter = null, int? HeroArmorBefore = null);

internal enum BattleOutcome { Unknown, Win, Draw, Loss }
internal sealed record CombatResult(int Turn, BattleOutcome Outcome, int? Damage);
internal sealed record CombatTrace(int Moment, CombatStep[] Steps, CombatField? Resolved, bool EndObserved, bool Truncated,
    int Turn = 0, BattleOutcome Outcome = BattleOutcome.Unknown, VisibleDuel? Opening = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal BattleOutcome ObservedOutcome => Outcome == BattleOutcome.Unknown ? HeroDamageOutcome(Steps) : Outcome;

    internal int? ObservedDamage(BattleOutcome outcome)
    {
        int total = 0;
        foreach (var hit in Steps.Where(hit => hit.HeroStrike && hit.FriendlyAttack == (outcome == BattleOutcome.Win)))
        {
            if (hit.Defender.Life is not int before || hit.HeroLifeAfter is not int after) return null;
            total += Math.Max(0, before - after) + Math.Max(0, (hit.HeroArmorBefore ?? 0) - (hit.HeroArmorAfter ?? 0));
        }
        return total > 0 ? total : null;
    }

    internal static BattleOutcome HeroDamageOutcome(IEnumerable<CombatStep> steps)
    {
        bool won = false, lost = false;
        foreach (var hit in steps)
        {
            if (!hit.HeroStrike || !(hit.Defender.Life > hit.HeroLifeAfter || hit.HeroArmorBefore > hit.HeroArmorAfter)) continue;
            if (hit.FriendlyAttack) won = true;
            else lost = true;
        }
        return won == lost ? BattleOutcome.Unknown : won ? BattleOutcome.Win : BattleOutcome.Loss;
    }
}

internal sealed partial class PowerParser
{
    private sealed class PendingStrike(int depth)
    {
        public readonly int Depth = depth;
        public int Attacker, Defender;
        public int? Step;
        public AwaitingDuel? Opening;
        public bool Prepared;
    }

    private sealed class BattleTrace(int moment, int turn, int friendly, int opposing)
    {
        public readonly int Moment = moment, Friendly = friendly, Opposing = opposing;
        public readonly int Turn = turn;
        public readonly List<CombatStep> Steps = [];
        public readonly List<PendingStrike> Open = [];
        public readonly Dictionary<int, Entity> Minions = [];
        public int Depth;
        public bool Truncated;
        public CombatField? Resolved;
        public int? EmptyAfterDeaths;
        public readonly Stack<int> Deaths = new();
        public readonly Dictionary<int, AssemblerEvidence> AssemblerSources = [];
        public AssemblerTrigger? AssemblerTrigger;

        public CombatTrace Copy(bool end) => new(Moment, [.. Steps], Resolved, end, Truncated, Turn,
            end && !Truncated ? Outcome() : BattleOutcome.Unknown);

        private BattleOutcome Outcome()
        {
            var observed = CombatTrace.HeroDamageOutcome(Steps);
            if (observed != BattleOutcome.Unknown || Steps.Any(step => step.HeroStrike)) return observed;
            return EmptyAfterDeaths == Steps.Count && Steps.FirstOrDefault() is { Field.Friendly.Length: > 0, Field.Opposing.Length: > 0 }
                ? BattleOutcome.Draw : BattleOutcome.Unknown;
        }
    }

    private const int CombatStepLimit = 200;
    private readonly List<CombatTrace> combatTraces = [];
    private BattleTrace? battleTrace;
    private CombatResult? lastCombatResult;

    private void StartTrace(int moment, Entity player, Entity other)
    {
        if (player.Number("PLAYER_ID") is not int local || other.Number("PLAYER_ID") is not int opposing) return;
        battleTrace = new(moment, turn, local, opposing);
        foreach (var (id, entity) in entities)
            RefreshCombatMinion(id, entity);
    }

    private void EndTrace(bool endObserved)
    {
        if (battleTrace is not { } trace) return;
        if (endObserved && !trace.Truncated && trace.AssemblerTrigger is null) LearnAssemblers(trace);
        if (trace.Steps.Count > 0)
        {
            var finished = trace.Copy(endObserved);
            combatTraces.Add(finished);
            var outcome = finished.ObservedOutcome;
            if (endObserved && outcome != BattleOutcome.Unknown)
                lastCombatResult = new(trace.Turn, outcome,
                    outcome is BattleOutcome.Win or BattleOutcome.Loss ? finished.ObservedDamage(outcome) : null);
        }
        battleTrace = null;
    }

    private void RefreshCombatMinion(int id, Entity entity)
    {
        if (battleTrace is not { } trace) return;
        if (IsMinion(entity) && entity.Get("ZONE") is "PLAY" or "1" &&
            entity.Number("CONTROLLER") is int owner && (owner == trace.Friendly || owner == trace.Opposing))
            trace.Minions[id] = entity;
        else
            trace.Minions.Remove(id);
    }

    private static bool IsMinion(Entity entity) => entity.Get("CARDTYPE") is "MINION" or "4";
    private static bool IsHero(Entity entity) => entity.Get("CARDTYPE") is "HERO" or "3";

    private static CombatPiece Piece(int id, Entity entity)
    {
        int? life = entity.Number("HEALTH");
        return new(id, entity.Card, entity.Number("ATK"),
            life - (entity.Number("DAMAGE") ?? 0), ShieldHitsRemaining(entity) > 0);
    }

    private static CombatField Field(BattleTrace trace)
    {
        var friendly = new List<CombatPiece>(7);
        var opposing = new List<CombatPiece>(7);
        foreach (var (id, entity) in trace.Minions.OrderBy(x => x.Value.Number("ZONE_POSITION")).ThenBy(x => x.Key))
        {
            if (entity.Number("ZONE_POSITION") is not > 0 || entity.Card.Length == 0) continue;
            var side = entity.Number("CONTROLLER") == trace.Friendly ? friendly : opposing;
            if (side.Count < 7) side.Add(Piece(id, entity));
        }
        return new([.. friendly], [.. opposing]);
    }

    private void ObserveCombatBlock(string message)
    {
        if (battleTrace is not { } trace) return;
        if (message.StartsWith("BLOCK_START ", StringComparison.Ordinal))
        {
            trace.Depth++;
            if (trace.AssemblerSources.Count > 0 && message.StartsWith("BLOCK_START BlockType=TRIGGER ", StringComparison.Ordinal))
                BeginAssemblerTrigger(trace, message);
            if (message.StartsWith("BLOCK_START BlockType=ATTACK ", StringComparison.Ordinal))
                trace.Open.Add(new(trace.Depth));
            else if (message.StartsWith("BLOCK_START BlockType=DEATHS ", StringComparison.Ordinal))
                trace.Deaths.Push(trace.Depth);
            else if (trace.Steps.Count == 0 && trace.Open.LastOrDefault() is { Opening.Duel: { } duel, Step: null } preparing &&
                message.StartsWith("BLOCK_START BlockType=TRIGGER ", StringComparison.Ordinal) && OpeningTriggerModelled(message, duel))
                preparing.Prepared = true;
        }
        else if (message == "BLOCK_END" && trace.Depth > 0)
        {
            EndAssemblerTrigger(trace);
            if (trace.Deaths.TryPeek(out int deaths) && deaths == trace.Depth)
            {
                trace.Deaths.Pop();
                trace.EmptyAfterDeaths = trace.Minions.Values.All(entity =>
                    entity.Number("HEALTH") is int health && health <= (entity.Number("DAMAGE") ?? 0))
                    ? trace.Steps.Count : null;
            }
            if (trace.Open.LastOrDefault() is { } strike && strike.Depth == trace.Depth)
            {
                trace.Open.RemoveAt(trace.Open.Count - 1);
                if (strike.Step is int index)
                {
                    if (trace.Steps[index].HeroStrike && entities.TryGetValue(strike.Defender, out var hero))
                        trace.Steps[index] = trace.Steps[index] with
                        {
                            HeroLifeAfter = Piece(strike.Defender, hero).Life,
                            HeroArmorAfter = hero.Number("ARMOR")
                        };
                    trace.Resolved = Field(trace);
                }
            }
            trace.Depth--;
        }
        else ObserveAssemblerEffect(trace, message);
    }

    private void ObserveStrike(int id, string tag, string value)
    {
        if (value != "1" || tag is not ("ATTACKING" or "DEFENDING") || battleTrace is not { } trace ||
            trace.Open.LastOrDefault() is not { Step: null } strike) return;
        if (tag == "ATTACKING") strike.Attacker = id;
        else strike.Defender = id;
        if (!entities.TryGetValue(strike.Attacker, out var attacker) || !entities.TryGetValue(strike.Defender, out var defender) ||
            attacker.Card.Length == 0 || defender.Card.Length == 0) return;
        var from = attacker.Number("CONTROLLER");
        var to = defender.Number("CONTROLLER");
        if (!((from == trace.Friendly && to == trace.Opposing) || (from == trace.Opposing && to == trace.Friendly))) return;
        bool heroes = IsHero(attacker) && IsHero(defender);
        if (!heroes && !(IsMinion(attacker) && IsMinion(defender))) return;
        if (trace.Steps.Count == CombatStepLimit)
        {
            trace.Truncated = true;
            return;
        }
        strike.Step = trace.Steps.Count;
        trace.Steps.Add(new(Piece(strike.Attacker, attacker), Piece(strike.Defender, defender), Field(trace), from == trace.Friendly, heroes,
            HeroArmorBefore: heroes ? defender.Number("ARMOR") : null));
        if (!heroes) RecordDuel(strike.Attacker, attacker, strike.Defender, defender, from == trace.Friendly,
            strike.Prepared ? strike.Opening : null);
    }

    private bool OpeningTriggerModelled(string message, VisibleDuel duel)
    {
        if (!entities.TryGetValue(ParseId(message), out var source)) return false;
        if (message.EndsWith(" TriggerKeyword=BACON_RALLY", StringComparison.Ordinal))
            return source.Card is "BG33_883" or "BG33_883_G" or "BG34_Giant_680" or "BG34_Giant_680_G";
        if (!message.EndsWith(" TriggerKeyword=SECRET", StringComparison.Ordinal) || duel.Secrets is not { } secrets)
            return false;
        var (friendly, opposing) = Players();
        int? owner = source.Number("CONTROLLER");
        return owner is not null &&
            (owner == friendly?.Number("PLAYER_ID") && secrets.Friendly.Contains(source.Card) ||
             owner == opposing?.Number("PLAYER_ID") && secrets.Enemy.Contains(source.Card));
    }

    private void ObserveProposedStrike(int defenderId)
    {
        if (battleTrace is not { Steps.Count: 0 } trace || trace.Open.LastOrDefault() is not { Step: null } strike ||
            Get(gameEntity).Number("PROPOSED_ATTACKER") is not int attackerId ||
            !entities.TryGetValue(attackerId, out var attacker) || !entities.TryGetValue(defenderId, out var defender) ||
            !IsMinion(attacker) || !IsMinion(defender)) return;
        var from = attacker.Number("CONTROLLER");
        var to = defender.Number("CONTROLLER");
        if (from == trace.Friendly && to == trace.Opposing || from == trace.Opposing && to == trace.Friendly)
        {
            var opening = ReadDuel(attackerId, attacker, defenderId, defender, from == trace.Friendly);
            if (opening?.Duel.Exchange is not null)
            {
                strike.Opening = opening;
                strike.Prepared = defender.Card is "BG37_182" or "BG37_182_G";
            }
        }
    }
}
