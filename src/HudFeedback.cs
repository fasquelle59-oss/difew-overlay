using System.Windows;
using System.Windows.Controls;

namespace Vigie;

internal sealed record AdviceOpportunity(string Match, int Round, int Gold, string Shop, string Action, string? Card);
internal sealed record AdviceCounts(int Comparable, int Aligned);
internal sealed record AdviceHistory(string[] Matches, Dictionary<string, AdviceCounts> Counts);

public partial class MainWindow
{
    private const string AdviceHistoryFile = "conseils-observes.json";
    private readonly Dictionary<(int Round, int Gold, string Shop), AdviceOpportunity> adviceOpportunities = [];
    private string? adviceMatch;
    private string? adviceSavedMatch;

    private void ObserveAdvice(LiveState state, RecruitOption option, string? card)
    {
        if (demo || state.MatchId is not string match || state.Gold is not int gold || state.Shop is not { Length: > 0 } shop) return;
        if (adviceMatch != match)
        {
            adviceMatch = match;
            adviceOpportunities.Clear();
        }
        string? action = option.Action switch
        {
            RecruitAction.Acheter when card is not null => "Achat",
            RecruitAction.Relancer => "Actualisation",
            RecruitAction.Monter => "Montée de taverne",
            RecruitAction.Geler when state.ShopFrozen == false => "Bascule du gel",
            _ => null
        };
        if (action is null || adviceOpportunities.Count >= 1000) return;
        string offers = string.Join(',', shop.Select(unit => unit.Id));
        adviceOpportunities.TryAdd((state.Round, gold, offers), new(match, state.Round, gold, offers, action, card));
    }

    private void SaveAdviceOutcomes(Replay replay)
    {
        if (adviceMatch != replay.Id || adviceSavedMatch == replay.Id || adviceOpportunities.Count == 0 ||
            replay.Decisions is not { Length: > 0 } decisions)
            return;
        var old = storage.Read(AdviceHistoryFile, new AdviceHistory([], []));
        if (old.Matches.Contains(replay.Id)) { adviceSavedMatch = replay.Id; return; }
        var matched = new HashSet<(int, int, string)>();
        foreach (var decision in decisions)
        {
            if (decision.Gold is not int gold) continue;
            if (decision.Action == "Achat" && decision.Target is null) continue;
            var context = (decision.Round, gold, string.Join(',', decision.Shop));
            if (!adviceOpportunities.TryGetValue(context, out var advised) || !matched.Add(context)) continue;
            var counts = old.Counts.GetValueOrDefault(advised.Action) ?? new AdviceCounts(0, 0);
            bool aligned = decision.Action == advised.Action && (advised.Card is null || advised.Card == decision.Target);
            old.Counts[advised.Action] = new(counts.Comparable + 1, counts.Aligned + (aligned ? 1 : 0));
        }
        if (matched.Count == 0) return;
        var next = old with { Matches = old.Matches.Append(replay.Id).TakeLast(1000).ToArray() };
        Persist(() => storage.Write(AdviceHistoryFile, next));
        adviceSavedMatch = replay.Id;
    }

    private Border FeedbackPanel()
    {
        var body = new StackPanel();
        var result = T("", 12, "Mint", top: 5);
        Add(body, T("Améliorations de Difew", 19, strong: true, bottom: 4),
            T("Préparez un résumé local tiré des conseils comparables à vos actions et du placement de vos panneaux.", 12, "Muted", bottom: 5),
            Btn("Copier les propositions d’amélioration", () =>
            {
                var data = storage.Read(AdviceHistoryFile, new AdviceHistory([], []));
                var output = new List<string> { "# Observations locales sur Difew Overlay" };
                var groups = data.Counts.Where(item => item.Value.Comparable >= 5).OrderByDescending(item => item.Value.Comparable).ToArray();
                if (groups.Length == 0) output.Add("Échantillon insuffisant pour proposer un ajustement des conseils de taverne.");
                foreach (var (action, counts) in groups)
                    output.Add($"- {action} · {counts.Aligned}/{counts.Comparable} actions observées concordent avec le conseil. " +
                        (counts.Aligned * 2 < counts.Comparable ? "Examiner la formulation et les alternatives proposées dans ce contexte." :
                        "Garder ce conseil comme point de comparaison pour les prochains essais."));
                foreach (var (module, count) in prefs.HudMoves.Where(item => item.Value >= 3).OrderByDescending(item => item.Value))
                    output.Add($"- Panneau {HudLayout.Modules.Single(spec => spec.Module == module).Label} déplacé {count} fois. Examiner son placement par défaut.");
                output.Add("Les rapprochements utilisent le tour, l’or et les offres du journal. Ils ne mesurent pas l’effet d’un conseil sur le classement.");
                try
                {
                    Clipboard.SetText(string.Join(Environment.NewLine, output));
                    result.Text = "Résumé copié.";
                }
                catch (System.Runtime.InteropServices.COMException) { result.Text = "Le presse-papiers est temporairement indisponible."; }
            }), result);
        return Panel(body);
    }
}
