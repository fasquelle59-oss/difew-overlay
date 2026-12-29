using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Microsoft.Win32;

namespace Vigie;

public partial class MainWindow
{
    private StrategyLibrary? strategyLibrary;
    private readonly Dictionary<(string Patch, string Mode), StrategyEvidence[]> strategyStats = new();
    private Task? sourceRefresh;
    private Task? guideRefresh;
    private MetaWatch? metaWatch;
    private MetaWatch Meta => metaWatch ??= new MetaWatch(storage, catalog);
    private readonly CancellationTokenSource sourceLifetime = new();

    private static readonly string[] KnowledgeLabels =
    [
        "Règles et patchs", "Catalogue", "Héros", "Compositions", "Cartes essentielles", "Cartes secondaires",
        "Plateaux finaux", "Transitions", "Économie", "Montée de taverne", "Synergies", "Contres", "Classement",
        "Stratégies de héros", "Ressources"
    ];

    private StrategyLibrary Strategy => strategyLibrary ??= new StrategyLibrary(storage);

    private Task SearchStrategySources()
    {
        if (sourceRefresh is { IsCompleted: false }) return sourceRefresh;
        return sourceRefresh = Strategy.FindSources(DateTimeOffset.UtcNow, sourceLifetime.Token);
    }

    private async Task RefreshStrategyOnStartup()
    {
        if (closed) return;
        var known = Strategy.Discovery;
        var now = DateTimeOffset.UtcNow;
        bool due = known is null || known.Checked < now.AddHours(known.Success == known.Checked ? -72 : -6);
        try { await Task.WhenAll(prefs.SearchStrategySources && due ? SearchStrategySources() : Task.CompletedTask,
            RefreshStrategicGuides(), prefs.SearchStrategySources ? Meta.Refresh(now, sourceLifetime.Token) : Task.CompletedTask,
            RefreshHeroFeed(now)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException) { }
    }

    private Task RefreshStrategicGuides(bool force = false)
    {
        if (guideRefresh is { IsCompleted: false }) return guideRefresh;
        return guideRefresh = Strategy.RefreshSubscriptions(DateTimeOffset.UtcNow, sourceLifetime.Token, force);
    }

    private Expander StrategyPanel()
    {
        var wrap = new StackPanel();
        var controls = Wrap();
        var output = new StackPanel();
        var discoveryList = new StackPanel();
        var status = T("", 13, "Muted", top: 5);
        var patch = Input(prefs.StrategyPatch, "Patch pour la veille stratégique");
        var query = Input("", "Rechercher un sujet ou une source");
        var catalogue = T("", 12, "Muted", bottom: 8);
        var pages = Wrap();
        var previous = Btn("Précédent");
        var next = Btn("Suivant");
        var number = T("", 13, "Muted", right: 12, top: 7);
        pages.Children.Add(previous);
        pages.Children.Add(number);
        pages.Children.Add(next);
        string? mode = null;
        KnowledgeKind? kind = null;
        var activeOnly = false;
        int pageIndex = 0;
        var modePicker = Choice(["Tous les modes", "Solo", "Duos"], "Tous les modes", "Mode de la veille", value =>
        {
            mode = value == "Solo" ? "solo" : value == "Duos" ? "duo" : null;
            ResetPage();
        });
        var filter = Choice(["Tous les sujets", .. KnowledgeLabels], "Tous les sujets", "Sujet de la veille", value =>
        {
            int index = Array.IndexOf(KnowledgeLabels, value);
            kind = index < 0 ? null : (KnowledgeKind)index;
            ResetPage();
        });
        controls.Children.Add(Field("Patch comparé", patch, 125));
        controls.Children.Add(Field("Recherche", query, 230));
        controls.Children.Add(modePicker);
        controls.Children.Add(filter);
        controls.Children.Add(Check("Patch compatible uniquement", false, value => { activeOnly = value; ResetPage(); }));
        var actions = Wrap();
        var search = Btn("Rechercher des sources");
        actions.Children.Add(search);
        actions.Children.Add(Btn("Importer des guides autorisés", () =>
        {
            var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                int count = Strategy.Import(dialog.FileName, DateTimeOffset.UtcNow);
                status.Text = $"{count} référence(s) dans le fichier de guides.";
                ResetPage();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            { status.Text = ex.Message; }
        }));
        var refreshStats = Btn("Consulter les statistiques communautaires");
        actions.Children.Add(refreshStats);
        actions.Children.Add(Btn("Importer des stats de héros", () =>
        {
            try { status.Text = ImportHeroStats(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { status.Text = "Le fichier ne contient pas une cohorte de héros valide."; }
        }));
        actions.Children.Add(Btn("Actualiser les sources", async () =>
        {
            try
            {
                await Meta.Refresh(DateTimeOffset.UtcNow, sourceLifetime.Token, force: true);
                if (closed) return;
                status.Text = $"YouTube · {Meta.Youtube.Status}   |   Reddit · {Meta.Reddit.Status}   |   BattleBytes · {Meta.BattleBytesStatus}";
                ResetPage();
            }
            catch (OperationCanceledException) { }
        }));
        actions.Children.Add(Btn("Importer depuis Reddit", OpenRedditTools));
        var automatic = Check("Découverte automatique des sources", prefs.SearchStrategySources, enabled =>
        {
            prefs.SearchStrategySources = enabled;
            SavePreferences();
        });
        actions.Children.Add(automatic);
        previous.Click += (_, _) => { pageIndex--; DrawTopics(); };
        next.Click += (_, _) => { pageIndex++; DrawTopics(); };
        var technical = new Expander
        {
            Header = "Sources découvertes sur GitHub",
            Foreground = B("Ink"),
            Margin = new Thickness(0, 10, 0, 3),
            Content = discoveryList
        };
        var feeds = new StackPanel();
        var feedRows = new StackPanel();
        var feedControls = Wrap();
        var feedUrl = Input("", "Adresse Raw GitHub du flux autorisé");
        var addFeed = Btn("S’abonner");
        var refreshFeeds = Btn("Vérifier les flux");
        feedControls.Children.Add(Field("Adresse Raw GitHub de difew-knowledge.json", feedUrl, 285));
        feedControls.Children.Add(addFeed);
        feedControls.Children.Add(refreshFeeds);
        Add(feeds, T("Abonnez-vous aux flux JSON publiés par les auteurs sous licence ouverte. La veille les vérifie chaque jour pendant que Difew est ouvert.",
            12, "Muted", top: 5, bottom: 8), feedControls, feedRows);
        var feedsSection = new Expander
        {
            Header = "Flux de guides autorisés", Foreground = B("Ink"), Content = feeds, Margin = new Thickness(0, 3, 0, 9)
        };
        var section = new Expander
        {
            Header = "Veille stratégique",
            Foreground = B("Ink"),
            Content = wrap
        };
        AutomationProperties.SetAutomationId(section, "Veille stratégique");
        var heroCoverage = new Expander { Header = "Couverture des notes de héros", Foreground = B("Ink") };
        heroCoverage.Expanded += (_, _) => heroCoverage.Content =
            new ScrollViewer { MaxHeight = 400, Content = HeroCoveragePanel("Solo") };
        Add(wrap, T("Comparez des règles d’un patch, des guides d’auteur et des observations chiffrées. Chaque entrée précise sa provenance.", 13, "Muted", top: 8, bottom: 9),
            catalogue, controls, actions, status, technical, feedsSection, heroCoverage, output, pages);
        patch.TextChanged += (_, _) => ResetPage();
        query.TextChanged += (_, _) => ResetPage();
        section.Expanded += (_, args) =>
        {
            if (!ReferenceEquals(args.Source, section)) return;
            ResetPage();
            DrawDiscovery();
            DrawSubscriptions();
        };
        feedsSection.Expanded += (_, _) => DrawSubscriptions();
        addFeed.Click += async (_, _) =>
        {
            try
            {
                Strategy.AddSubscription(feedUrl.Text);
                feedUrl.Text = "";
                await LoadFeeds(force: false);
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or IOException or UnauthorizedAccessException)
            { status.Text = ex.Message; }
        };
        refreshFeeds.Click += async (_, _) => await LoadFeeds(force: true);
        search.Click += async (_, _) =>
        {
            search.IsEnabled = false;
            status.Text = "Recherche de dépôts publics…";
            try { await SearchStrategySources(); status.Text = Strategy.Discovery?.Status ?? ""; DrawDiscovery(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            { if (!closed) status.Text = "La recherche a été interrompue."; }
            finally { search.IsEnabled = true; }
        };
        refreshStats.Click += async (_, _) =>
        {
            string? matchPatch = StrategyLibrary.Patch(patch.Text);
            if (matchPatch is null || mode is null)
            {
                status.Text = "Sélectionnez un patch valide et le mode Solo ou Duos.";
                return;
            }
            string requestMode = mode;
            refreshStats.IsEnabled = false;
            status.Text = "Consultation du pilote communautaire…";
            try
            {
                string address = storage.Read<CommunityIdentity?>(CommunityFile, null)?.Endpoint ?? "http://127.0.0.1:8765/";
                var endpoint = CommunityClient.Endpoint(address);
                var stats = await new CommunityClient().Stats(endpoint, matchPatch, requestMode);
                var time = DateTimeOffset.UtcNow;
                if (strategyStats.Count >= 12 && !strategyStats.ContainsKey((matchPatch, requestMode)))
                    strategyStats.Remove(strategyStats.Keys.First());
                strategyStats[(matchPatch, requestMode)] = StrategyLibrary.CommunityEvidence(stats, time,
                    new Uri(endpoint, $"v1/stats?patch={matchPatch}&mode={requestMode}"), DisplayName);
                status.Text = stats.Rows.Length == 0 ? "Échantillon insuffisant pour ce patch et ce mode." : "Statistiques de placement reçues.";
                ResetPage();
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException or TaskCanceledException)
            { status.Text = "Les statistiques du pilote sont indisponibles."; }
            finally { refreshStats.IsEnabled = true; }
        };
        return section;

        async Task LoadFeeds(bool force)
        {
            addFeed.IsEnabled = refreshFeeds.IsEnabled = false;
            try
            {
                status.Text = "Lecture des flux de guides…";
                await RefreshStrategicGuides(force);
                if (!closed) { status.Text = ""; DrawSubscriptions(); ResetPage(); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            { if (!closed) status.Text = "La vérification des flux a été interrompue."; }
            finally { addFeed.IsEnabled = refreshFeeds.IsEnabled = true; }
        }

        void DrawSubscriptions()
        {
            feedRows.Children.Clear();
            if (Strategy.Subscriptions.Count == 0) feedRows.Children.Add(T("Aucun flux de guides enregistré.", 12, "Muted", bottom: 5));
            foreach (var feed in Strategy.Subscriptions)
            {
                var address = new Uri(feed.Url);
                var row = Wrap();
                string ownerAndRepo = string.Concat(address.Segments.Skip(1).Take(2)).TrimEnd('/');
                row.Children.Add(StrategyLink(ownerAndRepo, feed.Url));
                row.Children.Add(Btn("Se désabonner", () =>
                {
                    try { Strategy.RemoveSubscription(feed.Url); DrawSubscriptions(); ResetPage(); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = ex.Message; }
                }));
                Add(feedRows, row, T(feed.Status + (feed.Success is { } date ? $" · Lu le {date.ToLocalTime():g}" : ""), 12, "Muted", bottom: 6));
            }
        }

        void ResetPage()
        {
            pageIndex = 0;
            DrawTopics();
        }

        void DrawTopics()
        {
            output.Children.Clear();
            if (catalog.Update is { } update)
                catalogue.Text = $"Catalogue chargé · {update.Build} · lecture du {update.CheckedAt:g}";
            else catalogue.Text = "Catalogue hors ligne";
            if (catalog.LastChange is { } change)
                catalogue.Text += $"\nDernier différentiel · {change.Added} ajouts · {change.Changed} modifications · {change.Removed} retraits";
            string? key = StrategyLibrary.Patch(patch.Text);
            if (key is null)
            {
                output.Children.Add(T("Indiquez le patch à comparer, par exemple 37.2.0.", 13, "Gold", top: 6));
                pages.Visibility = Visibility.Collapsed;
                return;
            }
            if (prefs.StrategyPatch != key) { prefs.StrategyPatch = key; SavePreferences(); redrawCompositionPaths?.Invoke(); }
            string searchKey = Catalog.SearchKey(query.Text.Trim());
            var stats = strategyStats.Where(pair => pair.Key.Patch == key && (mode is null || pair.Key.Mode == mode)).SelectMany(pair => pair.Value);
            var now = DateTimeOffset.UtcNow;
            var results = Strategy.Topics(key, mode, now, catalog, stats.Concat(Meta.Records(now)))
                .Where(topic => (!activeOnly || topic.Status == EvidenceStatus.Compatible) && (kind is null || kind == topic.Kind) &&
                    (searchKey.Length == 0 || Catalog.SearchKey(topic.Subject).Contains(searchKey, StringComparison.Ordinal) ||
                     topic.Evidence.Any(row => Catalog.SearchKey(row.Publisher).Contains(searchKey, StringComparison.Ordinal) ||
                                               Catalog.SearchKey(row.Summary).Contains(searchKey, StringComparison.Ordinal)))).ToArray();
            if (results.Length == 0)
            {
                output.Children.Add(T("Aucune connaissance disponible avec ces filtres.", 13, "Muted", top: 6));
                pages.Visibility = Visibility.Collapsed;
                return;
            }
            const int perPage = 6;
            int lastPage = (results.Length - 1) / perPage;
            pageIndex = Math.Clamp(pageIndex, 0, lastPage);
            pages.Visibility = lastPage > 0 ? Visibility.Visible : Visibility.Collapsed;
            previous.IsEnabled = pageIndex > 0;
            next.IsEnabled = pageIndex < lastPage;
            number.Text = $"{pageIndex + 1} / {lastPage + 1}";
            foreach (var topic in results.Skip(pageIndex * perPage).Take(perPage)) output.Children.Add(StrategyCard(topic, key));
        }

        void DrawDiscovery()
        {
            discoveryList.Children.Clear();
            var snapshot = Strategy.Discovery;
            if (snapshot is null)
            {
                discoveryList.Children.Add(T("La découverte ajoute des liens de consultation.", 13, "Muted", top: 6));
                return;
            }
            var date = snapshot.Success is { } success ? $" · Dernier résultat {success.ToLocalTime():g}" : "";
            discoveryList.Children.Add(T(snapshot.Status + date, 12, "Muted", top: 5, bottom: 5));
            foreach (var source in snapshot.Sources.Take(20))
            {
                if (!StrategyLibrary.PublicLink(source.Url, out _)) continue;
                var row = Wrap();
                row.Children.Add(StrategyLink(source.Name, source.Url));
                row.Children.Add(T($"Code · {source.Licence ?? "licence à vérifier"} · activité {source.Updated:dd/MM/yyyy}", 12, "Muted", top: 7));
                discoveryList.Children.Add(row);
            }
        }
    }

    private Border StrategyCard(StrategyTopic topic, string activePatch)
    {
        var body = new StackPanel();
        var freshness = Freshness(topic.Status);
        var scope = topic.Mode == "duo" ? " · Duos" : topic.Mode == "solo" ? " · Solo" : "";
        Add(body, T(topic.Subject, 16, strong: true, bottom: 4),
            T($"{KnowledgeLabels[(int)topic.Kind]} · {freshness}{(topic.Patch is { } patch ? $" ({patch})" : "")}{scope}",
                12, topic.Status == EvidenceStatus.Compatible ? "Mint" : "Muted", bottom: 4));
        if (topic.Divergent) body.Children.Add(T("Les observations des jeux de données indépendants divergent.", 12, "Gold", bottom: 5));
        if (topic.Evidence.Length > 1)
            body.Children.Add(T($"{topic.Evidence.Length} références · {topic.Datasets} jeux de données distincts", 12, "Muted", bottom: 6));
        foreach (var evidenceGroup in topic.Evidence.GroupBy(row => row.Dataset, StringComparer.OrdinalIgnoreCase))
        {
            var row = evidenceGroup.OrderBy(item => StrategyLibrary.Current(item, activePatch, DateTimeOffset.UtcNow, catalog))
                .ThenBy(item => item.Origin).ThenByDescending(item => item.Published).First();
            string sourceType = row.Origin switch
            {
                EvidenceOrigin.Editeur => "Règle publiée par l’éditeur",
                EvidenceOrigin.Donnees when row is { Sample: >= 30, Contributors: >= 10 } => "Agrégat descriptif",
                EvidenceOrigin.Donnees => "Petit échantillon",
                EvidenceOrigin.Auteur => "Conseil d’auteur",
                _ => "Lien de consultation"
            };
            var date = row.Published is { } added ? " · " + added.ToString("dd/MM/yyyy") : "";
            if (row.Origin == EvidenceOrigin.Donnees && row.Published is not null) date = " · Consulté le " + row.Published.Value.ToString("dd/MM/yyyy");
            Add(body, T(row.Summary, 13, bottom: 3),
                T($"{sourceType} · {row.Publisher}{date}{(row.Licence is string licence ? $" · {licence}" : "")}", 12, "Muted", bottom: 4));
            if (row.Cards is { Length: > 0 })
                body.Children.Add(T(string.Join(" · ", row.Cards.Select(DisplayName)), 12, "Violet", bottom: 4));
            var evidenceStatus = StrategyLibrary.Current(row, activePatch, DateTimeOffset.UtcNow, catalog);
            if (evidenceStatus != topic.Status) body.Children.Add(T(Freshness(evidenceStatus), 12, "Gold", bottom: 4));
            body.Children.Add(StrategyLink("Consulter la source", row.Url, row.Origin == EvidenceOrigin.Donnees));
            foreach (var related in evidenceGroup.Where(item => item.Url != row.Url).Take(4))
                body.Children.Add(StrategyLink($"Même jeu de données · {related.Publisher}", related.Url, related.Origin == EvidenceOrigin.Donnees));
        }
        return Panel(body, 11);
    }

    private static string Freshness(EvidenceStatus status) => status switch
    {
        EvidenceStatus.Compatible => "Patch compatible",
        EvidenceStatus.AutrePatch => "Autre patch",
        EvidenceStatus.Archive => "Observation ancienne",
        EvidenceStatus.CarteAbsente => "Carte absente du catalogue actuel",
        _ => "Patch non renseigné"
    };

    private Button StrategyLink(string label, string url, bool allowPilot = false)
    {
        var button = Btn(label, () =>
        {
            bool accepted = StrategyLibrary.PublicLink(url, out var address);
            if (!accepted && allowPilot && Uri.TryCreate(url, UriKind.Absolute, out var local) && local.IsLoopback &&
                local.Scheme is "http" or "https" && local.UserInfo.Length == 0)
            {
                accepted = true;
                address = local;
            }
            if (!accepted) return;
            try { Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        });
        button.ToolTip = url;
        button.HorizontalAlignment = HorizontalAlignment.Left;
        return button;
    }
}
