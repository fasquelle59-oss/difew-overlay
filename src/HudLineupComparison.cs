using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Vigie;

public partial class MainWindow
{
    private string? comparisonFirst;
    private string? comparisonSecond;
    private Action<LiveState, LineupFit[], LineupPivot?>? refreshLineupComparison;
    private (CompositionPath Path, double? Chance)[]? measuredLineups;
    private LiveState? measuredLineupState;
    private LineupFit[] lineupFits = [];

    private LineupFit[] MeasureLineups(LiveState state, (CompositionPath Path, double? Chance)[] paths)
    {
        if (ReferenceEquals(measuredLineupState, state) && ReferenceEquals(measuredLineups, paths)) return lineupFits;
        measuredLineupState = state;
        measuredLineups = paths;
        return lineupFits = LineupComparison.Measure(state, catalog, paths.Select(item => item.Path));
    }

    private void OpenPivotComparison(LineupPivot pivot)
    {
        comparisonFirst = pivot.From.Name;
        comparisonSecond = pivot.To.Name;
        selectCompositionTab?.Invoke(3);
        UpdateHud();
    }

    private StackPanel PivotAlert(LineupPivot pivot)
    {
        var target = pivot.To;
        var alert = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
        var title = Btn("Pivot possible · comparer", () => OpenPivotComparison(pivot), main: true);
        Add(alert, title, T(target.Name, 12, "Ink", true, top: 3),
            T(PivotDetail(pivot), 11, "Mint", bottom: 3));
        return alert;
    }

    private void PresentLineupComparison(StackPanel rows, LiveState state, LineupFit[] fits, LineupPivot? pivot)
    {
        const string key = "lineup-comparison";
        if (compositionHudKey == key)
        {
            refreshLineupComparison?.Invoke(state, fits, pivot);
            return;
        }
        compositionHudKey = key;
        rows.Children.Clear();
        var selectors = new UniformGrid { Columns = 2 };
        var first = Choice([], "", "Première composition à comparer", _ => { });
        var second = Choice([], "", "Deuxième composition à comparer", _ => { });
        first.Margin = new Thickness(0, 0, 4, 5);
        second.Margin = new Thickness(0, 0, 0, 5);
        selectors.Children.Add(first);
        selectors.Children.Add(second);
        Add(compositionCardFilters!, selectors);
        var result = new StackPanel();
        rows.Children.Add(result);
        bool refreshing = false;
        LiveState? previousState = null;
        LineupFit[] previousFits = [];
        LineupPivot? previousPivot = null;
        string? previousTracked = null;
        first.SelectionChanged += (_, _) => Select(first, ref comparisonFirst, second, comparisonSecond);
        second.SelectionChanged += (_, _) => Select(second, ref comparisonSecond, first, comparisonFirst);
        refreshLineupComparison = Refresh;
        Refresh(state, fits, pivot);

        void Select(ComboBox changed, ref string? selection, ComboBox other, string? otherSelection)
        {
            if (refreshing || changed.SelectedItem is not string picked) return;
            selection = picked;
            if (otherSelection == picked)
                other.SelectedItem = previousFits.FirstOrDefault(fit => fit.Name != picked)?.Name;
            Draw();
        }

        void Refresh(LiveState context, LineupFit[] available, LineupPivot? opportunity)
        {
            if (ReferenceEquals(previousState, context) && ReferenceEquals(previousFits, available) &&
                previousPivot == opportunity && previousTracked == prefs.TrackedComposition) return;
            previousState = context;
            previousFits = available;
            previousPivot = opportunity;
            previousTracked = prefs.TrackedComposition;
            var names = available.Select(fit => fit.Name).ToArray();
            refreshing = true;
            if (first.ItemsSource is not string[] old || !old.SequenceEqual(names))
            {
                first.ItemsSource = names;
                second.ItemsSource = names;
            }
            if (!names.Contains(comparisonFirst))
                comparisonFirst = opportunity?.From.Name ?? LineupComparison.Baseline(available, prefs.TrackedComposition)?.Name ??
                    names.FirstOrDefault();
            if (!names.Contains(comparisonSecond) || comparisonFirst == comparisonSecond)
                comparisonSecond = opportunity?.To.Name is { } alternative && alternative != comparisonFirst
                    ? alternative : names.FirstOrDefault(name => name != comparisonFirst);
            first.SelectedItem = comparisonFirst;
            second.SelectedItem = comparisonSecond;
            selectors.Visibility = names.Length >= 2 ? Visibility.Visible : Visibility.Collapsed;
            refreshing = false;
            Draw();
        }

        void Draw()
        {
            result.Children.Clear();
            if (previousFits.FirstOrDefault(fit => fit.Name == comparisonFirst) is not { } a ||
                previousFits.FirstOrDefault(fit => fit.Name == comparisonSecond) is not { } b)
            {
                result.Children.Add(T("Il faut deux compositions compatibles pour les comparer.", 12, "Muted"));
                return;
            }
            string budget = LineupComparison.Recruiting(previousState!) && previousState!.Gold is int gold
                ? $"Or disponible · {gold}" : "Budget de recrutement en attente";
            if (previousPivot is { } signal && (signal.From.Name == a.Name && signal.To.Name == b.Name ||
                signal.From.Name == b.Name && signal.To.Name == a.Name))
                Add(result, T($"Pivot possible · {signal.To.Name}", 12, "Gold", true),
                    T(PivotDetail(signal), 11, "Mint", bottom: 4));
            Add(result, T(budget, 12, "Mint", true, bottom: 5));
            Row("Compositions", a.Name, b.Name, "Ink", true);
            Row("Sur le plateau", $"{a.OnBoard}/{a.Total}", $"{b.OnBoard}/{b.Total}");
            Row("Principales en main", a.InHand.ToString(), b.InHand.ToString());
            Row("Pièces en boutique", a.ShopPieces.Length.ToString(), b.ShopPieces.Length.ToString());
            Row("Pièces clés achetables", PurchaseLabel(a), PurchaseLabel(b), "Gold");
            Row("Encore à trouver", a.Missing.ToString(), b.Missing.ToString());
            Row("Serviteurs conservés", a.Kept.ToString(), b.Kept.ToString());
            Row("Serviteurs de la famille", a.FamilyOnBoard.ToString(), b.FamilyOnBoard.ToString());
            Row("Places à libérer", a.Replacements?.ToString() ?? "—", b.Replacements?.ToString() ?? "—");
            ShowOffers(a);
            ShowOffers(b);

            void ShowOffers(LineupFit fit)
            {
                foreach (var offer in fit.ShopPieces)
                    result.Children.Add(LineupCard(offer.Id, $"{offer.Price?.ToString() ?? "≈3"} or · {fit.Path.Definition.Types[0]}",
                        fit.Purchases.Contains(offer) ? "Gold" : "Muted"));
            }

            void Row(string label, string left, string right, string tone = "Ink", bool heading = false)
            {
                var row = new Grid { Background = heading ? HudTheme.Selection : HudTheme.RowAlt, Margin = new Thickness(0, 0, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition());
                Cell(label, 0, "Muted", false);
                Cell(left, 1, tone, true);
                Cell(right, 2, tone, true);
                result.Children.Add(row);

                void Cell(string value, int column, string color, bool strong)
                {
                    var text = T(value, 11, color, strong);
                    text.Margin = new Thickness(4, 3, 4, 3);
                    Grid.SetColumn(text, column);
                    row.Children.Add(text);
                }
            }
        }
    }

    private static string PurchaseLabel(LineupFit fit) => fit.PurchaseCost is not int cost ? "—" :
        fit.Purchases.Length == 0 ? "0 pièce" : $"{fit.Purchases.Length} · {(fit.EstimatedCost ? "≈" : "")}{cost} or";

    private string PivotDetail(LineupPivot pivot) => pivot.Bridge is { } bridge
        ? $"{DisplayName(bridge.Offer)} · {PivotCost(pivot)}{(bridge.InReserve ? " · à garder en main" :
            bridge.Swaps > 0 ? " · 1 place à libérer" : "")}\n{bridge.Reason}"
        : $"{pivot.To.Ready}/{pivot.To.Total} pièces accessibles · {PurchaseLabel(pivot.To)}";

    private static string PivotCost(LineupPivot pivot) => pivot.Bridge is { } bridge
        ? $"{(bridge.Offer.Price is null ? "≈" : "")}{bridge.Cost} or" : PurchaseLabel(pivot.To);

    internal void AuditLineupReplay(Replay replay, string mode, string directory, string report)
    {
        prefs.StrategyPatch = StrategyReferences.CurrentPatch;
        var frames = new List<(LiveState State, LineupFit[] Fits, LineupPivot? Pivot)>();
        foreach (var moment in replay.Timeline.Where(moment => moment.Phase == "Recrutement"))
        {
            var state = new LiveState(Round: moment.Round, Tier: moment.Level, Gold: moment.Gold,
                Life: moment.Life, Active: true, Mode: mode, Board: moment.Board, Hand: moment.Recruitment?.Hand,
                Shop: moment.Shop, MatchId: replay.Id, Deity: moment.Deity);
            UpdateCompositionMatch(state);
            var fits = MeasureLineups(state, RankLineups(state, PlayableFamilies(state), null));
            if (fits.Length >= 2 && state.Hand is not null && state.Gold is >= 0)
                frames.Add((state, fits, LineupComparison.FindPivot(state, fits, null)));
        }
        if (frames.Count == 0) throw new InvalidOperationException("Pas de comparaison exploitable dans ce replay.");
        var sample = frames.OrderByDescending(item => item.Pivot is not null)
            .ThenByDescending(item => item.Fits.Sum(fit => fit.Purchases.Length)).ThenByDescending(item => item.State.Round).First();
        var dimensions = new HudBounds(20, 20, 1100, 720);
        PresentCompositionHud(sample.State, dimensions, 1, 1);
        if (sample.Pivot is not null) OpenPivotComparison(sample.Pivot);
        else selectCompositionTab?.Invoke(3);
        PresentCompositionHud(sample.State, dimensions, 1, 1);
        if (compositionHud?.Content is not FrameworkElement view)
            throw new InvalidOperationException("Rendu du HUD impossible.");
        Diagnostics.Capture(view, System.IO.Path.Combine(directory, "hud-replay.png"));
        var audit = frames.Select(frame => new
        {
            frame.State.Round,
            frame.State.Gold,
            Pivot = frame.Pivot?.To.Name,
            Fits = frame.Fits.Select(fit => new { fit.Name, fit.OnBoard, fit.InHand, Offers = fit.ShopPieces.Length,
                Purchases = fit.Purchases.Select(offer => offer.Id), fit.PurchaseCost, fit.Replacements })
        });
        System.IO.File.WriteAllText(report, System.Text.Json.JsonSerializer.Serialize(audit,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }
}
