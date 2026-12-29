using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vigie;

internal enum Trigger { DebutTour, CarteCible, Triple, Decouverte, OrDisponible, Niveau, Chronometre, Composition, PlacesLibres }
internal enum MacroAction { Acheter, Vendre, Geler, Actualiser, Monter, Choisir, Positionner, Triple,
    StopRelance, Sort, Pouvoir, Combo, Economie, Panique, Construire }

internal sealed record MacroMove(MacroAction Action, string Card = "", int Amount = 0);
internal sealed record MacroRule(Trigger Trigger, MacroAction Action, string Card, int MinGold = 0, int Priority = 1,
    bool Enabled = true, bool Once = false, int Cooldown = 0, int MinTier = 1, string EventCard = "",
    int MinSlots = 0, int SecondsLeft = 5, int DelaySeconds = 0, int Count = 1, int Amount = 0, MacroMove[]? Moves = null,
    bool PassiveAlert = false, int? BuildCopies = null);
internal sealed record MacroProfile(bool Enabled, List<MacroRule> Rules);
internal sealed record TrainingResult(int Gold, int Tier, bool Frozen, string[] Shop, string[] Board, string[] Log,
    string[] Discoveries, string? Spell, int GoldReserved, bool RollsStopped, bool PowerUsed);

internal static class MacroEngine
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private static readonly string[] Pool = ["Sentinelle", "Artilleur", "Éclaireur", "Forgeron", "Gardien", "Archiviste"];
    internal const string Coin = "Pièce d’atelier";
    internal const string Map = "Carte de repérage";

    internal static MacroProfile Default => new(true,
    [
        new(Trigger.Triple, MacroAction.Triple, "Sentinelle", Priority: 4),
        new(Trigger.CarteCible, MacroAction.Acheter, "Sentinelle", 3, 3),
        new(Trigger.CarteCible, MacroAction.Geler, "Sentinelle", Priority: 2),
        new(Trigger.DebutTour, MacroAction.Actualiser, "", 1, Once: true)
    ]);

    public static MacroProfile Import(string path)
    {
        if (new FileInfo(path).Length > 262144) throw new InvalidDataException("Le profil dépasse 256 Kio.");
        var profile = JsonSerializer.Deserialize<MacroProfile>(File.ReadAllText(path), Json) ??
            throw new InvalidDataException("Profil vide.");
        Validate(profile);
        return profile;
    }

    private static bool ValidCard(string? value) => value is { Length: <= 90 };

    internal static void Validate(MacroProfile profile)
    {
        if (profile.Rules is null || profile.Rules.Count > 100 || profile.Rules.Any(r =>
            r is null || !ValidCard(r.Card) || !ValidCard(r.EventCard) || !Enum.IsDefined(r.Trigger) || !Enum.IsDefined(r.Action)
            || r.MinGold is < 0 or > 100 || r.MinTier is < 1 or > 7 || r.Cooldown is < 0 or > 50 || r.Priority is < 0 or > 100
            || r.MinSlots is < 0 or > 7 || r.SecondsLeft is < 0 or > 90 || r.DelaySeconds is < 0 or > 90
            || r.Count is < 1 or > 7 || r.BuildCopies is < 1 or > 7 || r.Amount is < 0 or > 10
            || r.Action == MacroAction.Positionner && r.Amount > 6 || !ValidMoves(r)))
            throw new InvalidDataException("Profil invalide : vérifiez les règles, leurs actions et leurs seuils.");
    }

    private static bool ValidMoves(MacroRule rule) => rule.Action != MacroAction.Combo
        ? rule.Moves is null
        : rule.Moves is { Length: >= 2 and <= 4 } && rule.Moves.All(move =>
            move is not null && ValidCard(move.Card) && Enum.IsDefined(move.Action) &&
            move.Action is not (MacroAction.Combo or MacroAction.Panique or MacroAction.Construire) && move.Amount is >= 0 and <= 10 &&
            (move.Action != MacroAction.Positionner || move.Amount <= 6));

    public static TrainingResult Run(MacroProfile profile, int rounds = 4, int seed = 25, CancellationToken token = default,
        int turnSeconds = 30, bool realTime = false, IReadOnlyList<string>? wishlistCards = null)
    {
        Validate(profile);
        if (rounds is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(rounds));
        if (turnSeconds is < 1 or > 90) throw new ArgumentOutOfRangeException(nameof(turnSeconds));
        string[] pool = wishlistCards is { Count: > 0 } ? [.. Pool.Concat(wishlistCards).Distinct()] : Pool;
        var state = new Tavern(seed, pool);
        var log = new List<string>();
        var fired = new Dictionary<int, int>();
        var rules = profile.Rules.Select((r, i) => (Rule: r, Index: i)).Where(x => x.Rule.Enabled)
            .OrderByDescending(x => x.Rule.Priority).ToArray();
        bool clockRules = rules.Any(x => x.Rule.Trigger == Trigger.Chronometre || x.Rule.DelaySeconds > 0);
        int step = 0;
        for (int round = 1; round <= rounds; round++)
        {
            token.ThrowIfCancellationRequested();
            state.BeginTurn(round);
            log.Add($"Tour {round} · {state.Gold} or · boutique : {string.Join(", ", state.Shop)} · sort : {state.Spell}");
            if (!profile.Enabled) continue;
            var waiting = new Dictionary<int, int>();
            int actions = 0;
            for (int time = 0; time <= turnSeconds; time++)
            {
                if (time > 0 && realTime) token.WaitHandle.WaitOne(1000);
                token.ThrowIfCancellationRequested();
                while (actions < 15 && !state.Halted)
                {
                    token.ThrowIfCancellationRequested();
                    var ready = new List<(MacroRule Rule, int Index, string Card)>();
                    foreach (var (rule, index) in rules)
                    {
                        bool cooling = fired.TryGetValue(index, out var previous) &&
                            (rule.Once || rule.Cooldown > 0 && step - previous <= rule.Cooldown);
                        bool atStart = time == 0 && actions == 0 || waiting.ContainsKey(index);
                        if (cooling || !Eligible(rule, state, atStart, turnSeconds - time))
                        {
                            waiting.Remove(index);
                            continue;
                        }
                        var card = rule.Action == MacroAction.Construire ? state.BuildTarget(rule.Card, rule.BuildCopies ?? rule.Count) : rule.Card;
                        if (!state.Can(new(rule.Action, card, rule.Amount), rule.Moves))
                        {
                            waiting.Remove(index);
                            continue;
                        }
                        waiting.TryAdd(index, time);
                        if (time - waiting[index] >= rule.DelaySeconds && (ready.Count == 0 || rule.Priority == ready[0].Rule.Priority))
                            ready.Add((rule, index, card));
                    }
                    if (ready.Count == 0) break;
                    var winner = ready[0];
                    if (ready.Count > 1)
                        log.Add($"  Conflit de priorité {winner.Rule.Priority} : règle {winner.Index + 1} départagée par son ordre.");
                    state.Apply(new(winner.Rule.Action, winner.Card, winner.Rule.Amount), winner.Rule.Moves);
                    waiting.Remove(winner.Index);
                    fired[winner.Index] = step++;
                    actions++;
                    string detail = winner.Rule.Moves is { } moves ? string.Join(" puis ", moves.Select(m => m.Action + " " + m.Card)) : winner.Card;
                    log.Add($"  {winner.Rule.Action} {detail} · règle {winner.Index + 1} · {state.Gold} or · {turnSeconds - time} s");
                    if (actions == 15) log.Add("  Limite de 15 actions atteinte.");
                }
                if (actions == 15 || state.Halted || !clockRules && !realTime) break;
            }
        }
        if (!profile.Enabled) log.Add("Profil désactivé · aucune action exécutée.");
        return new(state.Gold, state.Tier, state.Frozen, [.. state.Shop], [.. state.Board], [.. log],
            [.. state.Discoveries], state.Spell, state.Reserved, state.RollsStopped, state.PowerUsed);
    }

    private static bool Eligible(MacroRule rule, Tavern state, bool atStart, int secondsLeft)
    {
        if (state.Gold < rule.MinGold || state.Tier < rule.MinTier || 7 - state.Board.Count < rule.MinSlots) return false;
        string target = rule.EventCard.Length == 0 ? rule.Card : rule.EventCard;
        return rule.Trigger switch
        {
            Trigger.DebutTour => atStart,
            Trigger.CarteCible => state.Shop.Contains(target),
            Trigger.Triple => state.Board.Count(c => c == target) >= 3,
            Trigger.Decouverte => state.Discoveries.Count > 0,
            Trigger.Chronometre => secondsLeft <= rule.SecondsLeft,
            Trigger.Composition => Cards(target).Sum(card => state.Board.Count(c => IsPiece(c, card))) >= rule.Count && target.Length > 0,
            Trigger.PlacesLibres => 7 - state.Board.Count >= rule.Count,
            Trigger.OrDisponible or Trigger.Niveau => true,
            _ => false
        };
    }

    private static string[] Cards(string input) => input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal).ToArray();
    private static bool IsPiece(string boardCard, string requested) => boardCard == requested || boardCard == requested + " doré";

    private sealed class Tavern(int seed, string[] pool)
    {
        // Les essais d'un combo utilisent leur propre position dans la même suite de tirages.
        private readonly Random random = new(seed);
        private readonly List<double> draws = [];
        private int draw;
        public List<string> Shop { get; private set; } = [];
        public List<string> Board { get; private set; } = [];
        public List<string> Discoveries { get; private set; } = [];
        public int Gold { get; private set; }
        public int Tier { get; private set; } = 1;
        public int Reserved { get; private set; }
        public bool Frozen { get; private set; }
        public bool RollsStopped { get; private set; }
        public bool PowerUsed { get; private set; }
        public bool Halted { get; private set; }
        public string? Spell { get; private set; }

        public void BeginTurn(int round)
        {
            Gold = Math.Min(10, round + 2);
            if (!Frozen) Refresh();
            Frozen = RollsStopped = PowerUsed = Halted = false;
            Reserved = 0;
            Spell = round % 2 == 1 ? Coin : Map;
        }

        public string BuildTarget(string cards, int count) => Cards(cards).FirstOrDefault(card =>
            Shop.Contains(card) && Board.Count(piece => IsPiece(piece, card)) < count) ?? "";

        private int Next(int maximum)
        {
            if (draw == draws.Count) draws.Add(random.NextDouble());
            return (int)(draws[draw++] * maximum);
        }

        private void Refresh()
        {
            Shop.Clear();
            for (int i = 0; i < Math.Min(6, Tier + 2); i++) Shop.Add(pool[Next(pool.Length)]);
        }

        private bool Budget(int cost) => Gold - Reserved >= cost;

        public bool Can(MacroMove move, MacroMove[]? combo = null) => move.Action switch
        {
            MacroAction.Acheter or MacroAction.Construire => Budget(3) && Shop.Contains(move.Card) && Board.Count < 7,
            MacroAction.Vendre => Board.Contains(move.Card),
            MacroAction.Geler => Shop.Count > 0 && !Frozen,
            MacroAction.Actualiser => Budget(1) && !RollsStopped,
            MacroAction.Monter => Tier < 7 && Budget(Tier + 3),
            MacroAction.Choisir => Discoveries.Count > 0 && (move.Card.Length == 0 || Discoveries.Contains(move.Card)) && Board.Count < 7,
            MacroAction.Positionner => Board.IndexOf(move.Card) is >= 0 and var position &&
                position != Math.Min(move.Amount, Board.Count - 1),
            MacroAction.Triple => Board.Count(c => c == move.Card) >= 3,
            MacroAction.StopRelance => !RollsStopped,
            MacroAction.Sort => Spell is not null && (move.Card.Length == 0 || Spell == move.Card) &&
                (Spell == Coin ? Gold < 10 : Discoveries.Count == 0),
            MacroAction.Pouvoir => !PowerUsed && Budget(2) && Discoveries.Count == 0,
            MacroAction.Combo => combo is not null && TestCombo(combo),
            MacroAction.Economie => move.Amount != Reserved && move.Amount <= Gold,
            MacroAction.Panique => !Halted,
            _ => false
        };

        private bool TestCombo(MacroMove[] moves)
        {
            var trial = (Tavern)MemberwiseClone();
            trial.Shop = [.. Shop];
            trial.Board = [.. Board];
            trial.Discoveries = [.. Discoveries];
            foreach (var move in moves)
            {
                if (!trial.Can(move)) return false;
                trial.Apply(move);
            }
            return true;
        }

        private void Discover()
        {
            Discoveries.Clear();
            Discoveries.AddRange(pool.OrderBy(_ => Next(int.MaxValue)).Take(3));
        }

        public void Apply(MacroMove move, MacroMove[]? combo = null)
        {
            switch (move.Action)
            {
                case MacroAction.Acheter:
                case MacroAction.Construire:
                    Gold -= 3;
                    Shop.Remove(move.Card);
                    Board.Add(move.Card);
                    break;
                case MacroAction.Vendre: Gold++; Board.Remove(move.Card); break;
                case MacroAction.Geler: Frozen = true; break;
                case MacroAction.Actualiser: Gold--; Frozen = false; Refresh(); break;
                case MacroAction.Monter: Gold -= Tier + 3; Tier++; break;
                case MacroAction.Choisir: Board.Add(move.Card.Length == 0 ? Discoveries[0] : move.Card); Discoveries.Clear(); break;
                case MacroAction.Positionner: Board.Remove(move.Card); Board.Insert(Math.Min(move.Amount, Board.Count), move.Card); break;
                case MacroAction.Triple:
                    for (int i = 0; i < 3; i++) Board.Remove(move.Card);
                    Board.Add(move.Card + " doré");
                    Discover();
                    break;
                case MacroAction.StopRelance: RollsStopped = true; break;
                case MacroAction.Sort:
                    if (Spell == Coin) Gold++;
                    else Discover();
                    Spell = null;
                    break;
                case MacroAction.Pouvoir: Gold -= 2; PowerUsed = true; Discover(); break;
                case MacroAction.Combo:
                    foreach (var action in combo!) Apply(action);
                    break;
                case MacroAction.Economie: Reserved = move.Amount; break;
                case MacroAction.Panique: Halted = RollsStopped = true; Frozen = Shop.Count > 0; break;
            }
        }
    }
}
