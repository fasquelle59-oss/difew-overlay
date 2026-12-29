namespace Vigie;

internal sealed partial class PowerParser
{
    private readonly record struct AssemblerOrigin(int Owner, int Creator, string Host, string Card, int Attack, int Health);

    private sealed class AssemblerEvidence(AssemblerOrigin origin)
    {
        public readonly AssemblerOrigin Origin = origin;
        public int Firings;
        public bool Ambiguous;
    }

    private sealed class AssemblerTrigger(int source, int depth)
    {
        public readonly int Source = source, Depth = depth;
        public bool Fired;
        public int Normal, Golden;
    }

    // The enemy combat copies can expose one enchantment entity for several powers.
    // Keep only findings from a prior fight in the current game.
    private readonly Dictionary<AssemblerOrigin, (int Turn, int Count)> learnedAssemblers = [];

    private static AssemblerOrigin? GetAssemblerOrigin(Entity enchantment, Entity host, int hostId)
    {
        if (host.Card is not ("BG_TTN_401" or "BG_TTN_401_G") ||
            enchantment.Number("COPIED_FROM_ENTITY_ID") is not > 0 ||
            enchantment.Number("CREATOR") is not (> 0 and var creator) || creator == hostId ||
            enchantment.Number("CONTROLLER") is not (> 0 and var owner) ||
            enchantment.Number("TAG_SCRIPT_DATA_NUM_1") is not (> 0 and var attack) ||
            enchantment.Number("TAG_SCRIPT_DATA_NUM_2") is not (> 0 and var health))
            return null;
        return new(owner, creator, host.Card, enchantment.Card, attack, health);
    }

    private void CaptureAssemblerSources(BattleTrace trace)
    {
        foreach (var group in ActiveAssemblerEnchantments().GroupBy(item => item.Id))
            if (group.Take(2).ToArray() is [var item] && GetAssemblerOrigin(item.Enchantment, item.Host, item.Id) is { } origin)
                trace.AssemblerSources[item.Id] = new(origin);
    }

    private void BeginAssemblerTrigger(BattleTrace trace, string message)
    {
        if (!message.EndsWith(" TriggerKeyword=DEATHRATTLE", StringComparison.Ordinal)) return;
        int source = ParseId(message);
        if (!trace.AssemblerSources.TryGetValue(source, out var evidence) || trace.AssemblerTrigger is not null ||
            !entities.TryGetValue(source, out var host) || host.Get("ZONE") is not ("GRAVEYARD" or "4"))
            return;
        var owner = entities.Values.FirstOrDefault(e => e.Number("PLAYER_ID") == evidence.Origin.Owner);
        bool extra = owner is not null && ((owner.Number("EXTRA_DEATHRATTLES_ADDITIONAL") ?? owner.Number("1131")) is > 0 ||
            owner.Number("EXTRA_DEATHRATTLES_BASE") is > 1 || owner.Number("EXTRA_MINION_DEATHRATTLES_BASE") is > 1);
        bool repeatSource = trace.Minions.Values.Any(e => e.Number("CONTROLLER") == evidence.Origin.Owner &&
            e.Card is "BG25_354" or "BG25_354_G" or "BG27_518" or "BG27_518_G");
        if (extra || repeatSource)
            evidence.Ambiguous = true;
        else
            trace.AssemblerTrigger = new(source, trace.Depth);
    }

    private static void ObserveAssemblerEffect(BattleTrace trace, string message)
    {
        if (trace.AssemblerTrigger is not { } trigger) return;
        if (message.StartsWith("SUB_SPELL_START - SpellPrefabGUID=ReuseFX_Mech_OverrideSpawn_Gears_Super:", StringComparison.Ordinal))
        {
            int sourceAt = message.IndexOf(" Source=", StringComparison.Ordinal);
            if (sourceAt >= 0)
            {
                var rest = message.AsSpan(sourceAt + " Source=".Length);
                int end = rest.IndexOf(' ');
                trigger.Fired |= end >= 0 && int.TryParse(rest[..end], out int source) && source == trigger.Source;
            }
        }
        else if (message.StartsWith("FULL_ENTITY - Creating ", StringComparison.Ordinal))
        {
            if (message.EndsWith(" CardID=BG_TTN_401", StringComparison.Ordinal)) trigger.Normal++;
            if (message.EndsWith(" CardID=BG_TTN_401_G", StringComparison.Ordinal)) trigger.Golden++;
        }
    }

    private static void EndAssemblerTrigger(BattleTrace trace)
    {
        if (trace.AssemblerTrigger is not { } trigger || trace.Depth != trigger.Depth) return;
        trace.AssemblerTrigger = null;
        if (!trigger.Fired) return;
        var evidence = trace.AssemblerSources[trigger.Source];
        bool matches = evidence.Origin.Card == "BG32_172e" ? (trigger.Normal, trigger.Golden) == (1, 0)
            : (trigger.Normal, trigger.Golden) == (0, 1);
        if (matches) evidence.Firings++;
        else evidence.Ambiguous = true;
    }

    private void LearnAssemblers(BattleTrace trace)
    {
        foreach (var group in trace.AssemblerSources.Values.GroupBy(x => x.Origin))
        {
            if (group.Take(2).ToArray() is not [{ Ambiguous: false, Firings: >= 1 and <= 7 } observation]) continue;
            if (learnedAssemblers.TryGetValue(observation.Origin, out var old) && old.Count != observation.Firings)
                learnedAssemblers[observation.Origin] = (trace.Turn, 0);
            else if (observation.Firings > 1)
                learnedAssemblers[observation.Origin] = (trace.Turn, observation.Firings);
        }
    }
}
