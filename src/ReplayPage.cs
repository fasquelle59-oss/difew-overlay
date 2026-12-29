using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Vigie;

public partial class MainWindow
{
    private FrameworkElement ReplayCoachPanel(Replay replay, string mode)
    {
        var coach = new StackPanel();
        coach.Children.Add(T("Coach d’après-partie", 19, "Mint", true, bottom: 5));
        var decisions = ReplayCoach.Analyse(replay, catalog, mode);
        if (decisions.Length == 0)
        {
            coach.Children.Add(T("Les décisions enregistrées ne suffisent pas à faire ressortir un conseil de recrutement.", 13, "Muted"));
            return Panel(coach);
        }

        coach.Children.Add(T("Conseils basés sur la boutique et le plateau avant chaque décision. Le coach évalue le recrutement sans utiliser le résultat des combats.",
            12, "Muted", bottom: 9));
        foreach (var decision in decisions)
        {
            var row = new StackPanel();
            int cost = decision.Gold - decision.Next.Gold;
            string estimate = decision.Next.Estimated ? " (estimation)" : "";
            Add(row,
                T($"Tour {decision.Round}  ·  Or disponible {decision.Gold}  ·  Taverne {decision.Tier}",
                    14, "Gold", true, bottom: 4),
                T($"Ton choix · {decision.Played}", 13, bottom: 4),
                T(decision.ConfirmsChoice ? "Le coach valide ce choix" : "Alternative conseillée", 12, "Muted", true),
                T($"{decision.Next.Label}  ·  {cost} or{estimate}  ·  reste {decision.Next.Gold}",
                    15, "Mint", true, bottom: 4),
                T(string.Join("  ·  ", decision.Reasons), 12, "Muted", bottom: 5));
            if (decision.Historical)
                row.Children.Add(T("Replay ancien · statistiques de base du catalogue utilisées.", 11, "Muted", bottom: 4));

            var offers = Wrap();
            foreach (var offer in decision.Shop)
            {
                var name = Face(offer.Id)?.Name ?? offer.Name;
                bool target = decision.Next is { Kind: TurnStepKind.Buy, Slot: int slot } && slot == offer.Slot;
                var badge = Wrap();
                if (Face(offer.Id) is { } face)
                    badge.Children.Add(HudCardArt.Tile(face, hudArt, 26, 22));
                badge.Children.Add(T(name, 11, target ? "Mint" : "Ink", target, top: 3));
                offers.Children.Add(new Border
                {
                    Child = badge, Padding = new Thickness(4, 2, 5, 2), Margin = new Thickness(0, 0, 5, 4),
                    BorderThickness = new Thickness(target ? 1 : 0), BorderBrush = B("Mint"), CornerRadius = new CornerRadius(5)
                });
            }
            row.Children.Add(offers);
            coach.Children.Add(Panel(row));
        }
        return Panel(coach);
    }

    private Expander ReplayReviewPanel(Replay replay, Partie game, Action<int> select)
    {
        var review = ReplayReview.Summarize(replay, catalog);
        var content = new StackPanel();
        string placement = game.Mode == "Duo" ? "Place de l’équipe" : "Place finale";
        int known = review.Combats.Count(x => x.Outcome != BattleOutcome.Unknown);
        Add(content, T($"{placement} · #{game.Place}    ·    {known} {(known == 1 ? "issue de combat reconstituée" : "issues de combat reconstituées")}",
            15, "Gold", true, top: 5, bottom: 8));
        if (review.Turns.Length > 0)
        {
            Add(content, T("Économie observée par tour", 14, strong: true, bottom: 4),
                T("Or au dernier relevé du recrutement · achats, actualisations et montées capturés par le journal.", 12, "Muted", bottom: 6));
            foreach (var turn in review.Turns)
            {
                var moment = turn.Snapshot;
                string text = $"Tour {moment.Round} · or {Val(moment.Gold)} · niveau {Val(moment.Level)}" +
                    $" · achats {turn.Purchases} · actualisations {turn.Rolls} · montées {turn.Upgrades}";
                var row = Btn(text, () => select(turn.Moment));
                row.HorizontalAlignment = HorizontalAlignment.Left;
                row.Margin = new Thickness(0, 0, 0, 4);
                content.Children.Add(row);
            }
        }
        var alternatives = review.Turns.Where(t => t.OfferedTriples.Length > 0).ToArray();
        var hardest = review.Combats.Where(c => c is { Outcome: BattleOutcome.Loss, HeroDamage: > 0 })
            .MaxBy(c => c.HeroDamage);
        if (alternatives.Length > 0 || hardest is not null)
            content.Children.Add(T("Décisions et combats à revoir", 14, strong: true, top: 8, bottom: 5));
        foreach (var turn in alternatives)
        {
            var cards = turn.OfferedTriples.Select(id => DisplayName(id));
            content.Children.Add(Btn($"Tour {turn.Snapshot.Round} · triple possible avant une relance · {string.Join(", ", cards)}",
                () => select(turn.Moment)));
        }
        if (hardest is not null)
        {
            int round = replay.Timeline[hardest.Moment].Round;
            content.Children.Add(Btn($"Tour {round} · plus gros coup confirmé · {hardest.HeroDamage} dégâts",
                () => select(hardest.Moment)));
        }
        if (review.Turns.Length == 0 && known == 0)
            content.Children.Add(T("Les données du replay sont trop limitées pour ce bilan.", 13, "Muted"));
        return new Expander
        {
            Header = "Bilan de la partie", Content = content, Foreground = B("Ink"), Margin = new Thickness(0, 0, 0, 8)
        };
    }

    private StackPanel ReplayHighlights(Replay replay, Action<int> select)
    {
        var panel = new StackPanel();
        var chips = Wrap();
        var rounds = replay.Timeline.Select((m, i) => (Moment: m, Index: i))
            .Where(x => x.Moment.Phase == "Recrutement").ToArray();
        var decisions = replay.Decisions ?? [];
        var mostRolls = rounds.Select(x => (x.Moment.Round, x.Index,
                Count: decisions.Count(d => d.Round == x.Moment.Round && d.Action == "Actualisation")))
            .OrderByDescending(x => x.Count).FirstOrDefault();
        if (mostRolls.Count > 0) chips.Children.Add(Btn($"Tour {mostRolls.Round} · {mostRolls.Count} actualisations", () => select(mostRolls.Index)));
        var longest = (replay.Combats ?? []).Where(c => c.Moment >= 0 && c.Moment < replay.Timeline.Length)
            .MaxBy(x => x.Steps.Length);
        if (longest is not null)
            chips.Children.Add(Btn($"Tour {replay.Timeline[longest.Moment].Round} · {longest.Steps.Length} attaques", () => select(longest.Moment)));
        if (chips.Children.Count > 0)
        {
            chips.Margin = new Thickness(0, 0, 0, 10);
            Add(panel, T("Tours à revoir", 14, strong: true, bottom: 5), chips);
        }
        return panel;
    }

    private FrameworkElement ReplayHealth(ReplayMoment[] moments, Action<int> select)
    {
        var points = moments.Select((m, i) => (Moment: m, Index: i))
            .Where(x => x.Moment.Phase == "Recrutement" && x.Moment.Life is not null).ToArray();
        if (points.Length == 0) return new Border();
        const int height = 50;
        var max = Math.Max(1, points.Max(x => Math.Max(0, x.Moment.Life!.Value) + Math.Max(0, x.Moment.Armor ?? 0)));
        var bars = Wrap();
        foreach (var (moment, index) in points)
        {
            double life = height * (double)Math.Max(0, moment.Life!.Value) / max;
            double armor = height * (double)Math.Max(0, moment.Armor ?? 0) / max;
            var values = new StackPanel { Width = 16, VerticalAlignment = VerticalAlignment.Bottom };
            if (armor > 0) values.Children.Add(new Border { Background = B("Violet"), Height = armor });
            values.Children.Add(new Border { Background = B("Mint"), Height = life });
            var chart = new Grid { Height = height };
            chart.Children.Add(values);
            var bar = new StackPanel();
            Add(bar, chart, T(moment.Round.ToString(), 10, "Muted", top: 4));
            var button = Btn(bar, () => select(index));
            button.Padding = new Thickness(5, 6, 5, 4);
            button.Margin = new Thickness(0, 0, 3, 5);
            string label = $"Tour {moment.Round} · Vie {moment.Life} · Armure {Val(moment.Armor)}";
            button.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            bars.Children.Add(button);
        }
        var panel = new StackPanel();
        Add(panel, T("Vie au recrutement par tour", 14, strong: true, bottom: 4), bars,
            T("Vert · vie    Violet · armure renseignée", 11, "Muted", bottom: 8));
        return panel;
    }

    private FrameworkElement CombatPlayback(CombatTrace trace)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var report = new StackPanel();
        int index = 0;
        int last = trace.Steps.Length - (trace.Resolved is null ? 1 : 0);
        var counter = T("", 13, "Muted", right: 12);
        var controls = Wrap();
        var back = new Button { Content = "‹ Précédent", Margin = new Thickness(0, 0, 8, 0) };
        var forward = new Button { Content = "Suivant ›", Margin = new Thickness(0, 0, 8, 0) };
        var end = new Button { Content = "Dernière étape", Margin = new Thickness(0, 0, 8, 0) };
        back.Click += (_, _) => { index--; Show(); };
        forward.Click += (_, _) => { index++; Show(); };
        end.Click += (_, _) => { index = last; Show(); };
        controls.Children.Add(back);
        controls.Children.Add(forward);
        controls.Children.Add(end);
        controls.Children.Add(counter);
        Add(panel, T("Attaque par attaque", 17, strong: true, bottom: 8), controls, report);
        if (trace.Truncated || !trace.EndObserved)
            panel.Children.Add(T(trace.Truncated ? "La limite de capture a été atteinte." : "Fin du combat non confirmée dans ce journal.",
                12, "Gold", top: 8));
        Show();
        return Panel(panel);

        void Show()
        {
            report.Children.Clear();
            back.IsEnabled = index > 0;
            end.IsEnabled = forward.IsEnabled = index < last;
            CombatStep? step = index < trace.Steps.Length ? trace.Steps[index] : null;
            counter.Text = step is null ? $"{trace.Steps.Length} attaques observées" : $"{index + 1} / {trace.Steps.Length}";
            var field = step?.Field ?? trace.Resolved!;
            var title = step is null ? "Après la dernière attaque observée" :
                $"{DisplayName(step.Attacker.Card)} → {DisplayName(step.Defender.Card)}";
            report.Children.Add(T(title, 18, step is null ? "Violet" : step.FriendlyAttack ? "Mint" : "Gold", true, top: 10, bottom: 5));
            if (step is { HeroStrike: true })
            {
                string actor = step.FriendlyAttack ? "Héros adverse" : "Votre héros";
                report.Children.Add(T($"{actor} après le coup · Vie {Val(step.HeroLifeAfter)} · Armure {Val(step.HeroArmorAfter)}",
                    13, "Muted", bottom: 5));
            }
            if (step is null)
                report.Children.Add(T("Dernier état relevé à la clôture du bloc d’attaque.", 12, "Muted", bottom: 5));
            CombatRow(report, "Adversaire", field.Opposing, "Gold", step);
            CombatRow(report, "Vous", field.Friendly, "Mint", step);
        }
    }

    private void CombatRow(StackPanel parent, string title, CombatPiece[] units, string color, CombatStep? step)
    {
        parent.Children.Add(T(title, 13, color, true, top: 8, bottom: 4));
        if (units.Length == 0)
        {
            parent.Children.Add(T("Aucun serviteur relevé à cette étape.", 12, "Muted"));
            return;
        }
        var row = new UniformGrid { Rows = 1, Columns = 7 };
        foreach (var unit in units)
        {
            string? role = unit.Instance == step?.Attacker.Instance ? "Attaque" : unit.Instance == step?.Defender.Instance ? "Défense" : null;
            var label = new StackPanel();
            var cardName = T(DisplayName(unit.Card), 12, strong: true);
            cardName.ToolTip = cardName.Text;
            cardName.MaxHeight = 42;
            Add(label, cardName, T($"{Val(unit.Attack)}/{Val(unit.Life)}{(unit.Shield ? " · Bouclier" : "")}",
                11, color, top: 4));
            if (role is not null) label.Children.Add(T(role, 11, "Ink", top: 3));
            row.Children.Add(new Border
            {
                Child = label, Background = B("Background"), BorderBrush = B(role is null ? "Line" : color),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6), Margin = new Thickness(0, 0, 4, 0)
            });
        }
        parent.Children.Add(row);
    }
}
