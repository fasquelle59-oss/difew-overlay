using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace Vigie;

public partial class App : Application
{
    private Mutex? mutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
#if PORTABLE_IA
        if (e.Args is ["--installer-maj-ia", var previous] && int.TryParse(previous, out int process) &&
            Environment.ProcessPath is { } candidate)
        {
            Shutdown(PortableUpdate.Install(candidate, process));
            return;
        }
        if (e.Args is ["--verifier-maj-ia"] && Environment.ProcessPath is { } testCandidate)
        {
            Shutdown(await PortableUpdate.Schedule(testCandidate) ? 0 : 1);
            return;
        }
#endif
        if (e.Args is ["--collecte-ia", var captureFolder, .. var captureOptions] && captureOptions.Length <= 1)
        {
            if (captureOptions is ["--demarrage-auto"])
            {
                Shutdown();
                return;
            }
            string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(captureFolder));
            string folderKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())));
            mutex = new Mutex(true, $"DifewOverlay.Collecte.{folderKey}", out bool ownsCollector);
            if (!ownsCollector)
            {
                Shutdown();
                return;
            }
            MainWindow = LearningCapture.CreateWindow(folder,
                captureOptions.Length == 1 ? Path.GetFullPath(captureOptions[0]) : null);
            MainWindow.Show();
            return;
        }
        if (e.Args is ["--verifier-collecte-ia", var sourceJournal, var sampleFolder])
        {
            Diagnostics.VerifyLearningCapture(this, Path.GetFullPath(sourceJournal), Path.GetFullPath(sampleFolder));
            return;
        }
        if (e.Args is ["--audit-import-ia", var sourceExport, var auditFolder, var auditCatalogue])
        {
            Diagnostics.AuditLearningInbox(this, Path.GetFullPath(sourceExport), Path.GetFullPath(auditFolder), Path.GetFullPath(auditCatalogue));
            return;
        }
        if (e.Args is ["--audit-partage-ia", var sourceParts, var shareFolder])
        {
            Diagnostics.AuditLearningShare(this, Path.GetFullPath(sourceParts), Path.GetFullPath(shareFolder));
            return;
        }
        if (e.Args is ["--audit-combat-ia", var combatArchive, var combatHero, var combatReport, var combatCatalogue])
        {
            Diagnostics.AuditCapturedCombats(this, Path.GetFullPath(combatArchive), combatHero,
                Path.GetFullPath(combatReport), Path.GetFullPath(combatCatalogue));
            return;
        }
        if (e.Args is ["--audit-previsions-ia", var forecastJournal, var forecastReport, var forecastCatalogue])
        {
            Diagnostics.AuditHudForecastLearning(this, Path.GetFullPath(forecastJournal), Path.GetFullPath(forecastReport),
                Path.GetFullPath(forecastCatalogue));
            return;
        }
        if (e.Args.Length is 2 or 3 && e.Args[0] is "--verify" or "--verify-no-ocr")
        {
            Diagnostics.Run(this, Path.GetFullPath(e.Args[1]), e.Args.Length == 3 ? Path.GetFullPath(e.Args[2]) : null,
                verifyOcr: e.Args[0] == "--verify");
            return;
        }
        if (e.Args is ["--prepare-catalog", var asset, var cacheFolder, var version])
        {
            PrepareCatalog(asset, cacheFolder, version);
            return;
        }
        if (e.Args is ["--verify-community", var testServer])
        {
            Diagnostics.VerifyCommunityServer(this, testServer);
            return;
        }
        if (e.Args is ["--audit-meta", var metaReport])
        {
            AuditMeta(Path.GetFullPath(metaReport));
            return;
        }
        if (e.Args is ["--audit-shop-screen", var shopReport, var shopCatalog])
        {
            AuditShopScreen(Path.GetFullPath(shopReport), Path.GetFullPath(shopCatalog));
            return;
        }
        if (e.Args is ["--audit-lineup-replay", var replayFile, var replayMode, var replayReport, .. var catalogueFile])
        {
            Diagnostics.AuditLineupReplay(this, Path.GetFullPath(replayFile), replayMode,
                Path.GetFullPath(replayReport), catalogueFile.Length == 1 ? Path.GetFullPath(catalogueFile[0]) : null);
            return;
        }
        if (e.Args is ["--audit-tavern-hud", var tavernJournal, var tavernOutput])
        {
            Diagnostics.AuditTavernHud(this, Path.GetFullPath(tavernJournal), Path.GetFullPath(tavernOutput));
            return;
        }
        if (e.Args is ["--audit-replay-coach", var coachInput, var coachReport, var coachCatalogue])
        {
            Diagnostics.AuditReplayCoach(this, Path.GetFullPath(coachInput),
                Path.GetFullPath(coachReport), Path.GetFullPath(coachCatalogue));
            return;
        }
        if (e.Args is ["--audit-shop-image", var shopImage, var imageReport, var offerCount, .. var portraitFiles] &&
            int.TryParse(offerCount, out int expectedOffers))
        {
            try
            {
                var frame = Open(shopImage);
                var hits = ShopPortraitLocator.Locate(frame, portraitFiles.ToDictionary(file => Path.GetFileNameWithoutExtension(file), Open));
                var badges = ShopBadgeLocator.Locate(frame, expectedOffers);
                File.WriteAllText(imageReport, JsonSerializer.Serialize(new { hits, badges }, new JsonSerializerOptions { WriteIndented = true }));
                Shutdown();
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
            {
                File.WriteAllText(imageReport, ex.Message);
                Shutdown(1);
            }
            return;

            static System.Windows.Media.Imaging.BitmapSource Open(string path) =>
                new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.GetFullPath(path)));
        }
        if (e.Args is ["--diagnostic", var report])
        {
            try
            {
                Diagnostics.Report(Path.GetFullPath(report));
                Shutdown();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(ex.Message, "Difew Overlay");
                Shutdown(1);
            }
            return;
        }
        if (e.Args is ["--audit-log", var log, var audit])
        {
            try { Diagnostics.AuditLog(log, audit); Shutdown(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                File.WriteAllText(audit, ex.Message);
                Shutdown(1);
            }
            return;
        }
        if (e.Args.Length is >= 3 and <= 5 && e.Args[0] == "--audit-forecasts")
        {
            AuditForecasts(e.Args[1], e.Args[2], e.Args.ElementAtOrDefault(3), e.Args.ElementAtOrDefault(4));
            return;
        }
        if (e.Args.Length is >= 4 and <= 6 && e.Args[0] == "--macro")
        {
            string profile = e.Args[1], rounds = e.Args[2], output = e.Args[3];
            try
            {
                int seed = e.Args.Length >= 5 ? int.Parse(e.Args[4], CultureInfo.InvariantCulture) : 25;
                int seconds = e.Args.Length == 6 ? int.Parse(e.Args[5], CultureInfo.InvariantCulture) : 30;
                var result = MacroEngine.Run(MacroEngine.Import(profile), int.Parse(rounds, CultureInfo.InvariantCulture), seed, turnSeconds: seconds);
                File.WriteAllText(output, JsonSerializer.Serialize(result, MacroEngine.Json));
                Shutdown();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or FormatException or OverflowException or JsonException or UnauthorizedAccessException)
            {
                try { File.WriteAllText(output, JsonSerializer.Serialize(new { error = ex.Message })); }
                catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
                Shutdown(1);
            }
            return;
        }
        bool background = e.Args.Contains("--hud-start");
        mutex = new Mutex(true, "DifewOverlay.Desktop.1", out bool firstInstance);
        if (!firstInstance && (background || !AcquireAfterReopen()))
        {
            Shutdown();
            return;
        }
#if PORTABLE_IA
        if (Environment.ProcessPath is { } executable && !e.Args.Contains("--sans-maj-ia"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Window? progress = null;
            bool updating = await PortableUpdate.Schedule(executable, background ? null : () =>
            {
                progress = new Window
                {
                    Title = "Difew Overlay · Mise à jour",
                    Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Resources/Difew.ico")),
                    Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new System.Windows.Controls.TextBlock
                    {
                        Text = "Téléchargement de la nouvelle version…", Margin = new Thickness(20),
                        TextWrapping = TextWrapping.Wrap
                    }
                };
                progress.Show();
            });
            if (progress is not null)
            {
                progress.Close();
                MainWindow = null;
            }
            if (updating)
            {
                Shutdown();
                return;
            }
        }
#else
        await Task.CompletedTask;
#endif
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        MainWindow = new MainWindow(Storage.Default(), e.Args.Contains("--demo"));
        if (background)
        {
            MainWindow.ShowActivated = false;
            MainWindow.WindowState = WindowState.Minimized;
        }
        MainWindow.Show();
    }

    private bool AcquireAfterReopen()
    {
        // A second launch can arrive before the first window has a handle.
        for (int attempt = 0; attempt < 30; attempt++)
        {
            if (OverlayActivation.Reopen()) return false;
            try
            {
                if (mutex!.WaitOne(0)) return true;
            }
            catch (AbandonedMutexException) { return true; }
            Thread.Sleep(100);
        }
        MessageBox.Show("Difew Overlay est déjà lancé. Sa fenêtre n’a pas répondu au lancement.",
            "Difew Overlay", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private async void AuditShopScreen(string output, string catalogue)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var store = Storage.Default();
            var reader = new LogReader();
            var logPath = store.Read("reglages.json", new Preferences()).Logs;
            LiveState state;
            do { state = reader.Read(logPath); }
            while (reader.Status.StartsWith("Rattrapage", StringComparison.Ordinal));
            if (state is not { Fight: false, InCombatAnimation: false, Active: true, Round: > 0, Shop.Length: > 0, Place: null } ||
                VisualCapture.GameWindow() is not { } frame)
            {
                File.WriteAllText(output, $"Capture de boutique indisponible · {state.Phase} · tour {state.Round}.");
                Shutdown(2);
                return;
            }
            var capture = new System.Windows.Media.Imaging.PngBitmapEncoder();
            capture.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
            using (var file = File.Create(Path.ChangeExtension(output, ".png"))) capture.Save(file);
            var catalog = new Catalog(new Storage(Path.Combine(Path.GetDirectoryName(output)!, "audit-catalogue")), bundled: false);
            await catalog.Refresh(catalogue);
            var art = new HudCardArt(Path.Combine(store.Folder, "illustrations"));
            var shop = state.Shop.Where(card => !card.SpecialOffer && card.Slot > 0).OrderBy(card => card.Slot).ToArray();
            var originals = await Task.WhenAll(shop.Select(card => card.Id).Distinct().Select(async id => (id, Image: await art.ShopPortrait(id))));
            var templates = originals.Where(item => item.Image is not null).ToDictionary(item => item.id, item => item.Image!);
            var hits = ShopPortraitLocator.Locate(frame, templates);
            var badges = ShopBadgeLocator.Locate(frame, shop.Length);
            File.WriteAllText(output, JsonSerializer.Serialize(new
            {
                state.Round, frame.PixelWidth, frame.PixelHeight,
                Offers = shop.Select((offer, index) => new { offer.Id, offer.Slot, offer.Frozen,
                    Name = catalog.Find(offer.Id)?.Name, Rectangle = badges.Length == shop.Length ? badges[index] :
                        hits.TryGetValue(offer.Id, out var bounds) ? (HudBounds?)bounds : null })
            }, new JsonSerializerOptions { WriteIndented = true }));
            Shutdown(0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            File.WriteAllText(output, ex.Message);
            Shutdown(1);
        }
    }

    private async void AuditMeta(string output)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var folder = Path.GetDirectoryName(output)!;
            Directory.CreateDirectory(folder);
            var catalog = new Catalog(new Storage(AppContext.BaseDirectory));
            var meta = new MetaWatch(new Storage(folder), catalog);
            var now = DateTimeOffset.UtcNow;
            await meta.Refresh(now, CancellationToken.None, force: true);
            var videos = meta.Records(now).Where(row => row.Publisher.EndsWith(" · YouTube", StringComparison.Ordinal)).ToArray();
            var verified = videos.Where(video => video.Patch is not null && video.Mode == "tous").Count(video =>
            {
                var card = (video.Cards ?? []).Select(catalog.Find).OfType<Card>().FirstOrDefault(candidate =>
                    (candidate.IsBattlegroundsPoolMinion || candidate.IsBattlegroundsPoolSpell) && !candidate.IsBattlegroundsDuosExclusive);
                if (card is null) return false;
                var context = new LiveState(Active: true, Round: 7, Mode: "Solo", Tier: card.TechLevel, Gold: 10,
                    Shop: [new(card.Id, card.Name, card.Attack, card.Health, card.TechLevel, 1, "")]);
                return MetaCards.Opportunities(context, catalog, video.Patch!, [], [video]).Any(idea => idea.InShop.Contains(card.Id)) &&
                    MetaCards.Opportunities(context with { Shop = [] }, catalog, video.Patch!, [], [video]).Length == 0;
            });
            List<string> report =
            [
                $"YouTube · {meta.Youtube.Status}",
                $"{videos.Count(row => row.Cards is { Length: > 0 })} vidéos avec cartes reconnues",
                $"{videos.Count(row => row.Patch == StrategyReferences.CurrentPatch)} vidéos déclarant le patch {StrategyReferences.CurrentPatch}",
                $"{verified} publications réelles passent le test de l’offre puis du renouvellement dans un état de partie synthétique",
                $"Reddit · {meta.Reddit.Status}",
                $"BattleBytes · {meta.BattleBytesStatus} · {meta.BattleBytes?.Heroes.Length ?? 0} héros · " +
                    $"{meta.BattleBytes?.Compositions.Length ?? 0} compositions"
            ];
            var cohorts = Storage.Default().Read("statistiques-heros.json", new Dictionary<string, HeroCohort>());
            foreach (var mode in new[] { "solo", "duo" })
            {
                var patch = StrategyReferences.CurrentPatch;
                var cohort = cohorts.GetValueOrDefault($"{patch}:{mode}");
                var heroes = HeroGrades.Candidates(catalog, mode);
                var grades = cohort?.IsCurrent(patch, mode, now) == true ? HeroGrades.Compute(cohort.Stats) : [];
                report.Add($"Héros {patch} · {mode} · {heroes.Count(card => grades.ContainsKey(card.Id))}/{heroes.Length} notes vérifiées");
                if (meta.BattleBytes is { } reference && reference.CoversSolo(patch, mode, now))
                {
                    var publicIds = reference.Heroes.Where(hero => hero.Tier is not null).Select(hero => hero.Id).ToHashSet();
                    report.Add($"{heroes.Count(card => publicIds.Contains(card.Id))}/{heroes.Length} héros du catalogue avec une lettre BattleBytes · {reference.Patch}");
                }
            }
            File.WriteAllLines(output, report);
            Shutdown(meta.Youtube.Updated is null ? 1 : 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Shutdown(1);
        }
    }

    private async void PrepareCatalog(string input, string folder, string version)
    {
        try
        {
            var path = Path.GetFullPath(folder);
            await new Catalog(new Storage(path), false).Refresh(input, version);
            Shutdown();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Shutdown(1);
        }
    }

    private async void AuditForecasts(string logs, string output, string? asset, string? cases)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            await Task.Run(async () =>
            {
                var location = Path.GetFullPath(output);
                var auditCatalog = asset is null ? new Catalog(Storage.Default()) :
                    new Catalog(new Storage(Path.Combine(Path.GetDirectoryName(location)!, "catalogue-audit")), false);
                if (asset is not null) await auditCatalog.Refresh(Path.GetFullPath(asset));
                Diagnostics.AuditForecasts(Path.GetFullPath(logs), location, auditCatalog, cases);
            });
            Shutdown();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            try { File.WriteAllText(output, ex.Message); }
            catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
            Shutdown(1);
        }
    }
}
