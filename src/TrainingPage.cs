using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Vigie;

internal sealed record SavedTraining(string Selected, Dictionary<string, MacroProfile> Profiles);

public partial class MainWindow
{
    private const string TrainingFile = "profils-entrainement.json";
    private SavedTraining? training;
    private string trainingReport = "";
    private CancellationTokenSource? trainingCancellation;
    private string trainingRounds = "6", trainingSeconds = "30", trainingSeed = "25";
    private bool trainingRealTime;

    private static readonly string[] TriggerLabels = ["Début du tour", "Carte recherchée visible", "Triple disponible",
        "Découverte disponible", "Or disponible", "Niveau de taverne", "Temps restant", "Composition présente", "Places libres"];
    private static readonly string[] ActionLabels = ["Acheter", "Vendre", "Geler", "Relancer", "Monter de niveau", "Choisir une découverte",
        "Déplacer un serviteur", "Assembler un triple", "Bloquer les relances", "Utiliser un sort", "Utiliser le pouvoir",
        "Enchaîner des actions", "Réserver de l’or", "Geler et arrêter le tour", "Construire une composition"];

    private SavedTraining LoadTraining()
    {
        if (training is not null) return training;
        var saved = storage.Read<SavedTraining?>(TrainingFile, null);
        var profiles = new Dictionary<string, MacroProfile>(StringComparer.OrdinalIgnoreCase);
        if (saved?.Profiles is { } entries)
        {
            foreach (var (name, profile) in entries)
                if (name.Length is >= 1 and <= 40 && profiles.Count < 30 && Valid(profile)) profiles.TryAdd(name, profile);
        }
        if (profiles.Count == 0)
        {
            var legacy = storage.Read("entrainement.json", MacroEngine.Default);
            profiles.Add("Taverne", Valid(legacy) ? legacy : MacroEngine.Default);
        }
        string selected = profiles.Keys.FirstOrDefault(name => string.Equals(name, saved?.Selected, StringComparison.OrdinalIgnoreCase)) ?? profiles.Keys.First();
        training = new(selected, profiles);
        return training;

        static bool Valid(MacroProfile? profile)
        {
            if (profile is null) return false;
            try { MacroEngine.Validate(profile); return true; }
            catch (InvalidDataException) { return false; }
        }
    }

    private string[] LiveTrainingAlerts(LiveState state)
    {
        if (!state.Active || state.Fight || prefs.HudStreamer || demo) return [];
        var saved = LoadTraining();
        return TrainingAlerts.Match(saved.Profiles[saved.Selected], state, DateTime.Now, DisplayName)
            .Select(rule => $"{TriggerLabels[(int)rule.Trigger]} · {ActionLabels[(int)rule.Action]} {rule.Card}".TrimEnd()).ToArray();
    }

    private void Training()
    {
        training = LoadTraining();
        var current = training.Profiles[training.Selected];
        Heading("Atelier de macros", "Simulez des règles dans une taverne fictive. Les cibles 🛒 et ❄ de la wishlist y ajoutent des règles. Échap arrête la simulation.");
        var rules = new StackPanel();
        var report = new StackPanel();
        var status = T("", 13, "Gold", top: 5);
        var panel = new StackPanel();
        var profiles = Wrap();
        var names = training.Profiles.Keys.Order(StringComparer.CurrentCulture).ToArray();
        var profilePicker = Choice(names, training.Selected, "Profil d’entraînement", name =>
        {
            trainingCancellation?.Cancel();
            training = training with { Selected = name };
            trainingReport = "";
            SaveProfiles();
            Render();
        });
        profilePicker.VerticalAlignment = VerticalAlignment.Bottom;
        profiles.Children.Add(profilePicker);
        var nameBox = Input("", "Nom du nouveau profil");
        profiles.Children.Add(Field("Nouveau profil", nameBox, 160));
        profiles.Children.Add(Btn("Créer", () => NewProfile(false)));
        profiles.Children.Add(Btn("Dupliquer", () => NewProfile(true)));
        var removeProfile = Btn("Supprimer ce profil", () =>
        {
            if (training.Profiles.Count <= 1) return;
            if (MessageBox.Show(this, $"Supprimer le profil « {training.Selected} » ?", "Atelier de macros",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            training.Profiles.Remove(training.Selected);
            trainingCancellation?.Cancel();
            trainingReport = "";
            training = training with { Selected = training.Profiles.Keys.First() };
            SaveProfiles();
            Render();
        });
        removeProfile.IsEnabled = names.Length > 1;
        profiles.Children.Add(removeProfile);
        foreach (var button in profiles.Children.OfType<Button>()) button.VerticalAlignment = VerticalAlignment.Bottom;
        var controls = Wrap();
        controls.Children.Add(Check("Activer ce profil", current.Enabled, enabled =>
        {
            current = current with { Enabled = enabled };
            training.Profiles[training.Selected] = current;
            if (!enabled) trainingCancellation?.Cancel();
            SaveProfiles();
        }));
        controls.Children.Add(Btn("Importer le profil", () =>
        {
            var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var imported = MacroEngine.Import(dialog.FileName);
                if (training.Profiles.Count >= 30) throw new InvalidDataException("La bibliothèque est limitée à 30 profils.");
                int suffix = 1;
                string importedName;
                do { importedName = $"Profil importé {suffix++}"; } while (training.Profiles.ContainsKey(importedName));
                SaveNew(importedName, imported with { Enabled = false });
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { status.Text = ex.Message; }
        }));
        controls.Children.Add(Btn("Exporter le profil", () =>
        {
            var dialog = new SaveFileDialog { FileName = "profil-difew.json", Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(this) == true)
                Persist(() => File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(current, MacroEngine.Json)));
        }));
        Add(panel, profiles, controls, status, T("Règles du profil", 17, strong: true, top: 5, bottom: 8), rules, Divider());
        var builder = new StackPanel();
        Add(panel, builder, Divider());

        var rounds = Input(trainingRounds, "Tours à simuler");
        var seconds = Input(trainingSeconds, "Secondes simulées par tour");
        var seed = Input(trainingSeed, "Graine de la taverne");
        var settings = Wrap();
        settings.Children.Add(Field("Tours", rounds, 70));
        settings.Children.Add(Field("Secondes par tour", seconds, 110));
        settings.Children.Add(Field("Graine", seed, 105));
        settings.Children.Add(Check("Temps réel", trainingRealTime, value => trainingRealTime = value));
        settings.Children.Add(Btn("Simuler ce profil", () => Simulate(false), true));
        settings.Children.Add(Btn("Tester avant activation", () => Simulate(true)));
        settings.Children.Add(Btn("Arrêter", () => trainingCancellation?.Cancel()));
        Add(panel, T("Simulation", 17, strong: true, bottom: 6), settings);
        PageBody.Children.Add(Panel(panel));
        PageBody.Children.Add(report);
        BuildRuleEditor();
        DrawRules();
        DrawReport();

        void SaveProfiles() => Persist(() => storage.Write(TrainingFile, training));

        void SaveNew(string name, MacroProfile value)
        {
            trainingCancellation?.Cancel();
            training.Profiles.Add(name, value);
            training = training with { Selected = name };
            trainingReport = "";
            SaveProfiles();
            Render();
        }

        void NewProfile(bool copy)
        {
            string name = nameBox.Text.Trim();
            if (name.Length is < 1 or > 40 || names.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
            {
                status.Text = "Choisissez un nom différent de 1 à 40 caractères.";
                return;
            }
            if (training.Profiles.Count >= 30) { status.Text = "La bibliothèque est limitée à 30 profils."; return; }
            SaveNew(name, new(false, copy ? [.. current.Rules] : []));
        }

        void BuildRuleEditor(int? edit = null)
        {
            builder.Children.Clear();
            var value = edit is int index ? current.Rules[index] : new(Trigger.CarteCible, MacroAction.Geler, "");
            var trigger = value.Trigger;
            var action = value.Action;
            var card = Input(value.Card, "Carte de l’action");
            var eventCard = Input(value.EventCard.Length == 0 && trigger is Trigger.CarteCible or Trigger.Triple or Trigger.Composition
                ? value.Card : value.EventCard, "Carte ou composition surveillée");
            var minimum = Input(value.MinGold.ToString(), "Or minimum");
            var tier = Input(value.MinTier.ToString(), "Niveau minimum");
            var slots = Input(value.MinSlots.ToString(), "Places libres minimum");
            var priority = Input(value.Priority.ToString(), "Priorité");
            var cooldown = Input(value.Cooldown.ToString(), "Actions entre déclenchements");
            var delay = Input(value.DelaySeconds.ToString(), "Délai avant déclenchement");
            var threshold = Input(value.SecondsLeft.ToString(), "Seuil du chronomètre");
            var count = Input(value.Count.ToString(), "Nombre de cartes ou de places");
            var copies = Input((value.BuildCopies ?? value.Count).ToString(), "Copies voulues par carte");
            var amount = Input((action == MacroAction.Positionner ? value.Amount + 1 : value.Amount).ToString(), "Valeur d’action");
            bool once = value.Once;
            bool passive = value.PassiveAlert;
            var eventFields = Wrap();
            var actionFields = Wrap();
            var comboFields = new StackPanel();
            var eventCardField = Field("Carte surveillée", eventCard, 265);
            var thresholdField = Field("Secondes restantes au plus", threshold, 160);
            var countField = Field("Nombre requis", count, 96);
            eventFields.Children.Add(eventCardField);
            eventFields.Children.Add(thresholdField);
            eventFields.Children.Add(countField);
            var cardField = Field("Carte de l’action", card, 265);
            var amountField = Field("Or à réserver", amount, 118);
            var copiesField = Field("Copies voulues par carte", copies, 147);
            actionFields.Children.Add(cardField);
            actionFields.Children.Add(amountField);
            actionFields.Children.Add(copiesField);
            var fields = Wrap();
            fields.Children.Add(Field("Or min.", minimum, 80));
            fields.Children.Add(Field("Niveau min.", tier, 86));
            fields.Children.Add(Field("Places min.", slots, 88));
            fields.Children.Add(Field("Priorité", priority, 76));
            fields.Children.Add(Field("Délai en secondes", delay, 117));
            fields.Children.Add(Field("Pause en actions", cooldown, 110));
            fields.Children.Add(Check("Une fois", once, enabled => once = enabled));
            var alert = Check("Alerte passive dans le HUD", passive, enabled => passive = enabled);
            alert.ToolTip = "Affiche une suggestion lorsque le journal confirme les conditions. Le chronomètre et les délais sont réservés à l’entraînement.";
            fields.Children.Add(alert);

            var steps = (value.Moves ?? [new(MacroAction.Acheter), new(MacroAction.Geler)]).ToList();
            var stepActions = Enum.GetValues<MacroAction>().Where(x => x is not (MacroAction.Combo or MacroAction.Panique or MacroAction.Construire)).ToArray();
            DrawCombo();

            var choices = Wrap();
            choices.Children.Add(T("Si", 13, "Muted", right: 7, bottom: 8));
            choices.Children.Add(Choice(TriggerLabels, TriggerLabels[(int)trigger], "Événement", selected =>
            {
                trigger = (Trigger)Array.IndexOf(TriggerLabels, selected);
                DrawFields();
            }));
            choices.Children.Add(T("Alors", 13, "Muted", right: 7, bottom: 8));
            choices.Children.Add(Choice(ActionLabels, ActionLabels[(int)action], "Action", selected =>
            {
                var next = (MacroAction)Array.IndexOf(ActionLabels, selected);
                if (next != action && next is MacroAction.Economie or MacroAction.Positionner) amount.Text = "1";
                action = next;
                DrawFields();
            }));
            var buttons = Wrap();
            buttons.Children.Add(Btn(edit is null ? "Ajouter la règle" : "Enregistrer la règle", SaveRule, true));
            if (edit is not null) buttons.Children.Add(Btn("Annuler les modifications", () => BuildRuleEditor()));
            Add(builder, T(edit is null ? "Ajouter une règle" : $"Modifier la règle {edit + 1}", 17, strong: true, bottom: 8),
                choices, eventFields, fields, actionFields, comboFields, buttons);
            DrawFields();

            void DrawFields()
            {
                Show(eventCardField, trigger is Trigger.CarteCible or Trigger.Triple or Trigger.Composition,
                    trigger == Trigger.Composition ? "Pièces surveillées, séparées par une virgule" : "Carte surveillée");
                Show(thresholdField, trigger == Trigger.Chronometre);
                Show(countField, trigger is Trigger.Composition or Trigger.PlacesLibres);
                Show(cardField, action is MacroAction.Acheter or MacroAction.Vendre or MacroAction.Choisir or MacroAction.Positionner or
                    MacroAction.Triple or MacroAction.Sort or MacroAction.Construire,
                    action == MacroAction.Construire ? "Pièces à acheter, par ordre de préférence" :
                    action is MacroAction.Choisir or MacroAction.Sort ? "Carte facultative" : "Carte de l’action");
                Show(amountField, action is MacroAction.Economie or MacroAction.Positionner,
                    action == MacroAction.Economie ? "Or à réserver" : "Position de 1 à 7");
                Show(copiesField, action == MacroAction.Construire);
                alert.IsEnabled = trigger != Trigger.Chronometre;
                comboFields.Visibility = action == MacroAction.Combo ? Visibility.Visible : Visibility.Collapsed;
            }

            static void Show(StackPanel field, bool visible, string? caption = null)
            {
                field.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (caption is not null) ((TextBlock)field.Children[0]).Text = caption;
            }

            void DrawCombo()
            {
                comboFields.Children.Clear();
                for (int i = 0; i < steps.Count; i++)
                {
                    int slot = i;
                    var row = Wrap();
                    var moveCard = Input(steps[slot].Card, $"Carte de l’action {slot + 1}");
                    bool position = steps[slot].Action == MacroAction.Positionner;
                    var moveAmount = Input((steps[slot].Amount + (position ? 1 : 0)).ToString(), $"Valeur de l’action {slot + 1}");
                    row.Children.Add(Choice(stepActions.Select(x => ActionLabels[(int)x]).ToArray(), ActionLabels[(int)steps[slot].Action],
                        $"Action {slot + 1} du combo", label =>
                        {
                            steps[slot] = steps[slot] with { Action = (MacroAction)Array.IndexOf(ActionLabels, label), Amount = 0 };
                            DrawCombo();
                        }));
                    if (steps[slot].Action is MacroAction.Acheter or MacroAction.Vendre or MacroAction.Choisir or MacroAction.Positionner or MacroAction.Triple or MacroAction.Sort)
                    {
                        row.Children.Add(Field("Carte", moveCard, 155));
                        moveCard.TextChanged += (_, _) => steps[slot] = steps[slot] with { Card = moveCard.Text.Trim() };
                    }
                    if (steps[slot].Action is MacroAction.Economie or MacroAction.Positionner)
                    {
                        row.Children.Add(Field(position ? "Position de 1 à 7" : "Or à réserver", moveAmount, 135));
                        moveAmount.TextChanged += (_, _) => steps[slot] = steps[slot] with
                        {
                            Amount = int.TryParse(moveAmount.Text, out int number) && number >= 0 ? number - (position ? 1 : 0) : -1
                        };
                    }
                    if (steps.Count > 2) row.Children.Add(Btn("Retirer cette action", () => { steps.RemoveAt(slot); DrawCombo(); }));
                    comboFields.Children.Add(row);
                }
                if (steps.Count < 4)
                    comboFields.Children.Add(Btn("Ajouter une action au combo", () => { steps.Add(new(MacroAction.Geler)); DrawCombo(); }));
            }

            void SaveRule()
            {
                try
                {
                    var rule = new MacroRule(trigger, action, card.Text.Trim(), Number(minimum.Text, "L’or minimum", 0, 100),
                        Number(priority.Text, "La priorité", 0, 100), value.Enabled, once, Number(cooldown.Text, "La pause", 0, 50),
                        Number(tier.Text, "Le niveau minimum", 1, 7), eventCard.Text.Trim(), Number(slots.Text, "Les places libres", 0, 7),
                        Number(threshold.Text, "Le seuil du chronomètre", 0, 90), Number(delay.Text, "Le délai", 0, 90),
                        Number(count.Text, "Le nombre requis", 1, 7),
                        action == MacroAction.Positionner ? Number(amount.Text, "La position", 1, 7) - 1
                            : action == MacroAction.Economie ? Number(amount.Text, "L’or à réserver", 0, 10) : 0,
                        action == MacroAction.Combo ? [.. steps] : null, passive && trigger != Trigger.Chronometre,
                        action == MacroAction.Construire ? Number(copies.Text, "Le nombre de copies", 1, 7) : null);
                    var candidate = current with { Rules = [.. current.Rules] };
                    if (edit is int slot) candidate.Rules[slot] = rule;
                    else candidate.Rules.Add(rule);
                    MacroEngine.Validate(candidate);
                    current = candidate;
                    training.Profiles[training.Selected] = current;
                    SaveProfiles();
                    DrawRules();
                    BuildRuleEditor();
                    status.Text = "Règle enregistrée.";
                }
                catch (Exception ex) when (ex is InvalidDataException or FormatException) { status.Text = ex.Message; }
            }
        }

        void DrawRules()
        {
            rules.Children.Clear();
            if (current.Rules.Count == 0) rules.Children.Add(T("Aucune règle.", 13, "Muted"));
            for (int index = 0; index < current.Rules.Count; index++)
            {
                int slot = index;
                var rule = current.Rules[slot];
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                var buttons = Wrap();
                buttons.Children.Add(Btn("Modifier", () => BuildRuleEditor(slot)));
                buttons.Children.Add(Btn("Retirer", () => { current.Rules.RemoveAt(slot); SaveProfiles(); DrawRules(); BuildRuleEditor(); }));
                DockPanel.SetDock(buttons, Dock.Right);
                row.Children.Add(buttons);
                var check = Check($"{TriggerLabels[(int)rule.Trigger]} → {ActionLabels[(int)rule.Action]} {rule.Card} · priorité {rule.Priority}", rule.Enabled, enabled =>
                {
                    current.Rules[slot] = current.Rules[slot] with { Enabled = enabled };
                    SaveProfiles();
                });
                check.ToolTip = $"Or ≥ {rule.MinGold} · taverne ≥ {rule.MinTier} · places ≥ {rule.MinSlots} · délai {rule.DelaySeconds} s";
                row.Children.Add(check);
                rules.Children.Add(row);
            }
        }

        async void Simulate(bool preview)
        {
            if (trainingCancellation is not null) return;
            var startingProfile = training.Selected;
            try
            {
                int count = Number(rounds.Text, "Le nombre de tours", 1, 12);
                int duration = Number(seconds.Text, "La durée d’un tour", 1, 90);
                int randomSeed = Number(seed.Text, "La graine", 0, int.MaxValue);
                trainingRounds = rounds.Text;
                trainingSeconds = seconds.Text;
                trainingSeed = seed.Text;
                bool realTime = trainingRealTime;
                var profile = current with { Enabled = preview || current.Enabled, Rules = [.. current.Rules] };
                var wishlistCards = new List<string>();
                foreach (var id in prefs.Favorites.Distinct())
                {
                    if (catalog.Find(id) is not { IsBattlegroundsPoolMinion: true, Name.Length: <= 90 } card ||
                        prefs.WishlistSignals.GetValueOrDefault(id) is WishlistSignal.None) continue;
                    var signals = prefs.WishlistSignals[id];
                    if (signals.HasFlag(WishlistSignal.Buy) && profile.Rules.Count < 100)
                        profile.Rules.Add(new(Trigger.CarteCible, MacroAction.Acheter, card.Name, MinGold: 3, Priority: 52));
                    if (signals.HasFlag(WishlistSignal.Freeze) && profile.Rules.Count < 100)
                        profile.Rules.Add(new(Trigger.CarteCible, MacroAction.Geler, card.Name, Priority: 51));
                    wishlistCards.Add(card.Name);
                }
                using var cancellation = new CancellationTokenSource();
                trainingCancellation = cancellation;
                trainingReport = "Simulation en cours…";
                DrawReport();
                var outcome = await Task.Run(() => MacroEngine.Run(profile, count, randomSeed, cancellation.Token, duration, realTime, wishlistCards));
                trainingReport = $"{outcome.Gold} or dont {outcome.GoldReserved} réservés · Niveau {outcome.Tier} · Plateau : {string.Join(", ", outcome.Board)}\n" +
                    $"Relances {(outcome.RollsStopped ? "bloquées" : "disponibles")} · Taverne {(outcome.Frozen ? "gelée" : "ouverte")}\n\n" +
                    string.Join('\n', outcome.Log);
            }
            catch (OperationCanceledException) { if (training.Selected == startingProfile) trainingReport = "Simulation arrêtée."; }
            catch (Exception ex) when (ex is InvalidDataException or FormatException) { trainingReport = ex.Message; }
            finally
            {
                trainingCancellation = null;
                if (!closed && page == 5 && !PageBody.Children.Contains(report)) Render();
                else DrawReport();
            }
        }

        void DrawReport()
        {
            report.Children.Clear();
            if (trainingReport.Length > 0) report.Children.Add(Panel(T(trainingReport, 13, "Muted")));
        }
    }
}
