using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Vigie;

public partial class MainWindow
{
    private LiveState? placementState;
    private PlacementScenario? placementScenario;
    private PlacementComparison? placementResult;
    private CancellationTokenSource? placementRequest;
    private string? placementMessage;
    private StackPanel? placementRows;
    private ComboBox? placementFirst;
    private ComboBox? placementSecond;
    private Button? placementManual;
    private Button? placementSearch;
    private bool requestAutomaticPlacement;
    private bool updatingPlacementPair;
    private PlacementScenario? placementLastValid;
    private PlacementScenario? placementTested;
    private (int First, int Second)? placementManualPair;
    private DateTime? placementRetestAt;

    private void OpenPlacementTrial()
    {
        UpdateCompositionMatch(State);
        compositionLobby.Open = true;
        if (selectCompositionTab is null) compositionHudView = 11;
        else if (compositionHudView != 11) selectCompositionTab(4);
        requestAutomaticPlacement = true;
        UpdateHud();
    }

    private void CancelPlacementTrial()
    {
        placementRequest?.Cancel();
        placementRequest = null;
        placementState = null;
        placementScenario = null;
        placementResult = null;
        placementMessage = null;
        placementLastValid = null;
        placementTested = null;
        placementManualPair = null;
        placementRetestAt = null;
        requestAutomaticPlacement = false;
        placementRows = null;
    }

    private void PresentPlacementTrial(StackPanel rows, LiveState state)
    {
        bool rebuilding = compositionHudKey != "placement";
        if (rebuilding)
        {
            compositionHudKey = "placement";
            rows.Children.Clear();
            placementRows = new StackPanel();
            placementFirst = Choice([], "", "Première position à échanger", _ => { });
            placementSecond = Choice([], "", "Deuxième position à échanger", _ => { });
            placementFirst.Margin = new Thickness(0, 0, 4, 4);
            placementSecond.Margin = new Thickness(0, 0, 0, 4);
            var pair = new UniformGrid { Columns = 2 };
            pair.Children.Add(placementFirst);
            pair.Children.Add(placementSecond);
            placementManual = Btn("Tester cet échange", () =>
            {
                if (placementFirst.SelectedIndex >= 0 && placementSecond.SelectedIndex >= 0 &&
                    placementFirst.SelectedIndex != placementSecond.SelectedIndex)
                    StartPlacementTrial((placementFirst.SelectedIndex, placementSecond.SelectedIndex));
            });
            placementSearch = Btn("Chercher le meilleur échange", () => StartPlacementTrial(null), main: true);
            placementFirst.SelectionChanged += (_, _) => PlacementPairChanged();
            placementSecond.SelectionChanged += (_, _) => PlacementPairChanged();
            Add(rows, T("Positions depuis la gauche", 11, "Muted", bottom: 3), pair,
                placementManual, placementSearch, placementRows);
            placementState = null;
        }

        if (!ReferenceEquals(placementState, state))
        {
            placementState = state;
            var current = PlacementScenario.From(state);
            bool changed = placementScenario is null || current is null || !placementScenario.SameBoard(current);
            if (changed)
            {
                bool retest = current is not null && placementTested is { } tested &&
                    tested.Duel.Match == current.Duel.Match && tested.Duel.Turn == current.Duel.Turn &&
                    (placementRetestAt is not null || placementLastValid is { } prior && current.Reorders(prior));
                placementRequest?.Cancel();
                placementRequest = null;
                placementScenario = current;
                placementResult = null;
                placementRetestAt = retest ? DateTime.UtcNow.AddMilliseconds(450) : null;
                if (current is not null) placementLastValid = current;
                placementMessage = state.Mode == "Duo" ? "Comparaison disponible en Solo." :
                    !LineupComparison.Recruiting(state) ? "Disponible pendant le recrutement." :
                    state.Board is not { Length: >= 2 } ? "Il faut au moins deux serviteurs sur ton plateau." :
                    current is null ? "En attente d’un plateau adverse complet déjà observé." :
                    retest ? "Placement modifié · recalcul…" : null;
            }
            if (changed || rebuilding)
            {
                var labels = current?.Duel.Friendly.Select((card, index) => $"{index + 1}. {DisplayName(card)}").ToArray() ?? [];
                updatingPlacementPair = true;
                placementFirst!.ItemsSource = labels;
                placementSecond!.ItemsSource = labels;
                placementFirst.SelectedIndex = labels.Length >= 2 ? placementResult?.First ?? 0 : -1;
                placementSecond.SelectedIndex = labels.Length >= 2 ? placementResult?.Second ?? 1 : -1;
                updatingPlacementPair = false;
            }
            PaintPlacementTrial();
        }
        if (requestAutomaticPlacement && placementScenario is not null)
        {
            requestAutomaticPlacement = false;
            StartPlacementTrial(null);
        }
        else if (placementRetestAt <= DateTime.UtcNow && placementScenario is { } ready)
        {
            placementRetestAt = null;
            var pair = placementManualPair is { } selected && selected.First < ready.Duel.Friendly.Length &&
                selected.Second < ready.Duel.Friendly.Length ? placementManualPair : null;
            StartPlacementTrial(pair);
        }
    }

    private async void StartPlacementTrial((int First, int Second)? selected)
    {
        if (placementScenario is not { } scenario || placementRequest is not null) return;
        placementRetestAt = null;
        ForecastInput? input;
        try { input = ForecastInput.Prepare(scenario.Duel, catalog, out placementMessage); }
        catch (FormatException) { input = null; placementMessage = "Plateau non interprétable dans le simulateur."; }
        if (input is null)
        {
            placementResult = null;
            PaintPlacementTrial();
            return;
        }

        var request = new CancellationTokenSource();
        placementRequest = request;
        placementResult = null;
        placementMessage = "Comparaison en cours…";
        PaintPlacementTrial();
        try
        {
            var result = await Task.Run(() => PlacementTrial.Compare(input, selected, request.Token, scenario.AlAkir), request.Token);
            if (!ReferenceEquals(placementRequest, request) || closed) return;
            placementResult = result;
            placementTested = scenario;
            placementManualPair = selected;
            placementMessage = null;
            if (result.First is int first && result.Second is int second)
            {
                updatingPlacementPair = true;
                placementFirst!.SelectedIndex = first;
                placementSecond!.SelectedIndex = second;
                updatingPlacementPair = false;
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(placementRequest, request))
            {
                placementRequest = null;
                PaintPlacementTrial();
            }
            request.Dispose();
        }
    }

    private void PlacementPairChanged()
    {
        if (updatingPlacementPair) return;
        if (placementResult is { } result && (result.First != placementFirst!.SelectedIndex ||
            result.Second != placementSecond!.SelectedIndex))
        {
            placementResult = null;
            PaintPlacementTrial();
            return;
        }
        UpdatePlacementButtons();
    }

    private void UpdatePlacementButtons()
    {
        if (placementSearch is null || placementManual is null) return;
        placementSearch.IsEnabled = placementScenario is not null && placementRequest is null;
        placementManual.IsEnabled = placementSearch.IsEnabled && placementFirst!.SelectedIndex >= 0 &&
            placementSecond!.SelectedIndex >= 0 && placementFirst.SelectedIndex != placementSecond.SelectedIndex;
        placementFirst!.IsEnabled = placementSearch.IsEnabled;
        placementSecond!.IsEnabled = placementSearch.IsEnabled;
    }

    private void PaintPlacementTrial()
    {
        UpdatePlacementButtons();
        if (placementRows is not { } rows) return;
        rows.Children.Clear();
        if (placementScenario is not { } scenario)
        {
            rows.Children.Add(T(placementMessage ?? "En attente d’un plateau adverse.", 12, "Muted"));
            return;
        }
        rows.Children.Add(T($"Dernier adversaire observé · tour {scenario.ObservedRound}", 11, "Muted", bottom: 3));
        if (scenario.AlAkir) rows.Children.Add(T("Al’Akir · pouvoir appliqué à la place 1", 11, "Gold"));
        if (!string.IsNullOrWhiteSpace(scenario.Opponent))
            rows.Children.Add(T(scenario.Opponent, 12, "Ink", true, bottom: 4));
        if (placementResult is not { } result)
        {
            rows.Children.Add(T(placementMessage ?? "Choisis deux positions ou lance la recherche.", 12, "Muted"));
            return;
        }
        var before = new ForecastDisplay(scenario.Duel.Round, result.Before);
        var after = new ForecastDisplay(scenario.Duel.Round, result.After);
        Row("Résultat", "Avant", "Après", "Ink");
        Row("Victoire", before.Probability(result.Before.Wins), after.Probability(result.After.Wins), "Mint");
        Row("Égalité", before.Probability(result.Before.Draws), after.Probability(result.After.Draws), "Gold");
        Row("Défaite", before.Probability(result.Before.Losses), after.Probability(result.After.Losses), "HudLoss");
        if (result.First is int first && result.Second is int second)
        {
            Add(rows, T(result.ClearGain ? "Échange conseillé" : "Échange testé · gain non confirmé", 12,
                result.ClearGain ? "Mint" : "Gold", true, top: 5));
            Move(first, second);
            Move(second, first);
        }
        else rows.Children.Add(T("Aucun échange ne ressort des essais.", 12, "Muted", top: 4));
        if (result.Delta is double delta)
            rows.Children.Add(T($"Score victoire + ½ égalité · {delta * 100:+0.0;-0.0;0.0} points", 11, "Muted", top: 4));
        rows.Children.Add(T($"{PlacementTrial.ConfirmationTrials:N0} essais par ordre · mêmes tirages de départ", 11, "Muted", top: 4));
        if (result.Unmodelled.Length != 0)
            rows.Children.Add(T($"Simulation partielle · {result.Unmodelled.Length} effets hors modèle", 11, "Gold"));
        if (result.Before.Unresolved > 0 || result.After.Unresolved > 0)
            rows.Children.Add(T($"Essais non résolus · {result.Before.Unresolved} avant / {result.After.Unresolved} après", 11, "Muted"));

        void Move(int from, int to)
        {
            var card = scenario.Duel.Friendly[from];
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            if (Face(card.Id) is { } face)
            {
                var art = HudCardArt.Tile(face, hudArt, 24, 19);
                art.Margin = new Thickness(0, 0, 5, 0);
                DockPanel.SetDock(art, Dock.Left);
                row.Children.Add(art);
            }
            row.Children.Add(T($"{from + 1} → {to + 1}   {DisplayName(card)}", 12, "Ink", true));
            rows.Children.Add(row);
        }

        void Row(string label, string left, string right, string tone)
        {
            var row = new UniformGrid { Columns = 3, Background = HudTheme.RowAlt, Margin = new Thickness(0, 0, 0, 2) };
            foreach (string value in new[] { label, left, right })
            {
                var text = T(value, 12, tone, true);
                text.Margin = new Thickness(5, 3, 5, 3);
                row.Children.Add(text);
            }
            rows.Children.Add(row);
        }
    }
}
