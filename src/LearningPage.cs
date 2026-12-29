using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Vigie;

public partial class MainWindow
{
    private FrameworkElement LearningPanel(Action back)
    {
        var inbox = new LearningInbox(storage);
        var panel = new StackPanel();
        var list = new StackPanel();
        var detail = new StackPanel { Visibility = Visibility.Collapsed };
        var status = T("", 13, "Muted", bottom: 8);
        var pick = Btn("Importer des parties IA", main: true);
        var readLocal = Btn("Lire mon dossier IA");
        pick.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog
            {
                Title = "Importer IA-parties.zip ou les JSON des parties",
                Filter = "Parties IA (*.zip;*.json)|*.zip;*.json",
                Multiselect = true
            };
            if (dialog.ShowDialog(this) == true) Import(dialog.FileNames);
        };
        var local = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Parties"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "IA", "Parties")
        }.FirstOrDefault(Directory.Exists);
        readLocal.Click += (_, _) =>
        {
            try
            {
                var files = Directory.GetFiles(local!, "partie-*.json");
                if (files.Length == 0) { status.Text = "Le dossier IA ne contient encore aucune partie terminée."; return; }
                Import(files);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = "Le dossier IA n’est pas accessible.";
            }
        };
        readLocal.Visibility = local is null ? Visibility.Collapsed : Visibility.Visible;
        var commands = Wrap();
        commands.Children.Add(Btn("Retour à l’historique", back));
        commands.Children.Add(pick);
        commands.Children.Add(readLocal);
        Add(panel, T("Parties IA", 22, "Mint", true, bottom: 7), commands, status, list, detail);
        DrawList();
        return Panel(panel);

        async void Import(string[] files)
        {
            pick.IsEnabled = readLocal.IsEnabled = false;
            status.Text = "Lecture des parties IA…";
            try
            {
                var result = await Task.Run(() => inbox.Import(files));
                if (closed) return;
                status.Text = $"Ajoutées {result.Added}   ·   Déjà présentes {result.Duplicates}   ·   Illisibles {result.Rejected}";
                DrawList();
            }
            finally { pick.IsEnabled = readLocal.IsEnabled = true; }
        }

        void DrawList()
        {
            detail.Visibility = Visibility.Collapsed;
            list.Visibility = Visibility.Visible;
            list.Children.Clear();
            var entries = inbox.List();
            if (entries.Length == 0)
            {
                list.Children.Add(T("Ajoute le ZIP renvoyé par tes amis ou les fichiers partie-*.json du dossier IA → Parties.", 14, "Muted"));
                return;
            }
            var aggregate = Wrap();
            foreach (var group in entries.GroupBy(item => item.Mode))
            {
                int top = group.Key == "Solo" ? 4 : group.Key == "Duo" ? 2 : 0;
                string finish = top == 0 ? "" : $" · Top {top} {group.Count(item => item.Place <= top)}/{group.Count()}";
                aggregate.Children.Add(T($"{group.Key} · {group.Count()} partie(s) · {group.Sum(item => item.Decisions)} décisions{finish}",
                    14, "Gold", true, right: 12, bottom: 7));
            }
            list.Children.Add(aggregate);
            list.Children.Add(ForecastCohortPanel(entries));
            var trends = new StackPanel();
            foreach (var group in entries.GroupBy(item => item.Mode))
            {
                var timing = group.Select(item => item.Tier4Round).OfType<int>().Order().ToArray();
                string tier = timing.Length == 0 ? "" : $" · arrivée type en taverne 4 au tour {Median(timing):0.#} ({timing.Length} observées)";
                trends.Children.Add(T($"{group.Key} · {group.Average(item => item.Refreshes):0.#} actualisations par partie{tier}",
                    12, "Muted", bottom: 5));
            }
            var purchases = entries.SelectMany(item => item.Bought.GroupBy(card => card, StringComparer.Ordinal)
                .Select(cards => (Card: cards.Key, Purchases: cards.Count())))
                .GroupBy(item => item.Card).Select(group => (Card: group.Key, Games: group.Count(), Purchases: group.Sum(item => item.Purchases)))
                .OrderByDescending(item => item.Games).ThenByDescending(item => item.Purchases).Take(8).ToArray();
            if (purchases.Length > 0)
            {
                var chips = Wrap();
                foreach (var card in purchases)
                {
                    var chip = Wrap();
                    if (Face(card.Card) is { } face) chip.Children.Add(HudCardArt.Tile(face, hudArt, 24, 21));
                    chip.Children.Add(T($"{DisplayName(card.Card)} · {card.Purchases} achat(s) dans {card.Games} partie(s)",
                        12, "Ink", top: 3, right: 12, bottom: 5));
                    chips.Children.Add(chip);
                }
                Add(trends, T("Serviteurs les plus achetés", 13, "Mint", true, bottom: 5), chips);
            }
            list.Children.Add(new Expander
            {
                Header = "Habitudes observées", Content = trends, Foreground = B("Ink"),
                Margin = new Thickness(0, 3, 0, 8)
            });
            foreach (var item in entries)
            {
                var row = new DockPanel();
                var open = Btn("Analyser", () => Show(item));
                DockPanel.SetDock(open, Dock.Right);
                row.Children.Add(open);
                row.Children.Add(T($"{HeroName(item.Hero)}  ·  {item.Mode}  ·  #{item.Place}  ·  {item.Decisions} décisions", 14, strong: true));
                list.Children.Add(Panel(row, 10));
            }
        }

        void Show(LearningEntry entry)
        {
            if (inbox.Open(entry.File) is not { } game) return;
            detail.Children.Clear();
            list.Visibility = Visibility.Collapsed;
            detail.Visibility = Visibility.Visible;
            var header = new DockPanel();
            var close = Btn("Retour aux parties IA", DrawList);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(T($"{HeroName(game.Heros)}  ·  {game.Mode}  ·  #{game.Place}", 19, "Gold", true));
            var decisions = game.Decisions.OrderBy(choice => choice.Ordre).ToArray();
            var actions = Wrap();
            foreach (var group in decisions.GroupBy(choice => choice.Action).OrderByDescending(group => group.Count()))
                actions.Children.Add(T($"{group.Key} · {group.Count()}", 12, "Muted", right: 12, bottom: 4));
            var replay = LearningInbox.ToReplay(game, catalog);
            Add(detail, header, actions, ReplayCoachPanel(replay, game.Mode));
            var combat = game.Combats ?? [];
            if (combat.Length > 0)
                detail.Children.Add(T($"Combats observés · {combat.Count(item => item.Issue == "Victoire")} V / " +
                    $"{combat.Count(item => item.Issue == "Égalité")} É / {combat.Count(item => item.Issue == "Défaite")} D",
                    13, "Muted", bottom: 8));
            if (combat.Any(item => item.PrevisionsHud is { Length: > 0 }))
                detail.Children.Add(ForecastComparison(combat));
            var rounds = decisions.Select(choice => choice.Tour).Distinct().Order().ToArray();
            var labels = rounds.Select(round => round == 0 ? "Choix du héros" : $"Tour {round}").ToArray();
            var eventList = new StackPanel();
            detail.Children.Add(Choice(labels, labels[0], "Choisir un tour importé", value => DrawRound(Array.IndexOf(labels, value))));
            detail.Children.Add(eventList);
            DrawRound(0);
            Scroll.ScrollToTop();

            void DrawRound(int index)
            {
                if (index < 0) return;
                eventList.Children.Clear();
                foreach (var choice in decisions.Where(choice => choice.Tour == rounds[index]))
                {
                    var label = new[] { choice.CarteJouee, choice.Cible }.OfType<string>().Distinct().Select(DisplayName).ToArray();
                    var item = new Expander
                    {
                        Header = $"{choice.Action}{(label.Length > 0 ? " · " + string.Join(" → ", label) : "")} · {Val(choice.Or)} or",
                        Foreground = B("Ink"), Margin = new Thickness(0, 4, 0, 2)
                    };
                    item.Expanded += (_, args) =>
                    {
                        if (args.OriginalSource == item) item.Content ??= DecisionDetail(choice);
                    };
                    eventList.Children.Add(item);
                }
            }

            FrameworkElement DecisionDetail(CapturedDecision choice)
            {
                var state = new StackPanel();
                state.Children.Add(T($"Or {Val(choice.Or)} · Taverne {Val(choice.Niveau)} · Vie {Val(choice.Vie)} · Armure {Val(choice.Armure)}",
                    13, "Gold", bottom: 6));
                if (choice.ChoixProposes is { Length: > 0 } options)
                    state.Children.Add(T("Choix proposés · " + string.Join(" / ", options.Select(id => id is null ? "Carte inconnue" : DisplayName(id))),
                        12, "Mint", bottom: 6));
                if (choice.Boutique is not null || choice.Plateau is not null)
                    state.Children.Add(Split(BoardPanel("Boutique avant l’action", LearningInbox.Cards(choice.Boutique, catalog),
                        "Boutique indisponible.", offers: true), BoardPanel("Plateau avant l’action",
                        LearningInbox.Cards(choice.Plateau, catalog), "Plateau vide ou indisponible.")));
                if (choice.Main is { Length: > 0 })
                    state.Children.Add(BoardPanel("Main avant l’action", LearningInbox.Cards(choice.Main, catalog), "Main vide."));
                return state;
            }
        }

        string HeroName(string? id) => id is null ? "Héros inconnu" : DisplayName(id);
        static double Median(int[] sorted) => (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2d;
    }

    private FrameworkElement ForecastCohortPanel(LearningEntry[] entries)
    {
        var cohorts = LearningForecastReview.Build(entries);
        var content = new StackPanel();
        if (cohorts.Length == 0)
            content.Children.Add(T("Le bilan se remplit à partir des exports qui contiennent les prévisions du HUD.", 13, "Muted"));
        else
            Add(content, T("Score de Brier · plus bas = meilleur. Référence uniforme 0,667.", 12, "Muted", bottom: 6));
        foreach (var cohort in cohorts)
        {
            var group = new StackPanel();
            Add(group, T($"{cohort.Mode} · {cohort.Version}", 15, "Gold", true, bottom: 5));
            if (cohort.Paired.Length > 0)
                group.Children.Add(T($"Mêmes combats · {cohort.Paired.Length} · Brier ouverture {cohort.Paired.Average(item => item.Opening):F3}" +
                    $" · après la première attaque {cohort.Paired.Average(item => item.FirstAttack):F3}", 13, "Mint", bottom: 7));
            Add(group, Phase(LearningForecastReview.Opening, cohort.Opening),
                Phase(LearningForecastReview.FirstAttack, cohort.FirstAttack));
            content.Children.Add(Panel(group, 10));
        }
        return new Expander
        {
            Header = "Bilan des prévisions IA", Content = content, Foreground = B("Ink"),
            Margin = new Thickness(0, 3, 0, 8)
        };

        FrameworkElement Phase(string title, LearningForecastPhase phase)
        {
            var panel = new StackPanel();
            var score = phase.Score is double brier ? brier.ToString("F3") : "—";
            Add(panel, T(title, 13, strong: true, bottom: 3),
                T($"{phase.Cases.Length} combats comparés · {phase.Unknown} sans résultat exploitable · Brier {score}" +
                    $" · {phase.Surprises} issues sous 20 % · {phase.Cases.Count(item => item.Snapshot.Partielle)} simulations partielles",
                    12, "Muted", bottom: 4));
            if (phase.Cases.Length > 0)
            {
                string[] choices = ["Victoire", "Égalité", "Défaite"];
                var rows = new StackPanel();
                panel.Children.Add(Choice(choices, choices[0], "Choisir l’issue à comparer", value => Draw(Array.IndexOf(choices, value))));
                panel.Children.Add(rows);
                Draw(0);

                void Draw(int index)
                {
                    if (index < 0) return;
                    rows.Children.Clear();
                    var outcome = new[] { BattleOutcome.Win, BattleOutcome.Draw, BattleOutcome.Loss }[index];
                    foreach (var band in LearningForecastReview.Bands(phase, outcome))
                    {
                        string upper = band.ToPercent == 100 ? "100 %" : $"moins de {band.ToPercent} %";
                        rows.Children.Add(T($"{band.FromPercent} % à {upper} · {band.Count} combats · " +
                            $"annoncé {band.Predicted:P1} · observé {band.Observed:P1}", 12, top: 3));
                    }
                }
            }
            return Panel(panel, 9);
        }
    }

    private FrameworkElement ForecastComparison(CapturedCombat[] combats)
    {
        var paired = combats.Where(combat => combat.PrevisionsHud is { Length: > 0 }).OrderBy(combat => combat.Tour).ToArray();
        int surprises = paired.Count(combat => combat.PrevisionsHud!.First().Chance(combat.Issue) is < .2);
        var content = new StackPanel();
        foreach (var combat in paired)
        {
            var body = new StackPanel();
            var forecasts = combat.PrevisionsHud!;
            var first = forecasts[0];
            bool surprise = first.Chance(combat.Issue) is < .2;
            body.Children.Add(T($"Tour {(combat.Tour + 1) / 2} · Résultat {combat.Issue ?? "Inconnu"}" +
                (surprise ? " · Issue peu probable selon le HUD" : ""), 14, surprise ? "HudOrange" : "Gold", true, bottom: 4));
            foreach (var forecast in forecasts)
                body.Children.Add(T($"{forecast.Phase} · Victoire {forecast.Victoire} · Égalité {forecast.Egalite} · Défaite {forecast.Defaite}" +
                    (forecast.Partielle ? " · Simulation partielle" : ""), 12, "Ink", bottom: 3));
            content.Children.Add(Panel(body, 9));
        }
        return new Expander
        {
            Header = $"Prévisions du HUD · {paired.Length} combat(s) · {surprises} issue(s) sous 20 % à la première estimation",
            Content = content, Foreground = B("Ink"), Margin = new Thickness(0, 0, 0, 8)
        };
    }
}
