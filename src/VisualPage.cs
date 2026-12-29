using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Vigie;

public partial class MainWindow
{
    private bool visualCapturing;
    private bool visualWatchBusy;
    private StackPanel? visualHintPanel;
    private static readonly string[] VisualLabels = ["Or", "Vie", "Armure", "Niveau de taverne", "Coût de montée", "Cote", "Familles du lobby"];
    private (string Match, int Round, DateTime Until, VisualReading[] Values)? visualHints;
    private DateTime nextCompositionFamilyRead;

    private async Task RefreshVisualWatch()
    {
        if (closed || demo || !prefs.VisualWatch || prefs.HudStreamer || visualCapturing || visualWatchBusy) return;
        var state = actual;
        if (state is not { Active: true, Fight: false, MatchId: { } match } ||
            prefs.VisualZones is not { Count: > 0 } saved || !foregroundIsGame) { DrawVisualHints(state); return; }
        bool readFamilies = CompositionFamilies(state).Count == 0 && DateTime.Now >= nextCompositionFamilyRead;
        var zones = saved.Where(pair => pair.Value is { IsValid: true } &&
            (pair.Key == VisualField.Familles ? readFamilies :
                state.Round > 0 && pair.Key is >= VisualField.Or and <= VisualField.Montee && JournalValue(state, pair.Key) is null))
            .OrderByDescending(pair => pair.Key == VisualField.Familles).Take(3).ToArray();
        if (zones.Length == 0) { DrawVisualHints(state); return; }
        var frame = VisualCapture.GameWindow();
        if (frame is null) { DrawVisualHints(state); return; }
        DateTime capturedAt = DateTime.Now;
        if (zones.Any(pair => pair.Key == VisualField.Familles)) nextCompositionFamilyRead = capturedAt.AddSeconds(12);
        visualWatchBusy = true;
        try
        {
            var readings = await Task.Run(() => zones.Select(pair => VisualRecognition.Read(frame, pair.Key, pair.Value)).ToArray());
            if (closed || demo || !prefs.VisualWatch || prefs.HudStreamer || actual.MatchId != match ||
                actual.Round != state.Round || actual.Fight || !actual.Active) return;
            visualHints = (match, state.Round, capturedAt.AddSeconds(12), readings);
            ConfirmCompositionFamilies(match, readings);
            DrawVisualHints(actual);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or
            BadImageFormatException or PlatformNotSupportedException or InvalidDataException) { }
        finally { visualWatchBusy = false; }
    }

    private void DrawVisualHints(LiveState state)
    {
        if (page != 0 || visualHintPanel is not { } box) return;
        box.Children.Clear();
        if (VisualHints(state) is { } hint) box.Children.Add(hint);
    }

    private Expander VisualPanel()
    {
        var body = new StackPanel();
        var commands = Wrap();
        var status = T("", 13, "Muted", top: 5, bottom: 6);
        var results = new StackPanel();
        var image = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        var marker = new Rectangle { Stroke = B("Gold"), StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(22, 249, 194, 91)), IsHitTestVisible = false };
        var canvas = new Canvas { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Black, Visibility = Visibility.Collapsed };
        canvas.Children.Add(image);
        canvas.Children.Add(marker);
        var reads = Btn("Lire les zones");
        var restore = Btn("Effacer la zone");
        var capture = Btn("Capturer Hearthstone dans 3 secondes");
        var import = Btn("Ouvrir une capture d’écran");
        BitmapSource? frame = null;
        Point? start = null;
        VisualField field = VisualField.Cote;
        string? match = null;
        int capturedRound = 0;
        DateTime capturedAt = default;
        bool busyVisual = false;
        prefs.VisualZones ??= [];
        commands.Children.Add(import);
        commands.Children.Add(capture);
        commands.Children.Add(Choice(VisualLabels, VisualLabels[(int)field], "Valeur à cadrer", selected =>
        {
            field = (VisualField)Array.IndexOf(VisualLabels, selected);
            DrawZone();
        }));
        commands.Children.Add(restore);
        commands.Children.Add(reads);
        reads.IsEnabled = false;
        Add(body, T("Ouvrez une image ou capturez Hearthstone au premier plan. Choisissez une valeur puis tracez une zone autour de son texte. Les captures restent en mémoire.",
            13, "Muted", top: 5, bottom: 7),
            Check("Lire périodiquement les valeurs numériques manquantes en jeu", prefs.VisualWatch, enabled =>
            {
                prefs.VisualWatch = enabled;
                if (!enabled) visualHints = null;
                SavePreferences();
            }), commands, status, canvas, results);
        canvas.SizeChanged += (_, _) => DrawZone();
        canvas.MouseLeftButtonDown += (_, args) =>
        {
            if (frame is null || busyVisual) return;
            start = CanvasPoint(args.GetPosition(canvas));
            canvas.CaptureMouse();
        };
        canvas.MouseMove += (_, args) =>
        {
            if (start is Point anchor) ShowRectangle(anchor, CanvasPoint(args.GetPosition(canvas)));
        };
        canvas.MouseLeftButtonUp += (_, args) =>
        {
            if (start is not Point anchor) return;
            start = null;
            canvas.ReleaseMouseCapture();
            Point end = CanvasPoint(args.GetPosition(canvas));
            var area = new VisualZone(Math.Min(anchor.X, end.X) / canvas.Width, Math.Min(anchor.Y, end.Y) / canvas.Height,
                Math.Abs(end.X - anchor.X) / canvas.Width, Math.Abs(end.Y - anchor.Y) / canvas.Height,
                frame is { } drawing ? drawing.PixelWidth / (double)drawing.PixelHeight : null);
            if (area.IsValid)
            {
                prefs.VisualZones[field] = area;
                SavePreferences();
                status.Text = $"Zone enregistrée · {VisualLabels[(int)field]}.";
            }
            DrawZone();
        };
        canvas.LostMouseCapture += (_, _) => { start = null; DrawZone(); };
        restore.Click += (_, _) =>
        {
            prefs.VisualZones.Remove(field);
            SavePreferences();
            DrawZone();
        };
        import.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var file = new FileInfo(dialog.FileName);
                if (file.Length > 30 * 1024 * 1024) throw new InvalidDataException("Image trop volumineuse.");
                using var source = file.OpenRead();
                var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
                BitmapSource original = decoder.Frames[0];
                if ((long)original.PixelWidth * original.PixelHeight > VisualRecognition.MaximumPixels)
                    throw new InvalidDataException("Image de plus de 16 mégapixels.");
                var copy = new FormatConvertedBitmap(original, PixelFormats.Bgra32, null, 0);
                int stride = copy.PixelWidth * 4;
                var data = new byte[stride * copy.PixelHeight];
                copy.CopyPixels(data, stride, 0);
                var loaded = BitmapSource.Create(copy.PixelWidth, copy.PixelHeight, 96, 96, PixelFormats.Bgra32, null, data, stride);
                match = null;
                Show(loaded);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
            { status.Text = "Image illisible ou trop volumineuse."; }
        };
        capture.Click += async (_, _) =>
        {
            Toggle(true);
            status.Text = "Placez Hearthstone au premier plan…";
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
                if (closed || page != 7) return;
                visualCapturing = true;
                foreach (var window in hudWindows.Values) window.Conceal();
                HideTavernLayers();
                compositionHud?.Conceal();
                cardTip?.Conceal();
                rivalTip?.Conceal();
                foreach (var window in heroBadges.Values) window.Conceal();
                await Task.Delay(130);
                if (closed || page != 7) return;
                var captured = VisualCapture.GameWindow();
                if (captured is null) { status.Text = "Capture impossible. La fenêtre Hearthstone doit être visible au premier plan."; return; }
                match = !demo && actual is { Active: true, Fight: false, Round: > 0 } ? actual.MatchId : null;
                capturedRound = actual.Round;
                capturedAt = DateTime.Now;
                Show(captured);
                if (prefs.VisualZones.Count > 0) await ReadZones();
            }
            finally { visualCapturing = false; Toggle(false); }
        };
        reads.Click += async (_, _) => await ReadZones();
        return new Expander { Header = "Lecture visuelle locale", Content = body, Foreground = B("Ink") };

        async Task ReadZones()
        {
            if (frame is not { } frozen) return;
            var zones = prefs.VisualZones.Where(pair => Enum.IsDefined(pair.Key) && pair.Value is { IsValid: true }).ToArray();
            if (zones.Length == 0) return;
            Toggle(true);
            results.Children.Clear();
            status.Text = "Lecture des zones…";
            try
            {
                var output = await Task.Run(() => zones.Select(pair => VisualRecognition.Read(frozen, pair.Key, pair.Value)).ToArray());
                if (closed) return;
                status.Text = $"{output.Count(item => item.Accepted)} lecture(s) cohérente(s) sur {output.Length}.";
                foreach (var item in output)
                {
                    string value = item.Number?.ToString() ?? string.Join(" · ", item.Tribes);
                    results.Children.Add(T($"{VisualLabels[(int)item.Field]} · " + (item.Accepted ? $"{value} · confiance {item.Confidence}/100" : item.Status),
                        13, item.Accepted ? "Mint" : "Muted", bottom: 4));
                }
                if (match is not null && match == actual.MatchId && capturedRound == actual.Round && !actual.Fight &&
                    DateTime.Now - capturedAt <= TimeSpan.FromSeconds(12))
                {
                    visualHints = (match, capturedRound, capturedAt.AddSeconds(12), output);
                    ConfirmCompositionFamilies(match, output);
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or
                BadImageFormatException or PlatformNotSupportedException or InvalidDataException)
            { status.Text = "Lecture visuelle indisponible. Vérifiez le dossier vision et le runtime Visual C++ x64."; }
            finally { Toggle(false); }
        }

        void Show(BitmapSource source)
        {
            source.Freeze();
            frame = source;
            double scale = Math.Min(1, Math.Min(720d / source.PixelWidth, 400d / source.PixelHeight));
            canvas.Width = image.Width = source.PixelWidth * scale;
            canvas.Height = image.Height = source.PixelHeight * scale;
            image.Source = source;
            canvas.Visibility = Visibility.Visible;
            results.Children.Clear();
            status.Text = $"{source.PixelWidth} × {source.PixelHeight} · sélectionnez un champ puis cadrez sa valeur.";
            DrawZone();
        }

        void Toggle(bool running)
        {
            busyVisual = running;
            import.IsEnabled = capture.IsEnabled = restore.IsEnabled = !running;
            reads.IsEnabled = !running && frame is not null && prefs.VisualZones.Count > 0;
        }

        Point CanvasPoint(Point point) => new(Math.Clamp(point.X, 0, canvas.Width), Math.Clamp(point.Y, 0, canvas.Height));

        void DrawZone()
        {
            marker.Visibility = Visibility.Collapsed;
            reads.IsEnabled = !busyVisual && frame is not null && prefs.VisualZones.Count > 0;
            if (frame is not null && prefs.VisualZones.TryGetValue(field, out var zone) && zone is { IsValid: true })
                ShowRectangle(new(zone.X * canvas.Width, zone.Y * canvas.Height),
                    new((zone.X + zone.Width) * canvas.Width, (zone.Y + zone.Height) * canvas.Height));
        }

        void ShowRectangle(Point a, Point b)
        {
            Canvas.SetLeft(marker, Math.Min(a.X, b.X));
            Canvas.SetTop(marker, Math.Min(a.Y, b.Y));
            marker.Width = Math.Abs(a.X - b.X);
            marker.Height = Math.Abs(a.Y - b.Y);
            marker.Visibility = Visibility.Visible;
        }
    }

    private FrameworkElement? VisualHints(LiveState state)
    {
        if (demo || prefs.HudStreamer || visualHints is not { } hint || hint.Match != state.MatchId || hint.Round != state.Round ||
            hint.Until < DateTime.Now || state.Fight || !state.Active) return null;
        var values = hint.Values.Where(item => item.Accepted).Select(item =>
        {
            int? official = JournalValue(state, item.Field);
            if (official == item.Number && official is not null) return "";
            return $"{VisualLabels[(int)item.Field]} · {item.Number?.ToString() ?? string.Join(", ", item.Tribes)}" +
                (official is int known ? $" (journal : {known})" : $" ({item.Confidence}/100)");
        }).Where(value => value.Length > 0).ToArray();
        return values.Length > 0 ? Panel(T("Lecture visuelle · " + string.Join("  /  ", values), 12, "Muted"), 11) : null;
    }

    private IReadOnlyDictionary<VisualField, int>? VisualHud(LiveState state)
    {
        if (demo || prefs.HudStreamer || visualHints is not { } hint || hint.Match != state.MatchId ||
            hint.Round != state.Round || hint.Until < DateTime.Now || state.Fight || !state.Active) return null;
        return hint.Values.Where(item => item.Accepted && item.Number is not null)
            .ToDictionary(item => item.Field, item => item.Number!.Value);
    }

    private void ConfirmCompositionFamilies(string match, IEnumerable<VisualReading> readings)
    {
        if (readings.FirstOrDefault(item => item is { Field: VisualField.Familles, Accepted: true }) is { } result)
        {
            var previous = compositionLobby.Confirmed;
            compositionLobby.Confirm(match, result.Tribes);
            if (!previous.SequenceEqual(compositionLobby.Confirmed))
            {
                playState = null;
                tipState = null;
            }
        }
    }

    private static int? JournalValue(LiveState state, VisualField field) => field switch
    {
        VisualField.Or => state.Gold, VisualField.Vie => state.Life, VisualField.Armure => state.Armor,
        VisualField.Niveau => state.Tier, VisualField.Montee => state.UpgradeCost, _ => null
    };
}
