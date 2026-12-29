using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private bool simulateDuos, youFirst = true;
    private readonly string[] duoBoards = ["", "", "", ""];
    private readonly string[] duoGods = ["", "", "", ""];
    private string duoSeed = "25", duoSimStatus = "";
    private DuoOdds? duoOdds;
    private CancellationTokenSource? duoCancellation;

    private void ImportDuo(Observation[] friendly, DuoPartner partner, DeitySpec? deity)
    {
        if (simRunning || duoCancellation is not null) return;
        duoBoards[0] = CombatImport.Compile(friendly, catalog, deity).Lines;
        duoBoards[1] = CombatImport.Compile(partner.Board, catalog).Lines;
        duoBoards[2] = duoBoards[3] = duoGods[1] = duoGods[2] = duoGods[3] = "";
        duoGods[0] = !friendly.Any(item => DeitySpec.IsCard(item.Id)) ? deity?.Input ?? "" : "";
        youFirst = partner.FightsFirst ?? true;
        duoOdds = null;
        duoSimStatus = partner.FightsFirst is null ? "Ordre allié inconnu · vérifiez qui commence." : "Plateaux alliés importés · renseignez les adversaires dans leur ordre.";
        simulateDuos = true;
        Navigate(3);
    }

    private void DuoSimulator()
    {
        var body = new StackPanel();
        var result = new StackPanel();
        Add(body, T("Deux plateaux par équipe. Saisissez les adversaires dans leur ordre de combat. Écrivez « vide » si un plateau est réellement vide.",
            13, "Muted", bottom: 6), T(Combat.Syntax, 12, "Muted", bottom: 7));
        body.Children.Add(Check("Je combats avant mon partenaire", youFirst, value => { youFirst = value; Clear(); }));
        string[] names = ["Mon plateau", "Plateau du partenaire", "Premier adversaire", "Second adversaire"];
        var columns = new StackPanel[4];
        for (int i = 0; i < columns.Length; i++)
        {
            int slot = i;
            var input = Input(duoBoards[i], names[i], true);
            input.Height = 90;
            var god = Input(duoGods[i], "Divinité · " + names[i]);
            input.IsEnabled = god.IsEnabled = duoCancellation is null;
            input.TextChanged += (_, _) => { duoBoards[slot] = input.Text; Clear(); };
            god.TextChanged += (_, _) => { duoGods[slot] = god.Text; Clear(); };
            columns[i] = new StackPanel { Margin = new Thickness(0, 3, 0, 9) };
            Add(columns[i], T(names[i], 14, strong: true, bottom: 4), input,
                T("Divinité facultative", 12, "Muted", top: 4), god);
        }
        Add(body, Split(columns[0], columns[2]), Split(columns[1], columns[3]));
        var actions = Wrap();
        var seed = Input(duoSeed, "Graine Duos");
        seed.IsEnabled = duoCancellation is null;
        seed.TextChanged += (_, _) => { duoSeed = seed.Text; Clear(); };
        actions.Children.Add(Field("Graine", seed, 110));
        var run = Btn("Simuler les équipes", Simulate, true);
        run.IsEnabled = duoCancellation is null;
        actions.Children.Add(run);
        if (duoCancellation is not null) actions.Children.Add(Btn("Annuler les essais", () => duoCancellation?.Cancel()));
        Add(body, actions, result);
        PageBody.Children.Add(Panel(body, 14));
        Draw();

        void Clear()
        {
            if (duoCancellation is not null) return;
            duoOdds = null;
            duoSimStatus = "";
            Draw();
        }

        void Draw()
        {
            result.Children.Clear();
            if (duoSimStatus.Length > 0) result.Children.Add(T(duoSimStatus, 13, "Gold", bottom: 6));
            if (duoOdds is not { } odds) return;
            Add(result, T($"Victoire {Rate(odds.Wins)} · Égalité {Rate(odds.Draws)} · Défaite {Rate(odds.Losses)}",
                17, strong: true, bottom: 5), T($"{odds.Attempts:N0} essais · {odds.Unresolved:N0} non résolus · graine {duoSeed}", 12, "Muted", bottom: 4),
                T($"Relais allié {Rate(odds.YourHandoffs)} · Relais adverse {Rate(odds.EnemyHandoffs)}", 13, "Violet", bottom: 4),
                T("Modèle partiel · les plateaux survivants gardent leurs dégâts. Les effets entre partenaires et les dégâts aux héros restent hors de ce calcul.",
                    12, "Muted"));
            string Rate(int value) => (value / (double)odds.Attempts).ToString("P1");
        }

        async void Simulate()
        {
            if (duoCancellation is not null || simRunning) return;
            try
            {
                var input = duoBoards.Select((text, index) => new DuoWarband(
                    string.Equals(text.Trim(), "vide", StringComparison.OrdinalIgnoreCase) ? [] :
                    string.IsNullOrWhiteSpace(text) ? throw new FormatException($"Renseignez le champ « {names[index]} ».") : Combat.Parse(text),
                    DeitySpec.Parse(duoGods[index]))).ToArray();
                int randomSeed = Number(duoSeed, "La graine", 0, int.MaxValue);
                DuoWarband[] friendly = youFirst ? input[..2] : [input[1], input[0]];
                using var cancellation = new CancellationTokenSource();
                duoCancellation = cancellation;
                duoOdds = null;
                duoSimStatus = "Simulation des relais…";
                Render();
                duoOdds = await Task.Run(() => Combat.SimulateDuos(friendly, input[2..], 3000, randomSeed, cancellation.Token));
                duoSimStatus = "";
            }
            catch (FormatException ex) { duoSimStatus = ex.Message; }
            catch (OperationCanceledException) { duoSimStatus = "Essais annulés."; }
            finally { duoCancellation = null; if (!closed && page == 3 && simulateDuos) Render(); }
        }
    }

    private StackPanel PartnerPanel(DuoPartner? partner, Observation[] friendly, Observation[] hand,
        IEnumerable<DuoTransfer> transfers, DeitySpec? deity = null, int? localGold = null)
    {
        var title = partner is { Hero.Length: > 0 } ? $"Partenaire · {DisplayName(partner.Hero)}" : "Partenaire";
        var context = new List<string>();
        if (partner?.Tier is int tier) context.Add($"Taverne {tier}");
        if (partner?.Gold is int gold) context.Add($"Or du partenaire observé : {gold}");
        if (partner?.BoardRound is > 0) context.Add($"Plateau observé au tour {partner.BoardRound}");
        if (partner?.FightsFirst is bool first)
            context.Add(first ? "Vous combattez en premier" : "Le partenaire combat en premier");
        var result = BoardPanel(title, partner?.Board ?? [], "Le plateau s’affiche dès qu’il est observé.");
        if (context.Count > 0) result.Children.Insert(1, T(string.Join(" · ", context), 12, "Muted", bottom: 7));
        if (partner?.Gold is int partnerGold && localGold is int coins)
            result.Children.Add(T($"Budgets observés · vous {coins} or · partenaire {partnerGold} or", 12, "Muted", top: 5));
        if (partner?.Board is { Length: > 0 } board)
        {
            var shared = Tribes(board).Intersect(Tribes(friendly)).Order().ToArray();
            if (shared.Length > 0)
                result.Children.Add(T("Types en commun · " + string.Join(" · ", shared), 12, "Violet", top: 5));
            var common = friendly.Select(item => catalog.BaseId(item.Id)).Intersect(board.Select(item => catalog.BaseId(item.Id)))
                .Where(id => catalog.Find(id)?.IsBattlegroundsPoolMinion == true).ToArray();
            if (common.Length > 0) result.Children.Add(T("Copies recherchées en commun · " + string.Join(" · ", common.Select(DisplayName)),
                12, "Muted", top: 4));
        }
        var partnerTypes = Tribes(partner?.Board ?? []).ToHashSet();
        var suggestions = hand.Where(c => c.PartnerPassable && (c.PartnerCopies > 0 || catalog.Find(c.Id)?.Tribes.Any(partnerTypes.Contains) == true))
            .OrderByDescending(c => c.PartnerCopies).DistinctBy(c => c.Id).Take(5).ToArray();
        if (suggestions.Length > 0)
        {
            result.Children.Add(T("Passes à considérer", 15, strong: true, top: 8, bottom: 4));
            foreach (var card in suggestions)
                result.Children.Add(T($"{DisplayName(card.Id)} · {card.PartnerCopies switch { 2 => "Triple possible", 1 => "Paire possible", _ => "Type partagé" }}",
                    13, "Gold"));
            result.Children.Add(T("Coût de base d’une passe · 1 or du joueur qui envoie.", 12, "Muted", top: 4));
        }
        if (partner is not null)
            result.Children.Add(Btn("Ouvrir le scénario de combat Duos", () => ImportDuo(friendly, partner, deity)));
        var recent = transfers.ToArray();
        if (recent.Length > 0)
        {
            result.Children.Add(T("Transferts observés", 15, strong: true, top: 8, bottom: 4));
            foreach (var transfer in recent)
                result.Children.Add(T($"Tour {transfer.Round} · {(transfer.SentByYou ? "Envoyé" : "Reçu")} · {DisplayName(transfer.Card)}",
                    13, "Muted"));
        }
        return result;

        IEnumerable<string> Tribes(Observation[] units) =>
            units.Select(unit => catalog.Find(unit.Id)).OfType<Card>().SelectMany(card => card.Tribes).Where(tribe => tribe != "Tous");
    }
}
