using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private CommunityAnalysis? recruitmentStudy;
    private DateTimeOffset recruitmentStudyTime;
    private bool recruitmentBusy, recruitmentOpen;
    private string recruitmentNotice = "";
    private string? selectedComposition;
    private Action? redrawCompositionPaths;

    private static readonly string[] ExperienceLabels = ["Débutant", "Habitué", "Confirmé"];
    private static readonly string[] RecruitLabels = ["Acheter", "Vendre", "Relancer", "Geler", "Monter de taverne",
        "Jouer un sort", "Utiliser le pouvoir", "Changer de composition"];

    private CommunityAnalysis? StudyFor(LiveState state)
    {
        if (recruitmentStudy is not { } study || recruitmentStudyTime.AddMinutes(30) < DateTimeOffset.UtcNow ||
            study.Patch != prefs.StrategyPatch || study.Round != state.Round ||
            study.Mode != (state.Mode == "Solo" ? "solo" : state.Mode == "Duo" ? "duo" : null)) return null;
        return study;
    }

    private async Task RefreshRecruitmentStudy(LiveState state)
    {
        if (recruitmentBusy) return;
        try
        {
            string? mode = state.Mode == "Solo" ? "solo" : state.Mode == "Duo" ? "duo" : null;
            if (mode is null || state.Round is < 1 or > 60)
                throw new FormatException("Le mode et le tour doivent être visibles pour consulter les observations.");
            recruitmentBusy = true;
            recruitmentNotice = "Consultation des observations anonymes…";
            Redraw();
            string address = storage.Read<CommunityIdentity?>(CommunityFile, null)?.Endpoint ?? "http://127.0.0.1:8765/";
            recruitmentStudy = await new CommunityClient().Analysis(CommunityClient.Endpoint(address), prefs.StrategyPatch, mode, state.Round);
            recruitmentStudyTime = DateTimeOffset.UtcNow;
            recruitmentNotice = recruitmentStudy.Status == "observations"
                ? $"Observations reçues pour {recruitmentStudy.Patch} · {state.Mode} · tour {state.Round}."
                : $"Échantillon insuffisant pour {recruitmentStudy.Patch} · {state.Mode} · tour {state.Round}.";
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException or TaskCanceledException)
        {
            recruitmentNotice = ex is FormatException ? ex.Message : "Le pilote communautaire est indisponible.";
        }
        finally
        {
            recruitmentBusy = false;
            Redraw();
        }

        void Redraw()
        {
            if (closed) return;
            if (page == 0) PreserveScroll();
            if (page == 2) redrawCompositionPaths?.Invoke();
        }
    }

    private void PreserveScroll()
    {
        double offset = Scroll.VerticalOffset;
        Render();
        Scroll.UpdateLayout();
        Scroll.ScrollToVerticalOffset(offset);
    }

    private Expander RecruitmentPanel(LiveState state, RecruitmentReview review, CommunityAnalysis? evidence, bool historical = false)
    {
        var box = new StackPanel();
        var context = Wrap();
        int experience = Math.Clamp((int)prefs.RecruitmentExperience, 0, ExperienceLabels.Length - 1);
        context.Children.Add(T("Expérience", 12, "Muted", right: 7, top: 6));
        context.Children.Add(Choice(ExperienceLabels, ExperienceLabels[experience], "Expérience du joueur", selected =>
        {
            prefs.RecruitmentExperience = (RecruitmentExperience)Array.IndexOf(ExperienceLabels, selected);
            SavePreferences();
            PreserveScroll();
        }));
        var study = Btn("Consulter les observations communautaires", async () => await RefreshRecruitmentStudy(state));
        study.IsEnabled = !demo && !recruitmentBusy && state.Mode is "Solo" or "Duo";
        context.Children.Add(study);
        context.Children.Add(Btn("Voir les transitions", () => Navigate(2)));
        box.Children.Add(T(historical ? $"Relecture du dernier état observé au tour {state.Round} · règles du patch comparé {prefs.StrategyPatch}." :
            $"Notes stratégiques sur 100 · patch comparé {prefs.StrategyPatch}. Les taux de classement sont affichés séparément.",
            12, "Muted", top: 5, bottom: 8));
        if (!historical) box.Children.Add(context);
        if (!historical && !demo && recruitmentNotice.Length > 0) box.Children.Add(T(recruitmentNotice, 12, "Muted", bottom: 6));
        if (evidence is { Actions.Length: > 0 } && state.Tier is int tier && state.Gold is int coins && state.Life is int life)
        {
            var cohort = evidence.Actions.FirstOrDefault(group => group.Tier == tier &&
                group.GoldBand == (coins <= 2 ? 0 : coins <= 5 ? 1 : coins <= 8 ? 2 : 3) &&
                group.LifeBand == (life <= 12 ? 0 : life <= 25 ? 1 : 2));
            if (cohort is not null)
            {
                static string ActionName(string id) => id switch
                {
                    "buy" => "Achat", "buySpell" => "Achat de sort", "sell" => "Vente", "roll" => "Relance",
                    "freezeToggle" => "Gel/dégel", _ => "Montée"
                };
                box.Children.Add(T("Premières actions observées · " + string.Join(" · ", cohort.Outcomes.Select(item =>
                    $"{ActionName(item.Action)} {item.Observed.Top:P0} Top {evidence.Top} ({item.Observed.Samples} parties)")), 12, "Muted", bottom: 7));
            }
        }
        foreach (var option in review.Options)
        {
            string score = option.Score is int value ? $" · {value}/100" : "";
            string gold = option.Gold switch { 0 => " · gratuit", int cost when cost < 0 => $" · +{-cost} or", int cost => $" · {cost} or", _ => "" };
            var availability = option.Availability switch { RecruitAvailability.Disponible => "Budget et observations compatibles",
                RecruitAvailability.Bloquee => "Indisponible dans cet état", _ => "Conditions à vérifier" };
            string badge = option.Availability == RecruitAvailability.Disponible ? "" :
                option.Availability == RecruitAvailability.Bloquee ? " · Indisponible" : " · À vérifier";
            var details = new StackPanel();
            Add(details, T(availability, 12, option.Availability == RecruitAvailability.Disponible ? "Mint" : "Muted", top: 3, bottom: 4),
                T(string.Join(Environment.NewLine, option.Reasons.Where(reason => reason.Length > 0)), 12, "Muted", bottom: 4));
            box.Children.Add(new Expander
            {
                Header = RecruitLabels[(int)option.Action] + (option.Subject.Length > 0 ? $" · {option.Subject}" : "") + score + gold + badge,
                Content = details, Foreground = B("Ink"), Margin = new Thickness(0, 4, 0, 3)
            });
        }
        var panel = new Expander { Header = "Comparer les actions de taverne", Content = box, IsExpanded = !historical && recruitmentOpen, Foreground = B("Ink") };
        panel.Expanded += (_, args) => { if (!historical && ReferenceEquals(args.Source, panel)) recruitmentOpen = true; };
        panel.Collapsed += (_, args) => { if (!historical && ReferenceEquals(args.Source, panel)) recruitmentOpen = false; };
        return panel;
    }

    private Border AdaptiveCompositionPanel(LiveState state, CompositionPath[] plans)
    {
        var body = new StackPanel();
        var contents = new StackPanel();
        var controls = Wrap();
        int life = state.Life.GetValueOrDefault() + state.Armor.GetValueOrDefault();
        string pressure = state.Life is null ? "Vie non observée" : life <= 10 ? "Marge de survie faible" :
            life <= 20 ? "Marge de survie intermédiaire" : "Marge de survie élevée";
        var current = plans.FirstOrDefault(x => x.Current);
        var evidence = StudyFor(state);
        Add(body, T("Composition et transitions observées", 19, strong: true, bottom: 4),
            T($"{(current is null ? "Plateau en transition ou composition non reconnue" : "Composition reconnue · " + current.Definition.Name)} · {pressure}",
                12, "Muted", bottom: 7));
        if (!demo && state is { Active: true, Round: > 0, Mode: "Solo" or "Duo" })
        {
            var refresh = Btn("Consulter les observations communautaires", async () => await RefreshRecruitmentStudy(state));
            refresh.IsEnabled = !recruitmentBusy;
            controls.Children.Add(refresh);
            if (recruitmentNotice.Length > 0) controls.Children.Add(T(recruitmentNotice, 12, "Muted", top: 7));
        }
        if (plans.Length == 0)
        {
            Add(body, controls, T("Le catalogue et le filtre du lobby ne contiennent pas de plan suivi.", 13, "Muted"));
            return Panel(body, 14);
        }
        var labels = plans.Select(x => x.Definition.Name).ToArray();
        if (selectedComposition is null || !labels.Contains(selectedComposition)) selectedComposition = labels[0];
        controls.Children.Insert(0, Choice(labels, selectedComposition, "Trajectoire de composition", value =>
        {
            selectedComposition = value;
            Draw(plans[Array.IndexOf(labels, value)]);
        }));
        Add(body, controls, contents);
        Draw(plans[Array.IndexOf(labels, selectedComposition)]);
        return Panel(body, 14);

        void Draw(CompositionPath path)
        {
            contents.Children.Clear();
            var follow = Btn(prefs.TrackedComposition == path.Definition.Name ? "Arrêter ce suivi" : "Suivre cette composition", () =>
            {
                if (prefs.TrackedComposition == path.Definition.Name) FollowComposition(null, []);
                else FollowComposition(path.Definition.Name, path.Core.Select(card => card.Id).ToArray());
                Draw(path);
            });
            contents.Children.Add(follow);
            if (!path.PatchKnown) contents.Children.Add(T($"Repère du patch {path.Definition.Patch} · les conditions sont à revérifier.",
                12, "Gold", bottom: 6));
            string difficulty = path.Difficulty switch { TransitionDifficulty.EnPlace => "En place", TransitionDifficulty.Legere => "Légère",
                TransitionDifficulty.Moderee => "Modérée", _ => "Difficile" };
            string timing = path.NeedsLevel ? " · une montée est nécessaire pour certaines pièces" :
                path.Available.Length > 0 && !path.Affordable(state.Gold, catalog) ? " · budget immédiat à vérifier" : "";
            Add(contents, T($"Compatibilité {path.Compatibility}/100 · Transition {difficulty} · Achats estimés {path.PurchaseBudget} or{timing}",
                13, path.PatchKnown ? "Violet" : "Muted", bottom: 6),
                T("Pièces clés · " + string.Join(" · ", path.Core.Select(card => card.Name + $" (N{card.TechLevel})")), 13, bottom: 4),
                T("Plateau cible · " + string.Join(" → ", path.Core.Concat(path.Flex).Take(7).Select(card => card.Name)), 13, bottom: 4));
            if (path.Flex.Length > 0) contents.Children.Add(T("Options · " + string.Join(" · ", path.Flex.Select(card => card.Name)), 12, "Muted", bottom: 4));
            if (path.Missing.Length > 0) contents.Children.Add(T("Manquent · " + string.Join(" · ", path.Missing.Select(card => card.Name)), 12, "Gold", bottom: 4));
            if (path.HeldCore.Length > 0) contents.Children.Add(T("À jouer depuis la main · " + string.Join(" · ", path.HeldCore.Select(card => card.Name)), 12, "Violet", bottom: 4));
            if (path.Available.Length > 0) contents.Children.Add(T("En taverne · " + string.Join(" · ", path.Available.Select(DisplayName)), 12, "Mint", bottom: 4));
            if (path.Temporary.Length > 0) contents.Children.Add(T("Renforts temporaires · " + string.Join(" · ", path.Temporary.Select(DisplayName)), 12, "Muted", bottom: 4));
            if (path.Replaceable.Length > 0) contents.Children.Add(T("Remplaçables d’abord · " + string.Join(" · ", path.Replaceable.Select(DisplayName)), 12, "Muted", bottom: 4));
            Add(contents, T("Prérequis · " + path.Definition.Condition, 12, "Muted", bottom: 4),
                T("Croissance · " + path.Definition.Growth, 12, "Muted", bottom: 4),
                T("Positionnement · " + path.Definition.Positioning, 12, "Muted", bottom: 4),
                T("Priorités dorées · " + path.Definition.Golden, 12, "Muted", bottom: 4));
            if (path.Result is { } result && evidence is not null)
            {
                string confidence = result.Evidence == "positive" ? "Écart favorable" : result.Evidence == "negative" ? "Écart défavorable" : "Écart incertain";
                Add(contents, T($"Top 1 {result.Observed.FirstPlace:P0} · Top {evidence.Top} {result.Observed.Top:P0} · place moyenne {result.Observed.AveragePlace:N2} · {result.Observed.Samples} parties",
                    13, "Mint", bottom: 4),
                    T($"{confidence} dans les observations · intervalle Top {evidence.Top} {result.Observed.Low:P0} à {result.Observed.High:P0}.",
                        12, "Muted"));
            }
            else contents.Children.Add(T("Placement et potentiel de première place · aucun échantillon comparable pour ce noyau.", 12, "Muted"));
        }
    }
}
