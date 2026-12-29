using System.Net.Http;

namespace Vigie;

internal sealed record CommunityModel(int Schema, string Method, string Patch, string Mode, int Round, string Target,
    int Place, double[] Weights, double Temperature, double Brier, double Baseline, int Samples, int Contributors,
    long ValidatedThrough, long CreatedAt, string Version)
{
    public bool IsValid(CommunityModelReply reply) => Schema == 1 && Method == "calibrated_logistic" &&
        Patch == reply.Patch && Mode == reply.Mode && Round == reply.Round && Target == reply.Target && Place == reply.Place &&
        Weights is { Length: 5 } && Weights.All(weight => double.IsFinite(weight) && Math.Abs(weight) <= 100) &&
        Temperature is >= .6 and <= 2.5 && Brier is >= 0 and <= 1 && Baseline is >= 0 and <= 1 &&
        Brier + .005 < Baseline && Samples is >= 80 and <= 10_000 && Contributors >= 10 && Contributors <= Samples &&
        CreatedAt is > 0 and <= 253402300799999 && ValidatedThrough > 0 && ValidatedThrough <= CreatedAt + 3_600_000 &&
        Version is { Length: 20 } && Version.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static bool Fits(ReplayMoment moment) => moment is
        { Phase: "Recrutement", Round: >= 1 and <= 20, Level: >= 1 and <= 7, Gold: >= 0 and <= 100,
          Life: >= 0 and <= 1000, Board.Length: <= 7 };

    public double Predict(ReplayMoment moment)
    {
        if (!Fits(moment) || moment.Round != Round) throw new ArgumentException("État du tour incomplet ou incompatible.", nameof(moment));
        var features = new double[] { 1, (moment.Level!.Value - 3) / 3.0, (moment.Board.Length - 3) / 4.0,
            (Math.Min(moment.Life!.Value, 50) - 25) / 25.0, (Math.Min(moment.Gold!.Value, 15) - 5) / 10.0 };
        var score = Weights.Zip(features, (weight, value) => weight * value).Sum();
        return 1 / (1 + Math.Exp(-Math.Clamp(score / Temperature, -30, 30)));
    }
}

internal sealed record CommunityModelReply(string Patch, string Mode, int Round, string Target, int Place, string Status,
    CommunityModel? Model);

internal sealed partial class CommunityClient
{
    public async Task<CommunityModel?> GetModel(Uri endpoint, string patch, string mode, int round, string target)
    {
        CommunityDraft.ValidatePatch(patch);
        if (mode is not ("solo" or "duo") || round is < 1 or > 20 || target is not ("first" or "upper"))
            throw new FormatException("Choisissez un mode, un tour de 1 à 20 et un objectif valides.");
        var reply = await Send<CommunityModelReply>(endpoint, HttpMethod.Get,
            $"v1/model?patch={patch}&mode={mode}&round={round}&target={target}");
        var place = target == "first" ? 1 : mode == "duo" ? 2 : 4;
        if (reply.Patch == patch && reply.Mode == mode && reply.Round == round && reply.Target == target && reply.Place == place)
        {
            if (reply is { Status: "unavailable", Model: null }) return null;
            if (reply is { Status: "available", Model: { } model } && model.IsValid(reply)) return model;
        }
        throw new InvalidOperationException("Le modèle de classement reçu contient des données invalides.");
    }
}
