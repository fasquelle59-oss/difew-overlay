using System.IO;
using System.Text.Json;
using System.Windows;

namespace Vigie;

internal static partial class Diagnostics
{
    internal static void AuditTavernHud(Application app, string journal, string output)
    {
        Directory.CreateDirectory(output);
        var report = Path.Combine(output, "taverne.json");
        try
        {
            var reader = new LogReader(learning: true);
            var replays = new Dictionary<string, Replay>();
            do
            {
                reader.Read(journal);
                foreach (var replay in reader.Replays) replays[replay.Id] = replay;
            } while (reader.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
            if (reader.CurrentReplayForAudit() is { } current) replays[current.Id] = current;
            var window = new MainWindow(new Storage(Path.Combine(output, "reglages")), isDemo: true);
            try { window.AuditTavernHud(replays.Values, report, output); }
            finally { window.Close(); }
            app.Shutdown(0);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            File.WriteAllText(report, ex.ToString());
            app.Shutdown(1);
        }
    }
}

public partial class MainWindow
{
    internal void AuditTavernHud(IEnumerable<Replay> replays, string report, string output)
    {
        var spec = new HudSpec(HudModule.Shop, "Aide taverne", "Gold", 350, 8);
        var comparisons = new List<object>();
        var actionCounts = new Dictionary<string, int>();
        var recommendations = new Dictionary<string, int>();
        int changed = 0, calls = 0, scored = 0;
        bool captured = false;
        var mixChecks = new List<object>();
        foreach (var replay in replays)
        {
            (ShopDecision Action, LiveState State, HudPanel Panel, HudLine[] Play)? previous = null;
            foreach (var decision in replay.Decisions ?? [])
            {
                if (decision is not { Context: { ChoicePending: false } context, Gold: >= 0, Round: > 0, Tier: >= 1 } ||
                    context.Shop.Any(offer => offer.SpecialOffer))
                {
                    previous = null;
                    continue;
                }
                var state = new LiveState(Active: true, Round: decision.Round, Tier: decision.Tier, Gold: decision.Gold,
                    Life: decision.Life, Armor: context.Armor, Board: context.Board, Shop: context.Shop,
                    Hand: context.Recruitment.Hand, Power: context.Recruitment.Power, Mode: "Solo",
                    MatchId: replay.Id, UpgradeCost: context.Recruitment.UpgradeCost,
                    RollCost: context.Recruitment.RollCost, ShopFrozen: context.Recruitment.Frozen);
                var play = RecruitmentPlay(state);
                var panel = TavernAdvice(state, RecruitAction.Monter, spec);
                if (state.Gold is int gold && state.UpgradeCost is int cost && state.Tier < 6 && gold - cost >= 3)
                    mixChecks.Add(new
                    {
                        state.Round, state.Tier, Gold = gold, Upgrade = cost, state.RollCost, state.ShopFrozen, state.Life, state.Armor,
                        Slots = state.Board?.Length, OffersWithPrice = state.Shop?.Count(offer => offer.Price is not null),
                        Scores = Scores(panel)
                    });
                if (panel.Lines.FirstOrDefault(line => line.Label == "UP")?.Value?.EndsWith('%') == true) scored++;
                if (tavernPlans.FirstOrDefault() is { } plan)
                    recommendations[plan.Action] = recommendations.GetValueOrDefault(plan.Action) + 1;
                if (previous is { } before && before.State.Round == state.Round &&
                    (before.State.Gold != state.Gold || before.State.Tier != state.Tier ||
                        !before.State.Shop!.SequenceEqual(state.Shop!) || !before.State.Board!.SequenceEqual(state.Board!)))
                {
                    if (ReferenceEquals(before.Panel, panel) || ReferenceEquals(before.Play, play))
                        throw new InvalidOperationException("Le HUD a réutilisé un conseil après un changement du recrutement.");
                    calls++;
                    var oldScores = Scores(before.Panel);
                    var newScores = Scores(panel);
                    if (!oldScores.SequenceEqual(newScores)) changed++;
                    actionCounts[before.Action.Action] = actionCounts.GetValueOrDefault(before.Action.Action) + 1;
                    comparisons.Add(new { before.Action.Action, state.Round, OrAvant = before.State.Gold,
                        OrApres = state.Gold, NiveauAvant = before.State.Tier, NiveauApres = state.Tier, oldScores, newScores });
                }
                if (!captured && panel.Lines.FirstOrDefault(line => line.Label == "UP")?.Value?.EndsWith('%') == true)
                {
                    var surface = HudArtwork.Make(panel, out _, null);
                    surface.Measure(new Size(spec.Width, panel.Height));
                    surface.Arrange(new Rect(0, 0, spec.Width, panel.Height));
                    Diagnostics.Capture(surface, Path.Combine(output, "survol-montée.png"));
                    captured = true;
                }
                previous = (decision, state, panel, play);
            }
        }
        if (!captured || calls == 0) throw new InvalidOperationException("Le journal ne couvre pas assez de recrutements et de montées abordables.");
        File.WriteAllText(report, JsonSerializer.Serialize(new { calls, changed, scored, actionCounts, recommendations, mixChecks, comparisons },
            new JsonSerializerOptions { WriteIndented = true }));

        static string[] Scores(HudPanel panel) => panel.Lines.Where(line => line.Label is "UP" or "ROLL" or "MIX" ||
            line.Label.StartsWith("Conseil", StringComparison.Ordinal)).Select(line => line.Label + " " + line.Value).ToArray();
    }
}
