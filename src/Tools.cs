using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private string simulationSamples = "3000", simulationSeed = "", lastSeed = "";
    private int? lastSimulationCap;
    private FirstExchange? simulationOpening;
    private bool useSimulationOpening;
    private string simulationLeftDeity = "", simulationRightDeity = "";
    private int? simulationEnemyDeityRemaining;
    private string simulationLeftHand = "", simulationRightHand = "";
    private CombatHandState? simulationLeftHandState;
    private CombatHands? simulationSummonHands;
    private CombatUndeadBonuses? simulationUndeadAttack;
    private CombatBloodGems? simulationBloodGems;
    private CombatTentacles? simulationTentacles;
    private CombatSecrets? simulationSecrets;
    private CombatBeastBonuses? simulationBeasts;
    private CancellationTokenSource? simulationCancellation;
    private Odds? lastOdds;
    private string simulationStatus = "";
    private bool simRunning;
    private string chancePool = "100", chanceCopies = "5", chanceSlots = "5", chanceRolls = "3", chanceWanted = "1";

    private void Simulator()
    {
        Heading("Simulateur de combat", "Comparez deux plateaux et rejouez les mêmes tirages avec une graine.");
        var mode = Choice(["Solo", "Duos"], simulateDuos ? "Duos" : "Solo", "Mode du simulateur", value =>
        {
            simulateDuos = value == "Duos";
            Render();
        });
        mode.IsEnabled = !simRunning && duoCancellation is null;
        PageBody.Children.Add(mode);
        if (simulateDuos) { DuoSimulator(); return; }
        var inputs = new StackPanel();
        Add(inputs, T(Combat.Syntax, 13, "Muted", bottom: 6), T(Combat.EffectSyntax, 12, "Muted", bottom: 8),
            T("Modèle partiel · mots-clés saisis, invocations déterministes et plafond configurable. Les autres effets, dont pouvoirs et auras, restent hors modèle.",
                13, "Gold", bottom: 12));
        if (simulationSource is not null) inputs.Children.Add(T(simulationSource, 12, "Violet", bottom: 9));
        var fixedOpening = new CheckBox
        {
            Content = "Fixer l’attaquant et la cible du premier échange observé",
            Visibility = simulationOpening is null ? Visibility.Collapsed : Visibility.Visible,
            Margin = new Thickness(0, 0, 0, 8),
            IsChecked = useSimulationOpening, IsEnabled = !simRunning
        };
        inputs.Children.Add(fixedOpening);
        var coverage = T(simulationCoverage ?? "", 12, "Muted", bottom: 8);
        coverage.Visibility = simulationCoverage is null ? Visibility.Collapsed : Visibility.Visible;
        inputs.Children.Add(coverage);
        var a = Input(simulationLeft, "Serviteurs de votre plateau", true);
        var b = Input(simulationRight, "Serviteurs du plateau adverse", true);
        var at = Input(simulationLeftTier, "Votre niveau de taverne");
        var bt = Input(simulationRightTier, "Niveau de taverne adverse");
        a.Height = b.Height = 135;
        var first = new StackPanel();
        var second = new StackPanel();
        Add(first, T("Votre plateau", 15, strong: true, bottom: 5), a, T("Niveau de taverne", 12, "Muted", top: 8, bottom: 4), at);
        Add(second, T("Plateau adverse", 15, strong: true, bottom: 5), b, T("Niveau de taverne", 12, "Muted", top: 8, bottom: 4), bt);
        inputs.Children.Add(Split(first, second));
        var leftGod = Input(simulationLeftDeity, "Votre Divinité");
        var rightGod = Input(simulationRightDeity, "Divinité adverse");
        leftGod.IsEnabled = rightGod.IsEnabled = !simRunning;
        var gods = new StackPanel();
        Add(gods, T("Indiquez le nom et les statistiques à l’éveil, par exemple C’Thun 3/5. Ajoutez « dorée » si nécessaire.",
            12, "Muted", bottom: 6), Split(Field("Votre Divinité", leftGod, 184), Field("Divinité adverse", rightGod, 184)));
        inputs.Children.Add(new Expander
        {
            Header = "Divinités", Content = gods, Foreground = B("Ink"), Margin = new Thickness(0, 7, 0, 0),
            IsExpanded = simulationLeftDeity.Length > 0 || simulationRightDeity.Length > 0
        });
        var leftHand = Input(simulationLeftHand, "Cartes dans votre main");
        var rightHand = Input(simulationRightHand, "Cartes dans la main adverse");
        leftHand.IsEnabled = rightHand.IsEnabled = !simRunning;
        var extra = new StackPanel();
        Add(extra, T("Renseignez le nombre de cartes à l’ouverture pour simuler les effets d’ajout en main. Laissez vide si la taille est inconnue.",
            12, "Muted", bottom: 6), Split(Field("Votre main", leftHand, 184), Field("Main adverse", rightHand, 184)),
            T("Options après les autres effets · E=RALLIEMENT/1 ajoute une carte à l’attaque · E=MAIN-MORT/2 en ajoute deux à la mort · E=MAIN-DIVINITE/4/5 transmet +4/+5 à la Divinité après un ajout.",
                12, "Muted", top: 5));
        var handDetail = T("La main importée permet de simuler la défausse des Limons croissants.", 12, "Muted", top: 5);
        handDetail.Visibility = simulationLeftHandState?.CanResolveDiscards == true ? Visibility.Visible : Visibility.Collapsed;
        extra.Children.Add(handDetail);
        inputs.Children.Add(new Expander
        {
            Header = "Mains et réactions de combat", Content = extra, Foreground = B("Ink"), Margin = new Thickness(0, 7, 0, 0)
        });
        var report = new StackPanel();
        var cap = Input(simulationCap, "Plafond de dégâts");
        var seed = Input(simulationSeed, "Graine de simulation");
        var trials = Choice(["1000", "3000", "10000", "20000"], simulationSamples, "Nombre d’essais",
            value => { simulationSamples = value; ClearOdds(); });
        var options = Wrap();
        options.Margin = new Thickness(0, 10, 0, 0);
        options.Children.Add(Field("Plafond (0 = aucun)", cap, 176));
        options.Children.Add(Field("Graine facultative", seed, 165));
        var pick = new StackPanel();
        Add(pick, T("Nombre d’essais", 12, "Muted", true, bottom: 4), trials);
        options.Children.Add(pick);
        inputs.Children.Add(options);
        var actions = Wrap();
        actions.Margin = new Thickness(0, 11, 0, 0);
        Button run = Btn("Simuler", async () => await Run(false), true);
        run.IsEnabled = a.IsEnabled = b.IsEnabled = at.IsEnabled = bt.IsEnabled =
            cap.IsEnabled = seed.IsEnabled = trials.IsEnabled = !simRunning;
        actions.Children.Add(run);
        var placement = Btn("Tester des positions voisines", async () => await Run(true));
        placement.ToolTip = "Compare les positions au début d’un nouveau combat.";
        placement.IsEnabled = !simRunning;
        actions.Children.Add(placement);
        if (simRunning)
            actions.Children.Add(Btn("Annuler", () =>
            {
                simulationCancellation?.Cancel();
                simulationStatus = "Annulation…";
                Draw();
            }));
        if (State.OpponentRound > 0)
        {
            var reuse = Btn("Importer les plateaux observés", () => { ImportBoards(); Render(); });
            reuse.IsEnabled = !simRunning;
            actions.Children.Add(reuse);
        }
        inputs.Children.Add(actions);
        PageBody.Children.Add(Panel(inputs));
        PageBody.Children.Add(report);
        fixedOpening.Checked += (_, _) => { useSimulationOpening = true; ClearOdds(); };
        fixedOpening.Unchecked += (_, _) => { useSimulationOpening = false; ClearOdds(); };
        a.TextChanged += (_, _) => { simulationLeft = a.Text; MarkEdited(); };
        b.TextChanged += (_, _) => { simulationRight = b.Text; MarkEdited(); };
        at.TextChanged += (_, _) => { simulationLeftTier = at.Text; ClearOdds(); };
        bt.TextChanged += (_, _) => { simulationRightTier = bt.Text; ClearOdds(); };
        leftGod.TextChanged += (_, _) => { simulationLeftDeity = leftGod.Text; ClearOdds(); };
        rightGod.TextChanged += (_, _) => { simulationRightDeity = rightGod.Text; simulationEnemyDeityRemaining = null; ClearOdds(); };
        leftHand.TextChanged += (_, _) =>
        {
            simulationLeftHand = leftHand.Text;
            simulationLeftHandState = null;
            simulationSummonHands = null;
            handDetail.Visibility = Visibility.Collapsed;
            ClearOdds();
        };
        rightHand.TextChanged += (_, _) => { simulationRightHand = rightHand.Text; ClearOdds(); };
        cap.TextChanged += (_, _) => { simulationCap = cap.Text; ClearOdds(); };
        seed.TextChanged += (_, _) => { simulationSeed = seed.Text; ClearOdds(); };
        Draw();

        void MarkEdited()
        {
            simulationOpening = null;
            simulationTentacles = null;
            simulationSecrets = null;
            simulationBeasts = null;
            useSimulationOpening = false;
            fixedOpening.Visibility = Visibility.Collapsed;
            simulationCoverage = null;
            coverage.Visibility = Visibility.Collapsed;
            ClearOdds();
        }

        void ClearOdds()
        {
            if (simRunning) return;
            lastOdds = null;
            simulationStatus = "";
            Draw();
        }

        void Draw()
        {
            report.Children.Clear();
            if (simulationStatus.Length > 0) report.Children.Add(Panel(T(simulationStatus, 14, "Gold")));
            if (lastOdds is not Odds odds) return;
            var metrics = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
            foreach (var (title, value, tone) in new[] { ("VICTOIRE", odds.Wins, "Mint"), ("ÉGALITÉ", odds.Draws, "Ink"), ("DÉFAITE", odds.Losses, "Gold") })
            {
                var metric = new StackPanel();
                Add(metric, T(title, 12, "Muted", true, bottom: 4), T((value / (double)odds.Attempts).ToString("P1"), 27, tone, true));
                metrics.Children.Add(metric);
            }
            var body = new StackPanel();
            string meanFor = odds.Wins > 0 ? odds.DamageFor.ToString("N1") : "—";
            string meanAgainst = odds.Losses > 0 ? odds.DamageAgainst.ToString("N1") : "—";
            string capLabel = lastSimulationCap switch
            {
                null => "dégâts bruts · plafond inconnu",
                0 => "sans plafond",
                int limit => $"plafond {limit}"
            };
            bool damageKnown = odds.Distribution.Count > 0;
            Add(body, metrics, Divider(), T($"{odds.Attempts:N0} essais · graine {lastSeed}" + (damageKnown ? $" · {capLabel}" : ""),
                12, "Muted", bottom: 6));
            if (damageKnown) body.Children.Add(T($"Dégâts moyens · infligés en cas de victoire {meanFor} · reçus en cas de défaite {meanAgainst}", 13, "Muted"));
            else if (odds.Resolved > 0) body.Children.Add(T("Dégâts et élimination indisponibles · niveau de taverne manquant", 13, "Muted"));
            if (damageKnown && odds.LethalRisk(simulationHitPoints, lastSimulationCap) is string risk)
            {
                body.Children.Add(T($"Élimination à {simulationHitPoints} vie + armure · {risk}", 13, "Gold", top: 5));
            }
            if (damageKnown) body.Children.Add(DamageChart(odds));
            if (odds.Unresolved > 0)
                body.Children.Add(T($"{odds.Unresolved:N0} essais non résolus · limite de calcul ou aucune cible accessible.", 13, "Gold", top: 5));
            else
            {
                var (low, high) = Interval(odds.Wins, odds.Attempts);
                body.Children.Add(T($"Échantillonnage, victoire à 95 % · {low:P1} à {high:P1} dans ce modèle", 12, "Muted", top: 7));
            }
            report.Children.Add(Panel(body));
        }

        async Task Run(bool positions)
        {
            if (simRunning) return;
            try
            {
                lastOdds = null;
                var left = Combat.Parse(a.Text);
                var right = Combat.Parse(b.Text);
                if (left.Length == 0 && right.Length == 0) throw new FormatException("Ajoutez au moins un serviteur.");
                int? leftTier = string.IsNullOrWhiteSpace(at.Text) ? null : Number(at.Text, "Votre niveau de taverne", 1, 7);
                int? rightTier = string.IsNullOrWhiteSpace(bt.Text) ? null : Number(bt.Text, "Niveau de taverne adverse", 1, 7);
                var leftDeity = DeitySpec.Parse(leftGod.Text);
                var rightDeity = DeitySpec.Parse(rightGod.Text);
                if (rightDeity is not null && simulationEnemyDeityRemaining is int remaining)
                    rightDeity = rightDeity with { Remaining = remaining };
                var hands = new CombatHands(string.IsNullOrWhiteSpace(leftHand.Text) ? null : Number(leftHand.Text, "Votre main", 0, 10),
                    string.IsNullOrWhiteSpace(rightHand.Text) ? null : Number(rightHand.Text, "Main adverse", 0, 10), simulationLeftHandState,
                    simulationSummonHands?.FriendlyMinions, simulationSummonHands?.EnemyMinions,
                    simulationSummonHands?.FriendlyStartApplied == true, simulationSummonHands?.EnemyStartApplied == true,
                    simulationSummonHands?.EnemyState, simulationSummonHands?.EnemyOpeningDamagePending == true);
                int? limit = string.IsNullOrWhiteSpace(cap.Text) ? null : Number(cap.Text, "Le plafond de dégâts", 0, 1000);
                int gameSeed = string.IsNullOrWhiteSpace(seed.Text) ? Random.Shared.Next() : Number(seed.Text, "La graine", 0, int.MaxValue);
                int count = int.Parse(simulationSamples, System.Globalization.CultureInfo.InvariantCulture);
                if (positions && left.Length < 2) throw new FormatException("Ajoutez au moins deux serviteurs à votre plateau.");
                simRunning = true;
                simulationCancellation = new();
                var token = simulationCancellation.Token;
                simulationStatus = "Calcul en cours…";
                Render();
                if (positions)
                {
                    var change = await Task.Run(() => Combat.ImproveAdjacent(left, right, leftTier, rightTier, cap: limit, token: token,
                        leftDeity: leftDeity, rightDeity: rightDeity, hands: hands, undeadAttack: simulationUndeadAttack,
                        bloodGems: simulationBloodGems, tentacles: simulationTentacles, secrets: simulationSecrets, beasts: simulationBeasts));
                    simulationStatus = change.Left == 0 ? "Aucun échange entre deux voisins n’a amélioré le score lors de la vérification." :
                        $"Essayez d’échanger les positions {change.Left} et {change.Right}, depuis la gauche. Score simulé " +
                        $"{change.Baseline / (2d * change.Trials):P1} → {change.Candidate / (2d * change.Trials):P1} " +
                        "(victoire + ½ égalité).";
                }
                else
                {
                    var opening = useSimulationOpening ? simulationOpening : null;
                    lastOdds = await Task.Run(() => Combat.ParallelSimulate(left, right, leftTier, rightTier, count, limit, gameSeed,
                        token, opening, leftDeity, rightDeity, hands, simulationUndeadAttack, simulationBloodGems, simulationTentacles, simulationSecrets, beasts: simulationBeasts));
                    lastSeed = gameSeed.ToString();
                    lastSimulationCap = limit;
                    simulationStatus = "";
                }
            }
            catch (OperationCanceledException) { simulationStatus = "Simulation annulée."; }
            catch (FormatException ex) { simulationStatus = ex.Message; }
            finally
            {
                simulationCancellation?.Dispose();
                simulationCancellation = null;
                simRunning = false;
                if (!closed && page == 3) Render();
            }
        }
    }

    private FrameworkElement DamageChart(Odds odds)
    {
        var chart = new StackPanel();
        foreach (var (amount, count) in odds.Distribution)
        {
            double share = count / (double)odds.Attempts;
            string color = amount < 0 ? "Gold" : amount == 0 ? "Violet" : "Mint";
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            foreach (var width in new[] { new GridLength(65), new GridLength(1, GridUnitType.Star), new GridLength(65) })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            row.Children.Add(T($"{amount:+0;-0;0}", 12, color, true));
            var bar = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
            bar.Background = B("Line");
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - share), GridUnitType.Star) });
            bar.Children.Add(new Border { Background = B(color), CornerRadius = new CornerRadius(3) });
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);
            var value = T(share.ToString("P1"), 12, "Muted");
            value.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(value, 2);
            row.Children.Add(value);
            chart.Children.Add(row);
        }
        var body = new StackPanel();
        Add(body, T("Distribution des dégâts", 13, strong: true, top: 10, bottom: 5),
            new ScrollViewer
            {
                MaxHeight = 154, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = chart
            });
        return body;
    }

    private static (double Low, double High) Interval(int successes, int trials)
    {
        const double z = 1.959964;
        double p = successes / (double)trials, correction = z * z / trials;
        double center = (p + correction / 2) / (1 + correction);
        double spread = z * Math.Sqrt((p * (1 - p) + correction / 4) / trials) / (1 + correction);
        return (Math.Max(0, center - spread), Math.Min(1, center + spread));
    }

    private static int Number(string text, string field, int min = 0, int max = 100_000)
    {
        if (!int.TryParse(text, out int result) || result < min || result > max)
            throw new FormatException($"{field} doit être un nombre entier de {min} à {max}.");
        return result;
    }

    private static StackPanel Field(string title, TextBox input, double width = 126)
    {
        var box = new StackPanel { Width = width, Margin = new Thickness(0, 0, 10, 9) };
        Add(box, T(title, 12, "Muted", true, bottom: 4), input);
        return box;
    }

    private void Planner()
    {
        Heading("Planificateur", "Calculez l’or restant et estimez vos chances de trouver une carte à la taverne.");
        var baseGold = Input(plannerGold, "Or disponible");
        var buys = Input(plannerBuy, "Achats à 3 or");
        var sells = Input(plannerSell, "Ventes à 1 or");
        var rolls = Input(plannerRoll, "Relances à 1 or");
        var level = Input(plannerLevel, "Coût de montée de niveau");
        var extra = Input(plannerOther, "Autres coûts");
        var metrics = Wrap();
        metrics.Children.Add(Field("Or disponible", baseGold));
        metrics.Children.Add(Field("Achats (3 or)", buys));
        metrics.Children.Add(Field("Ventes (1 or)", sells));
        metrics.Children.Add(Field("Relances (1 or)", rolls));
        metrics.Children.Add(Field("Montée (coût)", level));
        metrics.Children.Add(Field("Autres coûts", extra));
        var goldPanel = new StackPanel();
        var goldResult = T("", 23, "Mint", true, top: 6);
        var alternatives = T("", 13, "Muted", top: 5);
        Add(goldPanel, T("Budget du tour", 21, strong: true, bottom: 8), metrics);
        if (State.Gold is int gold)
            goldPanel.Children.Add(Btn("Reprendre l’or observé", () => baseGold.Text = gold.ToString()));
        if (State.UpgradeCost is int cost)
            goldPanel.Children.Add(Btn("Reprendre le coût de montée", () => level.Text = cost.ToString()));
        Add(goldPanel, goldResult, alternatives);
        PageBody.Children.Add(Panel(goldPanel));

        var pool = Input(chancePool, "Cartes admissibles restantes");
        var targets = Input(chanceCopies, "Exemplaires recherchés");
        var slots = Input(chanceSlots, "Cartes par boutique");
        var repeats = Input(chanceRolls, "Actualisations simulées");
        var goal = Input(chanceWanted, "Copies à trouver");
        var chanceFields = Wrap();
        chanceFields.Children.Add(Field("Cartes restantes", pool));
        chanceFields.Children.Add(Field("Copies ciblées", targets));
        chanceFields.Children.Add(Field("Places par offre", slots));
        chanceFields.Children.Add(Field("Nombre d’offres", repeats));
        chanceFields.Children.Add(Field("Copies à trouver", goal));
        var chance = new StackPanel();
        var chanceResult = T("", 23, "Mint", true, top: 5);
        var expectation = T("", 13, "Muted", top: 5);
        Add(chance, T("Probabilité de trouver une carte", 21, strong: true, bottom: 5),
            T("Le calcul suppose un tirage uniforme sans remise dans une offre et un pool identique entre les offres. Indiquez uniquement les places du type de carte visé.", 13, "Muted", bottom: 11),
            chanceFields, chanceResult, expectation);
        var wishlist = prefs.Favorites.Select(id => catalog.Find(id)).OfType<Card>().Where(c => c.Type == "MINION").OrderBy(c => c.Name).ToArray();
        string? selectedIdentity = null;
        if (wishlist.Length > 0)
        {
            var observed = T("", 13, "Violet", top: 5);
            var starting = Input("", "Copies théoriques par carte");
            string identity = wishlist[0].Id;
            void MatchSelected()
            {
                var s = State;
                selectedIdentity = identity;
                int Count(IEnumerable<Observation> cards) => cards.Where(x => catalog.BaseId(x.Id) == identity)
                    .Sum(x => x.Id == identity ? 1 : 3);
                int own = Count((s.Board ?? []).Concat(s.Hand ?? []));
                var recent = s.Rivals ?? [];
                bool lastWasShown = s.PresentedDuel is not null || s.OpponentRound > 0 && s.OpponentRound < s.Round;
                int other = recent.Length > 0 ? Count(recent.SelectMany(view => view.Board)) :
                    lastWasShown ? Count(s.OpposingBoard ?? []) : 0;
                string coverage = recent.Length > 0
                    ? $"sur {recent.Length} dernier(s) plateau(x) distinct(s) · tours {recent.Min(x => x.Round)} à {recent.Max(x => x.Round)}"
                    : lastWasShown ? $"sur le dernier plateau · tour {s.OpponentRound}" : "· aucun plateau adverse confirmé";
                observed.Text = $"Copies relevées · {own} chez vous · {other} chez les adversaires {coverage}";
                if (int.TryParse(starting.Text, out int theoretical) && theoretical is >= 0 and <= 100)
                    targets.Text = Math.Max(0, theoretical - own - other).ToString();
                goal.Text = Math.Max(1, 3 - (s.Board ?? []).Concat(s.Hand ?? []).Count(x => x.Id == identity)).ToString();
            }
            var targetInputs = Wrap();
            var entries = wishlist.Select(c => $"{c.Name} · {c.Id}").ToArray();
            targetInputs.Children.Add(Choice(entries, entries[0], "Carte à estimer", label =>
            {
                identity = wishlist[Array.IndexOf(entries, label)].Id;
                MatchSelected();
            }));
            targetInputs.Children.Add(Field("Copies initiales", starting));
            starting.TextChanged += (_, _) => MatchSelected();
            Add(chance, Divider(), T("Estimation à partir de la wishlist", 16, strong: true, bottom: 5), targetInputs, observed,
                T("Les plateaux observés peuvent avoir changé. La conversion suppose trois copies par serviteur doré. Ajustez le pool et les copies selon les informations dont vous disposez.",
                    12, "Muted", top: 4));
            MatchSelected();
        }
        PageBody.Children.Add(Panel(chance));
        PageBody.Children.Add(Panel(OracleView(baseGold, level, pool, targets, slots, goal, () =>
            !demo && State is { Active: true, Fight: false, Shop: { Length: > 0 } offer } && selectedIdentity is not null
                ? offer.Count(card => card.Id == selectedIdentity) : null)));

        void Budget()
        {
            (plannerGold, plannerBuy, plannerSell, plannerRoll, plannerLevel, plannerOther) = (baseGold.Text, buys.Text, sells.Text, rolls.Text, level.Text, extra.Text);
            try
            {
                int upgrade = Number(level.Text, "Le coût de montée");
                int refreshes = Number(rolls.Text, "Le nombre de relances");
                int available = Number(baseGold.Text, "L’or disponible") + Number(sells.Text, "Le nombre de ventes") -
                    Number(extra.Text, "Les autres coûts");
                int remaining = available - 3 * Number(buys.Text, "Le nombre d’achats") - refreshes - upgrade;
                goldResult.Foreground = B(remaining < 0 ? "Gold" : "Mint");
                goldResult.Text = remaining < 0 ? $"Il manque {-remaining} or" : $"{remaining} or restant";
                alternatives.Text = $"Achats possibles à 3 or · sans montée {Math.Max(0, available - refreshes) / 3} " +
                    $"· avec montée {Math.Max(0, available - refreshes - upgrade) / 3} · après une relance supplémentaire " +
                    $"{Math.Max(0, available - refreshes - upgrade - 1) / 3}";
            }
            catch (FormatException ex) { goldResult.Text = ex.Message; alternatives.Text = ""; }
        }

        void Probability()
        {
            (chancePool, chanceCopies, chanceSlots, chanceRolls, chanceWanted) = (pool.Text, targets.Text, slots.Text, repeats.Text, goal.Text);
            try
            {
                int n = Number(pool.Text, "Le nombre de cartes restantes", 1);
                int k = Number(targets.Text, "Le nombre de copies ciblées", 0, n);
                int draw = Number(slots.Text, "Les places par offre", 1, Math.Min(n, 12));
                int attempts = Number(repeats.Text, "Le nombre d’offres", 1, 1000);
                int wanted = Number(goal.Text, "Les copies à trouver", 1, 3);
                var odds = PoolEstimator.Estimate(n, k, draw, attempts, wanted);
                chanceResult.Text = $"{odds.EnoughCopies:P1} de voir au moins {wanted} copie(s)";
                expectation.Text = double.IsFinite(odds.ExpectedOffersToFirst)
                    ? $"Une première copie tous les {odds.ExpectedOffersToFirst:N1} tirages en moyenne, soit {odds.ExpectedOffersToFirst:N1} or si chaque offre demande une relance à 1 or."
                    : "Aucune copie indiquée comme restante.";
            }
            catch (FormatException ex) { chanceResult.Text = ex.Message; expectation.Text = ""; }
        }

        foreach (var box in new[] { baseGold, buys, sells, rolls, level, extra }) box.TextChanged += (_, _) => Budget();
        foreach (var box in new[] { pool, targets, slots, repeats, goal }) box.TextChanged += (_, _) => Probability();
        Budget();
        Probability();
    }
}
