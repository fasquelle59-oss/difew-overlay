using System.Diagnostics;
using System.IO;

namespace Vigie;

internal sealed record HudForecastSnapshot(string Phase, string Victoire, string Egalite, string Defaite,
    int Gagnes, int Nuls, int Perdus, int NonResolus, bool Partielle, string Version)
{
    public double? Chance(string? outcome)
    {
        long resolved = (long)Gagnes + Nuls + Perdus;
        if (resolved <= 0 || Gagnes < 0 || Nuls < 0 || Perdus < 0) return null;
        return outcome switch
        {
            "Victoire" => Gagnes / (double)resolved,
            "Égalité" => Nuls / (double)resolved,
            "Défaite" => Perdus / (double)resolved,
            _ => null
        };
    }
}

internal sealed class HudForecastCapture(Storage root)
{
    private const string CollectionName = "DifewOverlay.CollectePrevisions.1";
    private static readonly string Version = typeof(HudForecastCapture).Assembly.GetName().Version!.ToString(3);
    private readonly Storage storage = new(Path.Combine(root.Folder, "previsions-hud"));
    private string? match;
    private Dictionary<int, HudForecastSnapshot[]> data = new();

    internal static EventWaitHandle OpenCollection() => new(false, EventResetMode.ManualReset, CollectionName);

    internal Dictionary<int, HudForecastSnapshot[]> Read(string id) =>
        KnownMatch(id) ? storage.Read($"combat-{id}.json", new Dictionary<int, HudForecastSnapshot[]>()) : new();

    internal void Record(string id, int turn, HudPanel displayed, ForecastDisplay projection, bool requireCollection = true)
    {
        if (!KnownMatch(id) || turn <= 0 || projection.Result is not { Resolved: > 0 } odds ||
            displayed.Spec.Module != HudModule.Combat) return;
        string? Value(string label) => displayed.Lines.FirstOrDefault(line => line.Label == label)?.Value;
        if (Value("Victoire") is not { } win || Value("Égalité") is not { } draw || Value("Défaite") is not { } loss ||
            win == "—" || draw == "—" || loss == "—") return;
        if (match != id)
        {
            match = id;
            data = Read(id);
        }
        var current = new HudForecastSnapshot(projection.ObservedExchange ? LearningForecastReview.FirstAttack : LearningForecastReview.Opening,
            win, draw, loss, odds.Wins, odds.Draws, odds.Losses, odds.Unresolved, projection.ConfidenceNote is not null, Version);
        var previous = data.GetValueOrDefault(turn) ?? [];
        if (previous.LastOrDefault() == current || previous.Length >= 8) return;
        try
        {
            if (requireCollection)
            {
                if (!EventWaitHandle.TryOpenExisting(CollectionName, out var signal)) return;
                signal.Dispose();
            }
            data[turn] = [.. previous, current];
            storage.Write($"combat-{id}.json", data);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            data[turn] = previous;
            Trace.TraceWarning("Prévisions HUD : {0}", error.Message);
        }
    }

    private static bool KnownMatch(string id) => id.Length == 64 && id.All(Uri.IsHexDigit);
}
