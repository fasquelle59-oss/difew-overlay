using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private void OpenRedditTools()
    {
        var url = Input("", "Lien Reddit");
        var title = Input("", "Titre de la publication");
        var excerpt = Input("", "Extrait à analyser", lines: true);
        title.MaxLength = 200;
        excerpt.MaxLength = 2000;
        excerpt.Height = 74;
        var status = T(Meta.Reddit.Status, 12, "Mint", top: 8);
        var body = new StackPanel { Margin = new Thickness(18) };
        var dialog = new Window
        {
            Title = "Difew Overlay · Importer depuis Reddit", Width = 480,
            MaxHeight = SystemParameters.WorkArea.Height, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true, ShowInTaskbar = false,
            Background = B("Panel"), Content = new ScrollViewer
            { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(sourceLifetime.Token);
        dialog.Closed += (_, _) => lifetime.Cancel();

        var import = Btn("Importer dans le HUD", () =>
        {
            try
            {
                var item = Meta.ImportRedditExcerpt(url.Text, title.Text.Trim(), excerpt.Text.Trim(), DateTimeOffset.UtcNow);
                compositionHudKey = null;
                UpdateHud();
                status.Text = item.Cards is { Length: > 0 } cards
                    ? $"Importé · {string.Join(", ", cards.Select(DisplayName))}"
                    : "Importé dans Veille méta · aucune carte reconnue.";
                url.Clear();
                title.Clear();
                excerpt.Clear();
            }
            catch (FormatException ex) { status.Text = ex.Message; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { status.Text = "L’extrait n’a pas pu être enregistré."; }
        }, main: true);
        var refresh = Btn("Actualiser Reddit");
        var save = Btn("Enregistrer et tester");
        var clear = Btn("Effacer l’accès enregistré");
        refresh.Click += async (_, _) => await Refresh();
        var actions = Wrap();
        actions.Children.Add(import);
        actions.Children.Add(refresh);
        var credentials = new StackPanel();
        var id = Input("", "Identifiant de l’application Reddit");
        var agent = Input("", "Agent utilisateur Reddit");
        var secret = new PasswordBox { MinHeight = 32, MaxLength = 500 };
        var token = new PasswordBox { MinHeight = 32, MaxLength = 1800 };
        System.Windows.Automation.AutomationProperties.SetName(secret, "Secret Reddit facultatif");
        System.Windows.Automation.AutomationProperties.SetName(token, "Jeton de renouvellement Reddit");
        save.Click += async (_, _) =>
        {
            try
            {
                new RedditAccess(id.Text.Trim(), secret.Password.Trim(), token.Password.Trim(), agent.Text.Trim()).Save(storage);
                secret.Clear();
                token.Clear();
                await Refresh();
            }
            catch (FormatException ex) { status.Text = ex.Message; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            { status.Text = "Windows n’a pas pu enregistrer l’accès Reddit."; }
        };
        var accessActions = Wrap();
        clear.Click += async (_, _) =>
        {
            try
            {
                RedditAccess.Clear(storage);
                await Refresh();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { status.Text = "L’accès Reddit n’a pas pu être effacé."; }
        };
        accessActions.Children.Add(save);
        accessActions.Children.Add(clear);
        Add(credentials, T("Identifiant de l’application", 12), id, T("Secret (facultatif)", 12, top: 5), secret,
            T("Jeton de renouvellement", 12, top: 5), token, T("Agent utilisateur", 12, top: 5), agent, accessActions,
            StrategyLink("Consulter la politique d’accès Reddit", "https://support.reddithelp.com/hc/en-us/articles/42728983564564-Responsible-Builder-Policy"));
        Add(body, T("Importer un extrait", 16, "Gold", true), T("Lien de la discussion", 12, top: 8), url,
            T("Titre", 12, top: 5), title, T("Passage à analyser", 12, top: 5), excerpt, actions,
            new Expander { Header = "Flux automatique · accès OAuth approuvé", Foreground = B("Ink"),
                Content = credentials, Margin = new Thickness(0, 10, 0, 0) },
            status, Btn("Fermer", dialog.Close));
        bool returnToGame = compositionLobby.Open && !demo;
        dialog.ShowDialog();
        if (returnToGame && gameHandle != 0) Win.SetForegroundWindow(gameHandle);
        UpdateHud();

        async Task Refresh()
        {
            refresh.IsEnabled = save.IsEnabled = clear.IsEnabled = false;
            status.Text = "Connexion à Reddit…";
            try
            {
                await Meta.RefreshReddit(DateTimeOffset.UtcNow, lifetime.Token, force: true);
                if (lifetime.IsCancellationRequested) return;
                status.Text = Meta.Reddit.Status;
                UpdateHud();
            }
            catch (OperationCanceledException) { }
            finally { refresh.IsEnabled = save.IsEnabled = clear.IsEnabled = true; }
        }
    }
}
