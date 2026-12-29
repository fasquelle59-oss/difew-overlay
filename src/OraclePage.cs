using System.Windows;
using System.Windows.Controls;

namespace Vigie;

public partial class MainWindow
{
    private StackPanel OracleView(TextBox gold, TextBox upgrade, TextBox pool, TextBox copies, TextBox slots,
        TextBox wanted, Func<int?> visibleTarget)
    {
        var view = new StackPanel();
        var nextGold = Input("10", "Or du prochain tour");
        var nextUpgrade = Input("", "Coût de montée du prochain tour");
        var afterPool = Input("", "Cartes restantes après la montée");
        var afterCopies = Input("", "Copies ciblées après la montée");
        var afterSlots = Input("", "Places par offre après la montée");
        var visible = Input("0", "Copies dans l’offre actuelle");
        var unknown = Input("0", "Copies possiblement détenues ailleurs");
        var buy = Input("3", "Prix d’une copie");
        var roll = Input("1", "Prix d’une relance");
        var inputs = Wrap();
        foreach (var (label, input) in new[]
        {
            ("Or au prochain tour", nextGold), ("Montée au prochain tour", nextUpgrade),
            ("Pool après montée", afterPool), ("Copies après montée", afterCopies),
            ("Places après montée", afterSlots), ("Copies déjà offertes", visible),
            ("Copies peut-être détenues", unknown), ("Prix d’une copie", buy), ("Prix d’une relance", roll)
        })
            inputs.Children.Add(Field(label, input, 155));

        string priority = "Par le prochain tour";
        var results = new StackPanel();
        var actions = Wrap();
        actions.Children.Add(Choice(["Par le prochain tour", "Dès ce tour", "Monter d’abord"], priority,
            "Priorité Oracle", value => { priority = value; if (results.Children.Count > 0) Evaluate(); }));
        var evaluate = Btn("Comparer les stratégies", Evaluate, true);
        actions.Children.Add(evaluate);
        var takeOffer = Btn("Reprendre l’offre observée", () => { if (visibleTarget() is int count) visible.Text = count.ToString(); });
        takeOffer.IsEnabled = visibleTarget() is not null;
        actions.Children.Add(takeOffer);
        Add(view, T("Oracle de taverne", 21, strong: true, bottom: 5),
            T("Comparez deux tours à partir de l’or actuel, du coût de montée et du pool saisis ci-dessus. Chaque scénario achète les copies disponibles et réserve le coût de montée prévu.",
                13, "Muted", bottom: 9), inputs, actions, results);

        var all = new[] { gold, upgrade, pool, copies, slots, wanted, nextGold, nextUpgrade, afterPool, afterCopies, afterSlots,
            visible, unknown, buy, roll };
        foreach (var field in all)
            field.TextChanged += (_, _) => results.Children.Clear();
        return view;

        void Evaluate()
        {
            results.Children.Clear();
            try
            {
                var current = ReadPool(pool, copies, slots, "actuel");
                var after = ReadPool(afterPool, afterCopies, afterSlots, "après montée");
                int shown = Number(visible.Text, "Les copies déjà en boutique", 0, current.Targets);
                var scenario = new OracleScenario(Number(gold.Text, "L’or du tour", 0, 500), Number(nextGold.Text, "L’or du prochain tour", 0, 500),
                    Number(upgrade.Text, "Le coût de montée actuel", 0, 500), Number(nextUpgrade.Text, "Le coût de montée au prochain tour", 0, 500),
                    Number(buy.Text, "Le prix d’une copie", 0, 500), Number(roll.Text, "Le prix d’une relance", 1, 500),
                    Number(wanted.Text, "Le nombre de copies à trouver", 1, 3), shown, current, after);
                int unseen = Number(unknown.Text, "Les copies potentiellement détenues", 0, 100);
                var baseResults = Oracle.Compare(scenario);
                var cautious = Oracle.Compare(scenario with
                {
                    Current = RemovePossiblyOwned(current, shown, unseen),
                    Upgraded = RemovePossiblyOwned(after, shown, unseen)
                }).ToDictionary(x => x.Timing);
                var ordered = baseResults.OrderBy(x => x.MissingGold > 0).ThenByDescending(x => priority switch
                {
                    "Dès ce tour" => x.Today,
                    "Monter d’abord" => x.Timing is UpgradeTiming.Now ? 2 : x.Timing is UpgradeTiming.Next ? 1 : 0,
                    _ => x.ByNext
                }).ThenByDescending(x => x.ByNext);
                foreach (var item in ordered)
                {
                    var row = new StackPanel();
                    string title = item.Timing switch
                    {
                        UpgradeTiming.Now => "Monter ce tour", UpgradeTiming.Next => "Monter au prochain tour", _ => "Rester au même niveau"
                    };
                    row.Children.Add(T(title, 15, "Ink", true, bottom: 4));
                    if (item.MissingGold > 0)
                        row.Children.Add(T($"Il manque {item.MissingGold} or pour financer la montée prévue.", 13, "Gold"));
                    else
                    {
                        var lower = cautious[item.Timing];
                        string horizon = unseen == 0 ? item.ByNext.ToString("P1") :
                            $"{Math.Min(lower.ByNext, item.ByNext):P1} à {Math.Max(lower.ByNext, item.ByNext):P1}";
                        Add(row, T($"Cible atteinte · {item.Today:P1} ce tour · {horizon} d’ici la fin du prochain", 14, "Mint", true),
                            T($"Achats immédiats {item.GuaranteedPurchases} · relances moyennes {item.ExpectedRolls:N1}", 12, "Muted", top: 4));
                    }
                    results.Children.Add(Panel(row, 10));
                }
                results.Children.Add(T("L’offre gratuite du prochain tour dépend du niveau atteint aujourd’hui. Les achats réduisent le pool simulé. La plage compare les hypothèses saisies sur les copies détenues.",
                    12, "Muted", top: 4));
            }
            catch (FormatException ex) { results.Children.Add(T(ex.Message, 13, "Gold", top: 6)); }
        }

        static OraclePool ReadPool(TextBox population, TextBox targets, TextBox places, string name)
        {
            int cards = Number(population.Text, "Le pool " + name, 1);
            return new(cards, Number(targets.Text, "Les copies ciblées du pool " + name, 0, cards),
                Number(places.Text, "Les places d’offre du pool " + name, 1, Math.Min(cards, 12)));
        }

        static OraclePool RemovePossiblyOwned(OraclePool pool, int visible, int maximum)
        {
            int remove = Math.Min(maximum, Math.Min(Math.Max(0, pool.Targets - visible), pool.Cards - pool.Slots));
            return pool with { Cards = pool.Cards - remove, Targets = pool.Targets - remove };
        }
    }
}
