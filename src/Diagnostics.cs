using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Vigie;

internal static partial class Combat
{
    internal static bool VerifyTimewarpCombatCounters()
    {
        var seaGlass = new Unit(Combat.Parse("10/8 E=VERRE-RALLIEMENT/2/2").Single());
        var goldenGlass = new Unit(Combat.Parse("10/8 E=VERRE-RALLIEMENT/3/1").Single());
        var eye = new Unit(Combat.Parse("2/3 E=STATS-DIVINITE-OUVERTURE/2").Single());
        var deity = new DeityState(new(DeityKind.NZoth, 4, 6));
        var effects = new Reactions(deity, 7, new Random(11));
        seaGlass.Health -= 2;
        for (int i = 0; i < 3; i++)
        {
            effects.RallySeaGlass(seaGlass);
            effects.RallySeaGlass(goldenGlass);
        }
        effects.StartDeityStats([eye]);
        if (seaGlass is not { Attack: 40, Health: 30, MaxHealth: 32, TimewarpRemaining: 0 } ||
            goldenGlass is not { Attack: 30, Health: 24, TimewarpRemaining: 0 } ||
            eye is not { Attack: 10, Health: 15 }) return false;

        var pagle = new Unit(Combat.Parse("4/3 E=PAGLE-TRIPLE/2/1").Single());
        var boar = new Unit(Combat.Parse("2/2 E=SANGLIER-CHRONODISTORDU/2/1").Single());
        var fallenBoar = new Unit(Combat.Parse("2/2 E=SANGLIER-CHRONODISTORDU/1/3").Single()) { Health = 0 };
        var peg = new Unit(new(1, 1, Reaction: new(ReactionKind.HandPirates, 1)));
        var pirate = new Unit(new(1, 2, Traits: CombatTrait.Pirate));
        var target = new Unit(new(1, 1));
        effects.RewardAttackKill(pagle, [target], [peg, pirate]);
        if (pagle.TimewarpRemaining != 1 || pirate.Attack != 1) return false;
        target.Health = 0;
        target.Killer = pagle;
        effects.RewardAttackKill(pagle, [target], [peg, pirate]);
        effects.RewardAttackKill(pagle, [target], [peg, pirate]);
        if (pagle.TimewarpRemaining != 0 || pirate.Attack != 5) return false;
        effects.RewardTimewarpBoarDeaths([target, boar, peg, pirate]);
        if (boar.TimewarpRemaining != 1 || pirate.Attack != 5) return false;
        effects.RewardTimewarpBoarDeaths([fallenBoar, boar, peg, pirate]);
        if (boar.TimewarpRemaining != 3 || pirate.Attack != 7) return false;

        var rylak = new Unit(Combat.Parse("1/1 O E=RYLAK-RACLE/2").Single());
        var mukla = new Unit(Combat.Parse(Combat.Format(new Fighter(3, 5, Battlecry: new(ReactionKind.DeathHand, 2)))).Single());
        var chief = new Unit(Combat.Parse("3/5 C=1").Single());
        var rylakEffects = new Reactions(null, 3, new Random(12));
        TriggerDeathrattle(rylak, rylakEffects, () => [peg, pirate], () => (mukla, chief), () => false,
            _ => throw new InvalidOperationException(), () => throw new InvalidOperationException(), new Random(13));
        return pirate.Attack == 19;
    }

    internal static bool VerifyRagnarosTarget(Fighter normal, Fighter golden)
    {
        var effects = new Reactions(null, null, new Random(11));
        var weakTaunt = new Unit(new(0, 7, Traits: CombatTrait.Taunt));
        var target = new Unit(new(0, 15, Traits: CombatTrait.Shield));
        List<Unit> opponent = [weakTaunt, target];
        effects.DamageHighestHealth(new(normal), opponent, effects);
        if (target.Health != 15 || target.Has(CombatTrait.Shield) || weakTaunt.Health != 7) return false;
        effects.DamageHighestHealth(new(golden), opponent, effects, golden.Reaction!.Amount);
        return target.Health == 7 && weakTaunt.Health == 7;
    }

    internal static bool VerifyEarthRaiser(Fighter[] fighters)
    {
        List<Unit> allies = fighters.Select(fighter => new Unit(fighter)).ToList();
        List<Unit> opponents = [new(new Fighter(1, 200))];
        var random = new Random(11);
        var effects = new Reactions(null, null, random) { Warband = allies };
        var enemyEffects = new Reactions(null, null, random);
        var ragnaros = allies[2];
        var titus = allies[3];
        int cursor = 0;
        if (allies[0].Template.Reaction is not { Kind: ReactionKind.DeathElementals, Amount: 72, Health: 48 } ||
            allies[1].Template is not { Golden: true, Reaction.Kind: ReactionKind.DeathElementals } ||
            !ragnaros.Tribes.HasFlag(CombatTribes.Elemental) || titus.Template.ExtraDeathrattles != 1) return false;
        allies[0].Health = 0;
        ResolveDeaths(allies, ref cursor, effects, opponents, enemyEffects, random);
        if (ragnaros is not { Attack: 159, Health: 115 } || allies[0] is not { Attack: 9, Health: 1 } ||
            allies[0].Has(CombatTrait.Reborn)) return false;
        allies[1].Health = 0;
        ResolveDeaths(allies, ref cursor, effects, opponents, enemyEffects, random);
        if (ragnaros is not { Attack: 447, Health: 307 } || allies[1] is not { Attack: 18, Health: 1 }) return false;
        allies[0].Health = 0;
        ResolveDeaths(allies, ref cursor, effects, opponents, enemyEffects, random);
        allies[0].Health = 0;
        ResolveDeaths(allies, ref cursor, effects, opponents, enemyEffects, random);
        return ragnaros is { Attack: 879, Health: 595 } && titus is { Attack: 1, Health: 5 };
    }

    internal static bool VerifyRylakBattlecries(Fighter[] fighters)
    {
        var rylak = new Unit(fighters[0]);
        var goldenWolf = new Unit(fighters[1]);
        var champion = new Unit(fighters[2]);
        var gunner = new Unit(fighters[3]);
        var ra = new Unit(fighters[4]);
        var peg = new Unit(new(1, 1, Reaction: new(ReactionKind.HandPirates, 1)));
        var pirate = new Unit(new(1, 2, Traits: CombatTrait.Pirate));
        var random = new Random(11);
        var effects = new Reactions(null, 5, random, gems: new(1, 1));
        if (goldenWolf.Template.Battlecry is not { Kind: ReactionKind.RallyBlessing, Amount: 2 } ||
            ra.Template.Reaction is not { Kind: ReactionKind.RallyDeathHand, Amount: 1 } ||
            ra.Template.Battlecry is not { Kind: ReactionKind.DeathHand, Amount: 1 }) return false;
        TriggerDeathrattle(rylak, effects, () => [goldenWolf, champion, peg, pirate], () => (goldenWolf, champion),
            () => false, _ => throw new InvalidOperationException(), () => throw new InvalidOperationException(), random);
        effects.PlayGems(pirate, 1, [pirate]);
        if (pirate is not { Attack: 12, Health: 13 }) return false;
        TriggerDeathrattle(rylak, effects, () => [gunner, ra, peg, pirate], () => (gunner, ra),
            () => false, _ => throw new InvalidOperationException(), () => throw new InvalidOperationException(), random);
        const CombatTrait bonusKeywords = CombatTrait.Shield | CombatTrait.Reborn | CombatTrait.Resilient |
            CombatTrait.Taunt | CombatTrait.Venom | CombatTrait.Windfury;
        return pirate.Attack == 14 && System.Numerics.BitOperations.PopCount((uint)(gunner.Effects & bonusKeywords)) == 4;
    }

    internal static bool VerifyRotAndGrowth()
    {
        var rot = new Unit(new(5, 6, Reaction: new(ReactionKind.RotOoze, 1, 2)));
        var growth = new Unit(new(1, 1, Reaction: new(ReactionKind.DiscardGrowth, 1)));
        Unit[] board = [rot, growth];
        var effects = new Reactions(null, 1, new Random(11), new([CombatHandCard.Other], 0), handMinions: [null]);
        effects.CastHeroCombatSpell(new(ReactionKind.ShinyRing, 1), board);
        if (rot.RotRemaining != 2) return false;
        effects.CastShiftingTide(rot, board);
        effects.CastShiftingTide(rot, board);
        effects.CastShiftingTide(rot, board);
        if (rot.RotRemaining != 0 || !effects.DiscardTwo(board) || effects.DiscardTwo(board) ||
            growth is not { Attack: 12, Health: 7 }) return false;

        var golden = new Unit(new(1, 1, Reaction: new(ReactionKind.DiscardGrowth, 2)));
        var known = new Fighter(7, 9, Traits: CombatTrait.Shield | CombatTrait.Windfury | CombatTrait.Deathrattle);
        var hand = new CombatHandState([CombatHandCard.Other, CombatHandCard.Other], 0);
        var observed = new Reactions(null, 2, new Random(12), hand, handMinions: [null, known]);
        return observed.DiscardTwo([golden]) && golden is { Attack: 15, Health: 19 } &&
            golden.Has(CombatTrait.Shield) && golden.Has(CombatTrait.Windfury) && !golden.Has(CombatTrait.Deathrattle);
    }

    internal static bool VerifyFrequentTimewarpEffects()
    {
        var clone = new Unit(new(0, 4, Reaction: new(ReactionKind.DiscardClone, 3, 2)));
        var trader = new Unit(new(0, 4, Reaction: new(ReactionKind.HealthOnAttackGain, 1)));
        var pirate = new Unit(new(1, 1, Traits: CombatTrait.Pirate));
        List<Unit> allies = [clone, trader, pirate];
        var hand = new CombatHandState([CombatHandCard.Other, CombatHandCard.Ooze], 0);
        var effects = new Reactions(null, 2, new Random(11), hand) { Warband = allies };
        if (!effects.DiscardTwo(allies) || pirate is not { Attack: 3, Health: 5 } || clone.CloneRemaining != 0 ||
            !effects.DiscardTwo(allies) || pirate is not { Attack: 7, Health: 10 } || effects.DiscardTwo(allies)) return false;
        var spellEffects = new Reactions(null, null, new Random(12));
        var tiger = new Unit(new(1, 3, Reaction: new(ReactionKind.TavernAttackOnDeathrattle, 2)));
        var caster = new Unit(new(1, 1, Reaction: new(ReactionKind.RallyTavern, 1)));
        List<Unit> spellBoard = [tiger, caster, new(new Fighter(1, 0, Traits: CombatTrait.Deathrattle)), new(new Fighter(1, 0))];
        spellEffects.OnDeaths(spellBoard, 2, friendly: true);
        spellEffects.UpgradeRallySpells(caster);
        spellEffects.CastHeroCombatSpell(new(ReactionKind.ShinyRing, 1), spellBoard);
        if (caster is not { Attack: 7, Health: 3 }) return false;
        var mech = new Unit(new(1, 1, Reaction: new(ReactionKind.AvengeHand, 2)));
        var peg = new Unit(new(1, 2, Reaction: new(ReactionKind.HandPirates, 1)));
        pirate = new Unit(new(1, 2, Traits: CombatTrait.Pirate));
        List<Unit> mechBoard = [mech, peg, pirate];
        var mechEffects = new Reactions(null, 9, new Random(12));
        mechEffects.Avenge(mechBoard, 2, [], spellEffects);
        if (pirate.Attack != 1) return false;
        mechEffects.Avenge(mechBoard, 1, [], spellEffects);
        return pirate is { Attack: 3, Health: 4 };
    }

    internal static bool VerifyTimewarpEffects()
    {
        var known = new Fighter(4, 7);
        var effects = new Reactions(null, null, new Random(12), spells: new(1, 0), handMinions: [known, null]);
        var murloc = new Unit(new(6, 8, Tribes: CombatTribes.Murloc));
        var source = new Unit(Combat.Parse("1/1 E=MAIN-VOISINS-MURLOCS/2").Single());
        var neutral = new Unit(new(3, 5));
        var immortal = new Unit(Combat.Parse("1/1 E=STATS-VOISINS/2").Single());
        effects.StartHandEffects([murloc, source, neutral, immortal]);
        effects.StartAdjacentStats([murloc, source, neutral, immortal]);
        if (murloc is not { Attack: 14, Health: 22 } || neutral is not { Attack: 3, Health: 5 } ||
            immortal is not { Attack: 7, Health: 11 }) return false;
        var beast = new Unit(new(2, 2, Tribes: CombatTribes.Beast));
        effects.CastHeroCombatSpell(new(ReactionKind.DeathBlessing, 4), [beast, neutral]);
        if (beast is not { Attack: 14, Health: 10 } || neutral is not { Attack: 3, Health: 5 }) return false;
        var born = new Unit(new(1, 1, Tribes: CombatTribes.Beast));
        effects.Summoned(born, [beast, born]);
        var cage = new Unit(new(3, 3, Reaction: new(ReactionKind.AvengeBlessing, 2)));
        var other = new Reactions(null, null, new Random(2));
        effects.Avenge([cage, beast], 2, [], other, [cage, beast, born]);
        if (born is not { Attack: 13, Health: 9 }) return false;
        effects.Avenge([cage, beast], 1, [], other, [cage, beast, born]);
        return born is { Attack: 19, Health: 13 };
    }

    internal static bool VerifyCryptMission(Fighter normal, Fighter golden)
    {
        var effects = new Reactions(null, null, new Random(14));
        var other = new Reactions(null, null, new Random(15));
        var stalker = new Unit(normal);
        var sentry = new Unit(new(8, 6, Traits: CombatTrait.Undead | CombatTrait.Poison,
            Reaction: new(ReactionKind.RelentlessSentry, 1)));
        List<Unit> allies = [stalker, sentry];
        effects.OnDeaths(allies, 6, friendly: true);
        if (sentry.Attack != 8 || stalker.MissionRemaining != 1) return false;
        effects.OnDeaths(allies, 1, friendly: false);
        effects.OnDeaths(allies, 1, friendly: true);
        effects.OnDeaths(allies, 7, friendly: true);
        effects.Avenge(allies, 4, [], other);
        var chicken = new Unit(new(3, 3, Traits: CombatTrait.Undead));
        effects.Summoned(chicken, allies);
        var goldenSide = new Reactions(null, null, new Random(16));
        List<Unit> goldenAllies = [new(golden), new(new(1, 1, Traits: CombatTrait.Undead))];
        goldenSide.OnDeaths(goldenAllies, 1, friendly: true);
        return sentry.Attack == 18 && sentry.Has(CombatTrait.Reborn) && sentry.Has(CombatTrait.Taunt) &&
            chicken.Attack == 13 && chicken.Health == 3 && goldenAllies[1].Attack == 21;
    }

    internal static bool VerifyBulotron(Fighter normal, Fighter golden)
    {
        var effects = new Reactions(null, null, new Random(11));
        var unshielded = new Fighter(119, 67, Traits: CombatTrait.Reborn);
        var armored = new Fighter(57, 49, Traits: CombatTrait.Shield | CombatTrait.Taunt | CombatTrait.Reborn);
        List<Unit> turn11 = [new(new Fighter(52, 31)), new(unshielded), new(normal), new(armored), new(new Fighter(16, 10))];
        effects.StartBulotron(turn11);
        if (turn11[0].Has(CombatTrait.Shield) || turn11[4].Has(CombatTrait.Shield) ||
            turn11[1].ShieldHits != 1 || turn11[3].ShieldHits != 3 || turn11[2].Has(CombatTrait.Shield)) return false;
        List<Unit> turn9 = [new(armored), new(normal), new(unshielded)];
        effects.StartBulotron(turn9);
        if (turn9[0].ShieldHits != 3 || turn9[2].ShieldHits != 1) return false;
        List<Unit> edge = [new(golden), new(armored), new(normal)];
        effects.StartBulotron(edge);
        return edge[1].ShieldHits == 6 && !edge[0].Has(CombatTrait.Shield) && !edge[2].Has(CombatTrait.Shield);
    }

    internal static bool VerifyMurlocOpening(Fighter regularScout, Fighter goldenScout, Fighter goldenChorus)
    {
        var regular = regularScout with { Attack = 113, Health = 112 };
        var golden = goldenScout with { Attack = 346, Health = 365 };
        var effects = new Reactions(null, null, new Random(9), handMinions: [null, regular, golden]);
        var board = Enumerable.Range(0, 5).Select(_ => new Unit(new Fighter(1, 1))).ToList();
        effects.StartHandEffects(board);
        if (board.Count != 7 || board[5] is not { Attack: 113, Health: 112 } || board[6] is not { Attack: 692, Health: 730 })
            return false;
        effects.StartHandEffects(board);
        if (board.Count != 7) return false;
        var chorus = new Reactions(null, null, new Random(10), handMinions:
            [new Fighter(934, 1056), goldenScout with { Attack = 982, Health = 1122 }, null, null]);
        board = [new Unit(goldenChorus with { Attack = 204, Health = 232 }),
            new Unit(goldenChorus with { Attack = 290, Health = 332 }),
            .. Enumerable.Range(0, 5).Select(_ => new Unit(new Fighter(1, 1)))];
        chorus.StartHandEffects(board);
        return board.Count == 7 && board[0] is { Attack: 4036, Health: 4588 } &&
            board[1] is { Attack: 4122, Health: 4688 };
    }

    internal static bool VerifyForager(Fighter normal, Fighter golden)
    {
        var first = new Fighter(982, 1122, Tribes: CombatTribes.Murloc);
        var second = new Fighter(934, 1056, Traits: CombatTrait.Shield, Tribes: CombatTribes.Murloc);
        var nonMurloc = new Fighter(2000, 2000, Tribes: CombatTribes.Demon);
        var effects = new Reactions(null, null, new Random(9), handMinions: [nonMurloc, second, first]);
        var source = new Unit(golden);
        var filler = Enumerable.Range(0, 5).Select(_ => new Unit(new Fighter(1, 1))).ToArray();
        List<Unit> board = [source, .. filler];
        int cursor = 1;
        effects.FillForagerSlots(board, ref cursor);
        if (board.Count != 7 || board[1] is not { Attack: 982, Health: 1122 } || source.ForagerRemaining != 1 || cursor != 2)
            return false;
        board.RemoveAt(6);
        effects.FillForagerSlots(board, ref cursor);
        if (board[1] is not { Attack: 934, Health: 1056 } || !board[1].Has(CombatTrait.Shield) ||
            board[2].Attack != 982 || source.ForagerRemaining != 0) return false;
        board.RemoveAt(6);
        effects.FillForagerSlots(board, ref cursor);
        if (board.Count != 6) return false;
        board = [new Unit(normal)];
        cursor = 0;
        effects.FillForagerSlots(board, ref cursor);
        return board.Count == 2 && board[1].Attack == 982;
    }

    internal static bool VerifyTormentorAndDjinn(Fighter[] fighters)
    {
        var effects = new Reactions(null, 2, new Random(12), new([CombatHandCard.Other, CombatHandCard.Other], 0));
        var tormentor = new Unit(fighters[0]);
        var djinn = new Unit(fighters[1]);
        var golden = new Unit(fighters[2]);
        Unit Create() => new(new Fighter(5, 1, Traits: CombatTrait.Aberration));
        var body = Create();
        effects.Summoned(body, [tormentor, body]);
        if (body.Attack != 53 || body.Health != 1 || !effects.DiscardTwo([tormentor])) return false;
        var next = Create();
        effects.Summoned(next, [tormentor, next]);
        if (next.Attack != 59) return false;
        var ordinary = new Unit(new(5, 1));
        effects.Summoned(ordinary, [tormentor, ordinary]);
        if (ordinary.Attack != 5) return false;
        Unit[] allies = [djinn, golden, body];
        effects.GrantKeyword(djinn, CombatTrait.Shield, allies);
        if (djinn.Attack != 42 || golden.Attack != 12) return false;
        effects.GrantKeyword(body, CombatTrait.Taunt, allies);
        effects.GrantKeyword(body, CombatTrait.Taunt, allies);
        return djinn is { Attack: 45, Health: 55 } && golden is { Attack: 18, Health: 18 };
    }

    internal static bool VerifyTavernAvenge(Fighter normal, Fighter golden)
    {
        var reactions = new Reactions(null, null, new Random(7), spells: new(6, 3));
        var other = new Reactions(null, null, new Random(8));
        var frog = new Unit(normal);
        var gilded = new Unit(golden);
        bool CheckRing(Reactions side, int attack, int health)
        {
            var target = new Unit(new(1, 1));
            side.CastHeroCombatSpell(new(ReactionKind.ShinyRing, 1), [target]);
            return target.Attack == 1 + attack && target.Health == 1 + health;
        }
        reactions.Avenge([frog], 2, [], other);
        if (!CheckRing(reactions, 7, 4)) return false;
        reactions.Avenge([frog], 1, [], other);
        if (!CheckRing(reactions, 9, 5) || frog.Attack != normal.Attack || frog.Health != normal.Health) return false;
        frog.Health = 0;
        reactions.Avenge([frog, gilded], 6, [], other);
        return CheckRing(reactions, 17, 9) && CheckRing(other, 1, 1);
    }

    internal static bool VerifyLeviathan(Fighter normal, Fighter golden)
    {
        var reactions = new Reactions(null, null, new Random(7), beasts: new(30, 24));
        var source = new Unit(normal);
        var second = new Unit(golden);
        var slammer = new Unit(new(1, 1, Reaction: new(ReactionKind.BananaSlammer, 1)));
        Unit Spawn(CombatTribes tribes, params Unit[] allies)
        {
            var token = new Unit(new(0, 1, Tribes: tribes));
            reactions.Summoned(token, allies);
            return token;
        }
        const CombatTribes beast = CombatTribes.Beast;
        if (Spawn(beast, source) is not { Attack: 111, Health: 25 } ||
            Spawn(CombatTribes.Demon, source).Attack != 0 ||
            Spawn(beast, source).Attack != 114) return false;
        source.Health = 0;
        return Spawn(beast, source).Attack == 30 &&
            Spawn(beast, slammer, second).Attack == (30 + 96) * 2 &&
            Spawn(beast, second).Attack == 30 + 102 &&
            Spawn(beast, new Unit(normal)).Attack == 111;
    }
}

internal static partial class Diagnostics
{
    internal static async void AuditHudForecastLearning(Application app, string log, string directory, string catalogue)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var storage = new Storage(directory);
        try
        {
            var catalog = new Catalog(storage, false);
            await catalog.Refresh(catalogue);
            var reader = new LogReader(learning: true);
            var games = new Dictionary<string, (Replay Replay, LiveState Result)>();
            do
            {
                var state = reader.Read(log);
                var results = reader.Completed.Append(state).Where(result => result is { Mode: "Solo", Place: not null }).ToArray();
                foreach (var replay in reader.Replays)
                    if (results.FirstOrDefault(result => result.MatchId == replay.Id) is { } result &&
                        (!games.TryGetValue(replay.Id, out var saved) || replay.Improves(saved.Replay)))
                        games[replay.Id] = (replay, result);
            } while (reader.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
            var sample = games.Values.LastOrDefault(game => game.Replay.Combats?.Any(combat => combat is
                { Opening: not null, ObservedOutcome: not BattleOutcome.Unknown }) == true);
            if (sample.Replay is null) throw new InvalidDataException("Aucune partie avec les données de combat nécessaires.");
            var writer = new HudForecastCapture(storage);
            using var running = HudForecastCapture.OpenCollection();
            int phases = 0;
            foreach (var combat in sample.Replay.Combats ?? [])
            {
                if (combat.Opening is not { } opening || combat.ObservedOutcome == BattleOutcome.Unknown ||
                    ForecastInput.Prepare(opening, catalog, out _) is not { } forecast) continue;
                var calculated = forecast.Calculate(default);
                if (calculated.Resolved == 0) continue;
                Save(forecast.View(calculated));
                if (forecast.CalculateObserved(default) is { } observed) Save(forecast.View(observed, observedExchange: true));

                void Save(ForecastDisplay view)
                {
                    var panel = HudLayout.Panels(new(Active: true, Round: opening.Round, Fight: true), false, false, false,
                        [], [], id => id, unit => unit.Name, forecast: view).Single(item => item.Spec.Module == HudModule.Combat);
                    var artwork = HudArtwork.Make(panel);
                    var values = panel.Lines.Take(3).Select(line => line.Value).ToArray();
                    var labels = Labels(artwork).ToHashSet();
                    if (!values.All(value => value is not null && labels.Contains(value)))
                        throw new InvalidOperationException("Pourcentages absents du rendu du HUD.");
                    writer.Record(sample.Replay.Id, combat.Turn, panel, view);
                    phases++;
                }
            }
            string name = $"partie-{Guid.NewGuid():N}.json";
            LearningCapture.Export(storage, name, sample.Replay, sample.Result, new HudForecastCapture(storage));
            var inbox = new LearningInbox(storage);
            var imported = inbox.Import([Path.Combine(storage.Folder, name)]);
            var recorded = inbox.List().Select(entry => inbox.Open(entry.File)).OfType<CapturedGame>().Single();
            var compared = (recorded.Combats ?? []).Where(combat => combat.PrevisionsHud is { Length: > 0 }).ToArray();
            storage.Write("audit-previsions-ia.json", new { phases, combats = compared, imported });
            app.Shutdown(phases > 0 && phases == compared.Sum(combat => combat.PrevisionsHud!.Length) &&
                compared.All(combat => combat.Issue is "Victoire" or "Égalité" or "Défaite") ? 0 : 1);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            storage.Write("audit-previsions-ia.json", new { Error = error.Message });
            app.Shutdown(1);
        }

        static IEnumerable<string> Labels(DependencyObject root)
        {
            if (root is System.Windows.Controls.TextBlock text) yield return text.Text;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var label in Labels(VisualTreeHelper.GetChild(root, i))) yield return label;
        }
    }

    internal static async void AuditCapturedCombats(Application app, string archive, string hero, string directory, string catalogue)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var storage = new Storage(directory);
        try
        {
            var catalog = new Catalog(storage, false);
            await catalog.Refresh(catalogue);
            using var zip = ZipFile.OpenRead(archive);
            var fights = new List<object>();
            foreach (var entry in zip.Entries.Where(item => item.Name.StartsWith("partie-", StringComparison.Ordinal) &&
                item.Name.EndsWith(".json", StringComparison.Ordinal) && item.Length <= 12 * 1024 * 1024))
            {
                using var input = entry.Open();
                using var json = JsonDocument.Parse(input);
                var match = json.RootElement;
                if (match.GetProperty("heros").GetString() != hero) continue;
                foreach (var combat in match.GetProperty("combats").EnumerateArray())
                {
                    var left = Board(combat.GetProperty("plateau"));
                    var right = Board(combat.GetProperty("adversaire"));
                    if (left.Length == 0 || right.Length == 0) continue;
                    int round = (combat.GetProperty("tour").GetInt32() + 1) / 2;
                    var duel = new VisibleDuel("export", round * 2, left, right, null, null, null, null, null, default);
                    if (ForecastInput.Prepare(duel, catalog, out _) is not { } forecast) continue;
                    var baseline = Combat.ParallelSimulate(forecast.Left.Select(Prior).ToArray(), forecast.Right.Select(Prior).ToArray(),
                        null, null, ForecastInput.Samples, seed: forecast.Seed);
                    var revised = forecast.Calculate(default);
                    fights.Add(new
                    {
                        round,
                        issue = combat.GetProperty("issue").GetString(),
                        complet = combat.GetProperty("complet").GetBoolean(),
                        avant = new { baseline.Wins, baseline.Draws, baseline.Losses, baseline.Unresolved },
                        apres = new { revised.Wins, revised.Draws, revised.Losses, revised.Unresolved },
                        effetsRestants = forecast.Unmodelled
                    });
                }
            }
            storage.Write("audit-combat-ia.json", fights);
            app.Shutdown(fights.Count > 0 ? 0 : 1);

            Observation[] Board(JsonElement cards)
            {
                if (cards.ValueKind != JsonValueKind.Array) return [];
                var records = cards.Deserialize<CapturedCard[]>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
                return LearningInbox.Cards(records, catalog).Select((unit, index) => records![index].MotsCles is null &&
                    catalog.Find(unit.Id) is { } card ? unit with { Flags = Combat.Flags(Combat.MetadataTraits(card.Mechanics ?? [])) } : unit).ToArray();
            }

            static Fighter Prior(Fighter unit) => unit.Reaction?.Kind is ReactionKind.Goldrinn or ReactionKind.SewerLord or
                ReactionKind.BananaSlammer or ReactionKind.LoyalKodo ? unit with { Reaction = null } : unit;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException)
        {
            storage.Write("audit-combat-ia.json", new { Error = error.Message });
            app.Shutdown(1);
        }
    }

    internal static void AuditLearningShare(Application app, string source, string destination)
    {
        var storage = new Storage(destination);
        try
        {
            var result = LearningShare.Create(source, destination);
            var original = Directory.GetFiles(source, "partie-*.json").ToDictionary(file => Path.GetFileName(file)!, file => file);
            long originalBytes = 0, zipBytes = 0;
            int verified = 0;
            foreach (var path in result.Archives)
            {
                zipBytes += new FileInfo(path).Length;
                using var zip = ZipFile.OpenRead(path);
                foreach (var entry in zip.Entries)
                {
                    using var packed = entry.Open();
                    using var local = File.OpenRead(original[entry.Name]);
                    if (!SHA256.HashData(packed).SequenceEqual(SHA256.HashData(local)))
                        throw new InvalidDataException("Une partie diffère dans le ZIP.");
                    originalBytes += local.Length;
                    verified++;
                }
            }
            var imported = new LearningInbox(storage).Import(result.Archives);
            storage.Write("audit-partage.json", new { result.Games, Archives = result.Archives.Length, originalBytes, zipBytes, verified, imported });
            app.Shutdown(verified > 0 && verified == imported.Added && imported.Rejected == 0 ? 0 : 1);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            storage.Write("audit-partage.json", new { Error = error.Message });
            app.Shutdown(1);
        }
    }

    internal static async void AuditLearningInbox(Application app, string path, string output, string catalogue)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var storage = new Storage(output);
        var inbox = new LearningInbox(storage);
        try
        {
            var catalog = new Catalog(storage, false);
            await catalog.Refresh(catalogue);
            var import = inbox.Import([path, path]);
            var games = inbox.List().Select(entry =>
            {
                var game = inbox.Open(entry.File)!;
                var chronicle = LearningInbox.ToReplay(game, catalog);
                var coaching = ReplayCoach.Analyse(chronicle, catalog, game.Mode);
                return new
                {
                    game.Mode, game.Place, entry.Decisions,
                    WithShopAndGold = game.Decisions.Count(choice => choice.Or is not null && choice.Boutique is { Length: > 0 }),
                    Coaching = coaching.Select(item => new { item.Round, item.Played, item.Gold, item.Next.Label, Remaining = item.Next.Gold })
                };
            }).ToArray();
            var forecasts = LearningForecastReview.Build(inbox.List()).Select(group => new
            {
                group.Mode, group.Version, Opening = group.Opening.Cases.Length,
                FirstAttack = group.FirstAttack.Cases.Length, Paired = group.Paired.Length,
                OpeningBrier = group.Opening.Score, FirstAttackBrier = group.FirstAttack.Score
            });
            storage.Write("audit-import.json", new { import, games, forecasts });
            app.Shutdown(import is { Added: > 0, Rejected: 0 } && import.Added == import.Duplicates ? 0 : 1);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            storage.Write("audit-import.json", new { Error = error.Message });
            app.Shutdown(1);
        }
    }

    internal static void VerifyLearningCapture(Application app, string journal, string output)
    {
        var reader = new LogReader(learning: true);
        var store = new Storage(output);
        var verified = new HashSet<string>();
        try
        {
            do
            {
                var state = reader.Read(journal);
                var results = reader.Completed.Append(state).Where(result => result.Place is not null).ToArray();
                foreach (var replay in reader.Replays)
                {
                    if (results.FirstOrDefault(result => result.MatchId == replay.Id) is not { } result ||
                        replay.Decisions is not { Length: > 0 } || !verified.Add(replay.Id)) continue;
                    LearningCapture.Export(store, $"partie-{verified.Count:D32}.json", replay, result);
                }
            } while (reader.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
            if (verified.Count > 0) LearningCapture.BuildProfile(store);
            app.Shutdown(verified.Count > 0 ? 0 : 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "erreur.txt"), ex.Message);
            app.Shutdown(1);
        }
    }

    internal static async void AuditReplayCoach(Application app, string input, string report, string catalogue)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var replays = new Dictionary<string, (Replay Replay, string Mode)>();
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
            if (Path.GetExtension(input).Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                var replay = JsonSerializer.Deserialize<Replay>(File.ReadAllText(input), json)
                    ?? throw new InvalidDataException("Replay illisible.");
                replays.Add(replay.Id, (replay, replay.Timeline.Any(moment => moment.Partner is not null) ? "Duo" : "Solo"));
            }
            else
            {
                var reader = new LogReader();
                do
                {
                    var state = reader.Read(input);
                    var modes = reader.Completed.Append(state).Where(result => result.MatchId is not null)
                        .GroupBy(result => result.MatchId!).ToDictionary(group => group.Key, group => group.Last().Mode);
                    foreach (var replay in reader.Replays)
                        replays[replay.Id] = (replay, modes.GetValueOrDefault(replay.Id, "Mode non précisé"));
                } while (reader.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
            }
            var catalog = new Catalog(new Storage(Path.Combine(Path.GetDirectoryName(report)!, "catalogue-coach")), false);
            await catalog.Refresh(catalogue);
            var results = replays.Values.Select(entry => new
            {
                entry.Mode,
                Decisions = entry.Replay.Decisions?.Length ?? 0,
                Contexts = entry.Replay.Decisions?.Count(decision => decision.Context is not null) ?? 0,
                Coaching = ReplayCoach.Analyse(entry.Replay, catalog, entry.Mode)
            }).ToArray();
            File.WriteAllText(report, JsonSerializer.Serialize(results, json));
            app.Shutdown(results.Length == 0 ? 1 : 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            File.WriteAllText(report, ex.Message);
            app.Shutdown(1);
        }
    }

    internal static async void AuditLineupReplay(Application app, string file, string mode, string directory, string? catalogue)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Directory.CreateDirectory(directory);
        string report = Path.Combine(directory, "comparaisons.json");
        try
        {
            var replay = JsonSerializer.Deserialize<Replay>(File.ReadAllText(file), new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidDataException("Replay illisible.");
            var store = new Storage(Path.Combine(directory, "profil"));
            if (catalogue is not null) await new Catalog(store, bundled: false).Refresh(catalogue);
            var window = new MainWindow(store, test: true);
            try { window.AuditLineupReplay(replay, mode, directory, report); }
            finally { window.Close(); }
            app.Shutdown(0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            File.WriteAllText(report, ex.Message);
            app.Shutdown(1);
        }
    }

    internal static void Report(string output)
    {
        var reader = new LogReader();
        var state = reader.Read(Storage.Default().Read("reglages.json", new Preferences()).Logs);
        using var process = Process.GetCurrentProcess();
        File.WriteAllLines(output,
        [
            $"Difew Overlay {typeof(App).Assembly.GetName().Version}",
            $"Windows {Environment.OSVersion.Version} · .NET {Environment.Version}",
            $"Journal trouvé : {reader.Found}", $"État : {state.Phase}",
            $"Mémoire privée : {process.PrivateMemorySize64 / 1048576d:N1} Mio"
        ]);
    }

    internal static void AuditLog(string file, string output)
    {
        var watch = Stopwatch.StartNew();
        var reader = new LogReader();
        var games = new Dictionary<string, LiveState>();
        var replays = new Dictionary<string, Replay>();
        LiveState last;
        do
        {
            last = reader.Read(file);
            foreach (var result in reader.Completed.Append(last))
            {
                if (result.Place is not null && result.MatchId is not null) games[result.MatchId] = result;
            }
            foreach (var replay in reader.Replays) replays[replay.Id] = replay;
        } while (reader.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
        if (!reader.Found || !reader.Status.StartsWith("Journal connecté", StringComparison.Ordinal))
            throw new InvalidDataException("Le journal n’a pas pu être lu complètement.");
        var moments = replays.Values.SelectMany(x => x.Timeline).ToArray();
        var recruit = moments.Where(x => x.Phase == "Recrutement").ToArray();
        var combat = moments.Where(x => x.Phase == "Combat").ToArray();
        var traces = replays.Values.SelectMany(x => x.Combats ?? []).ToArray();
        File.WriteAllLines(output,
        [
            $"Analyse de {new FileInfo(file).Length:N0} octets en {watch.Elapsed.TotalSeconds:N1} s.",
            $"Résultats : {games.Count}, modes : {string.Join(", ", games.Values.GroupBy(x => x.Mode).Select(g => $"{g.Count()} {g.Key}"))}.",
            $"Replays : {replays.Count}, recrutements : {recruit.Length}, combats : {combat.Length}.",
            $"Recrutements avec durée observée : {recruit.Count(x => x.RecruitmentSeconds is not null)}.",
            $"Combats avec plafond renseigné : {combat.Count(x => x.DamageCap is not null)}, dont {combat.Count(x => x.DamageCap == 0)} sans plafond.",
            $"Combats avec résilience observée : {combat.Count(x => x.Board.Concat(x.Opponent).Any(o => o.Flags.Contains('D')))}.",
            $"Combats synchronisés sur le premier échange visible : {reader.DuelPresentations}.",
            $"Derniers plateaux distincts attribués à un adversaire : {last.Rivals?.Count(rival => rival.Board.Length > 0) ?? 0}.",
            $"Combats détaillés : {traces.Length}, bornes de fin : {traces.Count(x => x.EndObserved)}, limites atteintes : {traces.Count(x => x.Truncated)}.",
            $"Attaques confirmées : {traces.Sum(x => x.Steps.Length)}, dont {traces.Sum(x => x.Steps.Count(s => s.HeroStrike))} coups aux héros.",
            $"Décisions et options capturées : {replays.Values.Sum(x => x.Decisions?.Length ?? 0)}.",
            $"Boutiques renseignées : {recruit.Count(x => x.Shop.Length > 0)}, or renseigné : {recruit.Count(x => x.Gold is not null)}, plateaux renseignés : {recruit.Count(x => x.Board.Length > 0)}.",
            $"Recrutements avec au moins un prix observé : {recruit.Count(x => x.Shop.Any(card => card.Price is not null && !card.SpecialOffer))}, " +
                $"coût de relance : {recruit.Count(x => x.Recruitment?.RollCost is not null)}, coût de montée : {recruit.Count(x => x.Recruitment?.UpgradeCost is not null)}, " +
                $"état du gel : {recruit.Count(x => x.Recruitment?.Frozen is not null)}, état du pouvoir : {recruit.Count(x => x.Recruitment?.Power?.Ready is not null)}.",
            $"Plateaux adverses renseignés : {combat.Count(x => x.Opponent.Length > 0)}, pouvoirs de héros renseignés : {games.Values.Count(x => x.HeroPower.Length > 0)}.",
            $"Dernier état : {last.Phase}, tour {last.Round}, place {last.Place?.ToString() ?? "inconnue"}."
        ]);
    }

    internal static void AuditForecasts(string folder, string output, Catalog catalog, string? cases = null)
    {
        var files = LogReader.LocateFiles(folder).Take(100).ToArray();
        if (files.Length == 0) throw new InvalidDataException("Aucun journal Power.log trouvé.");
        var solo = new HashSet<string>();
        var replays = new Dictionary<string, Replay>();
        foreach (var file in files)
        {
            var reader = new LogReader();
            do
            {
                var state = reader.Read(file.FullName);
                foreach (var result in reader.Completed.Append(state))
                    if (result is { Mode: "Solo", Place: not null, MatchId: { } id }) solo.Add(id);
                foreach (var replay in reader.Replays)
                    if (!replays.TryGetValue(replay.Id, out var saved) || replay.Improves(saved))
                        replays[replay.Id] = replay;
            } while (reader.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
            if (!reader.Found || !reader.Status.StartsWith("Journal connecté", StringComparison.Ordinal))
                throw new InvalidDataException("Un journal n’a pas pu être lu complètement.");
        }
        var cohort = replays.Values.Where(x => solo.Contains(x.Id)).ToArray();
        var openings = cohort.SelectMany(r => r.Combats ?? []).Select(c => c.Opening).OfType<VisibleDuel>().ToArray();
        var review = ForecastReview.Evaluate(cohort, catalog, default);
        var cohortKeys = review.Scored.Select(c => $"{c.Duel.Match}/{c.Duel.Turn}/{c.Outcome}").Order(StringComparer.Ordinal);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", cohortKeys))));
        if (cases is not null)
        {
            if (string.Equals(Path.GetFullPath(cases), output, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Utilisez deux fichiers distincts pour le bilan et les cas de combat.");
            File.WriteAllText(cases, JsonSerializer.Serialize(new
            {
                CohortDigest = digest,
                Cases = review.Scored.Select((c, i) => new
                {
                    Case = i + 1, Group = Array.IndexOf(cohort, cohort.First(r => r.Id == c.Duel.Match)) + 1,
                    c.Duel.Round, c.Duel.Tier, c.Duel.EnemyTier, c.Duel.FriendlyHand, c.Duel.FriendlyHandState,
                    c.Duel.FriendlyDeity, c.Duel.EnemyDeity, c.Duel.EnemyDeityUnknown, c.Duel.UndeadAttack, c.Duel.BloodGems, c.Duel.Tentacles,
                    c.Duel.Secrets, c.Duel.BeforeOpeningEffects,
                    Friendly = Board(c.Duel.Friendly), Enemy = Board(c.Duel.Enemy),
                    Outcome = c.Outcome.ToString(), Difew = c.Probabilities, c.RandomOpening, c.ObservedExchange, c.Unmodelled
                })
            }));
        }
        var ranked = review.Scored.SelectMany(c => c.Duel.Friendly.Where(m => CombatImport.IsUnmodelled(m, catalog, c.Duel.FriendlyDeity,
                    c.Duel.FriendlyHand, c.Duel.FriendlyHandState, c.Duel.BloodGems?.Friendly))
                .Concat(c.Duel.Enemy.Where(m => CombatImport.IsUnmodelled(m, catalog, c.Duel.EnemyDeity, null,
                    gems: c.Duel.BloodGems?.Enemy))).Select(m => m.Id).Distinct())
            .GroupBy(id => id).Select(g => (Card: catalog.Find(g.Key), Id: g.Key, Combats: g.Count()))
            .OrderByDescending(x => x.Combats).ThenBy(x => x.Id).Take(120)
            .Select(x => new { x.Id, Name = x.Card?.Name, x.Combats, Text = x.Card?.Rules }).ToArray();
        var traces = cohort.SelectMany(r => r.Combats ?? []).Where(t => t.Opening is not null)
            .ToLookup(t => (t.Opening!.Match, t.Opening.Turn));
        File.WriteAllText(output, JsonSerializer.Serialize(new
        {
            Files = files.Length, Bytes = files.Sum(f => f.Length), FinishedSolo = solo.Count,
            review.Replays, review.MatchesScored, review.Total, Scored = review.Scored.Length, review.MissingOpening,
            review.UnknownOutcome, review.IncompleteInput, review.UnresolvedSimulation, review.Score,
            MissingFriendlyTavernTier = openings.Count(o => o.Tier is not (>= 1 and <= 7)),
            MissingEnemyTavernTier = openings.Count(o => o.EnemyTier is not (>= 1 and <= 7)),
            MissingMinionTier = openings.Count(o => o.Friendly.Concat(o.Enemy)
                .Any(m => m.Tier <= 0 && catalog.Find(m.Id)?.TechLevel is not > 0)),
            MissingMinionLife = openings.Count(o => o.Friendly.Concat(o.Enemy).Any(m => m.Health <= 0)),
            WithObservedExchange = openings.Count(o => o.Exchange is not null),
            WithObservedFriendlyDeity = review.Scored.Count(c => c.Duel.FriendlyDeity is not null),
            WithObservedEnemyDeity = review.Scored.Count(c => c.Duel.EnemyDeity is not null),
            WithObservedUndeadAttack = review.Scored.Count(c => c.Duel.UndeadAttack is not null),
            WithObservedRituals = review.Scored.Count(c => c.Duel.Friendly.Concat(c.Duel.Enemy).Any(card => card.Rituals > 0)),
            WithObservedFriendlyBloodGems = review.Scored.Count(c => c.Duel.BloodGems?.Friendly is not null),
            WithObservedEnemyBloodGems = review.Scored.Count(c => c.Duel.BloodGems?.Enemy is not null),
            WithObservedAppliedGems = review.Scored.Count(c => c.Duel.Friendly.Concat(c.Duel.Enemy).Any(card => card.AppliedGems is not null)),
            WithGemTrinkets = review.Scored.Count(c => c.Duel.BloodGems?.FriendlyTrinkets is not null || c.Duel.BloodGems?.EnemyTrinkets is not null),
            WithBloodEarrings = review.Scored.Count(c => c.Duel.BloodGems is
                { FriendlyTrinkets.Earrings.Length: > 0 } or { EnemyTrinkets.Earrings.Length: > 0 }),
            WithAggem = review.Scored.Count(c => c.Duel.Friendly.Concat(c.Duel.Enemy).Any(card => card.Id is "BG20_302" or "BG20_302_G")),
            WithGemTransfer = review.Scored.Count(c => c.Duel.Friendly.Concat(c.Duel.Enemy).Any(card => card.Id is "BG34_Giant_104" or "BG34_Giant_104_G")),
            WithPendingTentacle = review.Scored.Count(c => c.Duel.Tentacles is not null),
            WithObservedSecrets = review.Scored.Count(c => c.Duel.Secrets is not null),
            BeforeOpeningEffects = review.Scored.Count(c => c.Duel.BeforeOpeningEffects),
            WithObservedFriendlyHandSize = review.Scored.Count(c => c.Duel.FriendlyHand is not null),
            WithObservedFriendlyDiscards = review.Scored.Count(c => c.Duel.FriendlyHandState?.CanResolveDiscards == true),
            WithObservedConverter = review.Scored.Count(c => c.Duel.Friendly.Any(unit =>
                unit.Id is "BG37_Giant_528" or "BG37_Giant_528_G" && unit.EffectValues is not null)),
            WithObservedHammer = review.Scored.Count(c => c.Duel.Friendly.Concat(c.Duel.Enemy).Any(unit =>
                unit.Id is "BG37_019" or "BG37_019_G" && unit.EffectValues is not null)),
            AffectedByUnmodelledEffects = review.Scored.Count(c => c.Unmodelled > 0),
            LossForecasts = new
            {
                RoundedTo100 = review.Scored.Count(c => c.Probabilities.Loss >= .995),
                WinsAmongThose = review.Scored.Count(c => c.Probabilities.Loss >= .995 && c.Outcome == BattleOutcome.Win),
                Exact100 = review.Scored.Count(c => c.Probabilities.Loss == 1),
                WinsAmongExact100 = review.Scored.Count(c => c.Probabilities.Loss == 1 && c.Outcome == BattleOutcome.Win),
                Examples = review.Scored.Where(c => c.Probabilities.Loss >= .995 && c.Outcome != BattleOutcome.Loss)
                    .Select(c => new { c.Duel.Round, c.Probabilities.Loss, Outcome = c.Outcome.ToString(), c.Unmodelled,
                        Friendly = c.Duel.Friendly.Select(unit => unit.Id), Enemy = c.Duel.Enemy.Select(unit => unit.Id) }).Take(12).ToArray()
            },
            review.Observed, review.Bands, review.Opening, review.CatalogBuild, UniformBrier = 2d / 3,
            LargestErrors = review.Scored.Select((sample, index) => (sample, index)).OrderByDescending(x => x.sample.Score).Take(12)
                .Select(x => new
                {
                    Case = x.index + 1, x.sample.Duel.Round, Outcome = x.sample.Outcome.ToString(), x.sample.Score,
                    x.sample.Probabilities, x.sample.ObservedExchange, x.sample.RandomOpening, x.sample.Unmodelled,
                    Steps = traces[(x.sample.Duel.Match, x.sample.Duel.Turn)].FirstOrDefault()?.Steps.Select(step => new
                    {
                        step.FriendlyAttack, step.HeroStrike, Attacker = Piece(step.Attacker), Defender = Piece(step.Defender),
                        Friendly = step.Field.Friendly.Select(Piece), Opposing = step.Field.Opposing.Select(Piece)
                    })
                }),
            CohortDigest = digest, UnmodelledCards = ranked
        }, new JsonSerializerOptions { WriteIndented = true }));

        static object Board(IEnumerable<Observation> board) => board.Select(card => new
        {
            card.Id, card.Attack, card.Health, card.Tier, card.Slot, card.Flags, card.EffectValues, card.Rituals, card.AppliedGems,
            card.Assemblers, card.PrototypeSummonObserved, card.MaxHealth
        });
        static object Piece(CombatPiece unit) => new { unit.Card, unit.Attack, unit.Life, unit.Shield };
    }

    internal static async void Run(Application app, string directory, string? publicCatalog, bool verifyOcr = true)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Directory.CreateDirectory(directory);
        var report = new StringBuilder();
        try
        {
            var watch = Stopwatch.StartNew();
            await VerifyDomain(directory);
            report.AppendLine($"Tests du domaine réussis en {watch.ElapsedMilliseconds} ms.");
            if (verifyOcr)
            {
                VerifyVisualRecognition();
                VerifyRatingCapture();
                report.AppendLine("OCR local vérifié sur chiffres, familles et variations de cote synthétiques.");
            }
            else report.AppendLine("OCR absent du paquet standard.");

            VerifyShopPortraitLocator();
            VerifyShopBadges();
            report.AppendLine("Aura automatique vérifiée sur des portraits de test à deux tailles, y compris les détections ambiguës.");
            if (publicCatalog is not null)
            {
                var real = new Catalog(new Storage(Path.Combine(directory, "catalogue-public")), false);
                await real.Refresh(publicCatalog);
                Assert(real.Cards.Count(c => c.Category == "Serviteur") >= 100 &&
                    real.Cards.Count(c => c.Category == "Sort") >= 20 && real.Cards.Count(c => c.Category == "Héros") >= 30,
                    "schéma public du catalogue");
                Assert(real.Cards.Any(c => c.IsBattlegroundsDuosExclusive), "métadonnées d’exclusivité Duos");
                VerifyMetaOpportunities(real);
                VerifyRedditImport(real);
                var lineupStorage = new Storage(Path.Combine(directory, "catalogue-public"));
                lineupStorage.Write("reference-battlebytes.json", new PublicReference(DateTimeOffset.UtcNow, "test", 24, [], [],
                    Archetypes: [new(["BG32_822", "BG24_003"], 24, 4, .5, "DRAGON", "BG32_822")]));
                var lineups = new MainWindow(lineupStorage, isDemo: true, test: true);
                try { lineups.VerifyLineupHud(directory); }
                finally { lineups.Close(); }
                report.AppendLine("HUD compositions vérifié : ouverture par partie, filtres, auras, comparaison et alerte de pivot avec budget actualisé.");
                report.AppendLine("Reddit vérifié : lien réel et mention en boutique, cache local, échange OAuth simulé et réponse 429.");
                Assert(real.Cards.Count(card => card.Type == "HERO" && card.BattlegroundsHero) >= 100,
                    "catalogue des héros dans la version publique");
                report.AppendLine($"Catalogue public vérifié : {real.Cards.Count()} références, dont {real.Cards.Count(c => c.Category == "Serviteur")} serviteurs du pool.");
                int recipes = CombatImport.CountRecipes(real);
                bool balance = real.Find("BGS_018")?.Attack == 6;
                Assert(recipes >= 176, "empreintes du registre de combat sur le catalogue téléchargé");
                if (balance) VerifyBalance3722(real);
                var ucha = new Observation("BG37_330", "", 4, 4, 4, 1, "O");
                var animals = Combat.Parse(CombatImport.Compile([ucha with { Id = "BG26_800" },
                    ucha with { Id = "BG31_HERO_811t7", Flags = "S" }], real).Lines);
                Assert(animals[0].OnDeath is { Count: 2, Token.Tribes: CombatTribes.Beast } &&
                    animals[1].Reaction is { Kind: ReactionKind.GainOnFriendlyDeath, Amount: 1, Health: 1 },
                    "famille des Tigrelins et Vengeance du Rôdeur");
                Assert(CombatImport.Compile([ucha], real).Unmodelled.Length == 1 &&
                    Combat.Parse(CombatImport.Compile([ucha with { EffectValues = new(96, 96) }], real).Lines)
                        .Single().OnDeath is { Count: 1, Token: { Attack: 96, Health: 96, Tribes: CombatTribes.Beast } },
                    "U’cha utilise les caractéristiques observées de son singe");
                var piggies = new Observation("BG26_867_G", "", 6, 6, 6, 1, "");
                var unknownGems = CombatImport.Compile([piggies], real);
                var knownGems = CombatImport.Compile([piggies], real, gems: new(5, 9));
                Assert(unknownGems.Unmodelled.Length == 1 && knownGems.Unmodelled.Length == 0 &&
                    Combat.Parse(knownGems.Lines).Single() is { Reaction: { Kind: ReactionKind.GemDeathQuilboars, Amount: 6 } } huran &&
                    huran.Traits.HasFlag(CombatTrait.Quilboar), "recette dorée et taille des Gemmes observée");
                var gemRules = CombatImport.Compile([new("BG20_302_G", "", 6, 12, 6, 1, ""),
                    new("BG34_Giant_104_G", "", 8, 8, 3, 2, "", AppliedGems: new(11, 13))], real, gems: new(5, 9));
                Assert(Combat.Parse(gemRules.Lines) is [{ Tribes: CombatTribes.Quilboar,
                        Reaction: { Kind: ReactionKind.GemAggem, Amount: 2 } },
                    { Reaction: { Kind: ReactionKind.GemTransfer, Amount: 2 }, AppliedGems: { Attack: 11, Health: 13 } }],
                    "variantes dorées d’Aggem, du Dos-hérissé et valeurs importées");
                var festergut = CombatImport.Compile([new("BG34_Giant_590", "", 7, 3, 5, 1, ""),
                    new("BG34_Giant_590_G", "", 14, 6, 5, 2, "")], real);
                Assert(Combat.Parse(festergut.Lines) is [{ Reaction: { Kind: ReactionKind.UndeadCreation, Amount: 1 } },
                    { Reaction: { Kind: ReactionKind.UndeadCreation, Amount: 2 } }] &&
                    festergut.Unmodelled is ["Pulentraille chronodistordu"],
                    "la Pulentraille invoque une ou deux créations et signale une main inconnue");
                var prototypes = CombatImport.Compile([new("BG37_018", "", 1, 1, 3, 1, "B", EffectValues: new(20, 1)),
                    new("BG37_018_G", "", 2, 2, 3, 2, "", EffectValues: new(20, 0))], real);
                Assert(Combat.Parse(prototypes.Lines) is [{ Reaction: { Kind: ReactionKind.Prototype, Amount: 1, Health: 20 } },
                    { Reaction: { Kind: ReactionKind.SpentPrototype, Amount: 2, Health: 20 } }],
                    "compteur d’automates et disponibilité observée de la Conceptrice");
                var dukes = CombatImport.Compile([new("BG37_Giant_523", "", 1670, 155, 3, 1, "R", EffectValues: new(47, 0)),
                    new("BG37_Giant_523_G", "", 1800, 450, 3, 2, "R", EffectValues: new(47, 0)),
                    new("BG37_Giant_523", "", 1670, 155, 3, 3, "R")], real);
                int dukeAmount = balance ? 3 : 4;
                Assert(Combat.Parse(dukes.Lines) is
                    [{ RebornAttack: var attack, Reaction: { Kind: ReactionKind.DiscardDuke, Amount: var normal, Health: 47 } },
                    { RebornAttack: var goldenAttack, Reaction: { Kind: ReactionKind.DiscardDuke, Amount: var golden, Health: 47 } },
                    { Reaction: null }] && normal == dukeAmount && golden == 2 * dukeAmount &&
                    attack == normal && goldenAttack == golden && dukes.Unmodelled is ["Duc chronodistordu"],
                    "le Duc conserve le compteur observé et signale son absence dans les anciens replays");
                if (!balance) VerifyGrowingOozeCombat(real);
                var candidates = new[] { new Observation("BG29_611", "Tireur de câble", 3, 5, 1, 1, "B"),
                    new Observation("BG26_817", "Collectionneur de lames", 8, 7, 4, 2, ""),
                    new Observation("BG23_318", "Leeroy le Téméraire", 5, 2, 5, 3, "") };
                var compiled = CombatImport.Compile(candidates, real);
                var imported = Combat.Parse(compiled.Lines);
                Assert(compiled.VerifiedEffects == 3 && compiled.Unmodelled.Length == 0 &&
                    imported[0].OnDeath is { Count: 1, Token: { Attack: 1, Health: 1 } } &&
                    imported[1].Traits.HasFlag(CombatTrait.Cleave) && imported[2].Reaction?.Kind == ReactionKind.ExecuteKiller,
                    "recettes connues à l’import");
                Assert(Combat.Simulate([imported[2]], [new Fighter(20, 20, Traits: CombatTrait.Shield)],
                    5, 5, 48, new Random(410)).Draws == 48, "Leeroy détruit son tueur même avec un bouclier");
                var handReward = new Observation("BG35_432_G", "", 4, 8, 3, 1, "");
                Assert(CombatImport.Compile([handReward], real).Unmodelled.Length == 1 &&
                    Combat.Parse(CombatImport.Compile([handReward], real, hand: 8).Lines)[0].Reaction is
                        { Kind: ReactionKind.DeathHand, Amount: 2 },
                    "récompense dorée importée et main inconnue signalée");
                var changed = real.Find("BG29_611")!;
                changed.Text += " ";
                Assert(CombatImport.Compile(candidates, real).VerifiedEffects == 2, "désactivation d’une recette après modification du texte");
                var additions = Combat.Parse(CombatImport.Compile(
                    [new("BG36_116", "", 2, 2, 2, 1, ""), new("BG36_116_G", "", 4, 4, 2, 2, ""),
                    new("BG37_051", "", 6, 4, 4, 3, ""), new("BG37_051_G", "", 12, 8, 4, 4, ""),
                    new("BG25_354", "", 1, 7, 5, 5, ""), new("BG25_354_G", "", 2, 14, 5, 6, "")], real).Lines);
                Assert(additions is [{ AttackGiftOnDeath: 1, OnDeath.Count: 1 }, { AttackGiftOnDeath: 2, OnDeath.Count: 2 },
                    { SummonsGainAttack: true, OnDeath.Count: 2 }, { SummonsGainAttack: true, OnDeath.Count: 4 },
                    { ExtraDeathrattles: 1 }, { ExtraDeathrattles: 2 }], "recettes normales et dorées importées dans le simulateur");
                var facts = new Observation("BG37_Giant_528", "", 6, 8, 3, 1, "", EffectValues: new(18, 18));
                var god = new DeitySpec(DeityKind.NZoth, 1, 1);
                var observed = CombatImport.Compile([facts], real, god);
                Assert(observed.VerifiedEffects == 1 && Combat.Parse(observed.Lines) is [{ DeityAttackGift: 18, DeityHealthGift: 18 }] &&
                    CombatImport.Compile([facts with { EffectValues = null }], real, god) is { VerifiedEffects: 0, Unmodelled.Length: 1 },
                    "le Convertisseur utilise le montant observé et signale les valeurs absentes");
                var hammer = new Observation("BG37_019", "", 1, 1, 4, 1, "B", EffectValues: new(10, 10));
                var compiledHammer = CombatImport.Compile([hammer], real);
                var fighter = Combat.Parse(compiledHammer.Lines).Single();
                var threat = new[] { new Fighter(5, 8) };
                var seed = new FirstExchange(true, 0, 0);
                Assert(fighter.Reaction is { Kind: ReactionKind.HammerShieldLoss, Amount: 10, Health: 10 } &&
                    Combat.Simulate([fighter], threat, 4, 4, 16, new Random(2), opening: seed).Wins == 16 &&
                    Combat.Simulate([fighter with { Reaction = null }], threat, 4, 4, 16, new Random(2), opening: seed).Losses == 16 &&
                    CombatImport.Compile([hammer with { EffectValues = null }], real).Unmodelled.Length == 1,
                    "l’As du marteau renverse le combat lors de la perte de son bouclier avec le bonus observé");
                report.AppendLine($"{recipes} empreintes de recettes et désactivation sur changement de texte vérifiées.");
            }
            var storage = new Storage(Path.Combine(directory, "fixture"));
            storage.Write("reglages.json", new Preferences());
            var window = new MainWindow(storage, isDemo: true, test: true);
            app.MainWindow = window;
            window.Show();
            Assert(window.ShowInTaskbar && window.Icon is { Width: > 0, Height: > 0 },
                "le logo de la fenêtre principale est disponible pour la barre des tâches");
            await window.VerifyPages(directory);
            VerifyHud(window, directory);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            using var process = Process.GetCurrentProcess();
            report.AppendLine($"Mémoire privée après rendu des écrans : {process.PrivateMemorySize64 / 1048576d:N1} Mio.");
            report.AppendLine($"Mémoire en résidence après rendu des écrans : {process.WorkingSet64 / 1048576d:N1} Mio.");
            var plate = Combat.Parse("7/5 B\n8/16 P\n5/11 F\n10/4 R\n2/6 V\n7/8\n8/10");
            watch.Restart();
            var bench = await Task.Run(() => Combat.ParallelSimulate(plate, plate.Reverse().ToArray(), 6, 6, ForecastInput.Samples));
            Assert(bench.Attempts == ForecastInput.Samples, "bench combat complet");
            report.AppendLine($"Banc de combat : {bench.Attempts:N0} essais de deux plateaux de sept serviteurs en {watch.Elapsed.TotalMilliseconds:N0} ms.");
            report.AppendLine("Écrans, catalogue, wishlist, simulation, replay et édition du HUD vérifiés.");
            report.AppendLine("Cinq panneaux permanents, survol adverse, couleurs de combat, fourchette, mode de déplacement et aura passive vérifiés sur l’hôte de test Windows.");
            window.Close();
            File.WriteAllText(Path.Combine(directory, "verification.txt"), report.ToString());
            app.Shutdown();
        }
        catch (Exception ex)
        {
            report.AppendLine(ex.ToString());
            File.WriteAllText(Path.Combine(directory, "verification.txt"), report.ToString());
            app.Shutdown(1);
        }
    }

    private static void VerifyHud(MainWindow window, string directory)
    {
        VerifyHeroBadges();
        var element = new Observation("Test", "Carte du test", 3, 5, 2, 1, "B");
        var test = new LiveState("Capitaine de la Vigie", Round: 7, Tier: 4, Gold: 10, Life: 23, Armor: 3, Active: true,
            Shop: [element], OpposingBoard: [element], OpponentRound: 6, Choices: ["Test"]);
        var estimate = new ForecastDisplay(7, new Odds(2080, 170, 750, 8, 6,
            new Dictionary<int, int> { [-6] = 750, [0] = 170, [8] = 2080 }), Unmodelled: ["Carte de test"], DamageCap: 10);
        var face = new HudCardFace("Test", "Carte du test", "Texte français de test", "Taverne 2");
        HudPanel[] Models(bool streamer) => HudLayout.Panels(test, true, false, streamer, ["Bêtes"], ["Cible"], id => id, x => x.Name,
            forecast: estimate, face: _ => face);
        var panels = Models(false);
        Assert(panels.Length == 5 && Models(true) is [{ Lines.Length: 2 }], "filtrage du HUD streamer");
        var combat = panels.Single(p => p.Spec.Module == HudModule.Combat);
        Assert(combat.Lines.Take(3).Select(line => line.Tone).SequenceEqual(["HudWin", "HudOrange", "HudLoss"]) &&
            combat.Lines[0].Damage is { Value: "8" } && combat.Lines[1].Damage is null &&
            combat.Lines[2].Damage is { Value: "6" }, "ordre victoire, égalité, défaite et dégâts sous les colonnes");
        var spread = new Odds(0, 0, 100, 0, 8, new Dictionary<int, int> { [-5] = 38, [-8] = 41, [-12] = 21 });
        Assert(spread.DamageBand(incoming: true) is { Low: 5, High: 8, Coverage: .79 } &&
            (estimate with { Result = spread, DamageCap = null }).DamageReadout(incoming: true) is { Value: "5–8", Detail: var detail } &&
            detail.Contains("bruts") && (estimate with { DamageKnown = false }).DamageReadout(incoming: true) is { Value: "—" } &&
            (estimate with { Result = new Odds(80, 20, 0, 0, 0, new Dictionary<int, int>()), Unmodelled = [] })
                .DamageReadout(incoming: true) is { Value: "0" },
            "dégâts estimés, intervalle de trois, plafond absent, niveaux absents et aucun dégât simulé");
        var resultView = estimate with { ConfirmedOutcome = BattleOutcome.Win, ConfirmedDamage = 10 };
        var heroHit = new CombatStep(new(1, "H1", null, 30, false), new(2, "H2", null, 20, false),
            new([], []), true, true, HeroLifeAfter: 13, HeroArmorAfter: 0, HeroArmorBefore: 3);
        Assert(new CombatTrace(0, [heroHit], null, true, false).ObservedDamage(BattleOutcome.Win) == 10 &&
            resultView.DamageReadout(incoming: false) is { Value: "10", Detail: "Observés" } &&
            resultView.DamageReadout(incoming: true) is { Value: "0" } &&
            (resultView with { ConfirmedOutcome = BattleOutcome.Loss }).DamageReadout(incoming: false) is { Value: "0" } &&
            (resultView with { ConfirmedOutcome = BattleOutcome.Draw }).DamageReadout(incoming: true) is { Value: "0" },
            "dégâts observés avec armure et zéro sur le côté qui ne subit aucun dégât");
        var extreme = new ForecastDisplay(12, new Odds(0, 0, 3000, 0, 6, new Dictionary<int, int> { [-6] = 3000 }),
            Unmodelled: ["Conceptrice de prototypes"], DamageCap: 10, LifeWithArmor: 5);
        var uncertain = HudLayout.Panels(test, false, true, false, [], [], id => id, unit => unit.Name,
            forecast: extreme).Single(panel => panel.Spec.Module == HudModule.Combat);
        Assert(extreme.Inconclusive && extreme.Probability(3000) == "> 99 %" && extreme.RiskLabel is null &&
            uncertain.Caption?.StartsWith("Simulation partielle") == true &&
            uncertain.Lines.Take(3).Select(line => line.Value).SequenceEqual(["< 1 %", "< 1 %", "> 99 %"]) &&
            uncertain.Lines.Any(line => line.Label == "Effets hors modèle") &&
            (extreme with { Unmodelled = [] }).Probability(3000) == "> 99 %",
            "le HUD affiche les fréquences extrêmes et signale les effets manquants sans risque létal");
        var partial = new ForecastDisplay(12, new Odds(40, 20, 40, 0, 0, new Dictionary<int, int>(), Unresolved: 100));
        Assert(partial.Probability(40) == 0.4.ToString("P0") && partial.SampleFrequency(100) == 0.5.ToString("P0") &&
            partial.ConfidenceNote == "Simulation partielle" && (partial with { Result = null }).Probability(0) == "—",
            "les pourcentages utilisent les essais résolus et indiquent les essais non résolus");
        var idle = HudLayout.Panels(new LiveState(Active: true), false, false, false, [], [], id => id, x => x.Name);
        Assert(idle.Length == 5 && idle.All(panel => panel.Spec.Module != HudModule.Scout) &&
            HudLayout.Defaults()[HudModule.Combat] is { X: .5, Y: 0 }, "cinq panneaux visibles en attente, combat centré");
        Assert(HudLayout.RivalPortraitAt(new(0, 0, 3440, 1440), new() { X = 827, Y = 269 }, 8)?.Rank == 1 &&
            HudLayout.RivalPortraitAt(new(0, 0, 3440, 1440), new() { X = 827, Y = 1174 }, 8)?.Rank == 8 &&
            HudLayout.RivalPortraitAt(new(600, 350, 800, 450), new() { X = 722, Y = 515 }, 8)?.Rank == 3 &&
            HudLayout.RivalPortraitAt(new(600, 350, 800, 450), new() { X = 800, Y = 515 }, 8) is null,
            "survol des portraits en plein écran large et en petite fenêtre déplacée");
        var rivalPanel = window.RivalBoardPanel(new(4, [element with { Slot = 2 }, element with { Slot = 1, Attack = 8 }],
            Name: "Joueur Démo A"));
        Assert(rivalPanel.Title == "Joueur Démo A" && rivalPanel.Caption == "Vu au tour 4" &&
            rivalPanel.Board is [{ Attack: 8, Health: 5 }, { Attack: 3, Health: 5 }] && rivalPanel.Lines.Length == 0,
            "plateau adverse ordonné avec statistiques sur les cartes");
        var wideRival = window.RivalBoardPanel(new(5, Enumerable.Range(1, 7)
            .Select(slot => element with { Slot = slot, Attack = slot * 13, Health = slot * 10 }).ToArray(), Name: "Joueur Démo A"));
        var smallGame = new HudBounds(600, 350, 800, 450);
        Assert(HudLayout.RelativeScale(new Preferences(), HudModule.Shop) == 1 &&
            HudLayout.FitScale(1.6, wideRival, new(0, 0, 400, 350), 1.25) < 1 &&
            HudLayout.FitScale(1.6, wideRival, new(0, 0, 1920, 1080), 1) == 1.6,
            "taille des panneaux compatible avec les anciens réglages et ajustée à la fenêtre et au DPI");
        using (var wheel = new HudWheel((_, _) => false))
        {
            Assert(wheel.Start(), "inscription Windows de Ctrl + molette");
            wheel.Stop();
            Assert(wheel.Start(), "reprise de l’écoute au retour du HUD");
        }
        var wheelPreferences = new Preferences();
        Assert(HudLayout.ResizeByWheel(wheelPreferences, HudModule.Shop, 120) &&
            HudLayout.ResizeByWheel(wheelPreferences, HudModule.Compositions, -60) &&
            HudLayout.ResizeByWheel(wheelPreferences, HudModule.Scout, 12000) &&
            !HudLayout.ResizeByWheel(wheelPreferences, HudModule.Scout, 120),
            "la molette ajuste uniquement le panneau visé et respecte les limites");
        var wheelStore = new Storage(Path.Combine(directory, "test-tailles-hud"));
        wheelStore.Write("reglages.json", wheelPreferences);
        var restored = wheelStore.Read("reglages.json", new Preferences());
        Assert(HudLayout.RelativeScale(restored, HudModule.Shop) == 1.05 &&
            HudLayout.RelativeScale(restored, HudModule.Compositions) == .975 &&
            HudLayout.RelativeScale(restored, HudModule.Scout) == HudLayout.MaximumPanelScale &&
            HudLayout.RelativeScale(restored, HudModule.Combat) == 1, "les tailles de la molette sont relues séparément");
        var portrait = new HudBounds(704, 498, 36, 34);
        var fitted = HudLayout.RivalBoardBounds(smallGame, portrait, wideRival, 1.25, 1);
        Assert(HudLayout.BetweenRivalAndBoard(portrait, fitted.Bounds, new() { X = 745, Y = 515 }) &&
            !HudLayout.BetweenRivalAndBoard(portrait, fitted.Bounds, new() { X = 700, Y = 515 }),
            "Ctrl conserve le plateau adverse pendant le passage du portrait vers le panneau");
        Assert(wideRival.Board?.Length == 7 && wideRival.Spec.Width > wideRival.Height * 3 &&
            fitted.Bounds.X > portrait.X + portrait.Width && fitted.Bounds.X + fitted.Bounds.Width <= smallGame.X + smallGame.Width &&
            fitted.Bounds.Width > 600 && fitted.Bounds.Y >= smallGame.Y &&
            fitted.Bounds.Y + fitted.Bounds.Height <= smallGame.Y + smallGame.Height,
            "sept portraits sur une seule rangée sans couvrir le portrait survolé en petite fenêtre");
        var boardArt = HudArtwork.Make(wideRival);
        var boardSize = new Size(wideRival.Spec.Width, wideRival.Height);
        boardArt.Measure(boardSize);
        boardArt.Arrange(new Rect(boardSize));
        Capture(boardArt, Path.Combine(directory, "hud-plateau-adverse.png"));
        var continuity = new HudContinuity();
        continuity.ObserveSurface(11, 1000);
        Assert(continuity.Target(0, 11, false, 1180) == 11 && continuity.Target(0, 11, false, 1700) == 0 &&
            continuity.Target(22, 11, false, 1180) == 22 && continuity.Target(22, 11, true, 1180) == 11 &&
            !continuity.RecentSurface(22, 1180), "le HUD ignore une perte brève du focus et reconnaît une vraie bascule");
        Assert(continuity.Target(0, 11, false, 1700, dragging: true) == 11 &&
            continuity.Target(22, 11, false, 1700, dragging: true) == 22,
            "un glisser-déposer garde le HUD sans premier plan et respecte une bascule vers une autre application");
        continuity.ClearSurface();
        Assert(continuity.Target(0, 11, false, 1180) == 0, "une fermeture du HUD efface la période de maintien");
        var activeLog = new LiveState(Active: true, MatchId: "partie");
        Assert(ReferenceEquals(continuity.AcceptLog("Power.log", true, activeLog, 1000), activeLog) &&
            ReferenceEquals(continuity.AcceptLog("Power.log", false, new(), 1900), activeLog) &&
            continuity.AcceptLog("Power.log", false, new(), 4600).MatchId is null &&
            !continuity.AcceptLog("Power.log", true, activeLog with { Active = false }, 5000).Active &&
            continuity.AcceptLog("autre.log", false, new(), 5100).MatchId is null,
            "le dernier état survit à un raté de lecture et cède à une fin de partie ou un changement de journal");
        continuity.AcceptLog("Power.log", true, activeLog, 6100);
        Assert(continuity.AcceptLog("Power.log", false, new(MatchId: "nouvelle partie"), 6200).MatchId is null,
            "le maintien du HUD cesse dès que le journal identifie une autre partie");
        Assert(Models(true).Single().Lines.All(x => x.Label != test.Hero), "masquage des noms dans le HUD streamer");
        var master = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var origin = new Win.Point();
        Assert(Win.GetClientRect(master, out var rect) && Win.ClientToScreen(master, ref origin), "rectangle de la fenêtre hôte");
        var host = new HudBounds(origin.X, origin.Y, rect.Right, rect.Bottom);
        var dpi = Win.GetDpiForWindow(master) / 96d;
        var knownHand = test with { Choices = [], HandSize = 4 };
        var hand = HudLayout.HandCounter(knownHand, host, dpi)!.Value;
        var movedHost = host with { X = host.X + 33, Y = host.Y + 21, Width = host.Width - 48 };
        var empty = HudLayout.HandCounter(knownHand with { HandSize = 0 }, movedHost, dpi)!.Value;
        Assert(hand.Panel is { Title: "4", Lines.Length: 0 } && empty.Panel.Title == "0" &&
            Math.Abs(hand.Bounds.X + hand.Bounds.Width / 2 - host.X - host.Width / 2) <= 1 &&
            Math.Abs(empty.Bounds.X + empty.Bounds.Width / 2 - movedHost.X - movedHost.Width / 2) <= 1 &&
            hand.Bounds.Y > host.Y + host.Height * .9 &&
            HudLayout.HandCounter(test with { HandSize = 4 }, host, dpi) is null &&
            HudLayout.HandCounter(knownHand with { Fight = true }, host, dpi) is null &&
            HudLayout.HandCounter(knownHand with { HandSize = null }, host, dpi) is null,
            "compteur de main discret, centré, réservé au recrutement et actualisé même à zéro");
        var handWindow = new HudWindow { Owner = window };
        handWindow.Present(hand.Panel, hand.Bounds, 1, .88);
        Assert(handWindow.Content is System.Windows.Controls.Border { Child: System.Windows.Controls.TextBlock { Text: "4" } } &&
            (Win.GetWindowLongW(handWindow.Handle, -20) & 0x08000020) == 0x08000020,
            "chiffre seul et transparent aux clics");
        handWindow.Present(empty.Panel, empty.Bounds, 1, .88);
        Assert(Win.GetWindowRect(handWindow.Handle, out var handRect) && handRect.Left == empty.Bounds.X && handRect.Top == empty.Bounds.Y,
            "compteur ancré sur la fenêtre après déplacement et redimensionnement");
        handWindow.Close();
        var positions = HudLayout.Defaults();
        var wishlist = panels.Single(panel => panel.Spec.Module == HudModule.Wishlist);
        var wishlistBounds = HudLayout.Resolve(host, positions[HudModule.Wishlist], wishlist.Spec, wishlist.Height, dpi);
        var interactive = new HudWindow { Owner = window };
        interactive.AttachControls(new System.Windows.Controls.Button { Content = "Recherche" });
        interactive.UpdateDrag(true);
        interactive.Present(wishlist, wishlistBounds, 1, .95);
        for (int tick = 0; tick < 4; tick++)
        {
            interactive.UpdateDrag(true);
            interactive.Present(wishlist, wishlistBounds, 1, .95);
            Assert((Win.GetWindowLongW(interactive.Handle, -20) & 0x08000020) == 0x08000000 &&
                interactive.IsVisible && interactive.Bounds == wishlistBounds,
                "Ctrl maintenu garde le panneau interactif visible et empêche son activation");
        }
        interactive.UpdateDrag(false);
        Assert((Win.GetWindowLongW(interactive.Handle, -20) & 0x08000020) == 0 && interactive.IsVisible,
            "la recherche redevient interactive au relâchement de Ctrl");
        interactive.Close();
        foreach (var panel in panels)
        {
            var area = HudLayout.Resolve(host, positions[panel.Spec.Module], panel.Spec, panel.Height, dpi);
            var hud = new HudWindow { Owner = window };
            hud.Present(panel, area, 1, .95);
            var handle = new System.Windows.Interop.WindowInteropHelper(hud).Handle;
            int styles = Win.GetWindowLongW(handle, -20);
            Assert((styles & 0x08000020) == 0x08000020, "HUD non activable et transparent aux clics");
            hud.UpdateDrag(true);
            Assert((Win.GetWindowLongW(handle, -20) & 0x08000020) == 0x08000000, "déplacement autorisé sans activation");
            hud.UpdateDrag(false);
            Assert((Win.GetWindowLongW(handle, -20) & 0x08000020) == 0x08000020, "retour du passage des clics");
            Assert(Win.GetWindowRect(handle, out var positioned) && positioned.Left == area.X && positioned.Top == area.Y &&
                positioned.Right - positioned.Left == area.Width && positioned.Bottom - positioned.Top == area.Height,
                "coordonnées natives du panneau");
            if (panel.Spec.Module == HudModule.Summary)
            {
                Capture((FrameworkElement)hud.Content, Path.Combine(directory, "hud.png"));
                var previous = hud.Content;
                hud.Present(panel with { Caption = "Tour 7 · Écoulé 00:25" }, area, 1, .95);
                Assert(ReferenceEquals(previous, hud.Content), "le chrono met à jour son texte sans reconstruire le panneau");
            }
            if (panel.Spec.Module == HudModule.Combat)
                Capture((FrameworkElement)hud.Content, Path.Combine(directory, "hud-estimation.png"));
            if (panel.Spec.Module == HudModule.Shop)
            {
                var moved = HudLayout.Resolve(host with { X = host.X + 31, Y = host.Y + 21, Width = host.Width - 45 },
                    positions[panel.Spec.Module], panel.Spec, panel.Height, dpi);
                hud.Present(panel, moved, 1, .95);
                Assert(Win.GetWindowRect(handle, out var newPosition) && newPosition.Left == moved.X && newPosition.Top == moved.Y,
                    "suivi des coordonnées après déplacement et redimensionnement de l’hôte");
                var artArea = (FrameworkElement)hud.Content;
                artArea.UpdateLayout();
                var rowPoint = artArea.PointToScreen(new Point(18, panel.Caption is null ? 40 : 64));
                Assert(hud.CardAt(new Win.Point { X = (int)rowPoint.X, Y = (int)rowPoint.Y }) == face,
                    "identification passive de la carte sous le curseur");
            }
            hud.Conceal();
            Assert(!hud.IsVisible, "masquage du HUD");
            hud.Present(panel, area, 1, .95);
            Assert(hud.IsVisible, "réaffichage du HUD sans recréer la fenêtre");
            hud.Close();
        }
        var auraBounds = new HudBounds(host.X + 55, host.Y + 55, 85, 104);
        var aura = new HudAuraWindow { Owner = window };
        aura.Present(auraBounds, true);
        var artworkBounds = HudAuraWindow.VisualBounds(auraBounds);
        var auraHandle = new System.Windows.Interop.WindowInteropHelper(aura).Handle;
        Assert((Win.GetWindowLongW(auraHandle, -20) & 0x08000020) == 0x08000020 &&
            Win.GetWindowRect(auraHandle, out var auraRect) && auraRect.Left == artworkBounds.X && auraRect.Top == artworkBounds.Y &&
            auraRect.Right - auraRect.Left == artworkBounds.Width, "aura de carte native et transparente aux clics");
        var suggestion = new CompositionOfferAdvice(new("BG_B", "", 3, 3, 2, 1, ""), "Compo test", true,
            CompositionOfferAction.Freeze, "Or à réserver.");
        aura.Present(auraBounds, true, suggestion);
        var grid = (System.Windows.Controls.Grid)aura.Content;
        Assert(grid.Children.OfType<System.Windows.Controls.Border>().Single() is
            { Child: System.Windows.Controls.TextBlock { Text: "Gèle" } },
            "badge lisible sur une aura passive");
        var image = (BitmapSource)grid.Children.OfType<System.Windows.Controls.Image>().Single().Source;
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        byte[] center = new byte[4];
        bgra.CopyPixels(new Int32Rect(bgra.PixelWidth / 2, bgra.PixelHeight / 2, 1, 1), center, 4, 0);
        Assert(center[3] < 15, "centre transparent pour laisser lire le portrait");
        Capture(grid, Path.Combine(directory, "hud-aura-flammes.png"));
        aura.Close();
    }

    private static void VerifyHeroBadges()
    {
        HudLine[] choices = [new("Premier", HeroTier: "C"), new("Deuxième", HeroTier: "A"),
            new("Troisième", HeroTier: "S"), new("Quatrième", HeroTier: "B")];
        var panels = HudLayout.HeroBadgePanels(choices);
        Assert(panels.Select(panel => panel.Title).SequenceEqual(["C", "A", "S", "B"]) &&
            panels.Where(panel => panel.Marker == "hero-best").Select(panel => panel.Title).SequenceEqual(["S"]),
            "notes de héros dans l’ordre des portraits et meilleure note dorée");
        Assert(HudLayout.HeroBadgePanels([new("Premier", HeroTier: "A"), new("Deuxième", HeroTier: "A")])
                .All(panel => panel.Marker == "hero-best") &&
            HudLayout.HeroBadgePanels([new("Héros sans note")]) is [{ Title: "—", Marker: "hero" }],
            "notes égales mises en valeur et héros sans note explicite");
        var wide = new HudBounds(0, 0, 1720, 720);
        int[] referencePortraitX = [522, 749, 978, 1207];
        for (int i = 0; i < referencePortraitX.Length; i++)
        {
            var (badge, _) = HudLayout.HeroBadgeBounds(wide, i, 4, 1, 1);
            Assert(Math.Abs(badge.X + badge.Width / 2 - (referencePortraitX[i] - 43)) <= 9 &&
                badge.Y >= 235 && badge.Y + badge.Height <= 302, "placement sur les quatre portraits de la capture de référence");
        }

        var host = new Window { Title = "Test HUD · choix du héros", ShowActivated = false, Width = 900, Height = 520 };
        host.Show();
        try
        {
            var hostHandle = new System.Windows.Interop.WindowInteropHelper(host).Handle;
            foreach (var (x, y, width, height) in new[] { (75, 120, 960, 585), (170, 275, 650, 400) })
            {
                Assert(Win.SetWindowPos(hostHandle, 0, x, y, width, height, 0x0010 | 0x0004),
                    "déplacement et redimensionnement de la fenêtre de test");
                var origin = new Win.Point();
                Win.GetClientRect(hostHandle, out var rect);
                Win.ClientToScreen(hostHandle, ref origin);
                var game = new HudBounds(origin.X, origin.Y, rect.Right, rect.Bottom);
                double dpi = Win.GetDpiForWindow(hostHandle) / 96d;
                for (int count = 2; count <= 4; count++)
                {
                    int right = game.X;
                    for (int index = 0; index < count; index++)
                    {
                        var (bounds, scale) = HudLayout.HeroBadgeBounds(game, index, count, dpi, 1);
                        var badge = new HudWindow { Owner = host };
                        badge.Present(panels[index], bounds, scale, .98);
                        Assert(Win.GetWindowRect(badge.Handle, out var actual) && actual.Left == bounds.X &&
                            actual.Right == bounds.X + bounds.Width && actual.Top == bounds.Y &&
                            actual.Bottom == bounds.Y + bounds.Height && bounds.X >= right &&
                            bounds.X + bounds.Width <= game.X + game.Width &&
                            (Win.GetWindowLongW(badge.Handle, -20) & 0x08000020) == 0x08000020,
                            "badge passif et aligné dans une fenêtre déplacée pour deux à quatre héros");
                        right = bounds.X + bounds.Width;
                        badge.Close();
                    }
                }
            }
        }
        finally { host.Close(); }
    }

    internal static void Capture(FrameworkElement element, string file)
    {
        element.UpdateLayout();
        var dip = new Size(element.ActualWidth, element.ActualHeight);
        var image = new RenderTargetBitmap((int)Math.Ceiling(dip.Width), (int)Math.Ceiling(dip.Height), 96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }

    private static void VerifyShopPortraitLocator()
    {
        const int size = 100;
        var rgb = new byte[size * size * 4];
        var random = new Random(702);
        var colors = Enumerable.Range(0, 100).Select(_ => new[] { random.Next(20, 230), random.Next(20, 230),
            random.Next(20, 230) }).ToArray();
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int index = (x + y * size) * 4;
                var color = colors[y / 10 * 10 + x / 10];
                for (int channel = 0; channel < 3; channel++) rgb[index + channel] = (byte)color[channel];
                rgb[index + 3] = 255;
            }
        var portrait = Make(size, size, rgb);
        var query = new Dictionary<string, BitmapSource> { ["BG_TEST"] = portrait };
        foreach (var (w, h, x, y, d) in new[] { (960, 540, 515, 154, 66), (640, 480, 300, 137, 58) })
        {
            var hit = ShopPortraitLocator.Locate(Scene(w, h, d, [(x, y)]), query).GetValueOrDefault("BG_TEST");
            Assert(hit.Width > 0 && Math.Abs(hit.X + hit.Width / 2 - x) <= 5 && Math.Abs(hit.Y + hit.Height / 2 - y) <= 5,
                $"position du portrait dans la fenêtre {w} × {h}");
        }
        Assert(ShopPortraitLocator.Locate(Scene(640, 480, 58, [(229, 140), (383, 140)]), query).Count == 0 &&
            ShopPortraitLocator.Locate(Scene(640, 480, 58, []), query).Count == 0, "portraits identiques et écran vide ignorés");

        BitmapSource Scene(int w, int h, int diameter, (int X, int Y)[] units)
        {
            var scene = new byte[w * h * 4];
            for (int i = 0; i < scene.Length; i += 4) { scene[i] = 35; scene[i + 1] = 75; scene[i + 2] = 94; scene[i + 3] = 255; }
            int radius = diameter / 2;
            foreach (var (cx, cy) in units)
                for (int by = -radius; by < radius; by++)
                    for (int bx = -radius; bx < radius; bx++)
                    {
                        if (bx * bx + by * by > radius * radius) continue;
                        int from = ((by + radius) * size / diameter * size + (bx + radius) * size / diameter) * 4;
                        int to = ((cy + by) * w + cx + bx) * 4;
                        Array.Copy(rgb, from, scene, to, 4);
                    }
            return Make(w, h, scene);
        }

        static BitmapSource Make(int w, int h, byte[] bytes) =>
            BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bytes, w * 4);
    }

    private static void VerifyShopBadges()
    {
        var source = new DrawingVisual();
        using (var context = source.RenderOpen())
        {
            context.DrawRectangle(Brushes.Peru, null, new Rect(0, 0, 748, 420));
            foreach (int x in new[] { 319, 374, 429 })
            {
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(164, 24, 107)), null, new Rect(x - 5, 120, 11, 13));
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(221, 175, 53)), null, new Rect(x + 4, 124, 2, 4));
            }
        }
        var bitmap = new RenderTargetBitmap(748, 420, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(source);
        var positions = ShopBadgeLocator.Locate(bitmap, 3);
        Assert(positions.Length == 3 && positions.Zip(new[] { 319, 374, 429 })
            .All(pair => Math.Abs(pair.First.X + pair.First.Width / 2 - pair.Second) <= 3) &&
            ShopBadgeLocator.Locate(bitmap, 2).Length == 0,
            "le nombre et l’ordre des badges doivent correspondre à la boutique observée");
    }

    private static async Task VerifyDomain(string directory)
    {
        var left = HudLayout.For(new Preferences { Right = false, HudVertical = 90 });
        Assert(left[HudModule.Summary].X == 0 && left[HudModule.Summary].Y > 0, "migration des anciennes préférences du HUD");
        var host = new HudBounds(-1920, -180, 1600, 900);
        foreach (var spec in HudLayout.Modules)
        {
            int height = HudLayout.Height(spec.Rows);
            var far = new HudPlacement(1, 1, false);
            var actual = HudLayout.Resolve(host, far, spec, height, 1.75);
            Assert(actual.X >= host.X && actual.Y >= host.Y && actual.X + actual.Width <= host.X + host.Width &&
                actual.Y + actual.Height <= host.Y + host.Height, "position dans un hôte à coordonnées négatives et 175 %");
            Assert(HudLayout.Reposition(host, far, spec, height, 1.75, actual.X, actual.Y) == far, "aller-retour du déplacement");
        }
        var clock = new DateTime(2026, 12, 7, 18, 30, 0);
        Assert(HudLayout.Timer(clock, clock.AddSeconds(74)) == "01:14" &&
            HudLayout.Timer(clock, clock.AddSeconds(-1)) is null && HudLayout.Timer(clock, clock.AddMinutes(7)) is null,
            "durée écoulée et exclusion d’un horodatage ancien ou futur");
        var seed = new Random(11);
        Odds Fight(string a, string b) => Combat.Simulate(Combat.Parse(a), Combat.Parse(b), 4, 3, 250, seed);
        Assert(Fight("10/10 2", "1/1").Wins == 250, "victoire et ordre");
        Assert(Fight("10/10 2", "1/1").DamageFor == 6, "dégâts");
        Assert(Fight("1/1", "1/1").Draws == 250, "dégâts simultanés");
        Assert(Fight("0/2", "0/2").Draws == 250, "plateaux sans attaque");
        Assert(Fight("1/1 B", "1/1").Wins == 250, "bouclier divin");
        Assert(Fight("1/1 R", "1/1").Wins == 250, "réincarnation");
        Assert(Fight("1/1 V", "8/8").Draws == 250, "venin");
        Assert(Fight("2/2 F B", "1/1 P\n1/1").Wins == 250, "provocation et furie des vents");
        Assert(Fight("1/2", "9/9 P\n0/2").Losses == 250, "provocation force la cible");
        Assert(Fight("5/4\n0/1", "4/3 D").Wins == 250, "résilience arrondie au supérieur avant le coup létal");
        Assert(Fight("5/3 D\n0/1", "4/4").DamageFor == 5, "la résilience ne réduit pas la riposte");
        Assert(Fight("1/1 I=2x1/1", "1/1").DamageFor == 6, "invocation après des morts simultanées");
        Assert(Fight("1/1 I=7x0/1\n0/2\n0/2\n0/2\n0/2\n0/2\n0/2", "1/1").DamageFor == 11, "limite de sept places");
        Assert(Fight("1/1 V C\n0/1\n0/1", "10/99\n0/1 P B").Wins == 250, "bouclier et consommation du venin");
        string pole = "\n0/1\n0/1\n0/1", targets = "10/99\n0/99 P\n10/99";
        Assert(Fight("1/1 C T" + pole, targets).Wins == 250 && Fight("1/1 C V" + pole, targets).Losses == 250,
            "dégâts adjacents, poison persistant et venin à usage unique");
        Assert(Fight("2/2\n0/1", "0/2 S").Unresolved == 250, "camouflage sans cible et incertitude explicite");
        Assert(Fight("5/1 R A=0 K=-\n0/1", "1/6").Losses == 250, "attaque d’origine de la réincarnation");
        Assert(Combat.Simulate(Combat.Parse("10/10 7"), Combat.Parse("1/1"), 4, 3, 17, seed, cap: 2)
            .Distribution.GetValueOrDefault(2) == 17, "plafond de dégâts à l’issue du combat");
        var seededA = Combat.ParallelSimulate(Combat.Parse("3/4\n4/3"), Combat.Parse("2/5\n5/2"), 4, 3, 3000, seed: 414);
        var seededB = Combat.ParallelSimulate(Combat.Parse("3/4\n4/3"), Combat.Parse("2/5\n5/2"), 4, 3, 3000, seed: 414);
        Assert(seededA.Wins == seededB.Wins && seededA.Distribution.SequenceEqual(seededB.Distribution), "simulation reproductible");
        var parallel = Combat.ParallelSimulate(Combat.Parse("10/10"), Combat.Parse("1/1"), 1, 1, 501);
        Assert(parallel.Wins == 501 && parallel.Distribution[2] == 501, "agrégation parallèle et distribution");
        Odds WithFirst(string left, string right, bool friendly = true) => Combat.ParallelSimulate(Combat.Parse(left), Combat.Parse(right),
            1, 1, 32, seed: 414, opening: new(friendly, 0, 0));
        Assert(WithFirst("1/1 I=1x1/1 B=1", "2/3").Draws == 32 &&
            WithFirst("1/1 I=1x1/1", "2/3").Losses == 32, "bonus d’attaque du rejeton sur son propre tentacule");
        Assert(WithFirst("2/1 I=2x1/1 J", "3/6").Draws == 32 &&
            WithFirst("2/1 I=2x1/1", "3/6").Losses == 32, "les tentacules héritent de l’attaque en cours de l’infestateur");
        Assert(WithFirst("1/1 I=1x1/1\n0/3 X=1\n0/4 X=2", "1/1").Distribution.GetValueOrDefault(7) == 32 &&
            WithFirst("1/1 R I=3x1/1\n0/3 X=2\n0/4", "1/1").Distribution.GetValueOrDefault(8) == 32,
            "cumul des Titus, invocations plafonnées et priorité du râle sur la réincarnation de la même carte");
        Assert(WithFirst("1/1 I=1x1/1\n1/1 X=1", "1/1 C", false).Distribution.GetValueOrDefault(2) == 32,
            "un Titus mort dans le même échange ne répète pas le râle");
        VerifyDeities();
        VerifyCombatReactions();
        VerifyDuos();
        VerifyDuoCombat();
        var shielded = Combat.Parse("4/5 B");
        var pair = Combat.Parse("10/1\n1/2");
        Assert(Combat.ParallelSimulate(shielded, pair, 1, 1, 80, seed: 414, opening: new(true, 0, 0)).Wins == 80 &&
            Combat.ParallelSimulate(shielded, pair, 1, 1, 80, seed: 414, opening: new(true, 0, 1)).Draws == 80,
            "le premier attaquant et sa cible observés priment sur un nouveau tirage");
        var same = Combat.ImproveAdjacent(Combat.Parse("4/4\n4/4"), Combat.Parse("1/1"), 1, 1, 100);
        Assert(same.Left == 0 && same.Baseline == 200, "positionnement, aucun gain avec deux unités identiques");
        var recruitment = new LiveState(Round: 8, Active: true, Mode: "Solo", MatchId: "test-placement", OpponentRound: 7,
            Board: [new("BG_A", "Venin", 2, 1, 1, 1, "V"), new("BG_B", "Renfort", 2, 1, 1, 2, "")],
            OpposingBoard: [new("BG_C", "Bouclier", 1, 4, 1, 1, "B")]);
        var placement = PlacementScenario.From(recruitment)!;
        var input = new ForecastInput(placement.Duel with { Exchange = new(false, 0, 0) },
            Combat.Parse("2/1 V\n2/1"), Combat.Parse("1/4 B"), 1234, []);
        var exchange = PlacementTrial.Compare(input, null, default);
        var wind = PlacementScenario.From(recruitment with { Power = new("TB_BaconShop_HP_086", null, null) })!;
        var boosted = PlacementScenario.From(recruitment with { PlacementBonuses = new(new(2, 2), null) })!;
        Assert(boosted.Duel.Beasts?.Friendly == new CombatEffectValues(2, 2) && !placement.SameBoard(boosted),
            "le test de placement se recalcule après une Bénédiction de Goldrinn");
        var positions = input with { Left = Combat.Parse("1/1\n9/5"), Right = Combat.Parse("10/14") };
        Assert(wind.AlAkir && !placement.SameBoard(wind) &&
            PlacementTrial.Compare(positions, (0, 1), default, wind.AlAkir) is
                { Before.Losses: PlacementTrial.ConfirmationTrials, After.Wins: PlacementTrial.ConfirmationTrials, ClearGain: true } &&
            positions.Left.All(card => card.Traits == CombatTrait.None) &&
            PlacementTrial.Compare(positions, (0, 1), default).After.Losses == PlacementTrial.ConfirmationTrials,
            "le pouvoir d’Al’Akir suit la première position sans changer les serviteurs de départ");
        var reordered = PlacementScenario.From(recruitment with { Board = [.. recruitment.Board!.Reverse()
            .Select((card, index) => card with { Slot = index + 1 })] })!;
        Assert(exchange is { First: 0, Second: 1, ClearGain: true, Before.Losses: PlacementTrial.ConfirmationTrials,
                After.Draws: PlacementTrial.ConfirmationTrials } &&
            exchange == exchange with { Delta = PlacementTrial.Compare(input, (0, 1), default).Delta },
            "comparaison appariée, échange utile confirmé et reprise indépendante de l’ouverture observée");
        Assert(PlacementTrial.Compare(input with { Left = Combat.Parse("2/1\n2/1") }, (0, 1), default) is
            { ClearGain: false, Delta: 0 } && PlacementScenario.From(recruitment with { Fight = true }) is null &&
            PlacementScenario.From(recruitment with { Mode = "Duo" }) is null &&
            placement.SameBoard(PlacementScenario.From(recruitment with { Gold = 3 })!) &&
            !placement.SameBoard(reordered) && reordered.Reorders(placement) &&
            !placement.Reorders(placement) && !reordered.Reorders(placement with { Duel = placement.Duel with { Turn = 17 } }),
            "absence d’alerte sur un échange neutre, restrictions de phase et invalidation après déplacement");
        Assert(Math.Abs(PoolEstimator.Estimate(4, 2, 2, 1, 2).EnoughCopies - 1d / 6) < 1e-10, "pool sans remise");
        Assert(PoolEstimator.Estimate(4, 1, 1, 2, 2).EnoughCopies == .0625, "copies sur plusieurs offres");
        var usual = new OracleScenario(4, 3, 0, 0, 3, 1, 1, 0, new(2, 1, 1), new(2, 1, 1));
        Assert(Oracle.Compare(usual)[0] is { Today: .5, ByNext: .75, ExpectedRolls: 1 }, "achat probabiliste sur deux tours");
        Assert(Oracle.Compare(usual with { VisibleTargets = 1 })[0] is { Today: 1, ByNext: 1, ExpectedRolls: 0, GuaranteedPurchases: 1 },
            "achat de l’offre actuelle sans relance");
        Assert(Oracle.Compare(usual with { GoldNow = 0, BuyCost = 0, VisibleTargets = 1 })[0] is { Today: 1, ExpectedRolls: 0 },
            "achat gratuit de l’offre actuelle");
        var locked = usual with { GoldNow = 1, UpgradeNow = 1, Current = new(1, 0, 1), Upgraded = new(1, 1, 1) };
        var unlock = Oracle.Compare(locked);
        Assert(unlock[0].ByNext == 0 && unlock[1].ByNext == 1 && unlock[2].ByNext == 0 &&
            Oracle.Compare(locked with { UpgradeNow = 4 })[1].MissingGold == 3,
            "niveau de l’offre gratuite, montée différée et budget insuffisant");
        Assert(Oracle.Compare(usual with { Wanted = 2, Current = new(2, 2, 2), Upgraded = new(2, 2, 2) })[0]
            is { Today: 0, ByNext: 1 }, "achats reportés et retrait des copies déjà obtenues");
        Assert(Fight("1/3000", "1/3000").Unresolved == 250, "limite d’attaques signalée");
        var training = MacroEngine.Run(MacroEngine.Default, 7);
        Assert(training.Log.Any(x => x.Contains("Acheter")) && training.Log.Any(x => x.Contains("Actualiser")), "actions dans le bac à sable");
        Assert(MacroEngine.Run(MacroEngine.Default with { Enabled = false }).Board.Length == 0, "arrêt global des macros");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        bool stopped = false;
        try { MacroEngine.Run(MacroEngine.Default, token: cancel.Token); }
        catch (OperationCanceledException) { stopped = true; }
        Assert(stopped, "arrêt d’urgence");
        await VerifyTraining(directory);
        await VerifyStrategy(directory);
        Assert(Catalog.SearchKey("Élémentaire") == "ELEMENTAIRE", "recherche sans accents");

        string data = Path.Combine(directory, "fixture");
        Directory.CreateDirectory(data);
        string file = Path.Combine(data, "cards.json");
        await File.WriteAllTextAsync(file, """
        [
          {"id":"BG_A","name":"Mécano des docks","type":"MINION","race":"MECHANICAL","attack":4,"health":6,"techLevel":2,"isBattlegroundsPoolMinion":true},
          {"id":"BG_B","name":"Garde de cuivre","type":"MINION","race":"MECHANICAL","attack":5,"health":8,"techLevel":3,"isBattlegroundsPoolMinion":true},
          {"id":"BG_BONUS","name":"Pièce du capitaine","type":"SPELL","techLevel":3,"isBattlegroundsPoolSpell":true},
          {"id":"BG34_Giant_001","name":"Carte mineure de test","difewTimewarpPool":1,"type":"MINION","techLevel":3,"cost":2,"battlegroundsTimewarpCard":1},
          {"id":"BG34_Giant_006","name":"Carte majeure de test","difewTimewarpPool":2,"type":"MINION","techLevel":5,"cost":2,"battlegroundsTimewarpCard":1},
          {"id":"BG_DUO_TEST","name":"Portail de test","type":"SPELL","techLevel":4,"isBattlegroundsPoolSpell":true,"isBattlegroundsDuosExclusive":true},
          {"id":"P001","name":"Carte sans rapport","type":"MINION"}
        ]
        """);
        var storage = new Storage(data);
        string subpath = Path.Combine("dossier", "exemple.json");
        Assert(storage.Read(subpath, "repli") == "repli" && !storage.Exists(subpath),
            "le stockage traite un chemin imbriqué comme absent");
        try
        {
            storage.Write(subpath, "exemple");
            throw new InvalidOperationException("Le stockage doit refuser un chemin imbriqué à l’écriture.");
        }
        catch (InvalidDataException) { }
        var testStage = Directory.CreateDirectory(Path.Combine(data, ".mise-a-jour-verification"));
        string candidate = Path.Combine(testStage.FullName, "Difew Overlay.exe");
        string target = Path.Combine(data, "Difew Overlay.exe");
        await File.WriteAllTextAsync(candidate, "Candidat fictif");
        await File.WriteAllTextAsync(target, "Cible fictive");
        await File.WriteAllTextAsync(Path.Combine(testStage.FullName, "manifest.json"), new string(' ', 16 * 1024 + 1));
        Assert(PortableUpdate.Install(candidate, Environment.ProcessId) == 1 &&
            await File.ReadAllTextAsync(target) == "Cible fictive", "un manifeste trop grand est refusé avant le remplacement");
        var catalog = new Catalog(storage, false);
        await catalog.Refresh(file);
        Assert(catalog.Cards.Count() == 4 && new Catalog(storage, false).Find("BG_A")?.Health == 6, "chargement et cache catalogue");
        string updated = Path.Combine(data, "cards-update.json");
        await File.WriteAllTextAsync(updated, (await File.ReadAllTextAsync(file)).Replace("\"health\":6", "\"health\":7"));
        await catalog.Refresh(updated);
        Assert(catalog.Update is { Added: 0, Removed: 0, Changed: 1 }, "différentiel des cartes");
        Assert(catalog.LastChange?.Differences is [{ Id: "BG_A", Change: CatalogChange.Modified, Fields: ["PV · 6 → 7"] }],
            "détail daté des modifications du catalogue");
        var reference = catalog.LastChange;
        await catalog.Refresh(updated);
        Assert(catalog.Update?.Changed == 0 && catalog.LastChange == reference &&
            new Catalog(storage, false).LastChange?.Differences?.Single().Id == "BG_A",
            "une vérification sans changement préserve le dernier différentiel après réouverture");
        await catalog.Refresh(file);
        VerifyRecruitment(catalog);
        Assert(RivalIdentity.Label("Bob le barman", "TB_BaconShopBob") is null &&
            RivalIdentity.Label("Bartender Bob", "") is null, "filtre du barman");
        var firstSeat = new RivalBoard(6, [new("A", "A", 3, 5, 2, 1, "")], 3, Name: "Joueur Démo A", Rank: 1);
        var secondSeat = new RivalBoard(7, [new("B", "B", 8, 9, 3, 1, "")], 7, Name: "Joueur Démo B", Rank: 3);
        var movedSeats = RivalIdentity.Ranked([firstSeat with { Rank = 3 }, secondSeat with { Rank = 1 }], 8);
        Assert(movedSeats[1] is { Player: 7, Board: [{ Id: "B" }] } && movedSeats[3] is { Player: 3, Board: [{ Id: "A" }] } &&
            RivalIdentity.Ranked([firstSeat, secondSeat with { Rank = 1 }], 8).Count == 0, "rang mouvant, plateaux attribués, doublon ignoré");
        var units = new[] { new Observation("A", "A", 3, 5, 2, 1, "R"), new("B", "B", 2, 6, 2, 2, "C"),
            new("C", "C", 6, 4, 3, 3, ""), new("D", "D", 1, 4, 2, 4, "V") };
        Assert(MainWindow.PositionRanks(units).SequenceEqual([4, 1, 2, 3]), "ordre conseillé avec positions uniques");
        var cohort = new CommunityStats("37.2.0", "solo", 10,
            Enumerable.Range(1, 10).Select(i => new CommunityHeroStats("H" + i, 150, 25, 2 + i * .3, .1,
                .9 - .07 * i, null)).Append(new CommunityHeroStats("Insuffisant", 12, 10, 1.1, .9, .9, null)).ToArray());
        var grades = HeroGrades.Compute(cohort);
        Assert(grades["H1"].Letter == "S" && grades["H10"].Letter == "D" && !grades.ContainsKey("Insuffisant") &&
            grades["H1"].Lower > grades["H10"].Upper, "tiers de héros calculés et seuil de données");
        VerifyTurnAndSources(catalog);
        string config = Path.Combine(data, "log.config");
        await File.WriteAllTextAsync(config, "[Other]\r\nLogLevel=2\r\n[Power]\r\nVerbose=false\r\n[Zone]\r\nFilePrinting=false\r\n");
        Assert(MainWindow.ConfigureLog(data) && !MainWindow.ConfigureLog(data), "configuration idempotente");
        Assert(File.ReadAllText(config).Contains("[Zone]\r\nFilePrinting=false") && File.Exists(config + ".vigie.bak"), "préservation de la configuration");

        var log = Path.Combine(data, "Power.log");
        var logReader = new LogReader();
        var lines = new[]
        {
            "CREATE_GAME", "GameEntity EntityID=1", "tag=STATE value=RUNNING", "Player EntityID=2 PlayerID=7",
            "tag=HERO_ENTITY value=31", "tag=RESOURCES value=10", "tag=RESOURCES_USED value=4",
            "tag=PLAYER_TECH_LEVEL value=4", "tag=PLAYER_TRIPLES value=2", "Player EntityID=3 PlayerID=8",
            "tag=BACON_DUMMY_PLAYER value=1", "tag=HERO_ENTITY value=32",
            "TAG_CHANGE Entity=GameEntity tag=BACON_COMBAT_DAMAGE_CAP value=5",
            "FULL_ENTITY - Creating ID=31 CardID=BGX_HERO_01", "tag=CARDTYPE value=HERO", "tag=HEALTH value=30",
            "tag=NEXT_OPPONENT_PLAYER_ID value=6", "tag=HERO_POWER_ENTITY value=46",
            "tag=DAMAGE value=7", "tag=ARMOR value=4", "FULL_ENTITY - Creating ID=32 CardID=BGX_HERO_02", "tag=TECH_LEVEL value=3",
            "FULL_ENTITY - Creating ID=43 CardID=BG_A", "tag=CARDTYPE value=MINION", "tag=CONTROLLER value=7", "tag=ZONE value=PLAY",
            "tag=ZONE_POSITION value=1", "tag=ATK value=7", "tag=HEALTH value=8", "tag=DIVINE_SHIELD value=1",
            "FULL_ENTITY - Creating ID=44 CardID=BG_B", "tag=CARDTYPE value=MINION", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "tag=ZONE_POSITION value=1", "tag=ATK value=4", "tag=HEALTH value=6", "tag=KEYWORD_RESILIENT value=1",
            "tag=BACON_OVERRIDE_BG_COST value=2", "tag=FROZEN value=0",
            "FULL_ENTITY - Creating ID=45 CardID=BG_BONUS", "tag=CARDTYPE value=SPELL", "tag=CONTROLLER value=7",
            "tag=ZONE value=HAND", "tag=ZONE_POSITION value=1",
            "FULL_ENTITY - Creating ID=46 CardID=BG_HERO_POWER_A", "tag=CARDTYPE value=HERO_POWER", "tag=CONTROLLER value=7",
            "tag=ZONE value=PLAY", "tag=COST value=2", "tag=EXHAUSTED value=0",
            "FULL_ENTITY - Creating ID=47 CardID=TB_BaconShop_8p_Reroll_Button", "tag=CONTROLLER value=7", "tag=ZONE value=PLAY", "tag=COST value=1",
            "FULL_ENTITY - Creating ID=48 CardID=", "tag=CONTROLLER value=7", "tag=ZONE value=HAND", "tag=ZONE_POSITION value=2",
            "FULL_ENTITY - Creating ID=49 CardID=", "tag=CONTROLLER value=8", "tag=ZONE value=HAND", "tag=ZONE_POSITION value=1",
            "TAG_CHANGE Entity=GameEntity tag=TURN value=13",
            "FULL_ENTITY - Creating ID=60 CardID=BG_OldGod", "tag=CONTROLLER value=8", "tag=ZONE value=SECRET",
            "tag=BACON_EVOLUTION_CARD_ID value=132510", "tag=QUEST_PROGRESS_TOTAL value=3",
            "tag=TAG_SCRIPT_DATA_NUM_2 value=71", "tag=TAG_SCRIPT_DATA_NUM_3 value=73",
            "TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_ACTION"
        };
        static string Power(string line) => "D 15:06:01.1000000 GameState.DebugPrintPower() - " + line;
        await File.WriteAllTextAsync(log, string.Join('\n', lines.Select(Power)) + "\nD 15:06:01.1000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS\n");
        var state = logReader.Read(log);
        Assert(state is { Life: 23, Armor: 4, Round: 7, Gold: 6, Tier: 4, Triples: 2, Fight: false, Mode: "Solo" }, "lecture des ressources et de la phase");
        Assert(state.RecruitmentStartedAt is not null, "horodatage de l’ouverture du recrutement");
        Assert(state.Board?.Single().Flags == "B" && state.Shop?.Single().Id == "BG_B", "lecture de la boutique et du plateau");
        Assert(state is { HandSize: 2, Hand: [{ Id: "BG_BONUS" }] }, "comptage d’une carte sans identité dans la main locale seulement");
        Assert(state is { Power: { Cost: 2, Ready: true }, RollCost: 1, ShopFrozen: false, Shop: [{ Price: 2 }] },
            "lecture des coûts locaux, disponibilité du pouvoir et état du gel");
        var bonusParser = new PowerParser(log, DateTime.Today);
        foreach (string line in lines) bonusParser.Read(Power(line), 0);
        void ReadBonuses(params string[] changes)
        {
            foreach (string line in changes) bonusParser.Read(Power(line), 0);
        }
        HudLine[] Summary(LiveState live, bool compact = false) => HudLayout.Panels(live, false, compact, false,
            [], [], id => id, unit => unit.Name).Single(panel => panel.Spec.Module == HudModule.Summary).Lines;
        Assert(Summary(bonusParser.Snapshot()).Length == 4, "les bonus sans valeur observée restent masqués");
        ReadBonuses("FULL_ENTITY - Creating ID=80 CardID=BG26_159pe", "tag=CONTROLLER value=7", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=2", "tag=TAG_SCRIPT_DATA_NUM_2 value=5",
            "FULL_ENTITY - Creating ID=81 CardID=BG34_Giant_362pe", "tag=CONTROLLER value=7", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=8", "tag=TAG_SCRIPT_DATA_NUM_2 value=10",
            "FULL_ENTITY - Creating ID=82 CardID=BG26_159pe", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=90", "tag=TAG_SCRIPT_DATA_NUM_2 value=90",
            "TAG_CHANGE Entity=2 tag=TAVERN_SPELL_ATTACK_INCREASE value=3",
            "TAG_CHANGE Entity=2 tag=TAVERN_SPELL_HEALTH_INCREASE value=1");
        Assert(Summary(bonusParser.Snapshot(), compact: true).TakeLast(3).Select(line => line.Value)
            .SequenceEqual(["+3/+6", "+8/+10", "+3/+1"]), "gemmes, Goldrinn et sorts du joueur dans le HUD compact");
        ReadBonuses("TAG_CHANGE Entity=80 tag=TAG_SCRIPT_DATA_NUM_1 value=4",
            "TAG_CHANGE Entity=81 tag=TAG_SCRIPT_DATA_NUM_2 value=12",
            "TAG_CHANGE Entity=2 tag=TAVERN_SPELL_HEALTH_INCREASE value=3");
        Assert(Summary(bonusParser.Snapshot()).TakeLast(3).Select(line => line.Value)
            .SequenceEqual(["+5/+6", "+8/+12", "+3/+3"]), "les bonus du HUD actualisent chaque valeur");
        ReadBonuses("TAG_CHANGE Entity=GameEntity tag=TURN value=14");
        Assert(Summary(bonusParser.Snapshot()).Length == 4, "les lignes de bonus sont réservées au recrutement");
        ReadBonuses("CREATE_GAME");
        Assert(bonusParser.Snapshot().Bonuses is null, "les compteurs sont réinitialisés à la prochaine partie");
        var advice = Advisor.Evaluate(state.Shop!.Single(), catalog.Find("BG_B")!, state, catalog);
        Assert(advice.Score is >= 0 and <= 100 && advice.Reasons.Any(x => x.Contains("Type partagé")), "score contextualisé et explicable");
        await File.AppendAllTextAsync(log, Power("TAG_CHANGE Entity=48 tag=ZONE value=GRAVEYARD") + "\n");
        Assert(logReader.Read(log).HandSize == 1, "le nombre baisse quand une carte quitte la main");
        await File.AppendAllTextAsync(log, Power("TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_END").Replace("15:06:01", "15:06:37", StringComparison.Ordinal) + "\n");
        await File.AppendAllTextAsync(log, Power("TAG_CHANGE Entity=GameEntity tag=TURN value=14"));
        Assert(!logReader.Read(log).Fight, "ligne incomplète ignorée");
        await File.AppendAllTextAsync(log, "\n" + Power("BLOCK_START BlockType=ATTACK Entity=43 Target=0") + "\n");
        state = logReader.Read(log);
        Assert(state is { Fight: true, OpponentRound: 7, OpponentTier: 3, DamageCap: 5 } &&
            state.OpposingBoard?.Single() is { Id: "BG_B", Flags: "D" }, "capture du combat, de son plafond et de la résilience");
        Assert(state.RecruitmentStartedAt is null, "arrêt du chrono au combat");
        string[] fight =
        [
            "TAG_CHANGE Entity=GameEntity tag=PROPOSED_DEFENDER value=44",
            "TAG_CHANGE Entity=GameEntity tag=BACON_GLOBAL_OLD_GOD_DBID value=132510",
            "TAG_CHANGE Entity=GameEntity tag=BACON_GLOBAL_OLD_GOD_SUMMON_REQ value=3",
            "TAG_CHANGE Entity=3 tag=BACON_OLD_GOD_ATTACK value=5", "TAG_CHANGE Entity=3 tag=BACON_OLD_GOD_HEALTH value=7",
            "FULL_ENTITY - Creating ID=61 CardID=BG_OldGod", "tag=CONTROLLER value=8", "tag=ZONE value=SECRET",
            "tag=BACON_EVOLUTION_CARD_ID value=132510", "tag=QUEST_PROGRESS_TOTAL value=3", "tag=TAG_SCRIPT_DATA_NUM_1 value=2",
            "tag=TAG_SCRIPT_DATA_NUM_2 value=8", "tag=TAG_SCRIPT_DATA_NUM_3 value=10",
            "tag=BACON_EVOLUTION_CARD_OVERWRITE_ATK value=9", "tag=BACON_EVOLUTION_CARD_OVERWRITE_HEALTH value=11",
            "FULL_ENTITY - Creating ID=62 CardID=BG25_011pe", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=4",
            "FULL_ENTITY - Creating ID=63 CardID=BG37_900e", "tag=CONTROLLER value=8", "tag=ATTACHED value=44", "tag=ZONE value=PLAY",
            "FULL_ENTITY - Creating ID=64 CardID=BG37_900e", "tag=CONTROLLER value=8", "tag=ATTACHED value=44", "tag=ZONE value=SETASIDE",
            "FULL_ENTITY - Creating ID=65 CardID=BG26_159pe", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=4", "tag=TAG_SCRIPT_DATA_NUM_2 value=8",
            "FULL_ENTITY - Creating ID=66 CardID=BG20_GEMe", "tag=CONTROLLER value=8", "tag=ATTACHED value=44", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=5", "tag=TAG_SCRIPT_DATA_NUM_2 value=6",
            "FULL_ENTITY - Creating ID=67 CardID=BG20_GEMe2", "tag=CONTROLLER value=8", "tag=ATTACHED value=44", "tag=ZONE value=SETASIDE",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=8", "tag=TAG_SCRIPT_DATA_NUM_2 value=9",
            "FULL_ENTITY - Creating ID=68 CardID=BG30_MagicItem_546", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "FULL_ENTITY - Creating ID=69 CardID=BG32_MagicItem_904", "tag=CONTROLLER value=8", "tag=ZONE value=SETASIDE",
            "FULL_ENTITY - Creating ID=70 CardID=BG32_MagicItem_808", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=1",
            "FULL_ENTITY - Creating ID=71 CardID=BG32_MagicItem_808t", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "FULL_ENTITY - Creating ID=72 CardID=BG32_MagicItem_808", "tag=CONTROLLER value=8", "tag=ZONE value=SETASIDE",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=2",
            "FULL_ENTITY - Creating ID=73 CardID=BG32_172e", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY", "tag=ATTACHED value=44",
            "FULL_ENTITY - Creating ID=74 CardID=BG32_172_Ge", "tag=CONTROLLER value=8", "tag=ZONE value=SETASIDE", "tag=ATTACHED value=44",
            "FULL_ENTITY - Creating ID=75 CardID=BG32_172_Ge", "tag=CONTROLLER value=7", "tag=ZONE value=PLAY", "tag=ATTACHED value=44",
            "FULL_ENTITY - Creating ID=76 CardID=BG_TTN_401pe", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
            "tag=TAG_SCRIPT_DATA_NUM_1 value=3",
            "BLOCK_START BlockType=TRIGGER Entity=31 Target=0",
            "TAG_CHANGE Entity=44 tag=HEALTH value=7", "BLOCK_END",
            "TAG_CHANGE Entity=43 tag=ATTACKING value=1", "TAG_CHANGE Entity=44 tag=DEFENDING value=1",
            "TAG_CHANGE Entity=61 tag=BACON_EVOLUTION_CARD_OVERWRITE_ATK value=90",
            "TAG_CHANGE Entity=65 tag=TAG_SCRIPT_DATA_NUM_1 value=20",
            "TAG_CHANGE Entity=70 tag=TAG_SCRIPT_DATA_NUM_1 value=4",
            "TAG_CHANGE Entity=76 tag=TAG_SCRIPT_DATA_NUM_1 value=20",
            "TAG_CHANGE Entity=43 tag=DIVINE_SHIELD value=0", "TAG_CHANGE Entity=44 tag=DAMAGE value=7", "BLOCK_END",
            "BLOCK_START BlockType=ATTACK Entity=43 Target=44", "TAG_CHANGE Entity=43 tag=ATK value=9", "BLOCK_END",
            "BLOCK_START BlockType=DEATHS Entity=GameEntity Target=0", "TAG_CHANGE Entity=44 tag=ZONE value=GRAVEYARD", "BLOCK_END",
            "TAG_CHANGE Entity=31 tag=CONTROLLER value=7", "TAG_CHANGE Entity=32 tag=CARDTYPE value=HERO",
            "TAG_CHANGE Entity=32 tag=CONTROLLER value=8", "TAG_CHANGE Entity=32 tag=HEALTH value=30",
            "BLOCK_START BlockType=ATTACK Entity=31 Target=0",
            "TAG_CHANGE Entity=31 tag=ATTACKING value=1", "TAG_CHANGE Entity=32 tag=DEFENDING value=1",
            "TAG_CHANGE Entity=32 tag=DAMAGE value=5", "BLOCK_END",
            "TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=0",
            "TAG_CHANGE Entity=31 tag=PLAYER_LEADERBOARD_PLACE value=2",
            "TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE"
        ];
        await File.AppendAllTextAsync(log, string.Join('\n', fight.Select(Power)) + "\n");
        Assert(logReader.Read(log) is { Active: false, PresentedDuel: null }, "un combat réseau terminé n’est pas encore visible");
        static string Visual(string message) => "D 15:06:43.1000000 PowerTaskList.DebugPrintPower() - " + message;
        async Task<LiveState> Show(params string[] packets)
        {
            await File.AppendAllTextAsync(log, string.Join('\n', packets.Select(Visual)) + "\n");
            return logReader.Read(log);
        }
        Assert((await Show("TAG_CHANGE Entity=GameEntity tag=TURN value=12",
            "TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=1",
            "TAG_CHANGE Entity=43 tag=ATTACKING value=1", "TAG_CHANGE Entity=44 tag=DEFENDING value=1")).PresentedDuel is null,
            "rejet des entités rejouées au mauvais tour");
        Assert((await Show("TAG_CHANGE Entity=GameEntity tag=TURN value=14",
            "TAG_CHANGE Entity=42 tag=ATTACKING value=1", "TAG_CHANGE Entity=44 tag=DEFENDING value=1")).PresentedDuel is null,
            "rejet d’une attaque différente");
        state = await Show("TAG_CHANGE Entity=43 tag=ATTACKING value=1", "TAG_CHANGE Entity=44 tag=DEFENDING value=1");
        Assert(state is { Active: false, InCombatAnimation: true, PresentedDuel: { Turn: 14, EnemyTier: 3, Cap: 5 },
            Rivals: [{ Round: 7, Board: [{ Id: "BG_B" }] }] },
            "affichage pendant l’animation après avance de l’état réseau");
        var visible = state.PresentedDuel!;
        Assert(visible.Friendly.Single().Attack == 7 && visible.Enemy.Single() is
            { Health: 7, Rituals: 1, AppliedGems: { Attack: 8, Health: 9 }, Assemblers: { Normal: 1, Golden: 0, InvokedAutomata: 3 } } &&
            visible.Exchange is { Friendly: true, AttackerIndex: 0, DefenderIndex: 0 } &&
            visible is { FriendlyHand: 1, EnemyDeity: { Kind: DeityKind.NZoth, Attack: 9, Health: 11, Remaining: 2 },
                FriendlyDeity: null, UndeadAttack.Enemy: 4, BloodGems: { Friendly: null, Enemy: { Attack: 5, Health: 9 },
                    EnemyTrinkets: { Jars: 1, Basins: 0, StartEffectsApplied: true,
                        Earrings: [{ Threshold: 4, GemCount: 1, Remaining: 1 }, { Threshold: 5, GemCount: 2, Remaining: null }] } } } &&
            visible.Fresh(visible.ShownAt.AddSeconds(5)) && !visible.Fresh(visible.ShownAt.AddMinutes(4)),
            "main locale, Divinité du tour courant et plateaux figés au premier échange");
        var prepared = ForecastInput.Prepare(visible, catalog, out var issue);
        var noTier = ForecastInput.Prepare(visible with { EnemyTier = null }, catalog, out _);
        var unknownUnitTier = visible with { Enemy = [visible.Enemy.Single() with { Id = "BG_TEST_INCONNU", Tier = 0 }] };
        var noUnitTier = ForecastInput.Prepare(unknownUnitTier, catalog, out _);
        var noExchange = ForecastInput.Prepare(visible with { Exchange = new(true, 7, 0) }, catalog, out _);
        Assert(prepared is not null && issue is null && prepared.Calculate(default).Attempts == ForecastInput.Samples &&
            prepared.Unmodelled.Contains("Boucles d’oreille sanguines · compteur de sorts non observé") &&
            noTier is { DamageKnown: false }, "calcul sur l’état visible avec ou sans niveau de taverne");
        Assert(prepared!.CalculateObserved(default) is { Attempts: ForecastInput.Samples, Unresolved: 0 } &&
            noExchange is { ConfirmedExchange: null } && noExchange.CalculateObserved(default) is null,
            "le pronostic fixe le premier échange confirmé et écarte une cible hors du plateau");
        var fullOdds = prepared!.Calculate(default);
        var outcomeOdds = noTier!.Calculate(default);
        Assert(outcomeOdds.Distribution.Count == 0 && noTier.View(outcomeOdds).RiskLabel is null &&
            (outcomeOdds.Wins, outcomeOdds.Draws, outcomeOdds.Losses) == (fullOdds.Wins, fullOdds.Draws, fullOdds.Losses),
            "le niveau manquant écarte le risque létal et préserve les probabilités d’issue");
        Fighter[] weak = [new(1, 1)];
        Fighter[] strong = [new(25, 30, DamageTierUnknown: true)];
        var uncertainDamage = Combat.ParallelSimulate(weak, strong, null, null, 40, cap: 8, seed: 1,
            partialDamage: new(2, null));
        var reversed = Combat.ParallelSimulate(strong, weak, null, null, 40, seed: 1,
            partialDamage: new(3, null));
        Assert(uncertainDamage is { Losses: 40, PartialReceived: { Low: 2, High: 8 }, PartialInflicted: null } &&
            reversed is { Wins: 40, PartialInflicted: { Low: 4, High: 10 }, PartialReceived: null } &&
            new ForecastDisplay(3, uncertainDamage, DamageCap: 8, DamageKnown: false)
                .DamageReadout(incoming: true) is { Value: "2–8", Detail: "Niveaux partiels" },
            "niveaux manquants suivis sur les survivants, plafond respecté et fourchette affichée");
        Assert(noUnitTier is { DamageKnown: false } && noUnitTier.Calculate(default) is { Resolved: ForecastInput.Samples, Distribution.Count: 0 } &&
            ForecastInput.Prepare(unknownUnitTier, catalog, out _, requireKnownUnitTiers: true) is null,
            "un niveau de serviteur inconnu laisse les probabilités disponibles dans le HUD");
        Assert((await Show("TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=1",
            "TAG_CHANGE Entity=GameEntity tag=TURN value=15")).PresentedDuel == visible,
            "le tour suivant peut être annoncé pendant l’animation du combat précédent");
        Assert((await Show("TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=0")) is { PresentedDuel: null, InCombatAnimation: false } &&
            logReader.DuelPresentations == 1, "fin du HUD après l’animation et déduplication");
        await File.AppendAllTextAsync(log, Power("CREATE_GAME") + "\n");
        Assert(!logReader.Read(log).Active && logReader.Completed.Single().Place == 2, "lecture du classement et rotation de partie");
        var replay = logReader.Replays.Single();
        Assert(replay.Timeline.Length == 2 && replay.Timeline[1] is { OpponentLevel: 3, DamageCap: 5 },
            "replay du recrutement et du combat avec son plafond au moment observé");
        Assert(replay.Timeline[0].RecruitmentSeconds == 36, "durée mesurée entre les deux bornes du recrutement");
        var trace = replay.Combats!.Single();
        Assert(trace is { Moment: 1, EndObserved: true, Truncated: false, Outcome: BattleOutcome.Win, Opening: not null } &&
            trace.Steps.Length == 2 && trace.Opening.Friendly.SequenceEqual(visible.Friendly),
            "attaques confirmées, issue et ouverture du HUD enregistrées");
        Assert(trace.Steps[0] is { FriendlyAttack: true, HeroStrike: false, Attacker: { Instance: 43, Shield: true },
            Defender: { Instance: 44, Life: 7 } } && trace.Steps[0].Field.Opposing.Single().Life == 7,
            "cible confirmée et état après effet imbriqué");
        Assert(trace.Steps[1] is { HeroStrike: true, HeroLifeAfter: 25 } &&
            trace.Resolved is { Opposing.Length: 0 } && trace.Resolved.Friendly.Single().Shield == false,
            "coup au héros et plateau après la mort");
        Assert(replay.Improves(replay with { Combats = null }) && !replay.Improves(replay), "migration du replay local");
        Assert(replay.Improves(replay with { Combats = [trace with { Outcome = BattleOutcome.Unknown, Opening = null }] }),
            "les replays peuvent être enrichis avec les données du bilan");
        Assert(replay.Improves(replay with { Combats = [trace with { Opening = visible with { Exchange = null } }] }),
            "les ouvertures déjà sauvegardées peuvent recevoir le premier échange");
        Assert(replay.Improves(replay with { Combats = [trace with { Opening = visible with { EnemyDeity = null, FriendlyHand = null } }] }),
            "la relecture des journaux ajoute les nouvelles observations aux anciens replays");
        var detailed = replay with { Combats = [trace with { Opening = visible with { FriendlyHandState = new([CombatHandCard.Other], 0) } }] };
        var countOnly = replay with { Combats = [trace with { Opening = visible with { FriendlyHandState = null } }] };
        Assert(detailed.Improves(countOnly) && !countOnly.Improves(detailed) &&
            replay.Improves(replay with { Combats = [trace with { Opening = visible with { UndeadAttack = null } }] }) &&
            replay.Improves(replay with { Combats = [trace with { Opening = visible with { BloodGems = null } }] }),
            "une réimportation enrichit le replay avec l’ordre de la main et conserve ce détail");
        var oldPrototype = await ObservePrototype("SETASIDE", "8");
        var opposingBot = await ObservePrototype("PLAY", "7");
        var confirmedPrototype = await ObservePrototype("PLAY", "8");
        Assert(oldPrototype is { PrototypeSummonObserved: false, EffectValues.Health: 1 } &&
            opposingBot is { PrototypeSummonObserved: false, EffectValues.Health: 1 } &&
            confirmedPrototype is { PrototypeSummonObserved: true, EffectValues: { Attack: 3, Health: 0 } },
            "seul un Automate allié déjà entré en jeu épuise la Conceptrice avant le premier échange");
        Replay WithPrototype(Observation prototype) => replay with { Combats = [trace with { Opening = visible with { Enemy = [prototype] } }] };
        Assert(WithPrototype(confirmedPrototype).Improves(WithPrototype(oldPrototype)) &&
            !WithPrototype(oldPrototype).Improves(WithPrototype(confirmedPrototype)),
            "la réimportation conserve la preuve d’une invocation déjà consommée");

        var earthLog = Path.Combine(data, "leveur-bonus-tardif.log");
        var earthPackets = lines.Select(line => line == "FULL_ENTITY - Creating ID=44 CardID=BG_B"
                ? "FULL_ENTITY - Creating ID=44 CardID=BG37_014" : line).Select(Power)
            .Append("D 15:06:01.1000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS")
            .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14", "BLOCK_START BlockType=ATTACK Entity=43 Target=0" }.Select(Power))
            .Concat(fight.Select(Power))
            .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14", "BLOCK_START BlockType=ATTACK Entity=43 Target=44",
                "TAG_CHANGE Entity=44 tag=DEFENDING value=1", "TAG_CHANGE Entity=43 tag=ATTACKING value=1" }.Select(Visual));
        await File.WriteAllLinesAsync(earthLog, earthPackets);
        var earthReader = new LogReader();
        var earthBefore = earthReader.Read(earthLog).PresentedDuel!;
        await File.AppendAllLinesAsync(earthLog, new[] { "TAG_CHANGE Entity=44 tag=TAG_SCRIPT_DATA_NUM_1 value=72",
            "TAG_CHANGE Entity=44 tag=TAG_SCRIPT_DATA_NUM_2 value=48", "TAG_CHANGE Entity=44 tag=TAG_SCRIPT_DATA_NUM_1 value=3",
            "TAG_CHANGE Entity=44 tag=TAG_SCRIPT_DATA_NUM_2 value=2" }.Select(Power));
        var earthAfter = earthReader.Read(earthLog).PresentedDuel!;
        Assert(earthBefore.Enemy.Single().EffectValues is null &&
            earthAfter.Enemy.Single() == earthBefore.Enemy.Single() with { EffectValues = new(72, 48) } &&
            earthAfter.ShownAt == earthBefore.ShownAt && earthReader.DuelPresentations == 1,
            "un compteur tardif enrichit l’ouverture du même Leveur sans enregistrer une deuxième présentation");

        async Task<Observation> ObservePrototype(string zone, string owner)
        {
            string path = Path.Combine(data, $"prototype-{zone}-{owner}.log");
            string[] bot = ["FULL_ENTITY - Creating ID=77 CardID=BG_TTN_401", "tag=CARDTYPE value=MINION",
                $"tag=CONTROLLER value={owner}", "tag=CREATOR value=44", $"tag=ZONE value={zone}",
                "TAG_CHANGE Entity=77 tag=ZONE value=GRAVEYARD"];
            var setup = lines.SelectMany(line => line == "FULL_ENTITY - Creating ID=44 CardID=BG_B"
                ? new[] { "FULL_ENTITY - Creating ID=44 CardID=BG37_018", "tag=TRIGGER_VISUAL value=1" } : [line]);
            var packets = setup.Select(Power).Append("D 15:06:01.1000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS")
                .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14", "BLOCK_START BlockType=ATTACK Entity=43 Target=0" }.Select(Power))
                .Concat(bot.Select(Power)).Concat(fight.Select(Power))
                .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14", "BLOCK_START BlockType=ATTACK Entity=43 Target=44",
                    "TAG_CHANGE Entity=44 tag=DEFENDING value=1", "TAG_CHANGE Entity=43 tag=ATTACKING value=1" }.Select(Visual));
            await File.WriteAllLinesAsync(path, packets);
            return new LogReader().Read(path).PresentedDuel!.Enemy.Single();
        }

        var review = ForecastReview.Evaluate([replay, replay with { Combats = [trace with { Outcome = BattleOutcome.Unknown }] },
            replay with { Combats = null }], catalog.Freeze(), default);
        Assert(review is { Replays: 3, MatchesScored: 1, Total: 3, MissingOpening: 1, UnknownOutcome: 1, Opening.Count: 1 } &&
            review.Scored.Single().Outcome == BattleOutcome.Win && review.Bands.Sum(b => b.Count) == 1,
            "dénominateur du bilan et motifs d’exclusion");
        Assert(new OutcomeProbabilities(1, 0, 0).Brier(BattleOutcome.Win) == 0 &&
            new OutcomeProbabilities(1, 0, 0).Brier(BattleOutcome.Loss) == 2 &&
            Math.Abs(new OutcomeProbabilities(1d / 3, 1d / 3, 1d / 3).Brier(BattleOutcome.Draw) - 2d / 3) < 1e-12,
            "score de Brier à trois issues");
        Assert(await ObserveTentacle(alreadySummoned: false) is { Enemy: 6, Friendly: null } &&
            await ObserveTentacle(alreadySummoned: true) is null,
            "le pouvoir d’Ozumat conserve son tentacule en attente et ignore une invocation déjà consommée");

        var beforeGems = await ObserveOpeningEffects(knownSecret: true, modelledRally: true);
        var hiddenSecret = await ObserveOpeningEffects(knownSecret: false, modelledRally: false);
        var unrevealed = await ObserveOpeningEffects(knownSecret: false, modelledRally: false, reveal: false);
        Assert(beforeGems is { BeforeOpeningEffects: true, Friendly: [{ Attack: 7 }],
                Secrets.Enemy: [CombatSecrets.Matrix], UnknownCombatSecret: false } &&
            hiddenSecret is { BeforeOpeningEffects: false, Friendly: [{ Attack: 11 }], Secrets: null } &&
            unrevealed is { UnknownCombatSecret: true, Secrets: null },
            "l’ouverture conserve l’état avant le ralliement et ne remonte pas un secret révélé après la proposition");
        VerifyAssemblerLearning(repeatedByAura: false);
        VerifyAssemblerLearning(repeatedByAura: true);

        void VerifyAssemblerLearning(bool repeatedByAura)
        {
            var parser = new PowerParser("fixture-assembleur", DateTime.Today);
            int offset = 0;
            void Send(params string[] packets)
            {
                foreach (string packet in packets) parser.Read(Power(packet), offset++);
            }
            void ShowTurn(int phase, int host)
            {
                foreach (string packet in new[] { $"TAG_CHANGE Entity=GameEntity tag=TURN value={phase}",
                    "TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=1",
                    "TAG_CHANGE Entity=43 tag=ATTACKING value=1", $"TAG_CHANGE Entity={host} tag=DEFENDING value=1" })
                    parser.Read(Visual(packet), offset++);
            }
            void Open(int phase, int host, int enchantment, int creator)
            {
                Send($"TAG_CHANGE Entity=GameEntity tag=TURN value={phase}",
                    "TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=1",
                    $"FULL_ENTITY - Creating ID={host} CardID=BG_TTN_401_G", "tag=CARDTYPE value=MINION",
                    "tag=CONTROLLER value=8", "tag=ZONE value=PLAY", "tag=ZONE_POSITION value=1", "tag=ATK value=200", "tag=HEALTH value=150",
                    $"FULL_ENTITY - Creating ID={enchantment} CardID=BG32_172e", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
                    $"tag=ATTACHED value={host}", $"tag=CREATOR value={creator}", "tag=COPIED_FROM_ENTITY_ID value=50",
                    "tag=TAG_SCRIPT_DATA_NUM_1 value=6", "tag=TAG_SCRIPT_DATA_NUM_2 value=6",
                    $"BLOCK_START BlockType=ATTACK Entity=43 Target={host}",
                    "TAG_CHANGE Entity=43 tag=ATTACKING value=1", $"TAG_CHANGE Entity={host} tag=DEFENDING value=1");
                ShowTurn(phase, host);
            }
            Send(lines);
            parser.Read("D 15:06:01.1000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS", offset++);
            Send("TAG_CHANGE Entity=44 tag=ZONE value=GRAVEYARD",
                "FULL_ENTITY - Creating ID=76 CardID=BG_TTN_401pe", "tag=CONTROLLER value=8", "tag=ZONE value=PLAY",
                "tag=TAG_SCRIPT_DATA_NUM_1 value=25");
            Open(14, 81, 82, 61);
            if (repeatedByAura) Send("TAG_CHANGE Entity=3 tag=EXTRA_DEATHRATTLES_ADDITIONAL value=2");
            Send("TAG_CHANGE Entity=81 tag=ZONE value=GRAVEYARD", "BLOCK_END");
            for (int n = 0; n < 3; n++)
                Send("BLOCK_START BlockType=TRIGGER Entity=81 Target=0 TriggerKeyword=DEATHRATTLE",
                    "SUB_SPELL_START - SpellPrefabGUID=ReuseFX_Mech_OverrideSpawn_Gears_Super:essai Source=81 TargetCount=0",
                    $"FULL_ENTITY - Creating ID={90 + n} CardID=BG_TTN_401", "BLOCK_END");
            Assert(parser.Snapshot().PresentedDuel?.Enemy.Single().Assemblers is { Normal: 1, PriorTurn: null },
                "les invocations observées ne modifient pas l’ouverture du même combat");
            Send("TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=0");
            Open(16, 101, 102, 61);
            var sameOrigin = parser.Snapshot().PresentedDuel?.Enemy.Single().Assemblers;
            Assert(repeatedByAura ? sameOrigin is { Normal: 1, PriorTurn: null }
                : sameOrigin is { Normal: 3, InvokedAutomata: 25, PriorTurn: 14 },
                "les trois râles suivent une provenance déjà observée, sauf répétition par une aura");
            Send("TAG_CHANGE Entity=101 tag=ZONE value=GRAVEYARD", "BLOCK_END",
                "TAG_CHANGE Entity=GameEntity tag=BACON_IN_COMBAT_PHASE value=0");
            Open(18, 111, 112, 62);
            Assert(parser.Snapshot().PresentedDuel?.Enemy.Single().Assemblers is { Normal: 1, PriorTurn: null },
                "les mêmes statistiques ne suffisent pas à reconnaître un Assembleur d’une autre provenance");
        }

        async Task<VisibleDuel> ObserveOpeningEffects(bool knownSecret, bool modelledRally, bool reveal = true)
        {
            string path = Path.Combine(data, $"opening-effects-{knownSecret}-{reveal}.log");
            string[] secret = [$"FULL_ENTITY - Creating ID=80 CardID={(knownSecret ? CombatSecrets.Matrix : "")}",
                "tag=CONTROLLER value=8", "tag=ZONE value=SECRET"];
            string[] prepare = ["TAG_CHANGE Entity=GameEntity tag=PROPOSED_ATTACKER value=43",
                "TAG_CHANGE Entity=GameEntity tag=PROPOSED_DEFENDER value=44",
                "SHOW_ENTITY - Updating Entity=80 CardID=TB_Bacon_Secrets_07",
                "BLOCK_START BlockType=TRIGGER Entity=80 Target=0 TriggerKeyword=SECRET",
                "TAG_CHANGE Entity=80 tag=ZONE value=GRAVEYARD", "BLOCK_END",
                "BLOCK_START BlockType=TRIGGER Entity=43 Target=0 TriggerKeyword=BACON_RALLY",
                "TAG_CHANGE Entity=43 tag=ATK value=11", "BLOCK_END"];
            var setup = lines.Select(line => modelledRally
                ? line.Replace("Creating ID=43 CardID=BG_A", "Creating ID=43 CardID=BG33_883", StringComparison.Ordinal) : line);
            var exchange = fight.Skip(1).SelectMany(line => line == "TAG_CHANGE Entity=43 tag=ATTACKING value=1"
                ? (reveal ? prepare : prepare[..2].Concat(prepare[6..])).Append(line) : [line]);
            var packets = setup.Select(Power).Append("D 15:06:01.1000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS")
                .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14" }.Concat(secret)
                    .Append("BLOCK_START BlockType=ATTACK Entity=43 Target=0").Select(Power))
                .Concat(exchange.Select(Power))
                .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14", "TAG_CHANGE Entity=43 tag=ATTACKING value=1",
                    "TAG_CHANGE Entity=44 tag=DEFENDING value=1" }.Select(Visual));
            await File.WriteAllLinesAsync(path, packets);
            return new LogReader().Read(path).PresentedDuel!;
        }

        async Task<CombatTentacles?> ObserveTentacle(bool alreadySummoned)
        {
            string path = Path.Combine(data, $"ozumat-{alreadySummoned}.log");
            string[] power = ["FULL_ENTITY - Creating ID=80 CardID=BG23_HERO_201p", "tag=CARDTYPE value=HERO_POWER",
                "tag=CONTROLLER value=8", "tag=ZONE value=PLAY", "tag=TAG_SCRIPT_DATA_NUM_1 value=6"];
            string[] summon = ["FULL_ENTITY - Creating ID=81 CardID=BG23_HERO_201pt4", "tag=CARDTYPE value=MINION",
                "tag=CONTROLLER value=8", "tag=CREATOR value=80", "tag=ZONE value=PLAY", "TAG_CHANGE Entity=81 tag=ZONE value=GRAVEYARD"];
            var filler = Enumerable.Range(2, 6).SelectMany(slot => new[]
            {
                $"FULL_ENTITY - Creating ID={80 + slot} CardID=BG_B", "tag=CARDTYPE value=MINION", "tag=CONTROLLER value=8",
                "tag=ZONE value=PLAY", $"tag=ZONE_POSITION value={slot}", "tag=ATK value=1", "tag=HEALTH value=2"
            });
            var packets = lines.Select(Power).Append("D 15:06:01.1000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS")
                .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14" }.Concat(power).Concat(filler)
                    .Concat(alreadySummoned ? summon : []).Append("BLOCK_START BlockType=ATTACK Entity=43 Target=0").Select(Power))
                .Concat(fight.Select(Power))
                .Concat(new[] { "TAG_CHANGE Entity=GameEntity tag=TURN value=14", "TAG_CHANGE Entity=43 tag=ATTACKING value=1",
                    "TAG_CHANGE Entity=44 tag=DEFENDING value=1" }.Select(Visual));
            await File.WriteAllLinesAsync(path, packets);
            return new LogReader().Read(path).PresentedDuel!.Tentacles;
        }

        var practice = replay with
        {
            Decisions =
            [
                new(7, "Actualisation", null, 3, 25, 2, ["BG_A", "BG_BONUS", "BG_B"], ["BG_A", "BG_BONUS"], ["BG_A", "BG_BONUS"]),
                new(7, "Actualisation", null, 1, 25, 2, ["BG_B"], ["BG_B"], ["BG_B"]),
                new(7, "Achat de sort", "BG_BONUS", 2, 25, 2, ["BG_BONUS"], [], [])
            ],
            Combats = [trace with { Outcome = BattleOutcome.Loss, Steps =
                [trace.Steps[1] with { FriendlyAttack = false, HeroArmorBefore = 4, HeroArmorAfter = 0 }] }]
        };
        var analysis = ReplayReview.Summarize(practice, catalog);
        Assert(analysis.Turns.Single() is { Purchases: 1, Rolls: 2, OfferedTriples: ["BG_A"] } &&
            analysis.Combats.Single().HeroDamage == 9, "analyse de l’économie, des alternatives visibles et des dégâts réels");
        await VerifyCommunity(replay);
        var coachedReplay = VerifyReplayCoach(practice, catalog);
        VerifyLearningInbox(storage, coachedReplay, catalog);
        storage.Write($"replay-{replay.Id}.json", replay with { Decisions = coachedReplay.Decisions });
        storage.Write("parties.json", new List<Partie> { new(DateTime.Now, "Héros de test · données fictives", "Solo", 2, null, "Replay de test", replay.Id) });
    }

    private static void VerifyLearningInbox(Storage parent, Replay replay, Catalog catalog)
    {
        var sandbox = new Storage(Path.Combine(parent.Folder, $"import-ia-{Guid.NewGuid():N}"));
        var capture = new HudForecastCapture(sandbox);
        const int defeatTurn = 14, unknownTurn = 16;
        using (HudForecastCapture.OpenCollection())
        {
            var before = new ForecastDisplay(7, new Odds(2400, 597, 3, 0, 0, new Dictionary<int, int>()), Unmodelled: ["Effet de test"]);
            var after = before with { Result = new Odds(2700, 0, 300, 0, 0, new Dictionary<int, int>()), ObservedExchange = true };
            HudPanel Panel(ForecastDisplay view) => HudLayout.Panels(new(Active: true, Round: 7, Fight: true), false, false, false,
                [], [], id => id, unit => unit.Name, forecast: view).Single(panel => panel.Spec.Module == HudModule.Combat);
            capture.Record(replay.Id, defeatTurn, Panel(before), before);
            capture.Record(replay.Id, defeatTurn, Panel(before), before);
            capture.Record(replay.Id, defeatTurn, Panel(after), after);
            capture.Record(replay.Id, unknownTurn, Panel(before with { Round = 8 }), before with { Round = 8 });
        }
        var attacker = new CombatPiece(1, "BG_B", 5, 20, false);
        var defender = new CombatPiece(2, "BG_HERO_001", 0, 5, false);
        var loss = new CombatTrace(0, [new(attacker, defender, new([], []), false, true, HeroLifeAfter: 0)],
            null, false, false, Turn: defeatTurn);
        LearningCapture.Export(sandbox, "partie-exemple.json", replay with { Combats = [loss] }, new(Mode: "Solo", Place: 2), capture);
        string archivePath = Path.Combine(sandbox.Folder, "IA-parties.zip");
        using (var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(Path.Combine(sandbox.Folder, "partie-exemple.json"), "IA/Parties/partie-exemple.json");
            using var invalid = new StreamWriter(zip.CreateEntry("IA/Parties/partie-invalide.json").Open());
            invalid.Write("{}");
        }
        var inbox = new LearningInbox(sandbox);
        Assert(inbox.Import([archivePath, Path.Combine(sandbox.Folder, "partie-exemple.json")]) is
            { Added: 1, Duplicates: 1, Rejected: 1 }, "import IA local avec dédoublonnage du ZIP et du JSON");
        var entry = inbox.List().Single();
        var game = inbox.Open(entry.File)!;
        var imported = LearningInbox.ToReplay(game, catalog);
        Assert(entry is { Mode: "Solo", Place: 2, Decisions: 2 } &&
            imported.Decisions?.FirstOrDefault() is { Round: 7, Gold: 2, Context.Shop: [{ Id: "BG_B", Price: 1 }] } &&
            ReplayCoach.Analyse(imported, catalog, game.Mode).Any(result => result is { Round: 7, Next.Gold: 1 }),
            "le coach IA garde le vrai contexte de recrutement et le prix observé");
        Assert(!sandbox.Exists("parties.json"), "import IA séparé de l’historique personnel");
        Assert(game.Combats is
            [
                { Tour: defeatTurn, Issue: "Défaite", Complet: false, PrevisionsHud:
                    [{ Phase: "Ouverture simulée", Defaite: "< 1 %", Perdus: 3, Partielle: true },
                     { Phase: "Première attaque observée", Perdus: 300 }] },
                { Tour: unknownTurn, Issue: "Inconnue", PrevisionsHud.Length: 1 }
            ] && game.Combats[0].PrevisionsHud![0].Chance("Défaite") == .001,
            "pourcentages du HUD, deux étapes, issue confirmée par le coup au héros et issue inconnue conservée");
        var cohort = LearningForecastReview.Build(inbox.List()).Single();
        var lossBand = LearningForecastReview.Bands(cohort.Opening, BattleOutcome.Loss).Single();
        Assert(cohort.Opening is { Unknown: 1, Surprises: 1, Cases.Length: 1 } &&
            cohort.FirstAttack is { Unknown: 0, Cases.Length: 1 } &&
            cohort.Paired.Length == 1 && cohort.Paired[0].Opening > cohort.Paired[0].FirstAttack &&
            lossBand is { FromPercent: 0, ToPercent: 20, Count: 1, Predicted: .001, Observed: 1 },
            "bilan IA par étape, issue inconnue exclue, calibration et comparaison sur le même combat");
        var originals = Path.Combine(sandbox.Folder, "originales");
        Directory.CreateDirectory(originals);
        foreach (var token in new[] { Guid.NewGuid(), Guid.NewGuid() })
            File.Copy(Path.Combine(sandbox.Folder, "partie-exemple.json"), Path.Combine(originals, $"partie-{token:N}.json"));
        File.WriteAllText(Path.Combine(originals, "profil.json"), "{}");
        var share = LearningShare.Create(originals, Path.Combine(sandbox.Folder, "partage"), archiveTarget: 1);
        Assert(share is { Games: 2, Archives.Length: 2 } &&
            inbox.Import(share.Archives) is { Added: 0, Duplicates: 2, Rejected: 0 } &&
            Directory.EnumerateFiles(originals).Count() == 3,
            "partage des parties en plusieurs ZIP, fichiers d’origine conservés et profil exclu");
    }

    private static Replay VerifyReplayCoach(Replay replay, Catalog catalog)
    {
        var recorded = new ShopDecision(7, "Actualisation", null, 2, 20, 3, ["BG_B"], ["BG_A"], [],
            new([new("BG_B", "Garde de cuivre", 13, 16, 3, 1, "", Price: 1)],
                [new("BG_A", "Mécano des docks", 1, 1, 2, 1, "")],
                new([], null, 1, 5, false), 0, false));
        var legacy = recorded with { Context = null, Gold = 3, Board = [], Hand = ["BG_B"] };
        var old = replay with { Decisions = [legacy] };
        var current = old with { Decisions = [recorded] };
        Assert(current.Improves(old) && !old.Improves(current), "enrichissement des décisions du replay sans perte de contexte");
        var json = JsonSerializer.Serialize(current);
        Assert(JsonSerializer.Deserialize<Replay>(json)?.Decisions?.Single().Context?.Shop.Single().Price == 1,
            "conservation du prix observé dans le replay après réouverture");
        Assert(ReplayCoach.Analyse(current, catalog, "Solo") is
            [{ Gold: 2, Historical: false, Next: { Kind: TurnStepKind.Buy, Card: "BG_B", Gold: 1, Estimated: false } }],
            "le coach respecte le prix réduit observé et l’or restant");
        Assert(ReplayCoach.Analyse(old, catalog, "Solo") is
            [{ Gold: 3, Historical: true, Next: { Kind: TurnStepKind.Buy, Card: "BG_B", Gold: 0, Estimated: true } }],
            "le coach indique les estimations d’un ancien replay");
        var context = recorded.Context!;
        ShopDecision[] unavailable =
        [
            legacy with { Gold = 2 },
            recorded with { Gold = 0 },
            recorded with { Action = "Achat", Target = "BG_A" },
            recorded with { Context = context with { ChoicePending = true } },
            recorded with { Context = context with
                { Recruitment = context.Recruitment with { Hand = Enumerable.Repeat(context.Board[0], 10).ToArray() } } }
        ];
        Assert(ReplayCoach.Analyse(current with { Decisions = unavailable }, catalog, "Solo").Length == 0,
            "le coach écarte les achats irréalisables ou absents et les choix en cours");
        Assert(ReplayCoach.Analyse(current with { Decisions = [recorded with { Action = "Achat", Target = "BG_B" }] },
            catalog, "Solo") is [{ ConfirmsChoice: true }], "le coach distingue un bon choix confirmé d'une alternative");
        var multiple = current with { Decisions = [recorded, recorded, legacy with { Round = 8 }, recorded with { Round = 9 },
            recorded with { Round = 10 }] };
        var keys = ReplayCoach.Analyse(multiple, catalog, "Solo");
        Assert(keys.Length == 3 && keys.Select(x => x.Round).Distinct().Count() == 3,
            "au plus trois décisions clés, chacune à un tour différent");
        return current with { Decisions = [recorded, legacy with { Round = 8 }] };
    }

    private static void Assert(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException($"Échec : {check}");
    }

    private static void VerifyVisualRecognition()
    {
        BitmapSource Image(string text, bool dark, int width = 300, int height = 100, int font = 48)
        {
            var drawing = new DrawingVisual();
            var ink = dark ? Brushes.White : Brushes.Black;
            using (var context = drawing.RenderOpen())
            {
                context.DrawRectangle(dark ? Brushes.Black : Brushes.White, null, new Rect(0, 0, width, height));
                context.DrawText(new FormattedText(text, System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), font, ink, 1), new Point(15, 11));
            }
            var preview = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            preview.Render(drawing);
            preview.Freeze();
            return preview;
        }

        var full = new VisualZone(0, 0, 1, 1);
        var dark = VisualRecognition.Read(Image("13 482", true), VisualField.Cote, full);
        var light = VisualRecognition.Read(Image("27", false), VisualField.Vie, full);
        Assert(dark is { Accepted: true, Number: 13482 } && light is { Accepted: true, Number: 27 },
            $"lecture native des chiffres sur fonds clair et sombre ({dark.Status}, {dark.Confidence}, {light.Status}, {light.Confidence})");
        var family = VisualRecognition.Read(Image("Bêtes\nDragons\nPirates\nÉlémentaires\nAberrations", false, 360, 280, 35), VisualField.Familles, full);
        Assert(family is { Accepted: true, Tribes: ["Aberrations", "Bêtes", "Dragons", "Pirates", "Élémentaires"] },
            $"lecture native du modèle français ({family.Status}, {family.Confidence})");
        Assert(!VisualRecognition.Read(Image("42", false), VisualField.Niveau, full).Accepted &&
            !VisualRecognition.Read(Image("", false), VisualField.Or, full).Accepted &&
            !VisualRecognition.Read(Image("27", false), VisualField.Vie, full with { Aspect = 1 }).Accepted &&
            new VisualZone(.2, .3, .4, .4).Crop(100, 100) is { X: 20, Y: 30, Width: >= 40 and <= 41, Height: 40 },
            "rejet des valeurs impossibles, cases vides et formats différents");
        var observed = new LiveState(Active: true, Round: 4, Gold: 6);
        var fallback = new Dictionary<VisualField, int> { [VisualField.Or] = 9, [VisualField.Niveau] = 3 };
        var hud = HudLayout.Panels(observed, false, false, false, [], [], id => id, unit => unit.Name, visual: fallback);
        var broadcast = HudLayout.Panels(observed, false, false, true, [], [], id => id, unit => unit.Name, visual: fallback);
        Assert(hud[0].Lines.Any(line => line.Value == "6 / N3 OCR") &&
            broadcast[0].Lines.Any(line => line.Value == "6 / —"), "priorité du journal et masquage de l’OCR en mode streamer");
    }

    private static void VerifyRatingCapture()
    {
        BitmapSource Frame(int width, int height, string label, string total, string change)
        {
            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                context.DrawRectangle(Brushes.Black, null, new Rect(0, 0, width, height));
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(84, 37, 91)), null,
                    new Rect(width / 2d - height * .21, height * .642, height * .42, height * .145));
                Draw(label, -.055, .652, .028, Brushes.Plum);
                Draw(total, -.079, .697, .042, Brushes.White);
                Draw(change, .054, .697, .034, change.StartsWith('-') ? Brushes.Salmon : Brushes.Orange);

                void Draw(string value, double x, double y, double size, Brush color) => context.DrawText(new FormattedText(value,
                    System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    height * size, color, 1), new Point(width / 2d + height * x, height * y));
            }
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            bitmap.Freeze();
            return bitmap;
        }

        var gain = VisualRecognition.ReadResultRating(Frame(960, 540, "Cote", "4123", "+95"));
        var readings = new List<string>();
        var loss = VisualRecognition.ReadResultRating(Frame(640, 480, "Cote", "4038", "-85"), readings.Add);
        var neutral = VisualRecognition.ReadResultRating(Frame(1600, 720, "Rating", "4038", "+0"), readings.Add);
        Assert(gain == new RatingReading(4123, 95) && loss == new RatingReading(4038, -85) && neutral == new RatingReading(4038, 0),
            $"lecture des variations signées dans plusieurs cadrages ({gain}, {loss}, {neutral}) · {string.Join(" | ", readings)}");
        Assert(VisualRecognition.ReadResultRating(Frame(1280, 720, "Récompense", "4038", "+85")) is null,
            "un bonus de récompense ne doit pas remplir la cote");

        var tracker = new RatingResultCapture();
        var match = new LiveState(Active: true, Round: 9, MatchId: "match-1");
        var finished = match with { Active = false, Place = 3 };
        tracker.Update(finished, 1_000);
        Assert(tracker.PendingMatch is null, "un résultat historique ne lance pas l’OCR");
        tracker.Update(match, 1_500);
        tracker.Update(finished, 2_000);
        Assert(tracker.PendingMatch == match.MatchId && tracker.Confirm("match-2", 2_500, gain) is null &&
            tracker.Confirm("match-1", 2_500, gain) is null && tracker.Confirm("match-1", 3_300, null) is null &&
            tracker.Confirm("match-1", 4_100, gain) is null && tracker.Confirm("match-1", 4_900, gain) == gain,
            "deux lectures consécutives du même résultat se rattachent à la partie suivie");
        tracker.Update(finished, 47_100);
        Assert(tracker.PendingMatch is null, "la fenêtre de lecture expire même si le résultat reste dans le journal");
        tracker.Update(match, 48_000);
        tracker.Update(finished, 49_000);
        tracker.Update(match with { MatchId = "match-2" }, 50_000);
        Assert(tracker.PendingMatch is null, "une nouvelle partie annule la lecture précédente");
    }

    private static void VerifyTurnAndSources(Catalog catalog)
    {
        var buyer = new Observation("BG_B", "Garde de cuivre", 10, 12, 3, 1, "", Price: 3);
        var seller = new Observation("BG_A", "Mécano des docks", 1, 1, 2, 1, "");
        var board = new[] { seller }.Concat(Enumerable.Range(2, 6)
            .Select(i => new Observation($"INCONNUE_{i}", "", 3, 3, 1, i, ""))).ToArray();
        var state = new LiveState(Round: 5, Gold: 2, Tier: 3, Life: 10, Active: true, Board: board, Hand: [], Shop: [buyer]);
        var review = new RecruitmentReview(new Dictionary<Observation, ShopAdvice> { [buyer] = new(84, ["Renforcement immédiat."]) }, [], []);
        var plan = TurnPlanner.Compare(state, catalog, review, new HashSet<string>()).First();
        Assert(plan.Steps.Select(step => step.Card).SequenceEqual(["BG_A", "BG_B", "BG_B"]) &&
            plan.Steps.Select(step => step.Gold).SequenceEqual([3, 0, 0]), "vente avant achat quand le budget est insuffisant");
        Assert(TurnPlanner.Compare(state with { Choices = ["BG_B"] }, catalog, review, new HashSet<string>()).Single().Action == "Choix",
            "attente pendant une découverte");
        Assert(TurnPlanner.Compare(state, catalog, review, new HashSet<string> { "BG_A" }).First().Action == "Attente",
            "protection du serviteur verrouillé");
        var follow = seller with { Slot = 2, Price = 2 };
        var freeze = buyer with { Slot = 3, Price = 6 };
        var open = state with { Gold = 5, Board = [], Shop = [buyer, follow, freeze], ShopFrozen = false };
        var choices = review with { Scores = new Dictionary<Observation, ShopAdvice>
            { [buyer] = new(84, []), [follow] = new(75, []) } };
        var sequence = TurnPlanner.Compare(open, catalog, choices, new HashSet<string>(), new HashSet<string> { "BG_B" }).First();
        Assert(sequence.Steps.Select(step => step.Card).SequenceEqual(["BG_B", "BG_B", "BG_A", "BG_A", "BG_B"]) &&
            sequence.Steps.Select(step => step.Gold).SequenceEqual([2, 2, 0, 0, 0]) &&
            sequence.Steps[^1].Label.StartsWith("Gèle", StringComparison.Ordinal) && sequence.Steps[^1].Slot == 3,
            "deux achats abordables, placements libres et gel de l’offre restante signalée");
        Assert(TurnPlanner.Compare(open with { ShopFrozen = null, Board = board.Take(6).ToArray() }, catalog, choices,
            new HashSet<string>(), new HashSet<string> { "BG_B" }).First().Steps.Length == 2,
            "pas de deuxième placement ni de gel sans confirmation");
        var upgrade = new RecruitOption(RecruitAction.Monter, "Niveau 4", 95, 4, RecruitAvailability.Disponible, ["Taverne supérieure."]);
        var dualReview = choices with { Options = [upgrade] };
        var available = TurnPlanner.Compare(open, catalog, dualReview, new HashSet<string>());
        var dual = TurnPlanner.Recommend(open, catalog, available, new HashSet<string>(), null);
        Assert(dual is [{ Title: "Survie", Plan.Steps: [_, _, _, { Gold: 0 }] },
            { Title: "Progression", Plan.Action: "Montée", Plan.Steps: [{ Gold: 1 }] }],
            "deux plans distincts, urgence en premier et or cumulé");
        var fullHand = open with { Hand = Enumerable.Repeat(seller, 10).ToArray(), Board = board };
        Assert(TurnPlanner.Recommend(fullHand, catalog, TurnPlanner.Compare(fullHand, catalog, dualReview, new HashSet<string>()),
            new HashSet<string>(), null).All(item => item.Plan.Steps.All(step => step.Kind != TurnStepKind.Buy)),
            "aucun achat avec la main pleine");
        Assert(TurnPlanner.Recommend(open with { InCombatAnimation = true }, catalog, available, new HashSet<string>(), null).Length == 0 &&
            TurnPlanner.Recommend(open with { Choices = ["BG_B"] }, catalog, available, new HashSet<string>(), null).Length == 0,
            "plans masqués pendant le combat et les choix");
        var poor = open with { Gold = 0 };
        Assert(TurnPlanner.Recommend(poor, catalog, TurnPlanner.Compare(poor, catalog, dualReview, new HashSet<string>()),
            new HashSet<string>(), null) is [{ Title: "Survie et progression" }],
            "suppression des plans en double et actualisation du budget");
        var tactical = open with { Gold = 7, Life = 25, Shop = [buyer] };
        var roll = new RecruitOption(RecruitAction.Relancer, "", 67, 1, RecruitAvailability.Disponible, []);
        var tacticalReview = review with { Options = [upgrade with { Score = 70 }, roll] };
        TurnPlan Best(LiveState current, RecruitmentReview options) =>
            TurnPlanner.Compare(current, catalog, options, new HashSet<string>())[0];
        Assert(Best(tactical, tacticalReview) is { Action: "Mix", Steps: [{ Kind: TurnStepKind.Buy, Gold: 4 },
            { Kind: TurnStepKind.Play, Gold: 4 }, { Gold: 0 }] },
            "le mix joue le renfort avant la montée et respecte le budget");
        var weakShop = tacticalReview with { Scores = new Dictionary<Observation, ShopAdvice>() };
        Assert(Best(tactical with { Gold = 8 }, weakShop) is { Action: "Mix", Steps: [{ Gold: 4 }, { Gold: 3 }] } &&
            Best(tactical with { Gold = 7 }, weakShop).Action == "Montée" &&
            Best(tactical with { Gold = 3 }, weakShop).Action == "Relance",
            "le mix montée-relance garde un budget d’achat et disparaît si l’or manque");
        Assert(Best(tactical with { Gold = 8, ShopFrozen = null }, weakShop) is { Action: "Mix", Score: 72 } &&
            Best(tactical with { Gold = 8, ShopFrozen = true }, weakShop).Action == "Montée",
            "le gel inconnu permet une relance conditionnelle, une boutique gelée la retire");
        var noPrice = buyer with { Price = null };
        var estimatedBuy = tacticalReview with { Scores = new Dictionary<Observation, ShopAdvice> { [noPrice] = new(84, []) } };
        Assert(Best(tactical with { Shop = [noPrice] }, estimatedBuy) is
            { Action: "Mix", Steps: [{ Estimated: true, Gold: 4 }, _, { Gold: 0 }] },
            "le mix achat-montée affiche le coût estimé du serviteur dans le budget disponible");
        var weakBuy = tacticalReview with { Scores = new Dictionary<Observation, ShopAdvice> { [buyer] = new(45, []) } };
        TurnPlan[] weakMix = TurnPlanner.Compare(tactical, catalog, weakBuy, new HashSet<string>());
        Assert(weakMix[0].Action == "Montée" && weakMix.Single(plan => plan.Action == "Mix") is
            { Score: 40, Steps: [{ Gold: 4 }, _, { Gold: 0 }] } &&
            TurnPlanner.Compare(tactical with { Gold = 6 }, catalog, weakBuy, new HashSet<string>())
                .All(plan => plan.Action != "Mix"),
            "un mix abordable mais faible garde un score bas, distinct d’un mix hors budget");
        Assert(MainWindow.OverTavernButton(new(200, 300, 960, 540), 594, 400, "monter") &&
            MainWindow.OverTavernButton(new(0, 0, 3440, 1440), 1944, 268, "relancer") &&
            !MainWindow.OverTavernButton(new(200, 300, 960, 540), 760, 400, "monter") &&
            MainWindow.OverTavernButton(new(200, 300, 960, 540), 440, 444, "monter", new(.25, .267)),
            "détection du survol en fenêtré et en ultra-large, avec réglage manuel prioritaire");
        var lastCoin = tactical with { Gold = 1 };
        var weakRoll = TurnPlanner.Compare(lastCoin, catalog, tacticalReview with { Options = [roll with { Score = 21 }] }, new HashSet<string>());
        Assert(TurnPlanner.Recommend(lastCoin, catalog, weakRoll, new HashSet<string>(), null) is
            [{ Plan.Action: "Attente" }], "une relance au dernier or à faible score ne devient pas le plan de progression");
        var now = new DateTimeOffset(2026, 12, 8, 8, 0, 0, TimeSpan.Zero);
        var samples = Enumerable.Range(0, 12).Select(i => new TransitionSample(now.AddDays(i).DateTime, $"partie-{i}",
            i % 2 == 0 ? 2 : 5, ["BG_A", "BG_B"], [i == 11 ? "BG_D" : "BG_C", "BG_B"])).ToArray();
        Assert(LocalTransitions.Summarize(samples.Append(samples[9]), "Solo") is [{ Earlier: 8, Recent: 3, RecentTop: 2 }] &&
            LocalTransitions.Summarize(samples.Take(9), "Solo").Length == 0,
            "validation temporelle d’une transition personnelle et dédoublonnage par partie");
        const string reference = """
            {"meta":{"v":1,"generated":"2026-12-07T10:40Z","patches":["37.2.0.258741"],"games":319},
             "heroes":[{"id":"BG_HERO_01","games":24,"avg":3.46,"top4":0.67,"tier":"A"}],
             "comps":[{"core":[{"id":"BG33_823"},{"id":"BG33_825"}],"games":29,"avg":3.45,"top4":0.69}]}
            """;
        Assert(MetaWatch.ReadBattleBytes(reference, now) is
            { Patch: "37.2.0", Heroes: [{ Tier: "A", Games: 24 }], Compositions: [{ Games: 29, Cards.Length: 2 }] },
            "lecture des repères publics et conservation du patch déclaré");
        var detailed = MetaWatch.ReadBattleBytes(reference[..^1] + """
            ,"types":[{"type":"MIXED","games":10,"avg":4.3,"top4":0.4,"core":[{"id":"BG23_318"}]}],
            "archetypes":[{"type":"PIRATE","key":"BG33_823","games":29,"avg":3.45,"top4":0.69,"first":0.2,
            "core":[{"id":"BG33_823"}],"addon":[{"id":"BG33_825"}],"timewarp":[{"id":"BG34_Giant_580"}],
            "stages":[{"from":3,"to":5,"games":20,"cards":[{"id":"BG33_825"}]}]}],
            "archetypesPending":[{"type":"UNDEAD","key":"BG34_692"}]}
            """, now);
        Assert(detailed is { Families: [{ Tribe: "MIXED" }],
            Archetypes: [{ Key: "BG33_823", First: .2, Addons: ["BG33_825"], Timewarp: ["BG34_Giant_580"],
                Stages: [{ From: 3, To: 5, Games: 20, Cards: ["BG33_825"] }] }],
            PendingArchetypes: [{ Key: "BG34_692", Games: 0 }] },
            "les compositions publiques exposent les compléments, les tranches de tours et les variantes en observation");
        var mixed = MetaWatch.ReadBattleBytes(reference.Replace("\"37.2.0.258741\"", "\"37.2.0.258741\",\"37.2.2.260263\""), now);
        Assert(mixed.Patch == "37.2.2 + 37.2.0" && mixed.CoversSolo("37.2.2", "solo", now) &&
            !mixed.CoversSolo("37.2.1", "solo", now) && !mixed.CoversSolo("37.2.2", "duo", now) &&
            !mixed.CoversSolo("37.2.2", "solo", now.AddDays(8)), "repères récents pour les correctifs déclarés du même patch");
        try
        {
            MetaWatch.ReadBattleBytes(reference.Replace("\"37.2.0.258741\"", "\"37.2.0.258741\",\"38.0.0.260263\""), now);
            throw new InvalidOperationException("Repères publics de plusieurs familles de correctifs acceptés.");
        }
        catch (JsonException) { }
        var atom = """
          <feed xmlns="http://www.w3.org/2005/Atom" xmlns:yt="http://www.youtube.com/xml/schemas/2015">
          <entry><yt:videoId>AbC1234-_xy</yt:videoId><yt:channelId>test</yt:channelId><title>Build patch 37.2.1</title>
          <published>2026-12-07T06:00:00Z</published></entry>
          </feed>
          """;
        Assert(MetaWatch.ReadYoutube(atom, "test", now) is [{ Patch: "37.2.1", Kind: KnowledgeKind.Compositions,
            Origin: EvidenceOrigin.Reference }] && MetaWatch.ReadYoutube(atom, "autre", now).Length == 0,
            "métadonnées Atom, patch indiqué et contrôle de la chaîne");
        string posts = JsonSerializer.Serialize(new { data = new { children = new[] {
            new { data = new { subreddit = "BobsTavern", id = "testjeu", title = "Combo patch 37.2.1", author = "tester",
                created_utc = now.AddHours(-1).ToUnixTimeSeconds() } },
            new { data = new { subreddit = "BobsTavern", id = "ancien", title = "Ancien", author = "[deleted]",
                created_utc = now.AddHours(-1).ToUnixTimeSeconds() } } } } });
        Assert(MetaWatch.ReadReddit(posts, now) is [{ Patch: "37.2.1", Origin: EvidenceOrigin.Reference }],
            "références Reddit et publications supprimées écartées");
        var feed = new HeroStatsFeed(1, "Cohorte contrôlée", "https://example.org/historiques", "Toutes cotes", "autorise",
            now, new("37.2.1", "solo", 10, [new("BG_HERO_01", 100, 25, 4.1, .2, .55, null)]), now.AddHours(-2), now);
        string serialized = JsonSerializer.Serialize(feed, CommunityDraft.Json);
        Assert(HeroStatsFeed.Read(serialized, now).Stats.Patch == "37.2.1" &&
            !HeroStatsFeed.ValidStats(feed.Stats with { Mode = "duo" }), "import exact et séparation des modes de héros");
        var stored = new HeroCohort(feed.Stats, now, feed.Publisher, feed.Scope, feed.Url, feed.ObservedFrom, feed.ObservedTo);
        Assert(stored.IsCurrent("37.2.1", "solo", now) && !stored.IsCurrent("37.2.0", "solo", now) &&
            !stored.IsCurrent("37.2.1", "duo", now) &&
            !(stored with { Url = null, ObservedFrom = null }).IsCurrent("37.2.1", "solo", now),
            "même cohorte exacte et période obligatoire pour la sélection et la couverture");
        var grades = new Dictionary<string, HeroGrade>
        {
            ["H1"] = new("A", feed.Stats.Rows[0], .7, .60, .80),
            ["H2"] = new("D", feed.Stats.Rows[0], .4, .30, .50),
            ["H3"] = new("B", feed.Stats.Rows[0], .6, .50, .70)
        };
        Assert(HeroGrades.Prefer(["H1", "H2"], grades) == "H1" && HeroGrades.Prefer(["H1", "H3"], grades) is null &&
            HeroGrades.Prefer(["H1", "absent"], grades) is null && HeroGrades.Describe(grades["H1"], "solo").StartsWith("A ·"),
            "badge cohérent avec le tableau, écarts proches et héros inconnu");
        var source = new StrategyEvidence(KnowledgeKind.Compositions, "Piste", "À vérifier", EvidenceOrigin.Reference,
            "Source", "https://example.org/1", "37.2.1", now, "source1", Cards: ["BG_B"]);
        Assert(MetaCards.Relevant(state with { Mode = "Solo" }, catalog, "37.2.1", ["Méca"], [source]) is
            [{ Card: "BG_B", InShop: true }] &&
            MetaCards.Relevant(state with { Mode = "Solo" }, catalog, "37.2.0", ["Méca"], [source]).Length == 0,
            "une source cite l’offre visible seulement pour le bon patch");
    }

    private static void VerifyRedditImport(Catalog catalog)
    {
        var folder = Directory.CreateTempSubdirectory("difew-reddit-");
        try
        {
            var now = new DateTimeOffset(2026, 12, 8, 8, 0, 0, TimeSpan.Zero);
            var storage = new Storage(folder.FullName);
            var watch = new MetaWatch(storage, catalog);
            const string address = "https://www.reddit.com/r/hearthstone/comments/1yf93a5/3721_hotfix_patch_rolling_out_on_december_7/";
            const string title = "Correctif Patch 37.2.1";
            string cardName = catalog.Find("BG30_124")!.Name;
            string excerpt = $"La carte {cardName} apparaît dans cet exemple fictif.";
            var item = watch.ImportRedditExcerpt(address, title, excerpt, now);
            watch.ImportRedditExcerpt(address + "?utm_source=share", title, excerpt, now);
            var fresh = new MetaWatch(storage, catalog);
            var found = fresh.Records(now).ToArray();
            var state = new LiveState(Active: true, Round: 7, Mode: "Solo", Tier: 5, Gold: 6,
                Board: [], Hand: [], Shop: [new("BG30_124", "", 4, 4, 4, 1, "", Price: 3)]);
            Assert(item.Patch == "37.2.1" && found is [{ Dataset: "reddit-extrait" }] &&
                MetaCards.Opportunities(state, catalog, "37.2.1", ["Morts-vivants"], found) is
                    [{ Documented: false, InShop: ["BG30_124"] }] &&
                !fresh.Records(now.AddDays(8)).Any() &&
                !File.ReadAllText(Path.Combine(folder.FullName, "veille-reddit-extraits.json")).Contains(excerpt),
                "import Reddit d’un lien réel, mention en boutique, dédoublonnage et relecture locale sans extrait brut");

            var access = new RedditAccess("test-id", "", "test-refresh", "windows:DifewOverlay:0.26 (by /u/tester)");
            access.Save(storage);
            Assert(!File.ReadAllText(Path.Combine(folder.FullName, "veille-reddit-acces.json")).Contains(access.Refresh),
                "stockage Windows de l’accès Reddit chiffré");
            using var handler = new RedditFixtureHandler(now, cardName);
            using var http = new HttpClient(handler);
            var client = new MetaWatch(storage, catalog, http);
            var response = client.FetchReddit(access, now, CancellationToken.None).GetAwaiter().GetResult();
            Assert(response.Updated == now && response.Records is [{ Patch: "37.2.1", Cards: ["BG30_124"] }] &&
                handler.Requests == 2, $"échange du jeton et lecture du flux Reddit autorisé ({response.Status})");
            handler.Limited = true;
            response = client.FetchReddit(access, now, CancellationToken.None).GetAwaiter().GetResult();
            Assert(response.Updated is null && response.Records.Length == 0 && response.Status.Contains("429"),
                "limitation Reddit affichée sans données périmées");
        }
        finally { folder.Delete(recursive: true); }
    }

    private sealed class RedditFixtureHandler(DateTimeOffset now, string cardName) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public bool Limited { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            if (request.Method == HttpMethod.Post)
            {
                Assert(request.RequestUri?.AbsoluteUri == "https://www.reddit.com/api/v1/access_token" &&
                    request.Headers.Authorization?.Scheme == "Basic" &&
                    await request.Content!.ReadAsStringAsync(token) == "grant_type=refresh_token&refresh_token=test-refresh",
                    "renouvellement sur le point d’accès officiel Reddit");
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"test-access"}""") };
            }
            Assert(request.RequestUri?.Host == "oauth.reddit.com" && request.Headers.Authorization?.Scheme == "Bearer" &&
                request.Headers.Authorization.Parameter == "test-access", "jeton transmis au seul flux Reddit");
            if (Limited) return new(HttpStatusCode.TooManyRequests);
            string payload = JsonSerializer.Serialize(new { data = new { children = new[] { new { data = new
            {
                subreddit = "BobsTavern", id = "testjeu", title = "Patch 37.2.1", author = "tester",
                selftext = cardName, created_utc = now.AddHours(-1).ToUnixTimeSeconds()
            } } } } });
            return new(HttpStatusCode.OK) { Content = new StringContent(payload) };
        }
    }

    private static void VerifyMetaOpportunities(Catalog catalog)
    {
        var shaman = new Observation("BG35_431", "", 4, 4, 6, 1, "");
        var enchanter = new Observation("BG26_ICC_901", "", 1, 5, 5, 1, "", Price: 3);
        var state = new LiveState(Active: true, Round: 8, Mode: "Solo", Tier: 6, Gold: 2, Board: [shaman], Hand: [],
            Shop: [enchanter]);
        var video = StrategyReferences.Published.Single(row => row.Url == StrategyReferences.ShadyHuranGuide);
        MetaOpportunity[] Try(LiveState context, string patch = "37.2.0") =>
            MetaCards.Opportunities(context, catalog, patch, ["Huran"], [video]);
        Assert(Try(state) is [{ Documented: true, OnBoard: ["BG35_431"], InShop: ["BG26_ICC_901"], Missing.Length: 0 }] &&
            Try(state).Single().Condition.Contains("budget", StringComparison.Ordinal), "interaction YouTube sourcée et budget");
        Assert(Try(state with { Shop = [] }) is [{ Missing: ["BG26_ICC_901"], InShop.Length: 0 }] &&
            Try(state with { InCombatAnimation = true }).Length == 0 && Try(state, "37.2.1").Length == 0,
            "renouvellement de taverne, combat et référence d’un autre patch");
        var mention = video with { Url = "https://example.org/mentions" };
        Assert(MetaCards.Opportunities(state, catalog, "37.2.0", ["Huran"], [mention]) is
            [{ Documented: false, Cards.Length: 1 }, { Documented: false, Cards.Length: 1 }],
            "deux mentions ne créent pas un combo");
        var current = StrategyReferences.Published.Single(row => row.Url == StrategyReferences.HotfixDiscussion);
        var hotfixState = state with
        {
            Board = [], Shop = [new("BG37_510", "", 4, 5, 6, 1, "")],
            Deity = new(DeityKind.CThun, 3, 5)
        };
        Assert(MetaCards.Opportunities(hotfixState, catalog, "37.2.1", ["Aberrations"], [current]) is
            [{ Documented: true, InShop: ["BG37_510"] }] &&
            MetaCards.Opportunities(hotfixState with { Deity = null }, catalog, "37.2.1", ["Aberrations"], [current])
                .All(idea => !idea.Documented), "condition de Divinité du correctif");
    }

    private static void VerifyRecruitment(Catalog catalog)
    {
        var target = new Observation("BG_B", "Garde de cuivre", 3, 5, 3, 1, "B", Price: 2);
        var owned = new Observation("BG_A", "Mécano des docks", 7, 6, 2, 1, "");
        var second = owned with { Slot = 2 };
        var low = new LiveState(Round: 9, Tier: 3, Gold: 1, Life: 7, Active: true, Mode: "Solo",
            Board: [owned, second], Shop: [target], ShopFrozen: true, UpgradeCost: 5);
        var high = low with { Gold = 6, Life = 30, Round = 4, ShopFrozen = false, RollCost = 1,
            Hand = [target, target with { Slot = 2 }, new("BG_BONUS", "Pièce du capitaine", 0, 0, 0, 3, "", Price: 0)],
            Power = new("BG_HERO_POWER_A", 2, false) };
        var card = catalog.Find("BG_B")!;
        Assert(Advisor.Evaluate(target, card, high, catalog).Score - Advisor.Evaluate(target, card, low, catalog).Score >= 35,
            "le même serviteur change fortement de note selon le budget, le triple, le tour et la vie");
        var plan = new CompositionDefinition("Plan de test", ["Méca"], ["BG_A", "BG_B"], [], "Condition", "Position", "Dorée", "Croissance");
        var paths = CompositionPlanner.Analyse(low, catalog, ["Méca"], "37.2.0", definitions: [plan]);
        Assert(paths is [{ PatchKnown: true, Missing: [{ Id: "BG_B" }], Available: [{ Id: "BG_B" }], PurchaseBudget: 2 }] &&
            CompositionPlanner.Analyse(low, catalog, ["Bêtes"], "37.2.0", definitions: [plan]).Length == 0 &&
            !CompositionPlanner.Analyse(low, catalog, [], "37.3.0", definitions: [plan]).Single().PatchKnown,
            "transition calculée à partir des offres et filtrée par lobby et patch");
        var ready = Advisor.Review(high, catalog, [], "37.2.0", RecruitmentExperience.Confirme, definitions: [plan]);
        Assert(ready.Options.Select(x => x.Action).Distinct().Count() == 8 &&
            ready.Options.Any(x => x is { Action: RecruitAction.Sort, Availability: RecruitAvailability.Disponible, Gold: 0 }) &&
            ready.Options.Any(x => x is { Action: RecruitAction.Pouvoir, Availability: RecruitAvailability.Bloquee }) &&
            ready.Paths is [{ Current: false, HeldCore: [{ Id: "BG_B" }] }],
            "huit actions, sort gratuit, pouvoir épuisé et pièce encore en main");
        var blocked = Advisor.Review(low, catalog, [], "37.2.0", RecruitmentExperience.Habitue, definitions: [plan]);
        Assert(blocked.Options.Single(x => x.Action == RecruitAction.Acheter).Availability == RecruitAvailability.Bloquee &&
            blocked.Options.Single(x => x.Action == RecruitAction.Geler).Availability == RecruitAvailability.Bloquee &&
            Advisor.Review(low with { Fight = true }, catalog, [], "37.2.0", RecruitmentExperience.Confirme).Options.Length == 0,
            "les actions de recrutement sont bornées par l’or, le gel existant et la phase");
        var strong = new CommunityOutcomes(45, 2, .28, .85, .72, .93);
        var weak = new CommunityOutcomes(48, 5.7, .07, .25, .15, .41);
        var study = new CommunityAnalysis("37.2.0", "solo", 4, 4, 10, "observations",
            [new(3, ["BG_A", "BG_B"], strong, weak, "positive")],
            [new(3, 2, 2, ["BG_B", "BG_A"], strong, weak)], []);
        var comparable = high with { Shop = [target, owned with { Slot = 2 }], Hand = [] };
        var measured = Advisor.Review(comparable, catalog, [], "37.2.0", RecruitmentExperience.Habitue, study, [plan]);
        var differentPatch = Advisor.Review(comparable, catalog, [], "37.2.0", RecruitmentExperience.Habitue, study with { Patch = "37.3.0" }, [plan]);
        var filtered = Advisor.Review(comparable with { Shop = [target] }, catalog, [], "37.2.0", RecruitmentExperience.Habitue, study, [plan]);
        Assert(measured.Paths is [{ Result.Observed.Samples: 45 }] && measured.Scores[target].Reasons.Any(x => x.Contains("Observations comparables")) &&
            differentPatch.Paths is [{ Result: null }] && filtered.Scores[target].Reasons.All(x => !x.Contains("Observations comparables")),
            "preuves limitées au patch, mode, tour, tranche et offres communes");
    }

    private static async Task VerifyStrategy(string directory)
    {
        var storage = new Storage(Path.Combine(directory, "veille-fixture"));
        storage.Write("veille-abonnements.json", Array.Empty<GuideSubscription>());
        storage.Write("veille-guides.json", Array.Empty<StrategyEvidence>());
        using var handler = new StrategyFixtureHandler();
        using var http = new HttpClient(handler);
        var now = new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);
        var library = new StrategyLibrary(storage, http);
        var catalog = new Catalog(storage, false);
        Assert(library.Topics("37.2", null, now, catalog).Any(item => item.Subject == "Résilience" &&
            item.Patch == "37.2.0" && item.Status == EvidenceStatus.Compatible), "règle officielle datée et associée au patch");
        Assert(library.Topics("37.2.1", null, now, catalog).Any(item => item.Subject == "Résilience" &&
            item.Status == EvidenceStatus.AutrePatch), "une note du patch précédent reste historique");

        StrategyEvidence Measurement(string dataset, string host, double value) => new(KnowledgeKind.Classement,
            "Empereur · Top 4", "Mesure d’essai", EvidenceOrigin.Donnees, host, $"https://{host}/mesure", "37.2", now,
            dataset, "solo", Sample: 80, Contributors: 18, Value: value);
        var measurements = new[] { Measurement("cohorte-a", "a.example.test", .65),
            Measurement("cohorte-a", "mirror.example.test", .19), Measurement("cohorte-b", "b.example.test", .45) };
        var result = library.Topics("37.2", "solo", now, catalog, measurements).Single(item => item.Subject == "Empereur · Top 4");
        Assert(result is { Datasets: 2, Divergent: true, Evidence.Length: 3 } &&
            !library.Topics("37.2", "duo", now, catalog, measurements).Any(item => item.Subject == result.Subject) &&
            !library.Topics("37.2", "solo", now, catalog, measurements.Take(2)).Single(item => item.Subject == result.Subject).Divergent,
            "comparaison par mode et déduplication des reprises de la même cohorte");
        Assert(StrategyLibrary.CommunityEvidence(new("37.2.0", "duo", 10, [new("BG_A", 80, 20, 2.1, .2, null, .68)]),
            now, new Uri("http://127.0.0.1:8765/v1/stats"), id => id) is [{ Value: .2 }, { Value: .68 }],
            "conversion du Top 2 Duos avec l’effectif et l’adresse du pilote local");

        var discovery = await library.FindSources(now, default);
        Assert(discovery is { Sources: [{ Name: "test-lab/bg-notes", Licence: "MIT" }] }, "découverte de métadonnées publiques et rejet d’un lien extérieur");
        handler.Fail = true;
        Assert((await library.FindSources(now.AddDays(1), default)) is { Sources.Length: 1, Success: not null },
            "dernier résultat de découverte conservé en cas de panne");
        handler.Fail = false;
        Assert(!StrategyLibrary.ValidFeedUrl("https://127.0.0.1/difew-knowledge.json") &&
            !StrategyLibrary.ValidFeedUrl("https://raw.githubusercontent.com/test-lab/bg-notes/main/difew-knowledge.json?test=x"),
            "les flux distants sont bornés aux fichiers auteurs déclarés sur Raw GitHub");
        library.AddSubscription(StrategyFixtureHandler.AllowedFeed);
        await library.RefreshSubscriptions(now, default);
        Assert(library.Topics("37.2", null, now, catalog).Any(item => item.Subject == "Tempo de test" &&
            item.Status == EvidenceStatus.CarteAbsente && item.Evidence[0].Licence == "CC-BY-4.0"), "guide d’auteur importé avec licence et vérification de carte");
        await library.RefreshSubscriptions(now.AddHours(23), default);
        Assert(handler.FeedReads == 1, "un flux frais n’est pas téléchargé deux fois");
        handler.Fail = true;
        await library.RefreshSubscriptions(now.AddHours(25), default);
        Assert(library.Subscriptions[0] is { Success: not null, Records.Length: 1 }, "guide conservé après une indisponibilité");
        handler.Fail = false;
        handler.RemoveRecord = true;
        await library.RefreshSubscriptions(now.AddHours(26), default, force: true);
        Assert(new StrategyLibrary(storage, http).Subscriptions is [{ Records.Length: 0 }], "un éditeur peut retirer un guide en publiant une liste vide");
        library.RemoveSubscription(StrategyFixtureHandler.AllowedFeed);
        Assert(library.Subscriptions.Count == 0, "désabonnement avec retrait des références du flux");
    }

    private sealed class StrategyFixtureHandler : HttpMessageHandler
    {
        internal const string AllowedFeed = "https://raw.githubusercontent.com/test-lab/bg-notes/main/difew-knowledge.json";
        internal bool Fail;
        internal bool RemoveRecord;
        internal int FeedReads;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            Assert(request.Method == HttpMethod.Get && request.Headers.Authorization is null && request.Content is null,
                "aucune donnée de partie envoyée par la veille");
            if (uri.Host == "api.github.com")
            {
                Assert(uri.AbsolutePath == "/search/repositories" && request.Headers.UserAgent.Count == 1,
                    "utilisation de la recherche documentée GitHub");
                return Return("""
                    {"items":[{"full_name":"test-lab/bg-notes","html_url":"https://github.com/test-lab/bg-notes","pushed_at":"2026-12-01T00:00:00Z","license":{"spdx_id":"MIT"}},
                              {"full_name":"fake","html_url":"https://outside.example/test","pushed_at":"2026-12-01T00:00:00Z"}]}
                    """);
            }
            Assert(uri.AbsoluteUri == AllowedFeed, "l’abonnement ne consulte que le fichier déclaré");
            FeedReads++;
            return Return(RemoveRecord ? """{"schema":1,"licence":"CC-BY-4.0","records":[]}""" : """
                {"schema":1,"licence":"CC-BY-4.0","records":[{"kind":"Transition","subject":"Tempo de test","summary":"Conseil de fixture",
                "origin":"Auteur","publisher":"Auteur de test","url":"https://guides.example.test/guide","patch":"37.2",
                "published":"2026-12-01T00:00:00Z","dataset":"test-lab","cards":["BG_ABSENTE"]}]}
                """);

            Task<HttpResponseMessage> Return(string value) => Task.FromResult(Fail ? new(HttpStatusCode.ServiceUnavailable) :
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(value, Encoding.UTF8, "application/json") });
        }
    }

    private static async Task VerifyTraining(string directory)
    {
        TrainingResult Run(params MacroRule[] rules) => MacroEngine.Run(new(true, [.. rules]), rounds: 1);
        string target = Run().Shop[0];
        var timed = MacroEngine.Run(new(true,
        [
            new(Trigger.DebutTour, MacroAction.Economie, "", Priority: 4, Amount: 2),
            new(Trigger.CarteCible, MacroAction.Acheter, target, Priority: 3),
            new(Trigger.Chronometre, MacroAction.Panique, "", Priority: 3, SecondsLeft: 4, DelaySeconds: 2),
            new(Trigger.Chronometre, MacroAction.Actualiser, "", Priority: 3, SecondsLeft: 2)
        ]), rounds: 1, turnSeconds: 8);
        Assert(timed is { Gold: 3, GoldReserved: 2, Frozen: true, RollsStopped: true, Board.Length: 0 } &&
            timed.Log.Any(line => line.Contains("Panique") && line.EndsWith("2 s")) &&
            timed.Log.Any(line => line.Contains("Conflit")) && !timed.Log.Any(line => line.Contains("Actualiser")),
            "réserve d’or, délai, chronomètre, conflit et arrêt de tour");

        var composition = Run(
            new(Trigger.PlacesLibres, MacroAction.Construire, target, Priority: 3, Count: 1, BuildCopies: 1),
            new(Trigger.Composition, MacroAction.StopRelance, "", Priority: 2, EventCard: target),
            new(Trigger.OrDisponible, MacroAction.Sort, MacroEngine.Coin, Priority: 1),
            new(Trigger.OrDisponible, MacroAction.Actualiser, "", Priority: 0));
        Assert(composition is { Gold: 1, Board: [{ } piece], RollsStopped: true, Spell: null } && piece == target &&
            composition.Log.Count(line => line.Contains("Sort ")) == 1 && !composition.Log.Any(line => line.Contains("Actualiser")),
            "construction, état de composition, arrêt des relances et sort à usage unique");

        var discovery = Run(new(Trigger.Niveau, MacroAction.Pouvoir, "", Priority: 3),
            new(Trigger.Decouverte, MacroAction.Choisir, "", Priority: 2));
        Assert(discovery is { Gold: 1, PowerUsed: true, Board.Length: 1, Discoveries.Length: 0 } &&
            discovery.Log.Count(line => line.Contains("Pouvoir ")) == 1, "pouvoir limité et découverte consommée");
        string second = Run(new MacroRule(Trigger.DebutTour, MacroAction.Pouvoir, "", Once: true)).Discoveries.First(card => card != target);
        var reordered = MacroEngine.Run(new(true,
        [new(Trigger.CarteCible, MacroAction.Acheter, target, MinGold: 4, Priority: 5, Once: true),
         new(Trigger.Decouverte, MacroAction.Choisir, second, Priority: 4),
         new(Trigger.Composition, MacroAction.Positionner, target, Priority: 3, EventCard: second + "," + target, Count: 2),
         new(Trigger.OrDisponible, MacroAction.Pouvoir, "", Priority: 2, Once: true),
         new(Trigger.OrDisponible, MacroAction.Geler, "", Priority: 1, Once: true)]), 2);
        Assert(reordered.Board is [{ } left, { } right] && left == target && right == second &&
            reordered.Log.Count(line => line.Contains("Geler ")) == 1 && reordered.Log.Any(line => line.Contains("Positionner")),
            "déplacement, gel et déclenchement unique sur plusieurs tours");

        var combo = Run(new MacroRule(Trigger.DebutTour, MacroAction.Combo, "", Once: true,
            Moves: [new(MacroAction.Acheter, target), new(MacroAction.Vendre, target), new(MacroAction.Geler)]));
        Assert(combo is { Gold: 1, Board.Length: 0, Frozen: true } && combo.Log.Any(line => line.Contains("Acheter") && line.Contains("Vendre")),
            "enchaînement complet des actions d’un combo");
        var failedCombo = Run(new MacroRule(Trigger.DebutTour, MacroAction.Combo, "", Moves: [new(MacroAction.Actualiser), new(MacroAction.Acheter, target)]));
        Assert(failedCombo.Gold == 3 && failedCombo.Shop.SequenceEqual(Run().Shop) && failedCombo.Board.Length == 0,
            "aucun coût ni changement de boutique pour un combo irréalisable");

        var many = MacroEngine.Run(new(true,
        [new(Trigger.CarteCible, MacroAction.Acheter, target, Priority: 4), new(Trigger.Triple, MacroAction.Triple, target, Priority: 5),
         new(Trigger.Decouverte, MacroAction.Choisir, "", Priority: 3), new(Trigger.OrDisponible, MacroAction.Actualiser, "", Priority: 1)]), 12);
        Assert(many.Log.Any(line => line.Contains($"Triple {target}")) && many.Log.Any(line => line.Contains("Choisir ")),
            "triple assemblé et récompense de découverte jouée");

        var saved = Path.Combine(directory, "profil-historique.json");
        await File.WriteAllTextAsync(saved, """
            { "enabled": true, "rules": [{ "trigger": "DebutTour", "action": "Geler", "card": "", "once": true }] }
            """);
        Assert(MacroEngine.Run(MacroEngine.Import(saved), 1).Frozen, "un ancien profil JSON reste exécutable");
        var fromLive = new Observation("BG_ALERT_A", target, 1, 1, 1, 1, "");
        var liveState = new LiveState(Round: 3, Active: true, Gold: 3, Tier: 2, Shop: [fromLive], Board: [fromLive], Hand: [fromLive]);
        var alerts = new MacroProfile(true,
        [new(Trigger.Triple, MacroAction.Acheter, "BG_ALERT_A", MinGold: 3, PassiveAlert: true),
         new(Trigger.CarteCible, MacroAction.Geler, target),
         new(Trigger.PlacesLibres, MacroAction.Construire, "BG_ALERT_A", Count: 7, PassiveAlert: true),
         new(Trigger.Chronometre, MacroAction.Panique, "", PassiveAlert: true)]);
        Assert(TrainingAlerts.Match(alerts, liveState, DateTime.Now, item => item.Name) is [{ Trigger: Trigger.Triple }] &&
            TrainingAlerts.Match(alerts, liveState with { Gold = null }, DateTime.Now, item => item.Name).Length == 0 &&
            TrainingAlerts.Match(alerts, liveState with { Fight = true }, DateTime.Now, item => item.Name).Length == 0,
            "alerte passive opt-in uniquement sur des observations confirmées du recrutement");
        using var cancellation = new CancellationTokenSource();
        var waiting = Task.Run(() => MacroEngine.Run(new(true, [new(Trigger.Chronometre, MacroAction.Panique, "", SecondsLeft: 0)]),
            token: cancellation.Token, realTime: true));
        await cancellation.CancelAsync();
        try { await waiting; throw new InvalidOperationException("Le chronomètre doit permettre un arrêt immédiat."); }
        catch (OperationCanceledException) { }
    }

    private static async Task VerifyCommunity(Replay replay)
    {
        string token = new('A', 43);
        var secured = CommunityVault.Protect(token);
        Assert(secured != token && CommunityVault.Unprotect(secured) == token, "protection du jeton par Windows");
        replay = replay with
        {
            Decisions =
            [
                new(7, "Achat", "BG_A", 6, 25, 4, ["BG_A", "BG_B"], ["BG_A"], []),
                new(6, "Actualisation", null, 2, 25, 4, ["BG_A"], [], [])
            ]
        };
        var game = new Partie(DateTime.Now, "Nom local à omettre", "Solo", 2, 24, "Note privée à omettre", replay.Id);
        var draft = CommunityDraft.Build(game, replay, "37.2.0", token, includeSnapshots: true, DateTimeOffset.UtcNow);
        var again = CommunityDraft.Build(game, replay, "37.2.0", token, includeSnapshots: false, DateTimeOffset.UtcNow);
        var preview = CommunityDraft.Preview(draft);
        Assert(draft.Id == again.Id && draft.Hero == "BGX_HERO_01" && draft.Snapshots is [{ Round: 7 }] &&
            draft.Decisions is [{ Order: 1, Action: "buy", Offers: ["BG_A", "BG_B"] }] &&
            !preview.Contains(game.Hero) && !preview.Contains(game.Note) && !preview.Contains(replay.Id) &&
            !preview.Contains("\"mmr\"") && again.Snapshots is null && again.Decisions is null,
            "aperçu pseudonyme et limitation des champs transmis");
        using var handler = new CommunityFixtureHandler(token);
        using var http = new HttpClient(handler);
        var client = new CommunityClient(http);
        var endpoint = CommunityClient.Endpoint("https://communaute.example.test/difew");
        Assert((await client.Register(endpoint)).Token == token, "création d’une identité via le client");
        Assert(await client.Stats(endpoint, "37.2.0", "duo") is { Rows: [{ TopTwo: .5, TopFour: null }] },
            "agrégats publics Duos sans authentification");
        Assert(await client.Analysis(endpoint, "37.2.0", "duo", 8) is
            { Compositions: [{ Pieces: ["BG_A", "BG_B"], Evidence: "positive" }] },
            "analyse reçue et vérifiée avant affichage");
        var model = await client.GetModel(endpoint, "37.2.0", "solo", 7, "upper");
        var snapshot = replay.Timeline.Last(m => m.Round == 7 && m.Phase == "Recrutement");
        Assert(model is not null && Math.Abs(model.Predict(snapshot with { Life = 25 }) - .5) < 1e-12 &&
            model.Predict(snapshot with { Life = 50 }) > model.Predict(snapshot with { Life = 0 }),
            "estimation de classement calculée localement avec les variables du replay");
        Assert((await client.Submit(endpoint, token, draft)).Accepted && (await client.Submit(endpoint, token, draft)).Duplicate,
            "dépôt révocable et reprise idempotente");
        await client.Delete(endpoint, token);
        Assert(handler.Deleted && handler.Submitted == draft.Id, "suppression confirmée via le client");
    }

    internal static async void VerifyCommunityServer(Application app, string testServer)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var client = new CommunityClient();
        int exitCode = 0;
        try
        {
            var endpoint = CommunityClient.Endpoint(testServer);
            Assert(endpoint.IsLoopback, "le test HTTP utilise un serveur de test local");
            string? first = null, second = null;
            try
            {
                first = (await client.Register(endpoint)).Token;
                second = (await client.Register(endpoint)).Token;
                var test = new CommunityGame(Guid.NewGuid(), "37.2.0", "duo", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    "BGX_HERO_01", 2, [new(4, 3, 5, 25, ["BG_TT01"], ["BG_TT02"])],
                    [new(1, 4, "buy", "BG_TT02", 3, 5, 25, ["BG_TT01"], ["BG_TT02"], [])]);
                Assert((await client.Submit(endpoint, first, test)).Accepted && (await client.Submit(endpoint, first, test)).Duplicate,
                    "dépôt et déduplication sur le serveur SQLite");
                Assert((await client.Stats(endpoint, test.Patch, test.Mode)).Rows.Length == 0, "anonymat avec un seul contributeur");
                Assert((await client.Analysis(endpoint, test.Patch, test.Mode, 4)).Status == "insufficient",
                    "seuil de publication sur la route d’analyse réelle");
                Assert(await client.GetModel(endpoint, test.Patch, test.Mode, 4, "upper") is null,
                    "absence de modèle sans validation sur la route réelle");
                Assert((await client.Submit(endpoint, second, test with { Id = Guid.NewGuid(), Place = 3 })).Accepted, "second dépôt");
                Assert((await client.Stats(endpoint, test.Patch, test.Mode)).Rows is [{ Contributors: 2, TopTwo: .5 }],
                    "agrégat réellement reçu par le client Windows");
                await client.Delete(endpoint, first);
                first = null;
                Assert((await client.Stats(endpoint, test.Patch, test.Mode)).Rows.Length == 0, "retrait des données après révocation");
            }
            finally
            {
                if (first is not null) await client.Delete(endpoint, first);
                if (second is not null) await client.Delete(endpoint, second);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException or TaskCanceledException)
        {
            exitCode = 1;
        }
        app.Shutdown(exitCode);
    }

    private sealed class CommunityFixtureHandler(string token) : HttpMessageHandler
    {
        internal Guid? Submitted;
        internal bool Deleted;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/difew/v1/identity" && request.Method == HttpMethod.Post)
            {
                Assert(request.Headers.Authorization is null && request.Content is null, "création sans données de partie");
                return new(HttpStatusCode.Created) { Content = JsonContent.Create(new CommunityRegistration(token, 60)) };
            }
            if (path == "/difew/v1/stats" && request.Method == HttpMethod.Get)
            {
                Assert(request.Headers.Authorization is null && request.RequestUri.Query == "?patch=37.2.0&mode=duo",
                    "filtre des agrégats sans identité");
                return new(HttpStatusCode.OK)
                { Content = JsonContent.Create(new CommunityStats("37.2.0", "duo", 10, [new("BGX_HERO_01", 20, 10, 2.5, .25, null, .5)])) };
            }
            if (path == "/difew/v1/analysis" && request.Method == HttpMethod.Get)
            {
                Assert(request.Headers.Authorization is null && request.RequestUri.Query == "?patch=37.2.0&mode=duo&round=8",
                    "requête d’analyse sans identifiant de contributeur");
                return new(HttpStatusCode.OK)
                { Content = JsonContent.Create(new CommunityAnalysis("37.2.0", "duo", 8, 2, 10, "observations",
                    [new(4, ["BG_A", "BG_B"], new(20, 2, .3, .9, .7, .99), new(20, 3.5, 0, .1, .02, .38), "positive")],
                    [], [])) };
            }
            if (path == "/difew/v1/model" && request.Method == HttpMethod.Get)
            {
                Assert(request.Headers.Authorization is null && request.Content is null &&
                    request.RequestUri.Query == "?patch=37.2.0&mode=solo&round=7&target=upper",
                    "lecture du modèle sans identifiant ni état de jeu");
                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                return new(HttpStatusCode.OK)
                { Content = JsonContent.Create(new CommunityModelReply("37.2.0", "solo", 7, "upper", 4, "available",
                    new(1, "calibrated_logistic", "37.2.0", "solo", 7, "upper", 4, [0, 0, 0, 2, 0], 1, .17, .24,
                        120, 21, now - 60_000, now, new string('a', 20)))) };
            }
            Assert(request.Headers.Authorization is { Scheme: "Bearer" } credential && credential.Parameter == token,
                "jeton transmis seulement aux routes authentifiées");
            if (path == "/difew/v1/identity" && request.Method == HttpMethod.Delete)
            {
                Deleted = true;
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new CommunityDeletion(true)) };
            }
            Assert(path == "/difew/v1/games" && request.Method == HttpMethod.Post, "chemin de dépôt sur le serveur choisi");
            var message = await request.Content!.ReadFromJsonAsync<CommunityGame>(cancellationToken);
            Assert(message is { Hero: "BGX_HERO_01", Mode: "solo", Place: 2 }, "charge utile attendue");
            bool duplicate = Submitted == message!.Id;
            Submitted = message.Id;
            return new(duplicate ? HttpStatusCode.OK : HttpStatusCode.Created)
            { Content = JsonContent.Create(new CommunityAcceptance(!duplicate, duplicate)) };
        }
    }

    private static void VerifyBalance3722(Catalog catalog)
    {
        Observation[] elementalLineup = [new("BG37_014", "", 9, 3, 6, 1, "RO", EffectValues: new(72, 48)),
            new("BG37_014_G", "", 18, 6, 6, 2, "RO", EffectValues: new(72, 48)),
            new("BG34_Giant_580", "", 15, 19, 3, 3, ""),
            new("BG25_354", "", 1, 5, 5, 4, "")];
        var elementalImport = CombatImport.Compile(elementalLineup, catalog);
        var missingElemental = elementalLineup[0] with { EffectValues = null };
        var recovered = EarthRaiserEvidence.RecoverBoard([missingElemental, elementalLineup[1], elementalLineup[2], elementalLineup[3]]);
        Assert(Combat.VerifyEarthRaiser(Combat.Parse(elementalImport.Lines)) &&
            Combat.VerifyEarthRaiser(Combat.Parse(CombatImport.Compile(recovered, catalog).Lines)) &&
            EarthRaiserEvidence.RecoverBoard([missingElemental, elementalLineup[1], elementalLineup[1] with
                { EffectValues = new(75, 50) }])[0].EffectValues is null &&
            !elementalImport.Unmodelled.Contains("Leveur de terre") &&
            CombatImport.Compile([missingElemental], catalog).Unmodelled.Contains("Leveur de terre"),
            "Leveurs de terre avec Ragnaros et Titus : bonus observé, Réincarnation, dorée et compteur manquant");
        Observation[] defenders = [new("BG34_Giant_580", "", 4, 4, 3, 1, "")];
        var testRagnaros = new VisibleDuel("ragnaros", 15, [new("BG36_354", "", 6, 8, 3, 1, "")],
            defenders, 3, 3, 30, null, null, default, EnemyStartApplied: true);
        var normalFire = ForecastInput.Prepare(testRagnaros, catalog, out _)!;
        var goldenFire = ForecastInput.Prepare(testRagnaros with { Enemy = [defenders[0] with { Id = "BG34_Giant_580_G" }] }, catalog, out _)!;
        var observedFire = ForecastInput.Prepare(testRagnaros with { ShownAt = new DateTime(2026, 12, 15) }, catalog, out _)!;
        Assert(normalFire.Right.Single().Reaction is { Kind: ReactionKind.OpeningHighestDamage, Amount: 1 } &&
            goldenFire.Right.Single().Reaction is { Kind: ReactionKind.OpeningHighestDamage, Amount: 2 } &&
            Combat.VerifyRagnarosTarget(normalFire.Right.Single(), goldenFire.Right.Single()) &&
            normalFire.Calculate(default).Draws == ForecastInput.Samples &&
            goldenFire.Calculate(default).Losses == ForecastInput.Samples &&
            observedFire.Calculate(default).Wins == ForecastInput.Samples,
            "Ragnaros : tir normal ou doré sur le plateau à placer, Bouclier divin et reprise d’un combat sans répéter le tir");
        var rylakBattlecries = new[] { "BG37_Giant_300_G", "BG37_322_G", "BG23_017", "BG31_149_G", "BG34_319" }
            .Select((id, i) => new Observation(id, "", 3, 5, 3, i + 1, ""));
        Assert(Combat.VerifyRylakBattlecries(Combat.Parse(CombatImport.Compile(rylakBattlecries, catalog).Lines)),
            "Rylak doré : Goldrinn, gemmes, mots-clés distincts et capacité de main");
        var timewarps = catalog.TimewarpCards.ToArray();
        Assert(timewarps.All(card => card.BattlegroundsNormalDbfId == 0),
            "les cartes chronodistordues n’incluent pas leurs versions dorées");
        Assert(catalog.Find("BG35_881")?.IsBattlegroundsPoolMinion == true &&
            catalog.Find("BG36_181")?.IsBattlegroundsPoolMinion == true &&
            catalog.Find("BG35_911")?.IsBattlegroundsPoolSpell == true &&
            catalog.Find("BG32_172")?.TechLevel == 3 && catalog.Find("BG37_018")?.TechLevel == 4 &&
            catalog.TimewarpCards.Any(card => card.Id == "BG37_Giant_402" && card.Cost == 1) &&
            catalog.Find("TB_BaconShop_HERO_41") is { Armor: 10 } reno &&
            Battlegrounds3722.Armor(reno, "duo") == "Armure de départ · 8",
            "retours au pool, niveaux, chronons et armure du build 260263");

        var units = Combat.Parse(CombatImport.Compile(
            [new("BGS_018", "", 6, 6, 0, 1, ""), new("TB_BaconUps_085", "", 12, 12, 0, 2, ""),
            new("BG25_016", "", 5, 2, 0, 3, "F")], catalog).Lines);
        Assert(units is [{ Balance3722: true, Reaction: { Kind: ReactionKind.Goldrinn, Amount: 6 } },
            { Reaction: { Kind: ReactionKind.Goldrinn, Amount: 12 } }, { Reaction.Kind: ReactionKind.Sindorei }],
            "râles normal et doré de Goldrinn et Ralliement de Sin’dorei");
        var leviathan = new Observation("BG35_602", "", 33, 33, 0, 6, "");
        var swarm = CombatImport.Compile([leviathan with { EffectValues = new(81, 0) },
            leviathan with { Id = "BG35_602_G", Slot = 7, EffectValues = new(96, 0) }], catalog);
        var sources = Combat.Parse(swarm.Lines);
        Assert(swarm.Unmodelled.Length == 0 && Combat.VerifyLeviathan(sources[0], sources[1]) &&
            CombatImport.Compile([leviathan], catalog).Unmodelled.Length == 1,
            "Léviathan normal et doré, progression des tigrelins, mort et ancien replay sans compteur");
        var forager = new Observation("BG27_556", "", 4, 3, 0, 1, "");
        var foragers = CombatImport.Compile([forager with { EffectValues = new(1, 0) },
            forager with { Id = "BG27_556_G", Slot = 2, EffectValues = new(2, 0) }], catalog);
        var mud = Combat.Parse(foragers.Lines);
        Assert(foragers.Unmodelled.Length == 0 && Combat.VerifyForager(mud[0], mud[1]) &&
            CombatImport.Compile([forager], catalog).Unmodelled.Length == 1,
            "Fourrageur normal et doré, cases libres successives et plus fortes attaques Murloc observées");
        var murlocOpening = Combat.Parse(CombatImport.Compile([new("BG32_330", "", 4, 4, 0, 1, ""),
            new("BG32_330_G", "", 6, 6, 0, 2, ""), new("BG26_354_G", "", 12, 12, 0, 3, "")], catalog).Lines);
        Assert(Combat.VerifyMurlocOpening(murlocOpening[0], murlocOpening[1], murlocOpening[2]),
            "les mains des tours 11 et 13 reproduisent l’Éclaireur doré et les deux Chorales sans dépasser sept serviteurs");
        var bulotrons = Combat.Parse(CombatImport.Compile([new("BG37_Giant_172", "", 10, 13, 0, 1, ""),
            new("BG37_Giant_172_G", "", 20, 26, 0, 2, "")], catalog).Lines);
        Assert(bulotrons[0].Reaction is { Kind: ReactionKind.Bulotron, Amount: 2 } &&
            bulotrons[1].Reaction is { Kind: ReactionKind.Bulotron, Amount: 3 } &&
            Combat.VerifyBulotron(bulotrons[0], bulotrons[1]),
            "Bul-o-tron reproduit les boucliers des tours 9 et 11, respecte les bords et cumule le renforcement");
        var undead = Combat.Parse(CombatImport.Compile([new("BG37_042", "", 9, 14, 0, 1, "", EffectValues: new(7, 0)),
            new("BG37_042_G", "", 14, 19, 0, 2, "", EffectValues: new(1, 0)),
            new("BG26_RLK_833", "", 2, 7, 0, 3, "O")], catalog).Lines);
        Assert(undead[2].OnDeath is { Count: 1, Token: { Attack: 3, Health: 3 } } &&
            Combat.VerifyCryptMission(undead[0], undead[1]),
            "la septième mort termine la mission une seule fois et renforce la Volaille et les créations de Pulentraille");
        var spells = CombatImport.Compile([new("BG37_323", "", 3, 9, 0, 1, ""),
            new("BG37_323_G", "", 6, 18, 0, 2, ""), new("BG37_327", "", 4, 4, 0, 3, ""),
            new("BG37_327_G", "", 8, 8, 0, 4, "")], catalog);
        var spellUnits = Combat.Parse(spells.Lines);
        Assert(spells.Unmodelled.Length == 0 && Combat.VerifyTavernAvenge(spellUnits[0], spellUnits[1]) &&
            spellUnits[2].Reaction is { Kind: ReactionKind.RallyBlessing, Amount: 1 } &&
            spellUnits[3].Reaction is { Kind: ReactionKind.RallyBlessing, Amount: 2 },
            "Vengeance du Magicien, progression des sorts de chaque camp et Ralliement du Grand loup");
        var tormentor = new Observation("BG37_049", "", 29, 34, 0, 1, "");
        var triggers = CombatImport.Compile([tormentor with { EffectValues = new(15, 0) },
            new("BG37_887", "", 42, 51, 0, 2, "PBF"), new("BG37_887_G", "", 12, 10, 0, 3, ""),
            new("BGS_126", "", 6, 5, 0, 4, ""), new("TB_BaconUps_166", "", 12, 10, 0, 5, "")], catalog);
        var reactive = Combat.Parse(triggers.Lines);
        Assert(triggers.Unmodelled.Length == 0 && Combat.VerifyTormentorAndDjinn(reactive) &&
            reactive[3].Reaction is { Kind: ReactionKind.Wildfire, Amount: 1 } &&
            reactive[4].Reaction is { Kind: ReactionKind.Wildfire, Amount: 2 } &&
            CombatImport.Compile([tormentor], catalog).Unmodelled.Length == 1,
            "Tourmenteur avec 15 défausses, Djinn sans double comptage et surplus du feu de brousse");
        var shielded = new Fighter(1, 5, Traits: CombatTrait.Shield | CombatTrait.Reborn | CombatTrait.Resilient);
        var ritual = new Fighter(0, 1, Traits: CombatTrait.Taunt | CombatTrait.Deathrattle, Rituals: 1);
        Assert(Combat.Simulate([units[2]], [shielded], 4, 4, 1, new Random(2), opening: new(true, 0, 0)).Draws == 1 &&
            Combat.Simulate([ritual], [new Fighter(1, 2)], 3, 3, 1, new Random(1), opening: new(false, 0, 0)).Draws == 1 &&
            Combat.Simulate([ritual with { Balance3722 = true }], [new Fighter(1, 2)], 3, 3, 1, new Random(1), opening: new(false, 0, 0)).Losses == 1,
            "Sin’dorei conserve le bouclier et Rituel impie invoque un seul squelette sur le nouveau patch");
    }

    private static void VerifyGrowingOozeCombat(Catalog catalog)
    {
        Observation[] friendly =
        [
            new("BG37_514", "", 39, 20, 5, 1, ""), new("BG37_521_G", "", 402, 207, 3, 2, ""),
            new("BG37_515", "", 46, 21, 5, 3, ""), new("BG37_Giant_521", "", 393, 210, 3, 4, ""),
            new("BG37_051", "", 116, 59, 4, 5, ""), new("BG36_109", "", 92, 51, 6, 6, "")
        ];
        Observation[] enemy =
        [
            new("BG37_Giant_400", "", 709, 657, 5, 1, ""), new("BG21_015", "", 838, 795, 2, 2, "PB"),
            new("BG26_ICC_901", "", 9, 13, 5, 3, ""), new("BG37_012", "", 780, 733, 4, 4, ""),
            new("BG37_012", "", 771, 724, 4, 5, ""), new("BGS_041", "", 22, 26, 5, 6, ""),
            new("BG37_011", "", 777, 730, 6, 7, "")
        ];
        var duel = new VisibleDuel("1DBE7547", 28, friendly, enemy, 5, null, 30, 5, 0, default, new(false, 0, 5),
            new(DeityKind.NZoth, 1129, 725), FriendlyHand: 1, FriendlyHandState: new([CombatHandCard.Protected], 20));
        var prepared = ForecastInput.Prepare(duel, catalog, out _)!;
        Assert(prepared.Calculate(default) is { Draws: > 0, Unresolved: 0 } &&
            prepared.Calculate(default, observedExchange: true).Draws > 0 && !prepared.DamageKnown,
            "l’égalité du tour 14 redevient simulable avec les Limons croissants et N’Zoth");
        var incomplete = ForecastInput.Prepare(duel with { FriendlyHandState = null }, catalog, out _)!;
        Assert(incomplete.Unmodelled.Contains("Réplicateur chronodistordu") && incomplete.Calculate(default).Draws == 0,
            "un ancien replay sans contenu de main signale le râle manquant");
    }

    private static void VerifyCombatReactions()
    {
        Assert(Combat.VerifyTimewarpCombatCounters(),
            "chronodistorsion : compteurs de Ralliement, de triple et de morts, capacité de main, statistiques de la Divinité");
        Assert(Combat.VerifyRotAndGrowth(),
            "Pourriture : deux sorts ciblés utiles par tour ; Excroissance : stats, mots-clés bonus et exclusion des sorts défaussés");
        Assert(Combat.VerifyFrequentTimewarpEffects(),
            "chronodistorsion : clones après deux défausses, PV de la Trafiquante, limite de main du Coptère et bonus de sorts");
        var ragnaros = Combat.Parse("3/1 E=FEU-OUVERTURE/2");
        var target = Combat.Parse("5/6");
        Assert(Combat.VerifyTimewarpEffects() &&
            Combat.Simulate(ragnaros, target, 3, 3, 16, new Random(9)).Wins == 16 &&
            Combat.Simulate(ragnaros, target, 3, 3, 16, new Random(9), opening: new(true, 0, 0)).Losses == 16,
            "chronodistorsion : Ragnaros à l’ouverture, stats des voisins et Bénédictions en combat");
        var saurolisk = Combat.Parse("1/1 PO\n1/1 E=SAUROLISQUE/1");
        Assert(Combat.Simulate(saurolisk, Combat.Parse("2/4"), 3, 3, 16, new Random(9),
                opening: new(false, 0, 0)).Wins == 16,
            "le Saurolisque grandit lorsque le Râle d’agonie allié se résout");
        var bomb = Combat.Parse("1/1 P E=BOUM-OUVERTURE/1\n2/3");
        var goldenBomb = Combat.Parse("1/1 P E=BOUM-OUVERTURE/2\n2/3");
        var bombEnemy = Combat.Parse("0/3 B");
        Assert(Combat.Simulate(goldenBomb, bombEnemy, 3, 3, 16, new Random(9)).Wins == 16 &&
            Combat.Simulate(bomb, bombEnemy, 3, 3, 16, new Random(9)).Wins == 16 &&
            Combat.Simulate(bomb, Combat.Parse("5/3"), 3, 3, 16, new Random(9)).Wins == 16 &&
            Combat.Simulate(bomb, Combat.Parse("5/3"), 3, 3, 16, new Random(9),
                opening: new(true, 0, 0)).Draws == 16,
            "Boum-en-boîte épargne sa source, touche les deux camps et ne répète pas les dégâts déjà observés");
        var collector = Combat.Parse("3/1 C E=GARDE-DOREE/1\n0/1 Z");
        var noGold = Combat.Parse("3/1 C E=GARDE-DOREE/1 Z\n0/1");
        var guards = Combat.Parse("0/3\n5/3\n0/3");
        Assert(Combat.Simulate(collector, guards, 3, 3, 16, new Random(9), opening: new(true, 0, 1)).Wins == 16 &&
            Combat.Simulate(noGold, guards, 3, 3, 16, new Random(9), opening: new(true, 0, 1)).Wins == 16 &&
            Combat.Simulate(noGold, Combat.Parse("5/3"), 3, 3, 16, new Random(9), opening: new(true, 0, 0)).Wins == 16,
            "le Collectionneur frappe les deux voisins au premier échange");
        var ally = Combat.Parse("3/3 C E=GARDE-DOREE/1\n0/1 Z");
        var enemyWinsUnlessShield = Combat.Parse("5/3\n0/1\n2/2");
        Assert(Combat.Simulate(ally, enemyWinsUnlessShield, 3, 3, 16, new Random(9),
                opening: new(true, 0, 0)).Wins == 16 &&
            Combat.Simulate(noGold, enemyWinsUnlessShield, 3, 3, 16, new Random(9),
                opening: new(true, 0, 0)).Losses == 16,
            "le Collectionneur exige un autre allié doré pour gagner le bouclier");
        var withBulotron = Combat.Parse("1/1 PB\n0/1 E=BULOTRON/2");
        var enemyForBulotron = Combat.Parse("1/3");
        Assert(Combat.Simulate(withBulotron, enemyForBulotron, 3, 3, 16, new Random(9)).Wins == 16 &&
            Combat.Simulate(withBulotron, enemyForBulotron, 3, 3, 16, new Random(9),
                opening: new(true, 0, 0)).Losses == 16 &&
            Combat.Simulate(withBulotron, enemyForBulotron, 3, 3, 16, new Random(9),
                hands: new(null, null, FriendlyStartApplied: true)).Losses == 16,
            "Bul-o-tron démarre avant le premier échange et ne renforce pas une nouvelle fois un plateau déjà observé");
        var shielded = Combat.Parse("1/1 B S=3");
        var strikes = Combat.Parse("1/3");
        Assert(Combat.Parse(Combat.Format(shielded.Single())).Single().ShieldHits == 3 &&
            Combat.Simulate(shielded, strikes, 3, 3, 12, new Random(9), opening: new(false, 0, 0)).Wins == 12 &&
            Combat.Simulate(Combat.Parse("1/1 B"), strikes, 3, 3, 12, new Random(9),
                opening: new(false, 0, 0)).Losses == 12,
            "le Bouclier divin renforcé bloque trois coups avant de disparaître");
        var chorus = Combat.Parse("1/1 E=CHORALE-MAIN/1");
        var openingHand = new CombatHands(1, null, FriendlyMinions: [new Fighter(10, 10)]);
        Assert(Combat.Simulate(chorus, Combat.Parse("5/5"), 3, 3, 16, new Random(9), hands: openingHand).Wins == 16 &&
            Combat.Simulate(chorus, Combat.Parse("5/5"), 3, 3, 16, new Random(9),
                hands: openingHand with { FriendlyStartApplied = true }).Losses == 16 &&
            Combat.Simulate(chorus, Combat.Parse("5/5"), 3, 3, 16, new Random(9),
                hands: openingHand, opening: new(true, 0, 0)).Losses == 16,
            "la Chorale s’applique avant l’ouverture et ne se répète ni sur une ouverture observée ni sur un plateau déjà renforcé");
        var swimmer = Combat.Parse("0/1 P E=MAIN-RACLE-ALEATOIRE/2");
        var trainedMurloc = new Fighter(494, 494, 4, CombatTrait.Shield, Tribes: CombatTribes.Murloc);
        var swimmerHand = new CombatHands(1, null, FriendlyMinions: [trainedMurloc]);
        var openingFromHand = new FirstExchange(false, 0, 0);
        Assert(Combat.Simulate(swimmer, Combat.Parse("514/514"), 3, 3, 16, new Random(9),
                opening: openingFromHand, hands: swimmerHand).Wins == 16 &&
            Combat.Simulate(swimmer, Combat.Parse("515/515"), 3, 3, 16, new Random(9),
                opening: openingFromHand, hands: swimmerHand).Draws == 16 &&
            Combat.Simulate(swimmer, Combat.Parse("514/514"), 3, 3, 16, new Random(9),
                opening: openingFromHand).Losses == 16,
            "le Plonge-aileron doré invoque le Murloc observé à 514/514 avec son bouclier, sans fabriquer de carte inconnue");
        var lich = Combat.Parse("3/4 O I=2x1/1+M\n3/3\n6/6\n3/4");
        var elementals = Combat.Parse("6/5 E=FEU-BROUSSE/1\n2/4 BF\n6/5 E=DJINN-MOT-CLE/1");
        var skeletonTargets = new RecordedCombatTargets([4, 1, 2, 2, 0, 0]);
        var fight55 = Combat.Simulate(lich, elementals, 3, 3, 1, skeletonTargets, opening: new(true, 0, 0));
        Assert(fight55.Draws == 1 && skeletonTargets.Remaining == 0,
            "au combat 55 les deux squelettes de la Liche prennent ses tours d’attaque et le surplus touche son voisin");
        var friendly = Combat.Parse("27/18\n19/12\n34/28\n69/65\n13/14\n19/15 PRO A=5 K=PO E=MAIN-MORT/1 H=6\n19/11");
        var opponent = Combat.Parse("42/51 PBF E=DJINN-MOT-CLE/1\n43/48 E=DJINN-MOT-CLE/1\n4/2 O\n16/14 PRVO A=3 K=O H=1\n5/6 PO E=MAIN-MORT/1\n8/5\n6/8");
        var targets = new RecordedCombatTargets([0, 0, 4, 2, 1, 0, 2, 0, 1, 1, 0, 0]);
        var result = Combat.Simulate(friendly, opponent, 4, 4, 1, targets, opening: new(false, 0, 5), hands: new(1, null));
        Assert(result.Draws == 1 && targets.Remaining == 0,
            "le combat 58 se termine par une égalité avec les cibles observées, Furie des vents et Réincarnation");
        var saurcroc = Combat.Parse("101/102 B\n35/45\n69/71 O E=MAIN-MORT/1\n382/367\n30/22 PO E=MAIN-MORT/1");
        var akazamzarak = Combat.Parse("95/73 B\n57/48 O E=MAIN-MORT/1\n75/69\n57/48\n51/45\n35/34\n52/46");
        var cobraTargets = new RecordedCombatTargets([5, 0, 4, 0, 2, 0, 2]);
        var trap = new CombatSecrets([], [CombatSecrets.VenomTrap]);
        var loss = Combat.Simulate(saurcroc, akazamzarak, 4, 4, 1, cobraTargets, opening: new(false, 0, 4), secrets: trap);
        Assert(loss.Losses == 1 && cobraTargets.Remaining == 0,
            "le combat 60 conserve le piège quand le plateau est plein, puis le cobra tue Saurcroc");
        var beasts = Combat.Parse("0/1 6 P O E=GOLDRINN/5 N=1\n2/2 1 N=1");
        var enemy = Combat.Parse("3/7 3");
        var opening = new FirstExchange(false, 0, 0);
        Assert(Combat.Simulate(beasts, enemy, 6, 3, 10, new Random(1), opening: opening).Wins == 10 &&
            Combat.Simulate([beasts[0] with { Reaction = null }, beasts[1]], enemy, 6, 3, 10, new Random(1), opening: opening).Losses == 10,
            "le râle de Goldrinn renforce les Bêtes déjà présentes pendant le combat");
        var invokes = Combat.Parse("0/1 6 P O E=GOLDRINN/10 N=1\n0/1 3 P E=SEIGNEUR-EGOUTS/1 N=1\n" +
            "0/1 4 E=ATQ-BETE-INVOQUEE/1 N=1\n1/1 5 E=KODO-FIDELE/3 N=1");
        Assert(invokes.Length == 4 && invokes.All(unit => unit.Reaction is not null) &&
            Combat.Parse(Combat.Format(new Fighter(3, 2, OnDeath: new(1, new(2, 3, Tribes: CombatTribes.Beast)))))
                .Single().OnDeath?.Token.Tribes == CombatTribes.Beast,
            "les effets des invocations de Bêtes survivent à la conversion du plateau");
        Odds Fight(string own, string other, FirstExchange first, int? hand = null, DeitySpec? deity = null,
            CombatHandState? state = null, CombatUndeadBonuses? undeadAttack = null, CombatBloodGems? gems = null,
            CombatTentacles? tentacles = null, CombatSecrets? secrets = null) =>
            Combat.Simulate(Combat.Parse(own), Combat.Parse(other), 1, 1, 24, new Random(9), opening: first,
                leftDeity: deity, hands: new(hand, null, state), undeadAttack: undeadAttack, bloodGems: gems, tentacles: tentacles, secrets: secrets);
        const string pirates = "0/1 E=MAIN-PIRATE/1\n1/2 U E=RALLIEMENT/1";
        var attack = new FirstExchange(true, 1, 0);
        Assert(Fight(pirates, "2/3", attack, 9).Wins == 24 && Fight(pirates, "2/3", attack, 10).Losses == 24 &&
            Fight(pirates, "2/3", attack).Losses == 24, "le ralliement et Peggy exigent de la place confirmée en main");
        const string wolf = "0/1 E=MAIN-PIRATE/1\n1/2 U E=RALLIEMENT-BENEDICTION/2";
        Assert(Fight(wolf, "4/5", attack, 8).Wins == 24 && Fight(wolf, "4/5", attack, 9).Losses == 24 &&
            Fight(wolf, "2/3", attack, 10).Losses == 24 &&
            Fight("1/1 E=RALLIEMENT-BENEDICTION/1 N=1", "2/2", new(true, 0, 0), 0).Losses == 24,
            "le Grand loup ajoute les bénédictions dans la limite de la main sans les lancer");

        const string death = "1/1 P E=MAIN-MORT/2\n0/1 E=MAIN-PIRATE/1\n1/4 U";
        var defence = new FirstExchange(false, 0, 0);
        var middle = new FirstExchange(true, 0, 1);
        const string fire = "6/3 E=FEU-BROUSSE/1";
        const string neighbours = "0/2\n3/4\n0/2";
        Assert(Fight(fire, neighbours, middle).Losses == 24 &&
            Fight("6/3 E=FEU-BROUSSE/2", neighbours, middle).Draws == 24 &&
            Fight(fire, "3/4\n0/2", new(true, 0, 0)).Draws == 24 &&
            Fight(fire, "3/4\n0/2 B", new(true, 0, 0)).Losses == 24 &&
            Fight(fire, "3/6\n0/1", new(true, 0, 0)).Losses == 24 &&
            Fight(fire, "3/4\n0/2", defence).Losses == 24,
            "surplus uniquement à l’attaque, même mortelle, avec voisin unique, bouclier et version dorée");
        Assert(Fight("1/1", "2/2", defence, secrets: new([CombatSecrets.PackTactics], [])).Wins == 24 &&
            Fight("1/1", "2/2", defence, secrets: new([CombatSecrets.Matrix], [])).Draws == 24 &&
            Fight("1/1", "2/2", defence).Losses == 24,
            "les secrets observés protègent la cible ou invoquent sa copie avant l’échange");
        const string fullBoard = "1/1 P\n0/1\n0/1\n0/1\n0/1\n0/1\n0/1";
        var cobra = new CombatSecrets([CombatSecrets.VenomTrap], []);
        var blessing = new CombatBeastBonuses(new(6, 3), null);
        Assert(Combat.Simulate(Combat.Parse("1/1 O I=1x1/1:1"), Combat.Parse("3/8"), 1, 1, 24,
                new Random(9), opening: defence, beasts: blessing).Wins == 24 &&
            Combat.Simulate(Combat.Parse("1/1 N=1"), Combat.Parse("3/8"), 1, 1, 24,
                new Random(9), opening: defence, beasts: blessing).Losses == 24 &&
            Combat.Simulate(Combat.Parse("1/1 O I=1x1/1:2"), Combat.Parse("3/8"), 1, 1, 24,
                new Random(9), opening: defence, beasts: blessing).Losses == 24,
            "le bonus de Bénédiction de Goldrinn ne s’ajoute qu’aux nouvelles Bêtes");
        Assert(Fight("1/1", "382/367", defence, secrets: cobra).Draws == 24 &&
            Fight("1/1", "382/367 B", defence, secrets: cobra).Draws == 24 &&
            Fight("0/1", "382/367 B", defence, secrets: cobra).Losses == 24 &&
            Fight("1/1", "382/367", defence, secrets: new([CombatSecrets.ImprovedVenomTrap], [])).Wins == 24 &&
            Fight(fullBoard, "382/367", defence, secrets: cobra).Wins == 24 &&
            Fight("382/367", "1/1", new(true, 0, 0), secrets: new([], [CombatSecrets.VenomTrap])).Draws == 24,
            "le Cobra attend une place, respecte le bouclier et ne renaît que pour le piège amélioré");
        Assert(Fight("1/1", "1/4", defence, secrets: new([CombatSecrets.SnakeTrap], [])).Draws == 24 &&
            Fight("1/1\n0/1 E=ATQ-BETE-INVOQUEE/1", "1/5", defence, secrets: new([CombatSecrets.SnakeTrap], [])).Wins == 24,
            "les serpents sont des Bêtes et profitent du bonus à l’invocation");
        Assert(Fight("1/1 O\n1/1 E=GOULE-ACABRA/1", "3/6", defence).Wins == 24 &&
            Fight("1/1\n1/1 E=GOULE-ACABRA/1", "3/6", defence).Losses == 24,
            "la Goule-acabra renforce les survivants après un Râle uniquement");
        Assert(Fight(fullBoard, "3/6", defence, tentacles: new(8, null)).Wins == 24 &&
            Fight(fullBoard, "3/6", defence, tentacles: new(2, null)).Losses == 24,
            "le tentacule d’Ozumat apparaît une seule fois après la libération d’une place");
        const string deathGiftSource = "1/1 QPR E=MORT-DIVINITE/1";
        var deathGift = new DeitySpec(DeityKind.NZoth, 6, 1);
        Assert(Fight(deathGiftSource + " H=7\n1/1 QP", "5/11", defence, deity: deathGift).Wins == 24 &&
            Fight(deathGiftSource + " M=7\n1/1 QP", "5/11", defence, deity: deathGift).Wins == 24 &&
            Fight(deathGiftSource + "\n1/1 QP", "5/11", defence, deity: deathGift).Draws == 24,
            "le Rejeton donne ses PV maximum observés ou ses PV de base à sa réincarnation");
        Assert(Fight("1/1 P Q=1/0/4", "2/4", defence).Wins == 24 &&
            Fight("1/1 P", "2/4", defence).Losses == 24 &&
            Fight("1/1 P E=INVOCATION-AUTOMATE/2 Q=0/0/4", "2/4", defence).Wins == 24,
            "l’Assembleur natif ou magnétisé invoque un Automate avec le compteur du propriétaire");
        Assert(Fight("1/1 RP E=AUTOMATE/1/1", "4/7", defence).Draws == 24 &&
            Fight("1/1 RP E=AUTOMATE/2/1", "6/13", defence).Draws == 24,
            "un Automate réincarné revient avec 1 PV de base plus son bonus, en normal et doré");
        const string duke = "1670/155 R A=4 E=DUC-DEFAUSSE/4/47 H=4";
        const string goldenDuke = "1800/450 R A=8 E=DUC-DEFAUSSE/8/47 H=8";
        Assert(Fight(duke, "858/435\n188/192", defence).Wins == 24 &&
            Fight(duke, "858/435\n189/192", defence).Draws == 24 &&
            Fight(duke, "858/435\n189/193", defence).Losses == 24 &&
            Fight(goldenDuke, "858/435\n376/384", defence).Wins == 24 &&
            Fight(goldenDuke, "858/435\n377/384", defence).Draws == 24,
            "le Duc revient à 192/189 avec 47 défausses ou à 384/377 en doré");
        Assert(Fight("1/3 PR A=8 K=P\n1/1", "2/9", new(true, 0, 0)).Wins == 24,
            "le dernier attaquant éliminé en défense reprend sa place après sa réincarnation");
        Assert(Fight("2/1 P E=BOUCLIER-SUR-ATTAQUE/1\n1/1", "2/3", defence).Wins == 24 &&
            Fight("2/1 P\n1/1", "2/3", defence).Draws == 24 &&
            Fight("1/1 P I=1x1/1:16\n1/1 E=BOUCLIER-SUR-MECA/2", "2/4", defence).Wins == 24,
            "le Mécanisme protège un autre allié et les microbots réactivent le Déflect-o-bot");
        Assert(Fight("1/2 E=RALLIEMENT-RACLE/1\n0/1 B=1", "2/2", new(true, 0, 0)).Wins == 24,
            "le râle déclenché par l’Ara s’applique avant l’échange");
        Assert(Fight("1/2 E=RALLIEMENT-RACLE/1\n0/1 O\n0/1 S B=1", "2/2", new(true, 0, 0)).Unresolved == 24,
            "l’Ara ne saute pas un râle visible sans recette");
        Assert(Fight("1/1 P\n1/1 P\n1/1 P\n1/1 P\n7/1 E=VENGEANCE-PV-MAX/1", "2/10", defence).Wins == 24,
            "le Surveillant riposte après quatre morts alliées");
        var enhancedGems = new CombatBloodGems(new(2, 2), null);
        Assert(Fight("1/1 P E=GEMMES-MORT-HURANS/3\n1/1 H", "5/8", defence, gems: enhancedGems).Wins == 24 &&
            Fight("1/1 P E=GEMMES-MORT-HURANS/3\n1/1", "5/8", defence, gems: enhancedGems).Losses == 24 &&
            Fight("1/1 P E=GEMMES-MORT-HURANS/3\n1/1 H", "5/8", defence).Losses == 24,
            "les gemmes observées renforcent uniquement les Hurans ciblés par le râle");
        Assert(Fight("1/1 P E=GEMMES-MORT-AMELIORE/1/0\n1/2 H E=GEMMES-RALLIEMENT-SOI/1", "2/4", defence,
                gems: new(new(1, 1), null)).Wins == 24 &&
            Fight("1/2 Y\n1/1 E=GEMMES-SUR-RALLIEMENT/3", "4/5", new(true, 0, 0), gems: enhancedGems).Wins == 24 &&
            Fight("1/2\n1/1 E=GEMMES-SUR-RALLIEMENT/3", "4/5", new(true, 0, 0), gems: enhancedGems).Losses == 24,
            "ralliement, amélioration des gemmes et déclenchement du Seigneur de guerre");
        Assert(Fight("1/1 M P E=MOMIFICATION/1\n1/1 M\n1/1 E=GEMMES-SUR-MOT-CLE/2", "4/6", defence,
                gems: enhancedGems).Wins == 24 &&
            Fight("1/1 P E=GEMMES-MORT-HURANS/3\n1/1 H\n0/1 E=GEMMES-MULTIPLICATEUR/3", "5/8", defence,
                gems: new(new(1, 1), null)).Wins == 24,
            "une Réincarnation conférée active la Géoprêtresse et la Mégère multiplie les gemmes");
        Assert(Fight("1/1 P E=GEMMES-MORT-HURANS/1\n1/1 H E=GEMMES-AGGEM/1\n3/2 N=1", "4/8", defence,
                gems: enhancedGems).Draws == 24 &&
            Fight("1/1 P E=GEMMES-MORT-HURANS/1\n1/1 H E=GEMMES-AGGEM/1\n3/2", "4/8", defence,
                gems: enhancedGems).Losses == 24 &&
            Fight("1/1 P E=GEMMES-MORT-HURANS/1\n1/1 H E=GEMMES-AGGEM/1\n3/2 E=GEMMES-ROOGUG/1 N=1", "4/8", defence,
                gems: enhancedGems).Unresolved == 24,
            "Aggem cible les familles et borne une chaîne cyclique avec Roogug");
        Assert(Fight("4/4 P H E=GEMMES-TRANSFERT/1 W=3/3\n2/4 H", "6/9", defence).Wins == 24 &&
            Fight("4/4 P H E=GEMMES-TRANSFERT/1\n2/4 H", "6/9", defence).Losses == 24,
            "le transfert utilise les caractéristiques déposées et les applique sans rejouer une gemme");
        Assert(Fight("1/5 H", "4/4", new(true, 0, 0), gems: new(new(2, 2), null, new(Jars: 1))).Draws == 24 &&
            Fight("1/1 H", "2/3", defence, gems: new(new(1, 1), null, new(Basins: 1, StartEffectsApplied: false))).Wins == 24 &&
            Fight("1/1 H", "2/3", defence, gems: new(new(1, 1), null, new(Basins: 1))).Losses == 24 &&
            Fight("4/4 H P W=3/3", "5/6", defence, gems: new(null, null, new(GolemStickers: 1))).Draws == 24,
            "déclenchement du Bocal, Bassine déjà appliquée et Golem de sang");
        var firstAttack = new FirstExchange(true, 0, 0);
        CombatBloodGems Earrings(params BloodEarring[] effects) => enhancedGems with
        { FriendlyTrinkets = new(Earrings: effects) };
        const string ring = "1/1 E=ANNEAU-BRILLANT/1";
        Assert(Fight(ring, "3/3", firstAttack, gems: Earrings(new BloodEarring(4, 1, 1))).Wins == 24 &&
            Fight(ring, "3/3", firstAttack, gems: Earrings(new BloodEarring(4, 1, 2))).Losses == 24 &&
            Fight(ring, "3/3", firstAttack, gems: Earrings(new BloodEarring(4, 1, null))).Losses == 24 &&
            Fight(ring, "5/5", firstAttack, gems: Earrings(new BloodEarring(5, 2, 1))).Wins == 24 &&
            Fight(ring, "5/5", firstAttack, gems: Earrings(new BloodEarring(4, 1, 1), new BloodEarring(5, 2, 1))).Wins == 24 &&
            Fight("1/1 E=ANNEAU-BRILLANT/2", "6/6", firstAttack, gems: Earrings(new BloodEarring(4, 1, 1))).Losses == 24 &&
            Fight(ring + "\n0/1 E=SORT-REPETE/1", "4/4", firstAttack, gems: Earrings(new BloodEarring(4, 1, 2))).Wins == 24 &&
            Fight("1/1 H E=GEMMES-RALLIEMENT-SOI/1", "4/4", firstAttack,
                gems: Earrings(new BloodEarring(4, 1, 1))).Losses == 24,
            "les Boucles comptent les sorts du héros, distinguent les variantes et réinitialisent chaque compteur");
        Assert(Fight("1/1 P E=ORDRES-REINE/1\n2/2 N=64", "3/8", defence,
                gems: Earrings(new BloodEarring(4, 1, 1))).Wins == 24 &&
            Fight("1/1 P E=ORDRES-REINE/1\n2/2 N=64", "3/8", defence).Draws == 24 &&
            Fight("1/1 B E=SOUFFLE-DRAGON/1 N=4", "10/10", firstAttack).Wins == 24,
            "les Ordres lancés au râle activent le bibelot et le Souffle cumule Dragon et Bouclier divin");
        Assert(Fight(death, "3/6", defence, 8).Wins == 24 && Fight(death, "3/6", defence, 10).Losses == 24,
            "les cartes générées par le râle peuvent améliorer un Pirate survivant");
        const string replica = "1/1 Q P E=REPLICATION/12/4";
        var protectedHand = new CombatHandState([CombatHandCard.Other, CombatHandCard.Protected], 0);
        var discardableHand = new CombatHandState([CombatHandCard.Other, CombatHandCard.Other, CombatHandCard.Protected], 0);
        Assert(Fight(replica, "2/8", defence, 2, state: protectedHand).Losses == 24 &&
            Fight(replica, "2/8", defence, 3, state: discardableHand).Wins == 24,
            "le Réplicateur exige deux cartes défaussables et invoque un 12/4");
        Assert(Fight(replica + "\n9/5", "6/17", defence, 3, state: discardableHand,
                gems: new(new(2, 2), null, new(DiscardPortraits: 1))).Wins == 24 &&
            Fight(replica + "\n9/5", "6/17", defence, 3, state: discardableHand).Draws == 24,
            "le Portrait de meneur joue une gemme par carte effectivement défaussée");
        Assert(Fight("1/1 P E=CRANE/1/2\n1/2 M", "2/3", defence).Wins == 24 &&
            Fight("1/1 P E=CRANE/1/2\n1/2", "2/3", defence).Losses == 24,
            "le Crâne écarlate améliore uniquement un mort-vivant allié");
        Assert(Fight("1/1 P E=MOMIFICATION/1\n2/1 M A=2 K=M", "2/4", defence).Draws == 24 &&
            Fight("1/1 P\n2/1 M A=2 K=M", "2/4", defence).Losses == 24,
            "la réincarnation donnée en combat reprend les caractéristiques de base");
        Assert(Fight("1/1 M E=CREATION-MORTE-VIVANTE/1", "1/1", defence).Wins == 24 &&
            Fight("1/1 M R A=1 K=M", "2/5", defence, undeadAttack: new(4, 0)).Draws == 24 &&
            Fight("1/1 M R A=1 K=M", "2/5", defence).Losses == 24,
            "la création apparaît à la mort et le bonus d’attaque est rendu aux Morts-vivants réincarnés");
        Assert(Fight("1/1 M L=1", "2/3", defence).Draws == 24 && Fight("1/1 M", "2/3", defence).Losses == 24,
            "le Rituel impie enregistré ajoute ses deux squelettes");
        Assert(Fight("1/1 P E=DEGATS-ALLIES-MORT/5\n9/3", "2/5", defence).Losses == 24 &&
            Fight("1/1 P E=DEGATS-ALLIES-MORT/5\n9/3 B", "2/5", defence).Wins == 24,
            "l’Abomination tic-taquante déclenche les nouvelles morts et respecte le bouclier");
        Assert(Fight("1/1 P\n1/2 E=GAIN-MORT/1", "2/3", defence).Draws == 24 &&
            Fight("1/1 P\n1/2 E=GAIN-MORT-ALLIEE/1/2", "2/3", defence).Wins == 24 &&
            Fight("1/1 R P\n1/1 E=GAIN-REINCARNATION/2/3", "2/5", defence).Wins == 24,
            "les créations réagissent aux morts et aux réincarnations");
        Assert(Fight("1/1\n2/2 E=GAIN-ATTAQUE-ALLIEE/1", "1/4", new(true, 0, 0)).Wins == 24 &&
            Fight("3/6 E=AUTODESTRUCTION-ATTAQUE/1", "2/2", new(true, 0, 0)).Draws == 24,
            "les effets hérités interviennent après une attaque");
        Assert(Fight("1/1 M E=INVOCATION-CHEVALIER-ETERNEL/1", "2/5", defence, undeadAttack: new(0, 0, 1)).Wins == 24 &&
            Fight("1/1 M E=INVOCATION-CHEVALIER-ETERNEL/1", "2/5", defence).Draws == 24,
            "le Chevalier invoqué hérite du nombre de morts déjà observées");
        Assert(Fight("1/1 P\n1/1 E=PROTOTYPE/1/2", "4/5", defence).Wins == 24 &&
            Fight("1/1 P\n1/1 E=PROTOTYPE-UTILISE/1/2", "4/5", defence).Losses == 24 &&
            Fight("1/1 R E=AUTOMATE/1/2", "4/7", defence).Wins == 24,
            "une Conceptrice disponible remplit une place et un automate réincarné reprend le bonus cumulé");

        var cthun = new DeitySpec(DeityKind.CThun, 1, 1);
        const string sacrifices = "1/1 Q P\n1/1 Q P\n1/1 Q P\n1/1 Q P";
        Assert(Fight(sacrifices, "9/7", defence, deity: cthun).Losses == 24 &&
            Fight("1/1 Q P E=MORT-DIVINITE/2\n" + sacrifices[("1/1 Q P\n".Length)..], "9/7", defence, deity: cthun).Draws == 24,
            "transfert des caractéristiques maximales et version dorée");
        Assert(Fight(sacrifices + "\n0/1 E=VENGEANCE-DIVINITE/7/7", "5/11", defence, deity: cthun).Wins == 24 &&
            Fight(sacrifices + "\n0/1", "5/11", defence, deity: cthun).Losses == 24,
            "vengeance après trois morts alliées");
        const string handGod = "1/1 Q P E=RALLIEMENT/1\n1/1 Q P\n1/1 Q P\n1/1 Q P\n0/1 E=MAIN-DIVINITE/4/5";
        var lead = new FirstExchange(true, 0, 0);
        Assert(Fight(handGod, "5/9", lead, 9, cthun).Wins == 24 && Fight(handGod, "5/9", lead, 10, cthun).Losses == 24,
            "une entrée effective en main renforce la Divinité");
        const string soldier = "1/1 Q P B=1\n1/1 Q P\n1/1 Q P\n0/1";
        var nzoth = new DeitySpec(DeityKind.NZoth, 1, 1);
        Assert(Fight(soldier + " E=GAIN-DIVINITE/2", "8/8", defence, deity: nzoth).Wins >
            Fight(soldier, "8/8", defence, deity: nzoth).Wins, "le Soldat chronodistordu doré double le gain transféré");
        Assert(Fight("1/1 P I=1x1/1+Q\n1/2 E=INVOCATION-DIVINITE/2/1", "3/5", defence).Draws == 24 &&
            Fight("1/1 P I=1x1/1\n1/2 E=INVOCATION-DIVINITE/2/1", "3/5", defence).Losses == 24,
            "seule l’invocation d’une Aberration renforce le Pédoncule");
        var effects = Combat.Parse("1/2 U E=MAIN-DIVINITE/8/10\n2/1 Q E=GAIN-DIVINITE/2");
        Assert(effects.SequenceEqual(Combat.Parse(string.Join('\n', effects.Select(Combat.Format)))),
            "aller-retour du texte des nouvelles réactions et types");
    }

    private sealed class RecordedCombatTargets(IEnumerable<int> recorded) : Random
    {
        private readonly Queue<int> targets = new(recorded);
        public int Remaining => targets.Count;

        public override int Next(int maxValue)
        {
            if (!targets.TryDequeue(out int target) || target >= maxValue)
                throw new InvalidOperationException("La cible observée ne correspond plus au plateau simulé.");
            return target;
        }
    }

    private static void VerifyDeities()
    {
        Odds FightWith(DeitySpec? deity, string expectedOpponents, string first = "1/1 Q", int count = 4) =>
            Combat.Simulate(Combat.Parse(string.Join('\n', Enumerable.Repeat("1/1 Q", count - 1).Prepend(first))),
                Combat.Parse(expectedOpponents), 1, 1, 37, new Random(11), leftDeity: deity);
        Assert(DeitySpec.Parse(" C’Thun 3/7 ") is { Kind: DeityKind.CThun, Attack: 3, Health: 7, Required: 4 } &&
            DeitySpec.Parse("Y’Shaarj 2/2 dorée") is { Golden: true } &&
            DeitySpec.Observed(132510, 4, 1, 1) is null && DeitySpec.Observed(132510, 3, 1, 1)?.Required == 3,
            "saisie des Divinités et validation du seuil observé");
        Assert(FightWith(null, "5/4").Draws == 37 && FightWith(new(DeityKind.CThun, 1, 1), "5/4").Wins == 37,
            "C’Thun s’éveille après quatre morts alliées");
        Assert(FightWith(new(DeityKind.YShaarj, 1, 1), "8/7").Draws == 37 &&
            FightWith(new(DeityKind.YShaarj, 1, 1, true), "8/9").Draws == 37,
            "Y’Shaarj réinvoque deux ou quatre Aberrations");
        var granted = FightWith(new(DeityKind.YShaarj, 1, 1), "8/8", "1/1 PBQ K=PQ");
        var native = FightWith(new(DeityKind.YShaarj, 1, 1), "8/8", "1/1 PBQ K=PBQ");
        Assert(granted.Draws == 37 && native.Wins == 37,
            $"Y’Shaarj restitue un Bouclier natif et abandonne un Bouclier conféré ({granted.Draws} égalités, {native.Wins} victoires)");
        Assert(FightWith(new(DeityKind.NZoth, 1, 1), "2/8", count: 6).Draws == 37,
            "N’Zoth se réveille de nouveau après trois autres sacrifices");
        Assert(FightWith(new(DeityKind.CThun, 1, 1), "9/7", "1/1 Q G=2/1").Draws == 37,
            "le bonus du Sacrifice flottant persiste jusqu’à l’éveil");
        var spreading = Combat.Simulate(Combat.Parse("1/1 Q P\n1/1 Q P\n1/1 Q P\n1/1 Q P\n0/10"),
            Combat.Parse("9/8"), 1, 1, 20, new Random(0), leftDeity: new(DeityKind.CThun, 3, 9));
        Assert(spreading.Wins == 20, "C’Thun transmet de l’attaque et de la vie à un autre serviteur");
    }

    private static void VerifyDuoCombat()
    {
        DuoWarband Band(string input) => new(Combat.Parse(input));
        DuoOdds Duel(string first, string reserve, string opponent, string opponentReserve) =>
            Combat.SimulateDuos([Band(first), Band(reserve)], [Band(opponent), Band(opponentReserve)], 60, 545);
        Assert(Duel("5/7", "", "3/3", "3/3") is { Wins: 60, YourHandoffs: 0, EnemyHandoffs: 60 } &&
            Duel("5/5", "", "3/3", "3/3") is { Draws: 60, EnemyHandoffs: 60 }, "le survivant garde ses dégâts au relais en Duos");
        Assert(Duel("1/1", "3/5", "1/1", "3/3") is { Wins: 60, YourHandoffs: 60, EnemyHandoffs: 60 } &&
            Duel("1/1", "3/3", "1/1", "3/5") is { Losses: 60, YourHandoffs: 60, EnemyHandoffs: 60 }, "relais simultanés et issue d’équipe");
        Assert(Duel("0/1", "9/9", "0/1", "9/9") is { Draws: 60, YourHandoffs: 0, EnemyHandoffs: 0 } &&
            Duel("1/10 S", "", "1/10 S", "") is { Unresolved: 60 }, "blocages et égalités conservés en Duos");
    }

    private static void VerifyDuos()
    {
        var parser = new PowerParser("fixture-duos", DateTime.Today);
        int offset = 0;
        void Power(string line) => parser.Read("D 12:00:00.0000000 GameState.DebugPrintPower() - " + line, offset++);
        Power("CREATE_GAME");
        parser.Read("D 12:00:00.0000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS_DUO", offset++);
        var setup = new[]
        {
            "GameEntity EntityID=1", "tag=STATE value=RUNNING", "tag=BACON_GLOBAL_OLD_GOD_DBID value=132510",
            "tag=BACON_GLOBAL_OLD_GOD_SUMMON_REQ value=3", "Player EntityID=2 PlayerID=7", "tag=HERO_ENTITY value=31",
            "tag=2939 value=9", "tag=2975 value=1", "tag=BACON_OLD_GOD_ATTACK value=3", "tag=BACON_OLD_GOD_HEALTH value=5",
            "Player EntityID=3 PlayerID=8", "tag=BACON_DUMMY_PLAYER value=1",
            "SHOW_ENTITY - Updating Entity=[entityName=Héros id=31 zone=PLAY zonePos=0 cardId=BG_HERO_OWN player=7] CardID=BG_HERO_OWN",
            "tag=CARDTYPE value=HERO",
            "SHOW_ENTITY - Updating Entity=[entityName=Partenaire id=32 zone=PLAY zonePos=0 cardId=BG_HERO_PARTNER player=9] CardID=BG_HERO_PARTNER",
            "tag=CARDTYPE value=HERO", "tag=PLAYER_TECH_LEVEL value=4",
            "SHOW_ENTITY - Updating Entity=[entityName=Serviteur id=41 zone=PLAY zonePos=1 cardId=BG_PAR player=9] CardID=BG_PAR",
            "tag=CARDTYPE value=MINION", "tag=HEALTH value=4",
            "SHOW_ENTITY - Updating Entity=[entityName=Autre id=42 zone=PLAY zonePos=1 cardId=BG_OTHER player=10] CardID=BG_OTHER",
            "tag=CARDTYPE value=MINION", "tag=HEALTH value=4",
            "SHOW_ENTITY - Updating Entity=[entityName=Copie id=43 zone=HAND zonePos=1 cardId=BG_A player=7] CardID=BG_A",
            "tag=CARDTYPE value=MINION", "tag=3145 value=1", "tag=3178 value=1",
            "TAG_CHANGE Entity=GameEntity tag=TURN value=1"
        };
        foreach (var line in setup) Power(line);
        var state = parser.Snapshot();
        Assert(state is { Mode: "Duo", Partner: { Hero: "BG_HERO_PARTNER", Tier: 4, FightsFirst: true },
            Deity: { Kind: DeityKind.NZoth, Attack: 3, Health: 5 } } &&
            state.Partner.Board is [{ Id: "BG_PAR" }] && state.Hand is [{ PartnerCopies: 2, PartnerPassable: true }],
            "duo confirmé, plateau du partenaire distinct, passe et Divinité lues dans le journal");
        Power("TAG_CHANGE Entity=43 tag=3185 value=1");
        Power("TAG_CHANGE Entity=43 tag=CONTROLLER value=9");
        Power("TAG_CHANGE Entity=43 tag=ZONE value=HAND");
        Power("TAG_CHANGE Entity=GameEntity tag=TURN value=2");
        var replay = parser.GetTimeline();
        Assert(replay is { Transfers: [{ Round: 1, Card: "BG_A", SentByYou: true }] } &&
            replay.Timeline[0].Partner is { Board: [{ Id: "BG_PAR" }] } &&
            replay.Improves(replay with { Transfers = null }), "transfert unique et sauvegarde du partenaire dans le replay");
        Power("CREATE_GAME");
        Assert(parser.GetTimeline() is null && parser.Snapshot().Partner is null, "isolation du partenaire entre deux parties");
    }
}


