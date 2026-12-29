using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Vigie;

internal static partial class LearningCapture
{
    internal const string WindowTitle = "IA · Difew Overlay";
    [GeneratedRegex(@"^(?:BG|EBG_|TB_Bacon)[A-Za-z0-9_-]{1,70}$")]
    private static partial Regex CardCode();

    private static string? Card(string? id) => id is not null && CardCode().IsMatch(id) ? id : null;

    internal static void Export(Storage store, string name, Replay replay, LiveState result, HudForecastCapture? capture = null)
    {
        var predictions = capture?.Read(replay.Id) ?? new Dictionary<int, HudForecastSnapshot[]>();
        var traces = (replay.Combats ?? []).GroupBy(combat => combat.Turn).ToDictionary(group => group.Key,
            group => group.OrderByDescending(combat => combat.EndObserved).ThenByDescending(combat => combat.Steps.Length).First());
        var turns = traces.Keys.Concat(predictions.Keys).Distinct().Order();
        store.Write(name, new
        {
            schema = 1,
            jeu = "Hearthstone Champs de bataille",
            mode = result.Mode is "Solo" or "Duo" ? result.Mode : "Inconnu",
            place = result.Place,
            heros = Card(replay.HeroId),
            decisions = (replay.Decisions ?? []).Select((decision, index) => new
            {
                ordre = index + 1,
                tour = decision.Round,
                action = decision.Action,
                carteJouee = Card(decision.PlayedCard),
                cible = Card(decision.Target),
                positionCible = decision.TargetSlot,
                choixProposes = decision.ChoiceOffers?.Select(Card),
                or = decision.Gold,
                vie = decision.Life,
                armure = decision.Context?.Armor,
                niveau = decision.Tier,
                boutique = Units(decision.Context?.Shop),
                plateau = Units(decision.Context?.Board),
                main = Units(decision.Context?.Recruitment.Hand),
                coutActualisation = decision.Context?.Recruitment.RollCost,
                coutMontee = decision.Context?.Recruitment.UpgradeCost,
                boutiqueGelee = decision.Context?.Recruitment.Frozen,
                choixEnCours = decision.Context?.ChoicePending
            }),
            tours = replay.Timeline.Select(moment => new
            {
                tour = moment.Round,
                phase = moment.Phase,
                or = moment.Gold,
                vie = moment.Life,
                armure = moment.Armor,
                niveau = moment.Level,
                plateau = Units(moment.Board),
                boutique = Units(moment.Shop),
                adversaire = Units(moment.Opponent),
                main = Units(moment.Recruitment?.Hand)
            }),
            combats = turns.Select(turn =>
            {
                var combat = traces.GetValueOrDefault(turn);
                return new
                {
                    tour = turn,
                    issue = combat?.ObservedOutcome switch
                    {
                        BattleOutcome.Win => "Victoire",
                        BattleOutcome.Draw => "Égalité",
                        BattleOutcome.Loss => "Défaite",
                        _ => "Inconnue"
                    },
                    complet = combat is { EndObserved: true, Truncated: false },
                    previsionsHud = predictions.GetValueOrDefault(turn) ?? [],
                    plateau = Units(combat?.Opening?.Friendly),
                    adversaire = Units(combat?.Opening?.Enemy),
                    attaques = (combat?.Steps ?? []).Select(step => new
                    {
                        attaquant = Card(step.Attacker.Card),
                        defenseur = Card(step.Defender.Card),
                        attaqueAlliee = step.FriendlyAttack,
                        coupSurHeros = step.HeroStrike,
                        vieHerosApres = step.HeroLifeAfter,
                        armureHerosApres = step.HeroArmorAfter
                    })
                };
            }),
            duos = (replay.Transfers ?? []).Select(transfer => new { tour = transfer.Round, carte = Card(transfer.Card), envoye = transfer.SentByYou })
        });
    }

    private static object? Units(Observation[]? cards) => cards?.Select(card => new
    {
        id = Card(card.Id),
        attaque = card.Attack,
        pv = card.Health,
        niveau = card.Tier,
        position = card.Slot,
        cout = card.Price,
        motsCles = card.Flags,
        gelee = card.Frozen,
        offreSpeciale = card.SpecialOffer
    });

    internal static void BuildProfile(Storage store)
    {
        int games = 0;
        var actions = new Dictionary<(int Tour, string Action), int>();
        var buys = new Dictionary<string, int>();
        var finishes = new Dictionary<(string Mode, int Place), int>();
        foreach (var file in Directory.EnumerateFiles(store.Folder, "partie-*.json"))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                var match = document.RootElement;
                string mode = match.GetProperty("mode").GetString() ?? "Inconnu";
                int place = match.GetProperty("place").GetInt32();
                foreach (var choice in match.GetProperty("decisions").EnumerateArray())
                {
                    int round = choice.GetProperty("tour").GetInt32();
                    string action = choice.GetProperty("action").GetString() ?? "";
                    actions[(round, action)] = actions.GetValueOrDefault((round, action)) + 1;
                    if (action is "Achat" or "Achat de sort" && Card(choice.GetProperty("cible").GetString()) is { } card)
                        buys[card] = buys.GetValueOrDefault(card) + 1;
                }
                finishes[(mode, place)] = finishes.GetValueOrDefault((mode, place)) + 1;
                games++;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { }
        }
        store.Write("profil.json", new
        {
            schema = 1,
            parties = games,
            actionsParTour = actions.OrderBy(entry => entry.Key.Tour).ThenBy(entry => entry.Key.Action)
                .Select(entry => new { entry.Key.Tour, entry.Key.Action, total = entry.Value }),
            cartesAchetees = buys.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key)
                .Select(entry => new { carte = entry.Key, achats = entry.Value }),
            classements = finishes.OrderBy(entry => entry.Key.Mode).ThenBy(entry => entry.Key.Place)
                .Select(entry => new { entry.Key.Mode, entry.Key.Place, total = entry.Value })
        });
    }

    internal static Window CreateWindow(string folder, string? initialJournal = null)
    {
        var storage = new Storage(Path.Combine(folder, "Parties"));
        var forecastCapture = new HudForecastCapture(Storage.Default());
        var layout = new StackPanel { Margin = new Thickness(22) };
        var banner = new TextBlock { Text = "Collecteur Champs de bataille", FontSize = 23, FontWeight = FontWeights.SemiBold };
        var notice = new TextBlock
        {
            Text = "Le collecteur enregistre les parties suivies dans le dossier Parties. Le bouton de partage prépare des ZIP à envoyer.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 13)
        };
        var status = new TextBlock { Text = "Collecte arrêtée.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 2) };
        var toggle = new Button { Content = "Démarrer la collecte", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        var browse = new Button { Content = "Choisir le dossier des journaux…", Padding = new Thickness(10, 5, 10, 5) };
        var controls = new WrapPanel();
        controls.Children.Add(toggle);
        controls.Children.Add(browse);
        var prepare = new Button { Content = "Préparer le ZIP à partager", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        var reveal = new Button { Content = "Ouvrir le dossier des ZIP", Padding = new Thickness(10, 5, 10, 5), Visibility = Visibility.Collapsed };
        var shareControls = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        shareControls.Children.Add(prepare);
        shareControls.Children.Add(reveal);
        var shareStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) };
        foreach (var item in new FrameworkElement[] { banner, notice, controls, status, shareControls, shareStatus }) layout.Children.Add(item);
        var window = new Window
        {
            Title = WindowTitle, Width = 560, SizeToContent = SizeToContent.Height, Content = layout,
            ResizeMode = ResizeMode.CanMinimize, WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        LogReader? reader = null;
        string? path = initialJournal;
        string? followed = null;
        int saved = 0;
        bool busy = false;
        EventWaitHandle? forecastCollection = null;
        (Replay Replay, LiveState Result, string File, long EndsAt)? lastSaved = null;
        string? sharedFolder = null;
        prepare.Click += async (_, _) =>
        {
            prepare.IsEnabled = false;
            shareStatus.Text = "Compression des parties…";
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string destination = Path.Combine(desktop, $"IA à partager - {DateTime.Now:yyyy-MM-dd HHmmss}");
                while (Directory.Exists(destination)) destination += " bis";
                var result = await Task.Run(() => LearningShare.Create(storage.Folder, destination));
                if (result.Archives.Length == 0)
                {
                    shareStatus.Text = "Aucune partie terminée à partager.";
                    return;
                }
                sharedFolder = destination;
                reveal.Visibility = Visibility.Visible;
                shareStatus.Text = $"{result.Games} partie(s) · {result.Archives.Length} ZIP sur le Bureau.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                shareStatus.Text = "Écriture du ZIP impossible sur le Bureau.";
            }
            finally { prepare.IsEnabled = true; }
        };
        reveal.Click += (_, _) =>
        {
            if (sharedFolder is { } folderPath && Directory.Exists(folderPath))
            {
                using var explorer = Process.Start(new ProcessStartInfo(folderPath) { UseShellExecute = true });
            }
        };
        toggle.Click += (_, _) =>
        {
            if (reader is not null) { Stop(); return; }
            Start();
        };
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = "Sélectionner le dossier Logs de Hearthstone" };
            if (dialog.ShowDialog(window) == true)
            {
                path = dialog.FolderName;
                status.Text = "Dossier des journaux sélectionné.";
            }
        };
        window.Closed += (_, _) => Stop();
        timer.Tick += async (_, _) =>
        {
            if (busy || reader is not { } current) return;
            busy = true;
            try
            {
                var state = await Task.Run(() => current.Read(path));
                if (current != reader) return;
                if (lastSaved is { } recent)
                {
                    if (Environment.TickCount64 >= recent.EndsAt) lastSaved = null;
                    else if (current.Replays.FirstOrDefault(item => item.Id == recent.Replay.Id) is { } enriched && enriched.Improves(recent.Replay))
                    {
                        Export(storage, recent.File, enriched, recent.Result, forecastCapture);
                        lastSaved = (enriched, recent.Result, recent.File, recent.EndsAt);
                    }
                }
                var result = current.Completed.Append(state)
                    .FirstOrDefault(candidate => followed is not null && candidate.MatchId == followed && candidate.Place is not null);
                var replay = result is null ? null : current.Replays.FirstOrDefault(item => item.Id == followed);
                if (result is not null && replay is not null)
                {
                    string file = $"partie-{Guid.NewGuid():N}.json";
                    Export(storage, file, replay, result, forecastCapture);
                    lastSaved = (replay, result, file, Environment.TickCount64 + 5000);
                    followed = null;
                    saved++;
                    await Task.Run(() => BuildProfile(storage));
                    if (current != reader) return;
                }
                if (current.LiveSnapshotReady && state is { Active: true, Round: > 0, MatchId: { } active })
                    followed = active;
                timer.Interval = TimeSpan.FromMilliseconds(current.Found && !current.LiveSnapshotReady ? 150 : 1000);
                status.Text = $"{saved} partie(s) enregistrée(s) pendant cette ouverture.\n" +
                    (followed is null ? current.Status + " · En attente d’une partie." : "Partie suivie. Laisse la fenêtre ouverte jusqu’au résultat.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Stop();
                status.Text = "Écriture impossible dans Parties. Déplace le dossier IA dans un emplacement où tu peux écrire.";
            }
            finally { busy = false; }
        };
        return window;

        void Start()
        {
            if (reader is not null) return;
            reader = new LogReader(learning: true);
            forecastCollection = HudForecastCapture.OpenCollection();
            toggle.Content = "Arrêter la collecte";
            browse.IsEnabled = false;
            banner.Text = "Collecte active · Champs de bataille";
            status.Text = "Recherche du journal de Hearthstone…";
            timer.Start();
        }

        void Stop()
        {
            timer.Stop();
            reader = null;
            followed = null;
            lastSaved = null;
            forecastCollection?.Dispose();
            forecastCollection = null;
            browse.IsEnabled = true;
            toggle.Content = "Démarrer la collecte";
            banner.Text = "Collecteur Champs de bataille";
            status.Text = $"Collecte arrêtée. {saved} partie(s) enregistrée(s) pendant cette ouverture.";
        }
    }
}
