using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private Expander ReplayModelPanel(string gameMode, ReplayMoment snapshot)
    {
        string mode = gameMode == "Duo" ? "duo" : "solo";
        string upper = mode == "duo" ? "Top 2" : "Top 4";
        string endpoint = storage.Read<CommunityIdentity?>(CommunityFile, null)?.Endpoint ?? "http://127.0.0.1:8765/";
        var server = Input(endpoint, "Serveur public de modèles");
        var patch = Input("", "Patch de cette partie");
        var status = T("", 13, "Muted", top: 5);
        var fetch = Btn("Consulter le modèle");
        string target = "upper";
        var goal = Choice([upper, "Première place"], upper, "Classement à estimer", value =>
        {
            target = value == upper ? "upper" : "first";
            status.Text = "";
        });
        var fields = Wrap();
        fields.Children.Add(Field("Serveur communautaire", server, 285));
        fields.Children.Add(Field("Patch de la partie", patch, 125));
        fields.Children.Add(goal);
        fields.Children.Add(fetch);
        var content = new StackPanel();
        Add(content, T("Le serveur reçoit le patch, le mode, le tour et l’objectif. Le calcul utilise le plateau du replay sur cet ordinateur.",
            12, "Muted", top: 6, bottom: 5), fields, status);
        server.TextChanged += (_, _) => status.Text = "";
        patch.TextChanged += (_, _) => status.Text = "";
        fetch.Click += async (_, _) =>
        {
            fetch.IsEnabled = false;
            server.IsEnabled = patch.IsEnabled = goal.IsEnabled = false;
            status.Text = "Recherche d’un modèle validé…";
            try
            {
                var model = await new CommunityClient().GetModel(CommunityClient.Endpoint(server.Text), patch.Text.Trim(), mode, snapshot.Round, target);
                status.Text = model is null
                    ? "Aucun modèle validé pour ce patch, ce mode, ce tour et cet objectif."
                    : $"{model.Predict(snapshot):P0} · {goal.SelectedItem} · Tour {snapshot.Round}\n" +
                      $"Validation sur {model.Samples} parties de {model.Contributors} contributeurs. " +
                      $"Score de Brier {model.Brier:F3} · Référence {model.Baseline:F3} · Modèle {model.Version}";
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException or TaskCanceledException)
            {
                status.Text = ex is HttpRequestException or TaskCanceledException
                    ? "Le serveur de modèles est inaccessible." : ex is JsonException ? "Réponse du serveur illisible." : ex.Message;
            }
            finally { fetch.IsEnabled = server.IsEnabled = patch.IsEnabled = goal.IsEnabled = true; }
        };
        return new Expander
        {
            Header = "Estimation du classement", Content = content, Foreground = B("Ink"), Margin = new Thickness(0, 8, 0, 4)
        };
    }
}
