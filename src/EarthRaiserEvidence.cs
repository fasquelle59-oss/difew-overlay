namespace Vigie;

internal static class EarthRaiserEvidence
{
    internal static bool IsCard(string id) => id is "BG37_014" or "BG37_014_G";

    internal static CombatEffectValues? Read(int? attack, int? health) =>
        attack is >= 3 and <= 1000 && health is >= 2 and <= 1000 && attack.Value * 2 == health.Value * 3
            ? new(attack.Value, health.Value) : null;

    internal static bool IsScaled(CombatEffectValues? value) =>
        value is { Attack: > 3 } && Read(value.Attack, value.Health) is not null;

    internal static Observation[] RecoverBoard(Observation[] board)
    {
        var known = board.Where(card => IsCard(card.Id) && IsScaled(card.EffectValues))
            .Select(card => card.EffectValues!).Distinct().Take(2).ToArray();
        if (known is not [var bonus] || !board.Any(card => IsCard(card.Id) && card.EffectValues is null)) return board;
        return board.Select(card => IsCard(card.Id) && card.EffectValues is null ? card with { EffectValues = bonus } : card).ToArray();
    }
}

internal sealed partial class PowerParser
{
    private readonly Dictionary<Entity, (bool Friendly, int Slot, string Card, int Owner)> earthOpening = [];
    private int earthOpeningTurn;

    private void CaptureEarthOpening(VisibleDuel duel)
    {
        earthOpening.Clear();
        earthOpeningTurn = turn;
        if (!duel.Friendly.Concat(duel.Enemy).Any(card => EarthRaiserEvidence.IsCard(card.Id) &&
            !EarthRaiserEvidence.IsScaled(card.EffectValues))) return;
        var (friendly, opposing) = Players();
        Bind(duel.Friendly, friendly?.Number("PLAYER_ID"), true);
        Bind(duel.Enemy, opposing?.Number("PLAYER_ID"), false);

        void Bind(Observation[] board, int? owner, bool isFriendly)
        {
            if (owner is not int id) return;
            foreach (var card in board)
            {
                if (!EarthRaiserEvidence.IsCard(card.Id) || EarthRaiserEvidence.IsScaled(card.EffectValues)) continue;
                var matching = entities.Values.Where(entity => entity.Card == card.Id && entity.Number("CONTROLLER") == id &&
                    entity.Number("ZONE_POSITION") == card.Slot && entity.Get("ZONE") is "PLAY" or "1").Take(2).ToArray();
                if (matching is [var entity]) earthOpening[entity] = (isFriendly, card.Slot, card.Id, id);
            }
        }
    }

    private void ObserveEarthBonus(Entity entity)
    {
        if (earthOpeningTurn != turn || !earthOpening.TryGetValue(entity, out var source) ||
            entity.Card != source.Card || entity.Number("CONTROLLER") != source.Owner) return;
        var bonus = EarthRaiserEvidence.Read(entity.Number("TAG_SCRIPT_DATA_NUM_1"), entity.Number("TAG_SCRIPT_DATA_NUM_2"));
        // The client may restore the base pair during cleanup. Keep the resolved in-combat value.
        if (!EarthRaiserEvidence.IsScaled(bonus)) return;
        earthOpening.Remove(entity);
        if (pendingDuels.TryGetValue(turn, out var pending))
            pendingDuels[turn] = pending with { Duel = Enrich(pending.Duel) };
        if (presentedDuels.TryGetValue(turn, out var previous))
        {
            var enriched = Enrich(previous);
            presentedDuels[turn] = enriched;
            if (visibleDuel?.Turn == turn) visibleDuel = enriched;
        }

        VisibleDuel Enrich(VisibleDuel duel)
        {
            var board = source.Friendly ? duel.Friendly : duel.Enemy;
            var updated = board.Select(card => card.Slot == source.Slot && card.Id == source.Card
                ? card with { EffectValues = bonus } : card).ToArray();
            return source.Friendly ? duel with { Friendly = updated } : duel with { Enemy = updated };
        }
    }
}
