using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Vigie;

public partial class MainWindow
{
    private string historyMode = "Tous";
    private bool importingHistory;
    private string historyImportStatus = "";

    private void History(Partie? autoReplay = null)
    {
        Heading("Historique des parties", "Retrouvez vos classements et vos LP. Cliquez sur les LP d’une partie pour saisir ou corriger la variation affichée en jeu.");
        var heading = PageBody.Children.OfType<UIElement>().ToArray();
        var summary = new StackPanel();
        var entry = new StackPanel();
        var summaryPanel = Panel(summary);
        var entryPanel = Panel(entry);
        var table = new StackPanel();
        var replayPanel = new StackPanel();
        var filter = Wrap();
        filter.Children.Add(Choice(["Tous", "Solo", "Duo", "Mode non précisé"], historyMode, "Filtrer par mode", value => { historyMode = value; Draw(); }));
        filter.Children.Add(Btn("Exporter en CSV", ExportHistory));
        var import = Btn("Lire les anciens journaux", ImportHistory);
        import.IsEnabled = !importingHistory;
        filter.Children.Add(import);
        filter.Children.Add(Btn("Parties IA", () =>
        {
            summaryPanel.Visibility = entryPanel.Visibility = Visibility.Collapsed;
            foreach (var element in heading) element.Visibility = Visibility.Collapsed;
            replayPanel.Children.Clear();
            replayPanel.Children.Add(LearningPanel(() => { CloseReplay(); Scroll.ScrollToTop(); }));
            Scroll.ScrollToTop();
        }));
        filter.Children.Add(Btn("Partage communautaire", () =>
        {
            summaryPanel.Visibility = entryPanel.Visibility = Visibility.Collapsed;
            foreach (var element in heading) element.Visibility = Visibility.Collapsed;
            replayPanel.Children.Clear();
            replayPanel.Children.Add(CommunityPanel(() => { CloseReplay(); Scroll.ScrollToTop(); }));
            Scroll.ScrollToTop();
        }));
        filter.Children.Add(Btn("Bilan du simulateur", () =>
        {
            summaryPanel.Visibility = entryPanel.Visibility = Visibility.Collapsed;
            foreach (var element in heading) element.Visibility = Visibility.Collapsed;
            replayPanel.Children.Clear();
            replayPanel.Children.Add(ForecastReviewPanel(() => { CloseReplay(); Scroll.ScrollToTop(); }));
            Scroll.ScrollToTop();
        }));
        Add(summary, filter);
        if (historyImportStatus.Length > 0) summary.Children.Add(T(historyImportStatus, 12, "Violet", top: 5));
        summary.Children.Add(table);
        PageBody.Children.Add(summaryPanel);
        PageBody.Children.Add(replayPanel);

        var hero = Input("", "Héros");
        var rank = Input("", "Place finale");
        var mmr = Input("", "Variation de cote");
        var note = Input("", "Note de partie");
        var fields = Wrap();
        string mode = "Solo";
        fields.Children.Add(Field("Héros", hero, 178));
        fields.Children.Add(Field("Place", rank, 83));
        fields.Children.Add(Field("LP ±", mmr, 88));
        fields.Children.Add(Field("Note", note, 180));
        fields.Children.Add(Choice(["Solo", "Duo", "Mode non précisé"], mode, "Mode de la partie", item => mode = item));
        var result = T("", 12, "Gold", top: 6);
        Add(entry, T("Ajouter une partie", 18, strong: true, bottom: 9), fields, Btn("Enregistrer la partie", () =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(hero.Text)) throw new FormatException("Indiquez le nom du héros.");
                int place = Number(rank.Text, "La place", 1, mode == "Duo" ? 4 : 8);
                int? change = ParseHistoryPoints(mmr.Text);
                games.Add(new(DateTime.Now, hero.Text.Trim(), mode, place, change, note.Text.Trim()));
                SaveGames();
                hero.Clear(); rank.Clear(); mmr.Clear(); note.Clear();
                result.Text = "Partie enregistrée.";
                Draw();
            }
            catch (FormatException ex) { result.Text = ex.Message; }
        }, true), result);
        PageBody.Children.Add(entryPanel);
        Draw();
        if (autoReplay?.Source is { } source) OpenReplay(autoReplay, source);

        void Draw()
        {
            table.Children.Clear();
            CloseReplay();
            var items = games.Where(g => historyMode == "Tous" || g.Mode == historyMode).OrderByDescending(g => g.Date).ToArray();
            if (items.Length == 0) { table.Children.Add(T("Aucune partie enregistrée pour ce filtre.", 14, "Muted", top: 7)); return; }
            foreach (var group in items.GroupBy(g => g.Mode).OrderByDescending(g => g.Key == "Solo").ThenBy(g => g.Key))
            {
                var known = group.Where(g => g.Mmr is not null).ToArray();
                string points = known.Length == 0 ? "—" : known.Sum(g => g.Mmr!.Value).ToString("+0;-0;0");
                int count = group.Count();
                int cut = group.Key switch { "Solo" => 4, "Duo" => 2, _ => 0 };
                string top = cut == 0 ? "" : $" · Top {cut} {group.Count(g => g.Place <= cut) / (double)count:P0}";
                string mode = group.Key == "Duo" ? "Duos" : group.Key;
                table.Children.Add(T($"{mode} · {count} {(count == 1 ? "partie" : "parties")} · place moyenne {group.Average(g => g.Place):N1}" +
                    $" · Top 1 {group.Count(g => g.Place == 1) / (double)count:P0}{top} · bilan LP {points} ({known.Length}/{count})", 15, "Mint", true, top: 4));
            }
            var statistics = new Expander { Header = "Statistiques par héros", Foreground = B("Ink"), Margin = new Thickness(0, 7, 0, 3) };
            statistics.Content = T(string.Join(Environment.NewLine, items.GroupBy(g => (g.Hero, g.Mode)).OrderByDescending(g => g.Count())
                .Select(g => $"{g.Key.Hero} · {g.Key.Mode} · {g.Count()} partie(s) · place {g.Average(x => x.Place):N1} · Top 1 {g.Count(x => x.Place == 1) / (double)g.Count():P0}")), 13, "Muted", top: 5);
            table.Children.Add(statistics);
            foreach (var item in items.Take(100))
            {
                table.Children.Add(Divider());
                var row = new DockPanel();
                var place = T($"#{item.Place}", 21, "Gold", true, right: 11);
                DockPanel.SetDock(place, Dock.Left);
                row.Children.Add(place);
                var date = T(item.Date.ToString("g"), 12, "Muted");
                DockPanel.SetDock(date, Dock.Right);
                row.Children.Add(date);
                if (item.Source is { Length: 64 } id && id.All(Uri.IsHexDigit) && storage.Exists($"replay-{id}.json"))
                {
                    var replayButton = Btn("Revoir", () => OpenReplay(item, id));
                    DockPanel.SetDock(replayButton, Dock.Right);
                    row.Children.Add(replayButton);
                }
                var points = HistoryPointsButton(item, _ => Draw());
                DockPanel.SetDock(points, Dock.Right);
                row.Children.Add(points);
                var info = new StackPanel();
                Add(info, T(item.Hero, 14, strong: true), T($"{item.Mode} · {item.Note}", 12, "Muted"));
                row.Children.Add(info);
                table.Children.Add(row);
            }
            if (items.Length > 100) table.Children.Add(T("100 résultats affichés. L’export contient tout l’historique.", 12, "Muted", top: 8));
        }

        void CloseReplay()
        {
            historyReplaySource = null;
            replayPanel.Children.Clear();
            summaryPanel.Visibility = entryPanel.Visibility = Visibility.Visible;
            foreach (var element in heading) element.Visibility = Visibility.Visible;
        }

        void OpenReplay(Partie game, string id)
        {
            var replay = storage.Read<Replay?>($"replay-{id}.json", null);
            if (replay?.Timeline is not { Length: > 0 } moments) return;
            historyReplaySource = id;
            var body = new StackPanel();
            var detail = new StackPanel();
            var choices = moments.Select((m, i) => $"{i + 1} · Tour {m.Round} · {m.Phase}").ToArray();
            var momentPicker = Choice(choices, choices[0], "Choisir un moment du replay", value => ShowMoment(Array.IndexOf(choices, value)));
            var title = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var close = Btn("Retour à l’historique", () =>
            {
                CloseReplay();
                Scroll.ScrollToTop();
            });
            DockPanel.SetDock(close, Dock.Right);
            title.Children.Add(close);
            var points = HistoryPointsButton(game, updated => OpenReplay(updated, id));
            DockPanel.SetDock(points, Dock.Right);
            title.Children.Add(points);
            title.Children.Add(T(game.Hero + " · Replay", 23, strong: true, right: 12));
            var health = ReplayHealth(moments, moment => momentPicker.SelectedIndex = moment);
            var highlights = ReplayHighlights(replay, moment => momentPicker.SelectedIndex = moment);
            Add(body, title, ReplayCoachPanel(replay, game.Mode),
                highlights.Children.Count == 0 ? health : Split(health, highlights, 2, 1),
                ReplayReviewPanel(replay, game, moment =>
                {
                    momentPicker.SelectedIndex = moment;
                    momentPicker.BringIntoView();
                }), momentPicker, detail);
            summaryPanel.Visibility = entryPanel.Visibility = Visibility.Collapsed;
            foreach (var element in heading) element.Visibility = Visibility.Collapsed;
            replayPanel.Children.Clear();
            replayPanel.Children.Add(Panel(body));
            ShowMoment(0);
            Scroll.ScrollToTop();

            void ShowMoment(int index)
            {
                var snapshot = moments[index];
                detail.Children.Clear();
                detail.Children.Add(T($"Vie {Val(snapshot.Life)} · Armure {Val(snapshot.Armor)} · Or {Val(snapshot.Gold)} · Niveau {Val(snapshot.Level)}",
                    14, "Gold", bottom: 8));
                if (snapshot.Deity is { } deity)
                    detail.Children.Add(T($"Divinité observée · {deity.Name} {deity.Stats} · éveil après {deity.Required} morts",
                        13, "Violet", bottom: 8));
                if (snapshot.Phase == "Combat")
                {
                    var trace = replay.Combats?.FirstOrDefault(c => c.Moment == index);
                    if (snapshot.Board.Length > 0 && snapshot.Opponent.Length > 0)
                        detail.Children.Add(Btn("Tester le combat dans le simulateur", () =>
                        {
                            if (simRunning) return;
                            var source = $"Tour {snapshot.Round} · {game.Hero} · issu du replay";
                            if (trace?.Opening is { Exchange: not null } opening &&
                                opening.Friendly.All(x => x.Health > 0) && opening.Enemy.All(x => x.Health > 0) &&
                                opening.Exchange.Fits(opening.Friendly.Length, opening.Enemy.Length))
                            {
                                UseObservedBoards(opening.Friendly, opening.Enemy, opening.Tier, opening.EnemyTier,
                                    opening.Life, opening.Armor, $"Plateaux au premier échange visible · {source}", opening.Cap,
                                    opening.FriendlyDeity, opening.EnemyDeity, opening.FriendlyHand, opening.FriendlyHandState, opening.UndeadAttack,
                                    opening.BloodGems, opening.Tentacles, opening.Secrets, opening.Beasts);
                                simulationOpening = opening.Exchange;
                                simulationSummonHands = ForecastInput.Prepare(opening, catalog, out _)?.SummonHands;
                                simulationRightHand = simulationSummonHands?.Enemy?.ToString() ?? "";
                            }
                            else
                            {
                                UseObservedBoards(snapshot.Board, snapshot.Opponent, snapshot.Level, snapshot.OpponentLevel,
                                    snapshot.Life, snapshot.Armor, $"Plateaux · {source}", snapshot.DamageCap,
                                    snapshot.Board.Any(x => DeitySpec.IsCard(x.Id)) ? null : snapshot.Deity);
                            }
                            Navigate(3);
                        }));
                    if (trace is not null)
                    {
                        if (trace.Outcome != BattleOutcome.Unknown)
                            detail.Children.Add(T("Issue reconstituée · " + OutcomeLabel(trace.Outcome), 13, "Mint", bottom: 8));
                        detail.Children.Add(CombatPlayback(trace));
                    }
                    else
                    {
                    detail.Children.Add(Split(BoardPanel("Plateau", snapshot.Board, "Aucun serviteur observé."),
                            BoardPanel("Adversaire", snapshot.Opponent, "Aucun serviteur observé.")));
                        detail.Children.Add(T(replay.Combats is null
                            ? "Relisez les anciens journaux pour enrichir ce replay avec les attaques."
                            : "Aucune attaque confirmée dans ce combat.", 13, "Muted", top: 10));
                    }
                    return;
                }
                if (snapshot.Phase != "Recrutement") return;
                if (snapshot.RecruitmentSeconds is int seconds)
                    detail.Children.Add(T("Durée observée du recrutement · " + TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss"),
                        13, "Muted", bottom: 8));
                detail.Children.Add(Split(BoardPanel("Plateau", snapshot.Board, "Aucun serviteur observé."),
                    BoardPanel("Taverne", snapshot.Shop, "Aucune carte observée.")));
                if (snapshot.Recruitment is { } known)
                {
                    var state = new LiveState(Hero: game.Hero, Round: snapshot.Round, Tier: snapshot.Level, Gold: snapshot.Gold,
                        Life: snapshot.Life, Armor: snapshot.Armor, Active: true, Mode: game.Mode, Board: snapshot.Board,
                        Shop: snapshot.Shop, Hand: known.Hand, UpgradeCost: known.UpgradeCost, Power: known.Power,
                        RollCost: known.RollCost, ShopFrozen: known.Frozen);
                    var review = Advisor.Review(state, catalog, [], prefs.StrategyPatch, prefs.RecruitmentExperience);
                    detail.Children.Add(Panel(RecruitmentPanel(state, review, null, historical: true), 12));
                }
                if (game.Mode == "Duo")
                    detail.Children.Add(Panel(PartnerPanel(snapshot.Partner, snapshot.Board, [],
                        (replay.Transfers ?? []).Where(x => x.Round == snapshot.Round), snapshot.Deity, snapshot.Gold), 12));
                if (game.Mode is "Solo" or "Duo" && CommunityModel.Fits(snapshot) &&
                    !moments.Skip(index + 1).Any(moment => moment.Round == snapshot.Round && moment.Phase == "Recrutement"))
                    detail.Children.Add(ReplayModelPanel(game.Mode, snapshot));
                var decisions = (replay.Decisions ?? []).Where(d => d.Round == snapshot.Round).ToArray();
                if (decisions.Length == 0) return;
                detail.Children.Add(T("Décisions observées", 15, strong: true, top: 8, bottom: 6));
                foreach (var decision in decisions)
                {
                    var item = new Expander
                    {
                        Header = decision.Action + (decision.Target is string card ? $" · {DisplayName(card)}" : ""),
                        Foreground = B("Ink"), Margin = new Thickness(0, 0, 0, 5)
                    };
                    item.Content = T($"Avant l’action · or {Val(decision.Gold)} · vie {Val(decision.Life)} · niveau {Val(decision.Tier)}\n" +
                        $"Boutique : {string.Join(" · ", decision.Shop.Select(DisplayName))}\n" +
                        $"Plateau : {string.Join(" · ", decision.Board.Select(DisplayName))}\n" +
                        $"Main : {string.Join(" · ", decision.Hand.Select(DisplayName))}", 12, "Muted", top: 5);
                    detail.Children.Add(item);
                }
            }
        }
    }

    private Border ForecastReviewPanel(Action back)
    {
        var body = new StackPanel();
        var content = new StackPanel();
        var title = new DockPanel();
        var close = Btn("Retour à l’historique", back);
        DockPanel.SetDock(close, Dock.Right);
        title.Children.Add(close);
        title.Children.Add(T("Bilan du simulateur", 23, strong: true, right: 12));
        var ids = games.Where(g => g.Mode == "Solo").OrderByDescending(g => g.Date)
            .Select(g => g.Source).OfType<string>().Where(id => id.Length == 64 && id.All(Uri.IsHexDigit))
            .Distinct().Where(id => storage.Exists($"replay-{id}.json")).Take(50).ToArray();
        var runRow = Wrap();
        var cancelRow = Wrap();
        if (ids.Length > 0) runRow.Children.Add(Btn("Calculer le bilan", Calculate, true));
        string replayCount = ids.Length == 1 ? "replay Solo disponible" : "replays Solo disponibles";
        Add(body, title, T(ids.Length == 0 ? "Aucun replay Solo disponible. Vous pouvez relire vos anciens journaux depuis l’historique."
                : $"{ids.Length} {replayCount} · jusqu’aux 50 plus récents",
                14, "Muted", top: 5, bottom: 10), runRow, cancelRow, content);
        return Panel(body);

        async void Calculate()
        {
            using var request = new CancellationTokenSource();
            var status = T($"Lecture de {ids.Length} replay(s)…", 13, "Muted", top: 6);
            var cancel = Btn("Annuler", request.Cancel);
            RoutedEventHandler unloaded = (_, _) => request.Cancel();
            body.Unloaded += unloaded;
            runRow.Visibility = Visibility.Collapsed;
            cancelRow.Children.Add(cancel);
            content.Children.Clear();
            content.Children.Add(status);
            var progress = new Progress<int>(value =>
            {
                if (!request.IsCancellationRequested)
                    status.Text = $"Replays traités · {value}/{ids.Length}";
            });
            try
            {
                var snapshot = catalog.Freeze();
                var review = await Task.Run(() => ForecastReview.Evaluate(ids
                    .Select(id => storage.Read<Replay?>($"replay-{id}.json", null)).OfType<Replay>(),
                    snapshot, request.Token, progress));
                request.Token.ThrowIfCancellationRequested();
                content.Children.Clear();
                RenderForecastReview(content, review);
            }
            catch (OperationCanceledException) { status.Text = "Calcul annulé."; }
            finally
            {
                body.Unloaded -= unloaded;
                cancelRow.Children.Clear();
                runRow.Visibility = Visibility.Visible;
            }
        }
    }

    private void RenderForecastReview(StackPanel content, ForecastReview review)
    {
        string compared = review.Scored.Length == 1 ? "combat comparé" : "combats comparés";
        string matches = review.MatchesScored == 1 ? "partie évaluée" : "parties évaluées";
        Add(content, Divider(), T($"{review.Scored.Length} {compared} sur {review.Total} · {review.MatchesScored} {matches}",
                18, "Gold", true, top: 5, bottom: 4),
            T($"Combats écartés · {review.MissingOpening} sans ouverture synchronisée · {review.UnknownOutcome} sans issue établie · " +
              $"{review.IncompleteInput} aux données incomplètes · {review.UnresolvedSimulation} avec essais non résolus",
                13, "Muted", bottom: 8));
        if (review.Score is not double score)
        {
            content.Children.Add(T("Aucun combat comparable. Relisez les anciens journaux pour enrichir vos replays.", 14, "Muted"));
            return;
        }
        var metrics = new StackPanel();
        Add(metrics, T(score.ToString("F3"), 31, "Mint", true),
            T("Score de Brier · plus bas = meilleur", 13, strong: true),
            T("Prévision uniforme · 0,667", 12, "Muted", top: 4));
        var outcomes = new StackPanel();
        var observed = review.Observed!;
        Add(outcomes, T("Issues reconstituées", 15, strong: true, bottom: 6),
            T($"Victoire {observed.Win:P0} · Égalité {observed.Draw:P0} · Défaite {observed.Loss:P0}", 13, "Muted"),
            T($"{review.Scored.Count(c => c.Unmodelled > 0)} combats avec effets hors modèle signalés", 12, "Muted", top: 4));
        content.Children.Add(Split(Panel(metrics), Panel(outcomes)));
        if (review.Opening is { } comparison)
            content.Children.Add(T($"Premier échange · {comparison.Count} {(comparison.Count == 1 ? "combat comparé" : "combats comparés")} · " +
                $"Brier avec ouverture simulée {comparison.Standard:F3} · avec attaque observée {comparison.Fixed:F3}", 13, "Muted", top: 5));
        content.Children.Add(T("Probabilité de victoire", 16, strong: true, top: 8, bottom: 5));
        var grid = new Grid();
        for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        Row(0, "Plage", "Combats", "Prévue", "Observée");
        foreach (var band in review.Bands)
            Row(1 + band.FromPercent / 20, $"{band.FromPercent} à {(band.ToPercent < 100 ? "<" : "")}{band.ToPercent} %", band.Count.ToString(),
                band.Predicted?.ToString("P0") ?? "—", band.Observed?.ToString("P0") ?? "—");
        Add(content, grid, T($"Calcul local de {ForecastInput.Samples:N0} essais par combat · catalogue {review.CatalogBuild ?? "local"}",
                12, "Muted", top: 12),
            T("Les issues sont reconstituées d’après les dégâts aux héros et les fins de combats observées. Les résultats décrivent les combats comparables de cet historique.", 12, "Muted", top: 5));

        void Row(int index, params string[] labels)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int column = 0; column < labels.Length; column++)
            {
                var label = T(labels[column], 13, index == 0 ? "Ink" : "Muted", strong: index == 0, top: 4, bottom: 4);
                Grid.SetRow(label, index);
                Grid.SetColumn(label, column);
                grid.Children.Add(label);
            }
        }
    }

    private static string OutcomeLabel(BattleOutcome outcome) => outcome switch
    {
        BattleOutcome.Win => "Victoire",
        BattleOutcome.Draw => "Égalité",
        BattleOutcome.Loss => "Défaite",
        _ => "Indéterminée"
    };

    private static int? ParseHistoryPoints(string text)
    {
        string value = text.Trim().Replace('−', '-');
        return value.Length == 0 ? null : Number(value, "La variation de LP", -10000, 10000);
    }

    private Button HistoryPointsButton(Partie game, Action<Partie> updated)
    {
        string label = game.Mmr is int points ? $"{points:+0;-0;0} LP" : "Saisir les LP";
        string color = game.Mmr switch { > 0 => "HudWin", < 0 => "HudLoss", _ => "Muted" };
        var button = Btn(T(label, 12, color, true), () => EditHistoryPoints(game, updated));
        button.ToolTip = game.Mmr is null ? "Saisir la variation de LP" : "Modifier la variation de LP";
        System.Windows.Automation.AutomationProperties.SetName(button, $"{button.ToolTip} · {game.Hero} · {game.Date:g}");
        return button;
    }

    private void EditHistoryPoints(Partie game, Action<Partie> updated)
    {
        var input = Input(game.Mmr?.ToString("+0;-0;0") ?? "", "Variation de LP");
        var error = T("", 12, "HudLoss", top: 5);
        var body = new StackPanel { Margin = new Thickness(18) };
        var dialog = new Window
        {
            Owner = this, ShowInTaskbar = false, Title = "Variation de LP", Width = 360,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("Background"), Content = body
        };
        Partie? replacement = null;
        var save = Btn("Enregistrer", () =>
        {
            try
            {
                int? points = ParseHistoryPoints(input.Text);
                int index = games.FindIndex(item => ReferenceEquals(item, game));
                if (index < 0) { error.Text = "Cette partie a changé. Rouvrez sa fiche."; return; }
                replacement = SaveHistoryPoints(index, points);
                dialog.DialogResult = true;
            }
            catch (FormatException ex) { error.Text = ex.Message; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { error.Text = "Enregistrement local impossible. Réessayez."; }
        }, true);
        save.IsDefault = true;
        var cancel = Btn("Annuler");
        cancel.IsCancel = true;
        var actions = Wrap();
        actions.Children.Add(save);
        actions.Children.Add(cancel);
        Add(body, T($"{game.Hero} · #{game.Place} · {game.Mode}", 15, strong: true, bottom: 8),
            T("Exemples +95, -42 ou 0. Laissez vide si la variation est inconnue.", 12, "Muted", bottom: 8),
            input, error, actions);
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        if (dialog.ShowDialog() == true && replacement is not null) updated(replacement);
    }

    private Partie SaveHistoryPoints(int index, int? points)
    {
        var changed = games[index] with { Mmr = points };
        var snapshot = games.ToArray();
        snapshot[index] = changed;
        storage.Write("parties.json", snapshot);
        games[index] = changed;
        return changed;
    }

    private async void ImportHistory()
    {
        if (importingHistory) return;
        importingHistory = true;
        historyImportStatus = "Lecture des anciens journaux…";
        Render();
        var path = prefs.Logs;
        try
        {
            var scan = await Task.Run(() =>
            {
                var states = new List<LiveState>();
                var replays = new List<Replay>();
                int count = 0;
                foreach (var file in LogReader.LocateFiles(path).Take(100))
                {
                    var archive = new LogReader();
                    LiveState state;
                    do
                    {
                        state = archive.Read(file.FullName);
                        states.AddRange(archive.Completed);
                        replays.AddRange(archive.Replays);
                    } while (archive.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
                    if (state.Place is not null) states.Add(state);
                    count++;
                }
                return (states, replays, count);
            });
            if (!closed)
                historyImportStatus = $"{StoreResults(scan.states, scan.replays)} nouvelles parties · {scan.count} fichiers parcourus";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            historyImportStatus = "Lecture interrompue : " + ex.Message;
        }
        finally
        {
            importingHistory = false;
            if (!closed && page == 6) Render();
        }
    }

    private void ExportHistory()
    {
        var dialog = new SaveFileDialog { FileName = "vigie-taverne-parties.csv", DefaultExt = ".csv", Filter = "CSV (*.csv)|*.csv" };
        if (dialog.ShowDialog(this) != true) return;
        var output = new StringBuilder("Date;Héros;Mode;Place;Variation de cote;Note\r\n");
        foreach (var game in games.OrderByDescending(g => g.Date))
            output.AppendLine(string.Join(';', Csv(game.Date.ToString("s")), Csv(game.Hero), Csv(game.Mode), game.Place, game.Mmr, Csv(game.Note)));
        Persist(() => File.WriteAllText(dialog.FileName, output.ToString(), new UTF8Encoding(true)));
    }

    private static string Csv(string text)
    {
        string normalized = text.TrimStart();
        if (normalized.Length > 0 && "=+-@".Contains(normalized[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private void Settings()
    {
        Heading("Réglages", "Ajustez l’overlay et connectez le journal local de Hearthstone.");
        var layout = new StackPanel();
        var editor = LayoutEditor(out var redrawLayout);
        var opacity = new Slider { Minimum = .50, Maximum = 1, Value = HudLayout.Opacity(prefs.Opacity), Width = 190, TickFrequency = .05, SmallChange = .05, LargeChange = .1, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(opacity, "Opacité du HUD");
        var opacityText = T($"Opacité · {opacity.Value:P0}", 13, "Muted");
        bool opacityChanged = false;
        opacity.ValueChanged += (_, e) =>
        {
            prefs.Opacity = e.NewValue;
            opacityText.Text = $"Opacité · {e.NewValue:P0}";
            opacityChanged = true;
            redrawLayout();
            UpdateHud();
        };
        opacity.LostKeyboardFocus += (_, _) => { if (opacityChanged) { SavePreferences(); opacityChanged = false; } };
        opacity.PreviewMouseLeftButtonUp += (_, _) => { if (opacityChanged) { SavePreferences(); opacityChanged = false; } };
        Add(layout, T("HUD en jeu", 20, strong: true, bottom: 7),
            Check("Afficher le HUD lorsque Hearthstone est au premier plan", prefs.Hud, value => { prefs.Hud = value; SavePreferences(); UpdateHud(); }),
            Check("Mode compact", prefs.Compact, value => { prefs.Compact = value; SavePreferences(); redrawLayout(); UpdateHud(); }),
            Check("Mode streamer", prefs.HudStreamer, value => { prefs.HudStreamer = value; SavePreferences(); redrawLayout(); UpdateHud(); }),
            T("Le mode streamer limite le HUD au tour, à la vie, à l’or et au niveau de taverne.", 12, "Muted", bottom: 8),
            Check("Signal sonore pour la wishlist", prefs.WishlistSound, value => { prefs.WishlistSound = value; SavePreferences(); UpdateHud(); }),
            Check("Afficher les scores au survol des boutons de taverne", prefs.TavernHoverAdvice,
                value => { prefs.TavernHoverAdvice = value; SavePreferences(); UpdateHud(); }),
            opacityText, opacity,
            SettingSlider("Taille générale", .7, 1.3, HudLayout.UserScale(prefs.HudScale), .05, value => value.ToString("P0"), value => { prefs.HudScale = value; redrawLayout(); }),
            T("Ctrl + Alt + V bascule l’affichage. En partie, utilisez Ctrl + glisser pour déplacer un panneau et Ctrl + molette pour le redimensionner.", 13, "Muted"),
            T("Survolez l’étoile de montée ou la flèche de relance. Pour ajuster la zone, pointez le bouton puis faites Ctrl + Alt + U pour la montée ou R pour la relance. Utilisez G pour la pièce du prochain tour.", 13, "Muted", top: 5),
            T("Avec Ctrl + Alt, marquez la première et la dernière offre (1 et 2), le haut et le bas du classement (3 et 4), le dessous du premier et dernier serviteur (5 et 6), et la colonne des familles (F). Recalibrez les cartes si leur nombre change.", 13, "Muted", top: 5));
        PageBody.Children.Add(Panel(editor));
        PageBody.Children.Add(Panel(layout));
        PageBody.Children.Add(Panel(VisualPanel(), 14));
        PageBody.Children.Add(FeedbackPanel());

        var logs = new StackPanel();
        var path = T(prefs.Logs ?? "Détection automatique", 13, "Mint", true, bottom: 9);
        var actions = Wrap();
        actions.Children.Add(Btn("Choisir Power.log", async () =>
        {
            var dialog = new OpenFileDialog { Filter = "Journaux (*.log)|*.log", Title = "Choisir Power.log" };
            if (dialog.ShowDialog(this) == true) await SetPath(dialog.FileName);
        }));
        actions.Children.Add(Btn("Choisir le dossier Logs", async () =>
        {
            var dialog = new OpenFolderDialog { Title = "Choisir le dossier Logs de Hearthstone" };
            if (dialog.ShowDialog(this) == true) await SetPath(dialog.FolderName);
        }));
        actions.Children.Add(Btn("Détection auto", async () => await SetPath(null)));
        var setup = T("", 13, "Gold", top: 7);
        Add(logs, T("Journal de jeu", 20, strong: true, bottom: 4), path, actions, Divider(),
            T("Activez Power.log si Hearthstone ne l’écrit pas encore. Fermez puis relancez le jeu après ce réglage.", 13, "Muted", bottom: 7),
            Btn("Activer la journalisation Power", () =>
            {
                try { setup.Text = ConfigureLog() ? "Journalisation configurée. Relancez Hearthstone." : "La journalisation Power est déjà configurée."; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { setup.Text = ex.Message; }
            }, true), setup);
        PageBody.Children.Add(Panel(logs));
        PageBody.Children.Add(Panel(T("Données locales · " + storage.Folder, 12, "Muted")));

        async Task SetPath(string? value)
        {
            prefs.Logs = value;
            path.Text = value ?? "Détection automatique";
            SavePreferences();
            await LoadLog();
        }
    }

    private StackPanel SettingSlider(string label, double min, double max, double value, double step,
        Func<double, string> format, Action<double> set)
    {
        var panel = new StackPanel();
        var title = T($"{label} · {format(value)}", 13, "Muted");
        var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max),
            Width = 190, SmallChange = step, LargeChange = step * 2, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 5, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) =>
        {
            title.Text = $"{label} · {format(e.NewValue)}";
            set(e.NewValue);
            UpdateHud();
        };
        slider.LostKeyboardFocus += (_, _) => SavePreferences();
        slider.PreviewMouseLeftButtonUp += (_, _) => SavePreferences();
        Add(panel, title, slider);
        return panel;
    }

    internal static bool ConfigureLog(string? directory = null)
    {
        directory ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blizzard", "Hearthstone");
        var file = Path.Combine(directory, "log.config");
        var existing = File.Exists(file) ? File.ReadAllText(file) : "";
        string newline = existing.Contains("\r\n") || existing.Length == 0 ? "\r\n" : "\n";
        var section = Regex.Match(existing, @"(?im)^[ \t]*\[Power\][ \t]*\r?\n?(?<body>[\s\S]*?)(?=^[ \t]*\[|\z)");
        var body = section.Groups["body"].Value.TrimEnd('\r', '\n');
        foreach (var (key, value) in new[] { ("LogLevel", "1"), ("FilePrinting", "true"), ("Verbose", "true") })
        {
            var pattern = new Regex(@"(?im)^[ \t]*" + key + @"[ \t]*=[^\r\n]*");
            if (pattern.IsMatch(body)) body = pattern.Replace(body, $"{key}={value}");
            else body = body.Length == 0 ? $"{key}={value}" : body + newline + $"{key}={value}";
        }
        var config = "[Power]" + newline + body + newline + newline;
        var updated = section.Success ? existing[..section.Index] + config + existing[(section.Index + section.Length)..]
            : (existing.Length == 0 ? "" : existing.TrimEnd('\r', '\n') + newline + newline) + config;
        if (updated == existing) return false;
        Directory.CreateDirectory(directory);
        if (File.Exists(file) && !File.Exists(file + ".vigie.bak")) File.Copy(file, file + ".vigie.bak");
        File.WriteAllText(file + ".vigie.tmp", updated, new UTF8Encoding(false));
        File.Move(file + ".vigie.tmp", file, true);
        return true;
    }
}
