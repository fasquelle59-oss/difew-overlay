using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private StackPanel? turnPlanControls;
    private string? turnPlanSignature;
    private string? expandedTurnGoal;
    private const int TurnPlanSummaryHeight = 62;
    private const int TurnPlanDetailHeight = 103;

    private int PrepareTurnPlanControls(bool visible)
    {
        var plans = visible ? turnRecommendations : [];
        if (plans.Length == 0) expandedTurnGoal = null;
        turnPlanControls ??= new StackPanel();
        string signature = string.Join('|', plans.Select(item =>
            $"{item.Title}:{item.Plan.Reason}:{item.Plan.Review}:{string.Join(',', item.Plan.Steps.AsEnumerable())}"));
        if (turnPlanSignature != signature)
        {
            turnPlanSignature = signature;
            turnPlanControls.Children.Clear();
            foreach (var item in plans)
            {
                var plan = item.Plan;
                string tone = item.Title == "Survie" ? "HudBlue" : "Gold";
                string gold = $"{(plan.Steps.Any(step => step.Estimated) ? "≈ " : "")}{plan.Steps[^1].Gold} or";
                var headline = new StackPanel();
                var first = T(plan.Steps[0].Label, 11, "Ink", true);
                first.TextWrapping = TextWrapping.NoWrap;
                first.TextTrimming = TextTrimming.CharacterEllipsis;
                var title = T($"{item.Title} · {gold} à la fin", 12, tone, true);
                var action = new DockPanel();
                if (plan.Steps[0].Card is string firstCard && Face(firstCard) is { } portrait)
                {
                    var thumbnail = HudCardArt.Tile(portrait, hudArt, 20, 17);
                    thumbnail.Margin = new Thickness(0, 0, 4, 0);
                    DockPanel.SetDock(thumbnail, Dock.Left);
                    action.Children.Add(thumbnail);
                    first.Tag = portrait;
                }
                action.Children.Add(first);
                Add(headline, title, action);
                headline.Margin = new Thickness(0, 0, 4, 0);
                var reason = T(plan.Reason, 11, "Muted", bottom: 3);
                reason.MaxHeight = 27;
                reason.TextTrimming = TextTrimming.CharacterEllipsis;
                var details = new StackPanel { Margin = new Thickness(5, 1, 5, 3) };
                bool estimated = false;
                for (int i = 0; i < plan.Steps.Length; i++)
                {
                    var step = plan.Steps[i];
                    estimated |= step.Estimated;
                    var text = T($"{i + 1}. {step.Label} · {(estimated ? "≈ " : "")}{step.Gold} or", 11, "Ink", bottom: 3);
                    if (step.Card is string card && Face(card) is { } face) text.Tag = face;
                    details.Children.Add(text);
                }
                details.Children.Add(T(plan.Reason, 11, "Muted", top: 3, bottom: 3));
                if (plan.Review is string review) details.Children.Add(T(review, 11, "Muted"));
                var toggle = new Expander
                {
                    Header = headline, Content = new ScrollViewer { Height = TurnPlanDetailHeight,
                        Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                    IsExpanded = expandedTurnGoal == item.Title, HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                toggle.Expanded += (_, args) =>
                {
                    if (!ReferenceEquals(args.Source, toggle)) return;
                    expandedTurnGoal = item.Title;
                    foreach (var other in TurnExpanders())
                        if (other != toggle) other.IsExpanded = false;
                    UpdateHud();
                };
                toggle.Collapsed += (_, args) =>
                {
                    if (!ReferenceEquals(args.Source, toggle) || expandedTurnGoal != item.Title) return;
                    expandedTurnGoal = null;
                    UpdateHud();
                };
                var body = new StackPanel();
                Add(body, toggle, reason);
                turnPlanControls.Children.Add(new Border
                {
                    Background = HudTheme.RowAlt, BorderBrush = HudTheme.Tone(tone),
                    BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(5, 2, 4, 2),
                    Margin = new Thickness(5, 0, 5, 3), Child = body
                });
            }
            HudTheme.ApplyControls(turnPlanControls);
        }
        bool expanded = plans.Any(item => item.Title == expandedTurnGoal);
        turnPlanControls.Visibility = plans.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (plans.Length == 0) return 0;
        int height = plans.Length * TurnPlanSummaryHeight + (expanded ? TurnPlanDetailHeight : 0);
        turnPlanControls.Height = height;
        return height;

        IEnumerable<Expander> TurnExpanders() => turnPlanControls.Children.OfType<Border>()
            .Select(border => (StackPanel)border.Child).SelectMany(body => body.Children.OfType<Expander>());
    }
}
