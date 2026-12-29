using System.Net.Http;

namespace Vigie;

internal sealed record HeroCohort(CommunityStats Stats, DateTimeOffset Checked, string Source,
    string Scope = "Toutes cotes", string? Url = null, DateTimeOffset? ObservedFrom = null, DateTimeOffset? ObservedTo = null)
{
    internal bool IsCurrent(string patch, string? mode, DateTimeOffset now) =>
        Stats.Patch == patch && Stats.Mode == mode && Checked >= now.AddDays(-7) && Checked <= now.AddMinutes(10) &&
        HeroStatsFeed.ValidStats(Stats) && HeroStatsFeed.ConfirmedWindow(patch, ObservedFrom, ObservedTo, Checked);

    internal string Provenance => $"{Source} · {Scope} · publication {Checked:dd/MM/yyyy}" +
        (ObservedFrom is { } start && ObservedTo is { } end ? $" · parties du {start:dd/MM} au {end:dd/MM}" :
            " · période de collecte non fournie");
}
internal sealed record HeroGrade(string Letter, CommunityHeroStats Stats, double Top, double Lower, double Upper);

internal static class HeroGrades
{
    internal static Dictionary<string, HeroGrade> Compute(CommunityStats cohort)
    {
        var ranked = cohort.Rows.Where(row => row.Samples >= 50 && row.Contributors >= Math.Max(10, cohort.MinContributors))
            .Select(row => (Row: row, Top: cohort.Mode == "solo" ? row.TopFour : row.TopTwo))
            .Where(item => item.Top is >= 0 and <= 1).DistinctBy(item => item.Row.Hero)
            .Select(item => (item.Row, Top: item.Top!.Value, Interval: Interval(item.Top.Value, item.Row.Samples)))
            .OrderByDescending(item => item.Interval.Low).ThenBy(item => item.Row.AveragePlace).ThenBy(item => item.Row.Hero).ToArray();
        if (ranked.Length < 5) return [];
        return ranked.Select(item =>
        {
            double percentile = ranked.Count(other => other.Interval.Low > item.Interval.Low + .002) / (double)ranked.Length;
            string grade = percentile < .10 ? "S" : percentile < .30 ? "A" : percentile < .60 ? "B" : percentile < .85 ? "C" : "D";
            return (item.Row.Hero, Grade: new HeroGrade(grade, item.Row, item.Top, item.Interval.Low, item.Interval.High));
        }).ToDictionary(item => item.Hero, item => item.Grade);
    }

    internal static string? Prefer(IReadOnlyCollection<string> options, IReadOnlyDictionary<string, HeroGrade> grades)
    {
        var eligible = options.Distinct().Where(grades.ContainsKey).OrderByDescending(id => grades[id].Lower).ToArray();
        return eligible.Length == options.Distinct().Count() && eligible.Length >= 2 &&
            eligible.Skip(1).All(id => grades[eligible[0]].Lower > grades[id].Upper) ? eligible[0] : null;
    }

    internal static string Describe(HeroGrade grade, string mode) =>
        $"{grade.Letter} · {grade.Stats.Samples} parties · place {grade.Stats.AveragePlace:N2} · Top {(mode == "duo" ? "2" : "4")} {grade.Top:P0}";

    internal static Card[] Candidates(Catalog catalog, string mode) => catalog.Cards.Where(card =>
        card.Type == "HERO" && (card.BaconHeroCanBeDrafted || card.BattlegroundsHero) &&
        !card.Id.Contains("_SKIN_", StringComparison.OrdinalIgnoreCase) &&
        (mode == "duo" || !card.IsBattlegroundsDuosExclusive)).ToArray();

    private static (double Low, double High) Interval(double rate, int samples)
    {
        const double z = 1.96;
        double weight = 1 + z * z / samples;
        double middle = (rate + z * z / (2 * samples)) / weight;
        double half = z * Math.Sqrt((rate * (1 - rate) + z * z / (4 * samples)) / samples) / weight;
        return (Math.Max(0, middle - half), Math.Min(1, middle + half));
    }
}

public partial class MainWindow
{
    private const string HeroCohortsFile = "statistiques-heros.json";
    private Dictionary<string, HeroCohort>? heroCohorts;
    private readonly Dictionary<string, DateTimeOffset> heroAttempts = [];
    private bool heroFetchActive;
    private LiveState? playState;
    private HudLine[] playLines = [];
    private TurnPlan[] tavernPlans = [];
    private TurnRecommendation[] turnRecommendations = [];
    // Historical reference points as published by BattleBytes on 7 December.
    private static readonly Dictionary<string, (string Letter, int Games, double Top4, double Top1, double Place)> PreviousHeroNotes = new()
    {
        ["BG37_HERO_300"] = ("A", 94, .55, .19, 4.10),
        ["BG22_HERO_201"] = ("B", 30, .60, .13, 4.17),
        ["BG20_HERO_202"] = ("C", 25, .32, .08, 5.12),
        ["BG35_HERO_001"] = ("D", 34, .32, .06, 5.32)
    };

    private HudLine[] HeroChoiceLines(LiveState state)
    {
        if (state.Fight || state.Round > 1 || state.Choices is not { Length: > 0 } options) return [];
        var known = options.Select(catalog.Find).OfType<Card>().ToArray();
        if (known.Length == 0 || known.Any(card => card.Type != "HERO" || !card.BaconHeroCanBeDrafted && !card.BattlegroundsHero))
            return [];
        var patch = prefs.StrategyPatch;
        string? mode = state.Mode == "Solo" ? "solo" : state.Mode == "Duo" ? "duo" : null;
        heroCohorts ??= storage.Read(HeroCohortsFile, new Dictionary<string, HeroCohort>());
        var key = $"{patch}:{mode}";
        var now = DateTimeOffset.UtcNow;
        if (!demo && mode is not null && !heroFetchActive && heroAttempts.GetValueOrDefault(key).AddMinutes(15) < now)
            _ = RefreshHeroStats(key, patch, mode);
        var cohort = FindHeroCohort(patch, mode, now);
        var gradeMap = cohort is not null ? HeroGrades.Compute(cohort.Stats) : [];
        var reference = FindPublicHeroReference(patch, mode, now);
        string? best = HeroGrades.Prefer(options, gradeMap);
        string metric = mode == "duo" ? "Top 2" : "Top 4";
        return options.Select(id =>
        {
            var face = Face(id);
            if (face is null) return new HudLine(DisplayName(id), "Héros non identifié");
            if (patch == StrategyReferences.CurrentPatch && catalog.Find(id) is { } hero && Battlegrounds3722.Armor(hero, mode) is { } armor)
                face = face with { Rules = string.Join("\n", new[] { armor, face.Rules }.Where(rule => !string.IsNullOrEmpty(rule))) };
            var rating = gradeMap.GetValueOrDefault(id);
            if (rating is null)
            {
                if (reference?.Heroes.FirstOrDefault(hero => hero.Id == id && hero.Tier is not null) is { } publicHero)
                    return new HudLine(face.Name, $"{publicHero.Tier} · BattleBytes", "HudBlue", Card: face with
                    {
                        Rules = $"{face.Rules}\nBattleBytes · Solo · {reference.Patch} · {reference.Published:dd/MM}\n" +
                            $"{publicHero.Games} résultats · Top 4 {publicHero.Top4:P0} · place moyenne {publicHero.Place:N2}."
                    }, HeroTier: publicHero.Tier);
                if (HeroVideoNotes.For(id, patch, mode) is { } video)
                    return new HudLine(face.Name, $"{video} · vidéo 37.2", "Violet", Card: face with
                    {
                        Rules = $"{face.Rules}\n{HeroVideoNotes.Source}\nClassement de référence pour la version 37.2."
                    }, HeroTier: video);
                if (mode == "solo" && patch is "37.2.0" or "37.2.1" &&
                    PreviousHeroNotes.TryGetValue(id, out var previous))
                    return new HudLine(face.Name, $"Repère {previous.Letter} · 37.2", "Muted", Card: face with
                    {
                        Rules = $"BattleBytes · données publiées le 07/12/2026 · Solo · 37.2\n" +
                            $"{previous.Games} parties · place moyenne {previous.Place:N2} · Top 4 {previous.Top4:P0} · Top 1 {previous.Top1:P0}.\n" +
                            "Lettre publiée par la source. Données distinctes du correctif 37.2.1."
                    }, HeroTier: previous.Letter);
                return new HudLine(face.Name, "Données insuffisantes", Card: face with
                { Rules = $"{face.Rules}\nAucune cohorte suffisante · {patch} · {state.Mode}." });
            }
            string detail = $"{rating.Stats.Samples} parties · {metric} {rating.Top:P1} ({rating.Lower:P0}–{rating.Upper:P0}) · " +
                $"Top 1 {rating.Stats.FirstPlace:P1} · place {rating.Stats.AveragePlace:N2}\n" +
                $"{cohort!.Provenance}\n{patch} · {state.Mode}\n" +
                "Lettre calculée sur la borne basse du taux de Top. Tranches 10 %, 30 %, 60 % et 85 %.";
            return new HudLine(face.Name, id == best ? $"{rating.Letter} · conseillé" : $"{rating.Letter} · {metric} {rating.Top:P0}",
                id == best ? "Gold" : "HudBlue", id == best, face with { Rules = $"{face.Rules}\n{detail}" }, HeroTier: rating.Letter);
        }).ToArray();
    }

    private PublicReference? FindPublicHeroReference(string patch, string? mode, DateTimeOffset now) =>
        mode == "solo" && Meta.BattleBytes is { } report && report.CoversSolo(patch, mode, now) ? report : null;

    private async Task RefreshHeroStats(string key, string patch, string mode)
    {
        heroFetchActive = true;
        heroAttempts[key] = DateTimeOffset.UtcNow;
        try
        {
            string? address = storage.Read<CommunityIdentity?>(CommunityFile, null)?.Endpoint;
            if (address is null) return;
            var endpoint = CommunityClient.Endpoint(address);
            var stats = await new CommunityClient().Stats(endpoint, patch, mode);
            var checkedAt = DateTimeOffset.UtcNow;
            var incoming = new HeroCohort(stats, checkedAt, endpoint.Host, ObservedFrom: stats.ObservedFrom, ObservedTo: stats.ObservedTo);
            if (closed || !incoming.IsCurrent(patch, mode, checkedAt)) return;
            if (heroCohorts!.TryGetValue(key, out var existing) && existing.Url is not null &&
                existing.IsCurrent(patch, mode, checkedAt)) return;
            if (heroCohorts!.TryGetValue(key, out var previous) && previous.IsCurrent(patch, mode, checkedAt) &&
                HeroGrades.Compute(previous.Stats).Count > HeroGrades.Compute(stats).Count) return;
            heroCohorts[key] = incoming;
            heroCohortsRevision++;
            Persist(() => storage.Write(HeroCohortsFile, heroCohorts));
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException or
            FormatException or TaskCanceledException) { }
        finally { heroFetchActive = false; }
    }

    private HudLine[] RecruitmentPlay(LiveState state)
    {
        if (ReferenceEquals(playState, state)) return playLines;
        playState = state;
        turnRecommendations = [];
        tavernPlans = [];
        if (!LineupComparison.Recruiting(state) || state.Gold is not >= 0) return playLines = [];
        var locked = LockedShopTarget(state);
        var study = StudyFor(state);
        var review = Advisor.Review(state, catalog, CompositionFamilies(state), prefs.StrategyPatch, prefs.RecruitmentExperience,
            study, locked: locked);
        var freezes = prefs.WishlistSignals.Where(pair => pair.Value.HasFlag(WishlistSignal.Freeze))
            .Select(pair => catalog.BaseId(pair.Key)).Where(id => locked is null || locked.Includes(id)).ToHashSet();
        var target = locked ?? ShopTargetFor(state, null);
        var focus = target is null ? [] : target.Core.Concat(target.Flex).ToHashSet();
        var plans = tavernPlans = TurnPlanner.Compare(state, catalog, review, focus, freezes);
        if (plans is not [var best, ..]) return playLines = [];
        var pivot = LineupComparison.Recruiting(state)
            ? LineupComparison.FindPivot(state, MeasureLineups(state, RankLineups(state, PlayableFamilies(state), study)),
                prefs.TrackedComposition)
            : null;
        turnRecommendations = TurnPlanner.Recommend(state, catalog, plans, focus, pivot);
        var lead = turnRecommendations.FirstOrDefault()?.Plan;
        if (lead?.Advice is { } advice && (advice.Action != RecruitAction.Acheter || lead.Steps[0].Kind == TurnStepKind.Buy))
            ObserveAdvice(state, advice, lead.Steps[0].Card);
        var lines = new List<HudLine>();
        if (best.Action != "Choix")
            lines.Add(new($"{TavernPlanLabel(best.Action)} · {best.Steps[0].Label}", $"{best.Score} %", "Gold", true));
        else lines.Add(new(best.Steps[0].Label, Tone: "Gold"));
        if (pivot is not null)
            lines.Insert(0, new((pivot.Bridge?.InReserve == true ? "Pivot à préparer · " : "Pivot · ") + pivot.To.Name,
                PivotCost(pivot), "Gold", true, Face(pivot.FirstOffer.Id)));
        if (NextGold(state) is int next)
        {
            string projection = string.Join(" / ", next, Math.Min(10, next + 1), Math.Min(10, next + 2));
            lines.Add(new($"Or de base · T{state.Round + 1} à T{state.Round + 3}", $"{projection} or", "Gold"));
        }
        return playLines = [.. lines];
    }
}
