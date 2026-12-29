using System.IO;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Win32;

namespace Vigie;

internal sealed record HeroStatsFeed(int Schema, string Publisher, string Url, string Scope,
    string Usage, DateTimeOffset Published, CommunityStats Stats, DateTimeOffset? ObservedFrom = null,
    DateTimeOffset? ObservedTo = null)
{
    internal static HeroStatsFeed Read(string json, DateTimeOffset now)
    {
        var feed = JsonSerializer.Deserialize<HeroStatsFeed>(json, CommunityDraft.Json);
        if (feed is not { Schema: 1, Publisher.Length: > 0 and <= 80, Scope.Length: > 0 and <= 80,
            Usage: "autorise", Stats: { Rows.Length: > 0 and <= 300 } stats } ||
            !StrategyLibrary.PublicLink(feed.Url, out _) || feed.Published > now.AddMinutes(10) ||
            feed.Published <= DateTimeOffset.UnixEpoch || !ValidStats(stats) ||
            !ConfirmedWindow(stats.Patch, feed.ObservedFrom, feed.ObservedTo, feed.Published))
            throw new InvalidDataException("Le fichier doit contenir une source, la date, le patch, le mode et un cohortage de parties autorisé.");
        return feed;
    }

    internal static bool ConfirmedWindow(string patch, DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset published)
    {
        DateTimeOffset? beginning = patch switch
        {
            "37.2.1" => new(2026, 12, 7, 0, 0, 0, TimeSpan.Zero),
            StrategyReferences.CurrentPatch => StrategyReferences.BalanceDate,
            _ => null
        };
        return beginning is null || from is DateTimeOffset start && to is DateTimeOffset end &&
            start >= beginning && end >= start && end <= published;
    }

    internal static bool ValidStats(CommunityStats stats)
    {
        if (StrategyLibrary.Patch(stats.Patch) is not string patch || patch != stats.Patch ||
            stats.Mode is not ("solo" or "duo") || stats.MinContributors is < 1 or > 1000 ||
            stats.Rows is null || stats.Rows.Length > 300) return false;
        var ids = new HashSet<string>();
        return stats.Rows.All(row => row is not null && CommunityDraft.ValidCard(row.Hero) && ids.Add(row.Hero) &&
            row.Contributors >= stats.MinContributors && row.Samples >= row.Contributors && row.Samples <= 10_000_000 &&
            row.AveragePlace >= 1 && row.AveragePlace <= (stats.Mode == "solo" ? 8 : 4) &&
            row.FirstPlace is >= 0 and <= 1 &&
            (stats.Mode == "solo" ? row.TopFour : row.TopTwo) is double rate && rate >= row.FirstPlace && rate <= 1);
    }
}

public partial class MainWindow
{
    private static readonly HttpClient HeroFeedHttp = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 700_000 };
    private bool heroFeedBusy;
    private DateTimeOffset heroFeedAttempt;

    private string ImportHeroStats()
    {
        var dialog = new OpenFileDialog { Filter = "Statistiques de héros (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return "";
        var info = new FileInfo(dialog.FileName);
        if (info.Length > 700_000) throw new InvalidDataException("Ce fichier de statistiques est trop volumineux.");
        var feed = HeroStatsFeed.Read(File.ReadAllText(info.FullName), DateTimeOffset.UtcNow);
        AcceptHeroStats(feed);
        return $"{feed.Stats.Rows.Length} héros · {feed.Stats.Patch} · {feed.Stats.Mode} · {feed.Publisher}";
    }

    private async Task RefreshHeroFeed(DateTimeOffset now)
    {
        string? address = Environment.GetEnvironmentVariable("DIFEW_HERO_STATS_URL");
        if (heroFeedBusy || heroFeedAttempt > now.AddHours(-6) || !StrategyLibrary.PublicLink(address, out var url)) return;
        heroFeedBusy = true;
        heroFeedAttempt = now;
        try
        {
            var feed = HeroStatsFeed.Read(await HeroFeedHttp.GetStringAsync(url, sourceLifetime.Token), now);
            if (!closed) AcceptHeroStats(feed);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or
            UnauthorizedAccessException or OperationCanceledException) { }
        finally { heroFeedBusy = false; }
    }

    private void AcceptHeroStats(HeroStatsFeed feed)
    {
        heroCohorts ??= storage.Read(HeroCohortsFile, new Dictionary<string, HeroCohort>());
        var key = $"{feed.Stats.Patch}:{feed.Stats.Mode}";
        if (heroCohorts.TryGetValue(key, out var old) && old.Checked > feed.Published) return;
        heroCohorts[key] = new(feed.Stats, feed.Published, feed.Publisher, feed.Scope, feed.Url, feed.ObservedFrom, feed.ObservedTo);
        heroCohortsRevision++;
        Persist(() => storage.Write(HeroCohortsFile, heroCohorts));
    }
}
