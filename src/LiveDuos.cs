namespace Vigie;

internal sealed record DuoPartner(string Hero, int? Tier, Observation[] Board, int BoardRound, bool? FightsFirst, int? Gold = null);
internal sealed record DuoTransfer(int Round, string Card, bool SentByYou);

internal sealed partial class PowerParser
{
    private Entity? duoOwner;
    private DuoPartner? observedPartner;
    private readonly Dictionary<int, int> pendingPasses = [];
    private readonly List<DuoTransfer> duoTransfers = [];

    private void ResetDuos()
    {
        duoOwner = null;
        observedPartner = null;
        pendingPasses.Clear();
        duoTransfers.Clear();
    }

    private int? PartnerId(Entity? player)
    {
        if (player is null) return null;
        var id = player.Number("BACON_DUO_TEAMMATE_PLAYER_ID") ?? player.Number("2939");
        if (id is > 0) return id;
        var hero = GetHero(player);
        return hero?.Number("BACON_DUO_TEAMMATE_PLAYER_ID") ?? hero?.Number("2939");
    }

    private DuoPartner? ReadPartner(Entity? local, bool fight)
    {
        if (gameMode != "Duo" || PartnerId(local) is not int owner || owner <= 0 ||
            owner == local!.Number("PLAYER_ID")) return null;
        var partner = entities.Values.FirstOrDefault(e => e.Number("PLAYER_ID") == owner);
        var hero = partner is null ? null : GetHero(partner);
        hero ??= entities.Values.FirstOrDefault(e => e.Number("CONTROLLER") == owner && IsHero(e) && e.Get("ZONE") is "PLAY" or "1");
        int? tier = partner?.Number("PLAYER_TECH_LEVEL") ?? hero?.Number("PLAYER_TECH_LEVEL");
        int? order = local.Number("BACON_DUO_PLAYER_FIGHTS_FIRST_NEXT_COMBAT") ?? local.Number("2975");
        bool? fightsFirst = order is 0 or 1 ? order == 1 : null;
        var board = fight ? [] : BoardFor(owner);
        int round = (turn + 1) / 2;
        if (board.Length == 0)
        {
            board = observedPartner?.Board ?? [];
            round = observedPartner?.BoardRound ?? 0;
        }
        int? gold = fight || partner?.Number("RESOURCES") is not int total ? null :
            Math.Max(0, total - (partner.Number("RESOURCES_USED") ?? 0) + (partner.Number("TEMP_RESOURCES") ?? 0));
        return observedPartner = new(hero?.Card ?? observedPartner?.Hero ?? "", tier ?? observedPartner?.Tier,
            board, round, fightsFirst, gold);
    }

    private void ReadPassTag(int id, Entity card, string tag, string value)
    {
        if (gameMode != "Duo" || IsCombat || turn < 1 || duoTransfers.Count >= 200 ||
            tag is not ("IS_USING_PASS_OPTION" or "3185" or "CONTROLLER" or "ZONE")) return;
        if (duoOwner is null && tag is ("IS_USING_PASS_OPTION" or "3185")) _ = Players();
        if (duoOwner?.Number("PLAYER_ID") is not int local || PartnerId(duoOwner) is not int partner ||
            partner <= 0 || local == partner) return;
        if (tag is "IS_USING_PASS_OPTION" or "3185")
        {
            if (value == "1" && card.Get("ZONE") is "HAND" or "3" &&
                card.Number("CONTROLLER") is int owner && (owner == local || owner == partner) && pendingPasses.Count < 32)
                pendingPasses[id] = owner;
            else if (value == "0")
                pendingPasses.Remove(id);
            return;
        }
        if (!pendingPasses.TryGetValue(id, out int from) || card.Get("ZONE") is not ("HAND" or "3")) return;
        int to = from == local ? partner : local;
        if (card.Number("CONTROLLER") != to || card.Card.Length == 0) return;
        pendingPasses.Remove(id);
        duoTransfers.Add(new((turn + 1) / 2, card.Card, from == local));
    }

    private static int PartnerCopies(Entity entity)
    {
        if (entity.Get("BACON_DUO_TRIPLE_CANDIDATE_TEAMMATE") == "1" || entity.Get("3145") == "1") return 2;
        return entity.Get("BACON_DUO_PAIR_CANDIDATE_TEAMMATE") == "1" || entity.Get("3146") == "1" ? 1 : 0;
    }
}
