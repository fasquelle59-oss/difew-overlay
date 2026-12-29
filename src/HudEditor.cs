using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Vigie;

public partial class MainWindow
{
    private static readonly HudBounds PreviewArea = new(0, 0, 1280, 720);
    private Action? redrawHudEditor;
    private static readonly Lazy<LiveState> HudPractice = new(CreateHudExample);
    private static LiveState HudExample => HudPractice.Value;
    private static LiveState CreateHudExample() => Example with { Choices = ["DEMO_G", "DEMO_H", "DEMO_A"], UpgradeCost = 8 };
    private static IReadOnlyList<string> HudDemoTribes { get; } = ["Méca", "Dragons", "Nagas"];
    private static IReadOnlyList<string> HudDemoTargets { get; } = ["Triple possible · Sentinelle de cuivre", "★ Forgecœur (1/3)"];
    private static readonly ForecastDisplay SampleForecast = new(7, new Odds(2080, 170, 750, 8, 6,
        new Dictionary<int, int> { [-6] = 750, [0] = 170, [8] = 2080 }), Unmodelled: ["Forgecœur"], DamageCap: 10, LifeWithArmor: 7);

    private static string DemoHudName(string id) =>
        HudExample.Board?.Concat(HudExample.OpposingBoard ?? []).FirstOrDefault(x => x.Id == id)?.Name ?? id;

    private HudPanel[] HudSample(bool streamer) =>
        HudLayout.Panels(HudExample, true, prefs.Compact, streamer, HudDemoTribes, HudDemoTargets, DemoHudName, x => x.Name,
            forecast: SampleForecast);

    private StackPanel LayoutEditor(out Action redraw)
    {
        var editor = new StackPanel();
        var scene = new Canvas { Width = PreviewArea.Width, Height = PreviewArea.Height, ClipToBounds = true,
            Background = ColorBrush("#100D1C") };
        var backdrop = new Border
        {
            Width = 600, Height = 350, CornerRadius = new CornerRadius(74), BorderThickness = new Thickness(2),
            BorderBrush = ColorBrush("#372A52"), Background = ColorBrush("#1C1729"), IsHitTestVisible = false
        };
        backdrop.Child = new Border
        {
            Height = 2, Background = ColorBrush("#3B2C52"), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(36, 0, 36, 0)
        };
        Canvas.SetLeft(backdrop, (PreviewArea.Width - backdrop.Width) / 2);
        Canvas.SetTop(backdrop, (PreviewArea.Height - backdrop.Height) / 2);
        System.Windows.Automation.AutomationProperties.SetName(scene, "Maquette de la zone de jeu");
        var frame = new Border
        {
            CornerRadius = new CornerRadius(8), BorderBrush = B("Line"), BorderThickness = new Thickness(1),
            Background = ColorBrush("#100D1C"), Height = 375, Margin = new Thickness(0, 9, 0, 12),
            Child = new Viewbox { Stretch = Stretch.Uniform, Child = scene }
        };
        var selected = HudModule.Summary;
        var configure = Wrap();
        var specifics = new StackPanel();
        var positions = new StackPanel();
        var pieces = new Dictionary<HudModule, (Border Frame, HudPanel Panel)>();
        var preview = new Button { Content = "Ouvrir l’aperçu en fenêtre" };
        var modules = HudLayout.Modules.Select(x => (x.Module, x.Label))
            .Append((Module: HudModule.Compositions, Label: "Compos et combos"))
            .Append((Module: HudModule.Scout, Label: "Plateau adverse au survol")).ToArray();
        var options = modules.Select(x => x.Label).ToArray();
        var picker = new ComboBox { ItemsSource = options, SelectedIndex = 0, MinWidth = 140, Margin = new Thickness(0, 0, 8, 8) };
        System.Windows.Automation.AutomationProperties.SetName(picker, "Module du HUD à régler");
        configure.Children.Add(picker);
        configure.Children.Add(Btn("Disposition essentielle", () => Preset(false)));
        configure.Children.Add(Btn("Disposition analyse", () => Preset(true)));
        preview.Click += (_, _) =>
        {
            previewHud = !previewHud;
            UpdateHud();
            Draw();
        };
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0) return;
            selected = modules[picker.SelectedIndex].Module;
            Draw();
        };
        var actions = Wrap();
        actions.Children.Add(preview);
        Add(editor, T("Disposition des panneaux", 20, strong: true, bottom: 7),
            T("Choisissez un panneau pour régler sa taille. Glissez les panneaux fixes sur la maquette pour les placer.", 13, "Muted", bottom: 6),
            configure, frame, specifics, positions,
            Check("Afficher le plateau adverse au survol du portrait", prefs.RivalHover, enabled =>
            {
                prefs.RivalHover = enabled;
                SavePreferences();
                UpdateHud();
            }),
            actions);
        redraw = Draw;
        redrawHudEditor = Draw;
        Draw();
        return editor;

        void Preset(bool all)
        {
            var layout = HudLayout.Defaults();
            layout[HudModule.Shop] = layout[HudModule.Shop] with { Enabled = all };
            prefs.HudLayoutRevision = 1;
            prefs.HudPlacements = layout;
            SavePreferences();
            Draw();
            UpdateHud();
        }

        void Draw()
        {
            scene.Children.Clear();
            pieces.Clear();
            scene.Children.Add(backdrop);
            specifics.Children.Clear();
            var selection = selected;
            if (HudLayout.For(prefs).TryGetValue(selection, out var saved) && IsFixed(selection))
                specifics.Children.Add(Check("Afficher " + modules[picker.SelectedIndex].Label, saved.Enabled, enabled =>
                    {
                        var layout = HudLayout.For(prefs);
                        layout[selection] = layout[selection] with { Enabled = enabled };
                        SavePreferences();
                        Draw();
                        UpdateHud();
                    }));
            DrawSliders();
            preview.Content = previewHud ? "Fermer l’aperçu en fenêtre" : "Ouvrir l’aperçu en fenêtre";
            var sample = HudSample(false).AsEnumerable();
            if (selection == HudModule.Scout)
                sample = sample.Append(RivalBoardPanel(new(7, HudExample.OpposingBoard ?? [], Name: "Adversaire")));
            if (selection == HudModule.Compositions)
                sample = sample.Append(new(new(HudModule.Compositions, "Compos et combos", "Violet", 344, 0),
                    "COMPOS ET COMBOS", "Tour 7", [new("Début · Transition · Final"), new("Combo et renforts")], CompositionControlsHeight - 48));
            foreach (var panel in sample)
            {
                var art = HudArtwork.Make(panel);
                var id = panel.Spec.Module;
                bool fixedPanel = IsFixed(id);
                var piece = new Border
                {
                    Child = art, Cursor = fixedPanel ? Cursors.SizeAll : Cursors.Arrow, BorderThickness = new Thickness(id == selected ? 2 : 0),
                    BorderBrush = B("Ink"), CornerRadius = new CornerRadius(9),
                    Opacity = (!fixedPanel || HudLayout.For(prefs)[id].Enabled) && HudLayout.Visible(id, prefs.HudStreamer)
                        ? HudLayout.Opacity(prefs.Opacity) : .30
                };
                piece.ToolTip = panel.Spec.Label;
                scene.Children.Add(piece);
                pieces[id] = (piece, panel);
                Place(id);
                if (!fixedPanel)
                {
                    System.Windows.Controls.Panel.SetZIndex(piece, 3);
                    continue;
                }
                Point? anchor = null;
                piece.MouseLeftButtonDown += (_, e) =>
                {
                    if (!piece.CaptureMouse()) return;
                    anchor = e.GetPosition(piece);
                    System.Windows.Controls.Panel.SetZIndex(piece, 2);
                    e.Handled = true;
                };
                piece.MouseMove += (_, e) =>
                {
                    if (anchor is not Point origin || !piece.IsMouseCaptured) return;
                    var mouse = e.GetPosition(scene);
                    var layout = HudLayout.For(prefs);
                    layout[id] = HudLayout.Reposition(PreviewArea, layout[id], panel.Spec, panel.Height,
                        PreviewScale(panel), mouse.X - origin.X, mouse.Y - origin.Y);
                    Place(id);
                    UpdateHud();
                };
                piece.MouseLeftButtonUp += (_, e) =>
                {
                    if (!piece.IsMouseCaptured) return;
                    piece.ReleaseMouseCapture();
                    e.Handled = true;
                };
                piece.LostMouseCapture += (_, _) =>
                {
                    if (anchor is null) return;
                    anchor = null;
                    SavePreferences();
                    int index = Array.IndexOf(options, panel.Spec.Label);
                    if (picker.SelectedIndex != index) picker.SelectedIndex = index;
                    else DrawSliders();
                    System.Windows.Controls.Panel.SetZIndex(piece, 1);
                };

            }
        }

        static bool IsFixed(HudModule id) => id is not (HudModule.Scout or HudModule.Compositions);

        double PreviewScale(HudPanel panel) => HudLayout.FitScale(
            HudLayout.UserScale(prefs.HudScale) * HudLayout.RelativeScale(prefs, panel.Spec.Module), panel, PreviewArea, 1);

        void Place(HudModule id)
        {
            if (!pieces.TryGetValue(id, out var item)) return;
            var (piece, panel) = item;
            double scale = PreviewScale(panel);
            var placement = id switch
            {
                HudModule.Scout => new HudPlacement(.5, .45),
                HudModule.Compositions => prefs.CompositionHudPlacement ?? new HudPlacement(0, .98),
                _ => HudLayout.For(prefs)[id]
            };
            var bounds = HudLayout.Resolve(PreviewArea, placement, panel.Spec, panel.Height, scale);
            piece.Width = bounds.Width;
            piece.Height = bounds.Height;
            ((FrameworkElement)piece.Child).LayoutTransform = new ScaleTransform(scale, scale);
            Canvas.SetLeft(piece, bounds.X);
            Canvas.SetTop(piece, bounds.Y);
        }

        void DrawSliders()
        {
            positions.Children.Clear();
            var axes = Wrap();
            var id = selected;
            if (IsFixed(id))
            {
                var current = HudLayout.For(prefs)[id];
                axes.Children.Add(SettingSlider("Position horizontale", 0, 1, HudLayout.Unit(current.X), .02, v => v.ToString("P0"),
                    value => SetAxis(id, value, true)));
                axes.Children.Add(SettingSlider("Position verticale", 0, 1, HudLayout.Unit(current.Y), .02, v => v.ToString("P0"),
                    value => SetAxis(id, value, false)));
            }
            axes.Children.Add(SettingSlider("Taille du panneau", HudLayout.MinimumPanelScale, HudLayout.MaximumPanelScale,
                HudLayout.RelativeScale(prefs, id), .05, v => v.ToString("P0"), value =>
                {
                    prefs.HudPanelScales[id] = value;
                    Place(id);
                }));
            axes.Children.Add(Btn("Taille par défaut", () =>
            {
                prefs.HudPanelScales.Remove(id);
                SavePreferences();
                Place(id);
                DrawSliders();
                UpdateHud();
            }));
            positions.Children.Add(axes);
        }

        void SetAxis(HudModule module, double value, bool horizontal)
        {
            var target = HudLayout.For(prefs);
            var current = target[module];
            target[module] = horizontal ? current with { X = value } : current with { Y = value };
            Place(module);
        }
    }
}
