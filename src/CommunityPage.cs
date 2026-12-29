using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private const string CommunityFile = "communaute.json";
    private bool communityBusy;

    private Border CommunityPanel(Action back)
    {
        var api = new CommunityClient();
        var identity = storage.Read<CommunityIdentity?>(CommunityFile, null);
        var body = new StackPanel();
        var title = new DockPanel();
        var close = Btn("Retour à l’historique", back);
        DockPanel.SetDock(close, Dock.Right);
        title.Children.Add(close);
        title.Children.Add(T("Partage communautaire", 23, strong: true, right: 12));
        var server = Input(identity?.Endpoint ?? "http://127.0.0.1:8765/", "Adresse du serveur communautaire");
        server.IsReadOnly = identity is not null;
        var identityRow = Wrap();
        var accountStatus = T("", 13, "Muted", top: 5);
        var status = T("", 13, "Gold", top: 7);
        var gamesAvailable = games.Where(g => g.Source is { Length: 64 } id && id.All(Uri.IsHexDigit) &&
            storage.Exists($"replay-{id}.json")).OrderByDescending(g => g.Date).Take(100).ToArray();
        var labels = gamesAvailable.Select((g, index) => $"{index + 1} · {g.Date:g} · {g.Mode} · {g.Hero} · #{g.Place}").ToArray();
        int selected = 0;
        var choices = Wrap();
        var patch = Input("", "Patch Hearthstone à partager");
        bool includeRounds = false;
        var preview = new TextBox
        {
            Visibility = Visibility.Collapsed, IsReadOnly = true, MinHeight = 120, MaxHeight = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new System.Windows.Media.FontFamily("Consolas")
        };
        System.Windows.Automation.AutomationProperties.SetName(preview, "Aperçu JSON de la partie");
        CommunityGame? reviewed = null;
        var reviewActions = Wrap();
        var inspect = Btn("Préparer l’aperçu");
        var send = Btn("Envoyer cette partie", main: true);
        inspect.Click += (_, _) => Prepare();
        send.IsEnabled = false;
        send.Visibility = Visibility.Collapsed;
        reviewActions.Children.Add(inspect);
        reviewActions.Children.Add(send);
        if (labels.Length > 0)
        {
            choices.Children.Add(Choice(labels, labels[0], "Replay à partager", label =>
            {
                selected = Array.IndexOf(labels, label);
                ClearReview();
            }));
            choices.Children.Add(Field("Patch Hearthstone", patch, 150));
            choices.Children.Add(Check("Inclure les tours et décisions observés", false, value => { includeRounds = value; ClearReview(); }));
        }
        else
        {
            choices.Children.Add(T("Aucun replay local disponible pour un dépôt.", 13, "Muted"));
            inspect.IsEnabled = false;
        }
        patch.TextChanged += (_, _) => ClearReview();
        var endpointRow = Wrap();
        endpointRow.Children.Add(Field("Adresse du serveur", server, 310));
        var statsPanel = new StackPanel();
        var analysisPanel = new StackPanel();
        var mode = "solo";
        var statsPatch = Input("", "Patch des agrégats");
        var statsFields = Wrap();
        statsFields.Children.Add(Field("Patch", statsPatch, 140));
        statsFields.Children.Add(Choice(["Solo", "Duos"], "Solo", "Mode des agrégats", value =>
        {
            mode = value == "Solo" ? "solo" : "duo";
            statsPanel.Children.Clear();
            analysisPanel.Children.Clear();
        }));
        var readStats = Btn("Consulter les agrégats");
        var readAnalysis = Btn("Analyser les décisions et compositions");
        var round = Input("8", "Tour à analyser");
        statsFields.Children.Add(readStats);
        statsFields.Children.Add(Field("Tour à analyser", round, 94));
        statsFields.Children.Add(readAnalysis);
        send.Click += (_, _) => Run(Submit);
        readStats.Click += (_, _) => Run(ShowStats);
        readAnalysis.Click += (_, _) => Run(ShowAnalysis);
        round.TextChanged += (_, _) => analysisPanel.Children.Clear();
        statsPatch.TextChanged += (_, _) => ClearStudies();
        server.TextChanged += (_, _) => ClearStudies();
        Add(body, title, T("Choisissez une partie et vérifiez les données avant chaque envoi. Les notes personnelles et les journaux bruts restent sur cet ordinateur.",
            13, "Muted", top: 5, bottom: 10), endpointRow, identityRow, accountStatus, Divider(), choices, reviewActions, preview,
            Divider(), T("Statistiques communautaires", 17, strong: true, bottom: 6), statsFields, statsPanel, analysisPanel, status);
        DrawIdentity();
        return Panel(body);

        void DrawIdentity()
        {
            identityRow.Children.Clear();
            inspect.IsEnabled = identity is not null && labels.Length > 0 && !communityBusy;
            readStats.IsEnabled = !communityBusy;
            readAnalysis.IsEnabled = !communityBusy;
            server.IsReadOnly = identity is not null || communityBusy;
            if (identity is null)
            {
                accountStatus.Text = "Aucune identité enregistrée. La création de l’identité ne transmet aucune donnée de partie.";
                var create = Btn("Créer mon identité", () => Run(Register));
                create.IsEnabled = !communityBusy;
                identityRow.Children.Add(create);
                return;
            }
            accountStatus.Text = $"Identité pseudonyme enregistrée pour ce serveur · conservation annoncée {identity.RetentionDays} jours.";
            var delete = Btn("Supprimer mon identité et mes dépôts", () => Run(Delete));
            delete.IsEnabled = false;
            identityRow.Children.Add(Check("Confirmer la suppression des données sur le serveur", false,
                value => delete.IsEnabled = value && !communityBusy));
            identityRow.Children.Add(delete);
        }

        void ClearStudies()
        {
            statsPanel.Children.Clear();
            analysisPanel.Children.Clear();
        }

        void ClearReview()
        {
            reviewed = null;
            preview.Clear();
            preview.Visibility = Visibility.Collapsed;
            send.IsEnabled = false;
            send.Visibility = Visibility.Collapsed;
        }

        void Prepare()
        {
            ClearReview();
            if (identity is null || selected < 0 || selected >= gamesAvailable.Length) return;
            try
            {
                var game = gamesAvailable[selected];
                var replay = storage.Read<Replay?>($"replay-{game.Source}.json", null) ??
                    throw new FormatException("Ce replay n’est plus disponible.");
                var token = CommunityVault.Unprotect(identity.ProtectedToken);
                if (!CommunityClient.ValidToken(token)) throw new FormatException("Identité communautaire illisible.");
                reviewed = CommunityDraft.Build(game, replay, patch.Text.Trim(), token, includeRounds, DateTimeOffset.UtcNow);
                preview.Text = CommunityDraft.Preview(reviewed);
                preview.Visibility = Visibility.Visible;
                send.Visibility = Visibility.Visible;
                send.IsEnabled = !communityBusy;
                status.Text = $"Destinataire · {identity.Endpoint}";
            }
            catch (Exception ex) when (ex is FormatException or Win32Exception) { status.Text = ex.Message; }
        }

        async void Run(Func<Task> work)
        {
            if (communityBusy) return;
            communityBusy = true;
            inspect.IsEnabled = send.IsEnabled = false;
            DrawIdentity();
            status.Text = "Requête en cours…";
            try { await work(); }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or Win32Exception) { status.Text = ex.Message; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or UnauthorizedAccessException)
            { status.Text = "La requête ou l’enregistrement local a échoué. Vérifiez le serveur et réessayez."; }
            finally
            {
                communityBusy = false;
                DrawIdentity();
                send.IsEnabled = reviewed is not null && identity is not null;
            }
        }

        async Task Register()
        {
            if (storage.Read<CommunityIdentity?>(CommunityFile, null) is { } recorded)
            {
                identity = recorded;
                server.Text = recorded.Endpoint;
                status.Text = "L’identité enregistrée a été rechargée.";
                return;
            }
            var destination = CommunityClient.Endpoint(server.Text);
            var registration = await api.Register(destination);
            identity = new(destination.AbsoluteUri, CommunityVault.Protect(registration.Token), registration.RetentionDays);
            storage.Write(CommunityFile, identity);
            server.Text = identity.Endpoint;
            status.Text = "Identité créée. Vous pouvez préparer un aperçu.";
        }

        async Task Submit()
        {
            if (reviewed is not { } payload || identity is not { } account) return;
            if (storage.Read<CommunityIdentity?>(CommunityFile, null) != account)
            {
                ClearReview();
                throw new InvalidOperationException("L’identité enregistrée a changé. Rouvrez l’écran de partage.");
            }
            var response = await api.Submit(CommunityClient.Endpoint(account.Endpoint), CommunityVault.Unprotect(account.ProtectedToken), payload);
            status.Text = response.Duplicate ? "Cette partie est déjà enregistrée." : "Partie enregistrée par le serveur.";
            ClearReview();
        }

        async Task Delete()
        {
            if (identity is not { } account || storage.Read<CommunityIdentity?>(CommunityFile, null) != account)
                throw new InvalidOperationException("L’identité enregistrée a changé. Rouvrez l’écran de partage.");
            await api.Delete(CommunityClient.Endpoint(account.Endpoint), CommunityVault.Unprotect(account.ProtectedToken));
            storage.Write<CommunityIdentity?>(CommunityFile, null);
            identity = null;
            ClearReview();
            status.Text = "Le serveur a confirmé la suppression de l’identité et de ses dépôts. Les replays locaux restent disponibles.";
        }

        async Task ShowStats()
        {
            statsPanel.Children.Clear();
            string requested = statsPatch.Text.Trim(), requestedMode = mode;
            var destination = CommunityClient.Endpoint(server.Text);
            var stats = await api.Stats(destination, requested, requestedMode);
            status.Text = "";
            if (statsPatch.Text.Trim() != requested || mode != requestedMode) return;
            if (stats.Rows.Length == 0)
            {
                statsPanel.Children.Add(T($"Aucun résultat publié · seuil de {stats.MinContributors} contributeurs par héros.",
                    13, "Muted"));
                return;
            }
            foreach (var row in stats.Rows)
            {
                string top = requestedMode == "solo" && row.TopFour is double topFour ? $" · Top 4 {topFour:P0}" :
                    requestedMode == "duo" && row.TopTwo is double topTwo ? $" · Top 2 {topTwo:P0}" : "";
                statsPanel.Children.Add(T($"{DisplayName(row.Hero)} · {row.Samples} parties · {row.Contributors} contributeurs · " +
                    $"place moyenne {row.AveragePlace:N1} · Top 1 {row.FirstPlace:P0}{top}", 13, "Muted", bottom: 3));
            }
        }

        async Task ShowAnalysis()
        {
            analysisPanel.Children.Clear();
            string requested = statsPatch.Text.Trim(), requestedMode = mode, requestedRound = round.Text;
            int turn = Number(requestedRound, "Le tour", 1, 60);
            var result = await api.Analysis(CommunityClient.Endpoint(server.Text), requested, requestedMode, turn);
            status.Text = "";
            if (statsPatch.Text.Trim() != requested || mode != requestedMode || round.Text != requestedRound) return;
            analysisPanel.Children.Add(RenderAnalysis(result, message => status.Text = message));
        }
    }

    private StackPanel RenderAnalysis(CommunityAnalysis result, Action<string> status)
    {
        var analysisPanel = new StackPanel();
        if (result.Status == "insufficient")
        {
            analysisPanel.Children.Add(T($"Échantillon insuffisant pour le tour {result.Round} · minimum de {result.MinContributors} contributeurs par groupe.",
                13, "Muted", top: 5));
            return analysisPanel;
        }
        analysisPanel.Children.Add(T($"Tour {result.Round} · résultats observés sur d’autres contributeurs que pour la découverte des associations.",
            13, "Muted", top: 5, bottom: 5));

        if (result.Compositions.Length > 0) analysisPanel.Children.Add(T("Associations de cartes", 16, strong: true, top: 8));
        foreach (var formation in result.Compositions)
        {
            var part = new StackPanel();
            string confidence = formation.Evidence switch
            {
                "positive" => "Écart favorable observé", "negative" => "Écart défavorable observé", _ => "Écart incertain"
            };
            Add(part, T(string.Join(" · ", formation.Pieces.Select(DisplayName)), 14, strong: true),
                T($"Taverne {formation.Tier} · {confidence}", 12, "Violet", top: 3),
                T($"Avec ces cartes · {Outcomes(formation.Observed)}", 13, "Muted", top: 4),
                T($"Autres plateaux du même niveau · {Outcomes(formation.Comparison)}", 13, "Muted", top: 3));
            var cards = formation.Pieces.Select(catalog.BaseId).Distinct().Select(id => catalog.Find(id)).OfType<Card>()
                .Where(c => c.IsBattlegroundsPoolMinion && (result.Mode == "duo" || !c.IsBattlegroundsDuosExclusive)).ToArray();
            if (cards.Length > 0)
                part.Children.Add(Btn("Suivre les pièces disponibles", () =>
                {
                    foreach (var card in cards)
                        if (!prefs.Favorites.Contains(card.Id)) prefs.Favorites.Add(card.Id);
                    SavePreferences();
                    status("Pièces ajoutées à la wishlist.");
                }));
            analysisPanel.Children.Add(Panel(part, 10));
        }

        if (result.Purchases.Length > 0) analysisPanel.Children.Add(T("Les mêmes deux cartes en boutique", 16, strong: true, top: 8));
        foreach (var pair in result.Purchases)
        {
            var part = new StackPanel();
            Add(part, T(Context(pair.Tier, pair.GoldBand, pair.LifeBand), 12, "Violet"),
                T($"{DisplayName(pair.Options[0])} · {Outcomes(pair.Left)}", 13, top: 3),
                T($"{DisplayName(pair.Options[1])} · {Outcomes(pair.Right)}", 13, top: 3));
            analysisPanel.Children.Add(Panel(part, 10));
        }

        if (result.Actions.Length > 0) analysisPanel.Children.Add(T("Première action observée", 16, strong: true, top: 8));
        foreach (var group in result.Actions)
        {
            var part = new StackPanel();
            part.Children.Add(T(Context(group.Tier, group.GoldBand, group.LifeBand), 12, "Violet"));
            foreach (var action in group.Outcomes)
                part.Children.Add(T($"{ActionName(action.Action)} · {Outcomes(action.Observed)}", 13, top: 3));
            analysisPanel.Children.Add(Panel(part, 10));
        }

        return analysisPanel;

        string Outcomes(CommunityOutcomes value) =>
            $"{value.Samples} contributeurs · place {value.AveragePlace:N1} · Top 1 {value.FirstPlace:P0} · Top {result.Top} {value.Top:P0} " +
            $"(intervalle {value.Low:P0}–{value.High:P0})";

        static string Context(int tier, int gold, int life)
        {
            string budget = gold switch { 0 => "0–2", 1 => "3–5", 2 => "6–8", _ => "9+" };
            string health = life switch { 0 => "1–12", 1 => "13–25", _ => "26+" };
            return $"Taverne {tier} · or {budget} · vie {health}";
        }

        static string ActionName(string action) => action switch
        {
            "buy" => "Achat", "buySpell" => "Achat de sort", "sell" => "Vente", "roll" => "Actualisation",
            "freezeToggle" => "Bascule du gel", "upgrade" => "Montée de taverne", _ => action
        };
    }
}
