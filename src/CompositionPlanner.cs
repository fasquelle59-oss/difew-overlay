namespace Vigie;

internal sealed record CompositionDefinition(string Name, string[] Types, string[] Core, string[] Flex,
    string Condition, string Positioning, string Golden, string Growth, string Patch = "37.2.0");
internal enum TransitionDifficulty { EnPlace, Legere, Moderee, Difficile }
internal sealed record CompositionPath(CompositionDefinition Definition, Card[] Core, Card[] Flex, Card[] Missing,
    Observation[] Temporary, Observation[] Replaceable, Observation[] Available, Card[] HeldCore,
    int Compatibility, int PurchaseBudget, bool NeedsLevel, TransitionDifficulty Difficulty,
    CommunityFormation? Result, bool PatchKnown)
{
    public bool CanStart => Available.Length > 0 || HeldCore.Length > 0;
    public bool Current => PatchKnown && Core.Length > 0 && Missing.Length == 0 && HeldCore.Length == 0;
    public bool Affordable(int? gold, Catalog catalog) => gold is int budget &&
        Available.Any(offer => (offer.Price ?? (catalog.Find(offer.Id)?.Type == "MINION" ? 3 : int.MaxValue)) <= budget);
}

internal static class CompositionPlanner
{
    internal static Func<CompositionPath, int> LobbyRanking(LiveState state, Catalog catalog, IReadOnlySet<string> spotted)
    {
        var board = (state.Board ?? []).Select(card => catalog.BaseId(card.Id)).ToHashSet();
        var shop = (state.Shop ?? []).Where(offer => offer.Slot > 0 && !offer.SpecialOffer &&
                (offer.Price ?? 3) >= 0 && (offer.Price ?? 3) <= state.Gold)
            .Select(card => catalog.BaseId(card.Id)).ToHashSet();
        return Score;

        int Score(CompositionPath path)
        {
            int budget = state.Gold ?? -1;
            int affordable = 0;
            foreach (int cost in path.Available.Select(offer => offer.Price ?? 3).Where(price => price >= 0).Order())
            {
                if (cost > budget) break;
                budget -= cost;
                affordable++;
            }
            return 36 * path.Core.Count(card => board.Contains(card.Id)) + 23 * path.HeldCore.Length +
                24 * affordable + 12 * (path.Available.Length - affordable) +
                8 * path.Flex.Count(card => board.Contains(card.Id)) + 5 * path.Flex.Count(card => shop.Contains(card.Id)) +
                4 * path.Definition.Types.Count(spotted.Contains) + path.Compatibility / 5 -
                (path.NeedsLevel ? 8 : 0) - (path.Difficulty == TransitionDifficulty.Difficile ? 5 : 0);
        }
    }

    internal static readonly CompositionDefinition[] Definitions =
    [
        new("Méca · multiplier les Automates", ["Méca"], ["BG_TTN_401", "BG37_018"], ["BG32_172", "BG37_019", "BG37_182", "BGS_071"],
            "Pars sur les Automates si tu peux en invoquer plusieurs fois par combat.",
            "Fais attaquer le porteur de l’Assembleur tôt. Garde la Conceptrice à droite pour la première place libre.",
            "Conceptrice si elle récupère plusieurs mots-clés. Garde deux sources d’invocation tant que tu manques de volume.",
            "Chaque Automate invoqué nourrit les suivants. Magnétise l’Assembleur sur une cible qui meurt tôt."),
        new("Bêtes · rats et tortues", ["Bêtes"], ["BG35_604", "BG26_802"], ["BG19_010", "BGS_018", "BG35_602", "BG25_354"],
            "Conserve le Rat d’égout si tu as de quoi amplifier ses invocations.",
            "Fais mourir Goldrinn avant les rats. Laisse de la place aux tortues et protège les multiplicateurs à droite.",
            "Ça donne la banane pour tripler l’attaque des nouvelles Bêtes.",
            "Les rats laissent des tortues avec Provocation. Elles protègent les multiplicateurs pendant que les invocations s’enchaînent."),
        new("Aberrations · nourrir la Divinité", ["Aberrations"], ["BG37_050", "BG37_051"], ["BG36_116", "BG37_054", "BG37_514", "BG36_109"],
            "Avoir une source d’invocation et une Divinité observée", "Exposez les Aberrations qui invoquent. Gardez une place pour les tentacules.", "Infestateur pour les invocations, Pédoncule pour la croissance", "Invocations et croissance de la Divinité"),
        new("Bêtes · enchaîner les invocations", ["Bêtes"], ["BGS_018", "BG35_602"], ["BG35_604", "BGS_008", "BG37_330", "BGS_078"],
            "Prévoir des invocations de Bêtes et suffisamment de places", "Placez tôt les sources d’invocation. Évitez que le plateau plein absorbe leurs jetons.", "Léviathan pour le bonus récurrent, Goldrinn pour le bonus global", "Bonus permanents aux Bêtes"),
        new("Démons · renforcer puis dévorer", ["Démons"], ["BG36_762", "BG31_871"], ["BG35_152", "BG37_006", "BG35_155"],
            "Pouvoir lancer régulièrement des sorts de la taverne", "Protégez le moteur si votre plateau dépend de la répétition de ses effets.", "Garde de terreur si le flux de sorts est régulier", "Caractéristiques de la taverne transférées aux Démons"),
        new("Dragons · amplifier les bonus de plateau", ["Dragons"], ["BG24_003", "BG32_822"], ["BG31_301", "BG28_595", "BG26_963", "BG34_633"],
            "Garder des Dragons en jeu et disposer de sorts de taverne", "Placez les Dragons qui doivent attaquer tôt à gauche. Protégez les sources de croissance.", "Drake du Néant pour la croissance de plateau", "Bonus de fin de tour et de début de combat"),
        new("Élémentaires · grossir les offres", ["Élémentaires"], ["BG28_707", "BG37_013"], ["BG36_352", "BG37_014", "BGS_121", "BG34_865"],
            "Avoir des sorts de taverne à lancer et des achats d’Élémentaires à réaliser", "Conservez une place de passage pour les achats et ventes.", "Azérite vivante si les sorts sont réguliers", "Offres renforcées puis recrutées"),
        new("Méca · magnétiser le plateau", ["Méca"], ["BG34_175", "BG26_148"], ["BG29_503", "BG32_172", "BG37_182", "BG26_149"],
            "Disposer d’un Méca cible et de cartes Magnétisme", "Assignez le Magnétisme aux Mécas que vous gardez. Protégez le Jouteur.", "Jouteur pour les bonus d’équipe", "Bonus cumulés au fil des magnétisations"),
        new("Murlocs · préparer une réserve en main", ["Murlocs"], ["BG36_704", "BG26_354"], ["BG34_142", "BG37_022", "BG37_023", "BGS_020"],
            "Lancer des sorts sur des Murlocs et laisser des serviteurs en main", "Gardez les grosses réserves en main pour le début du combat.", "Chorale pour convertir davantage de statistiques", "Croissance en main et en jeu"),
        new("Pirates · transformer les sorts en puissance", ["Pirates"], ["BG33_826", "BG37_033"], ["BG33_821", "BG33_825", "BG26_810", "BG26_817"],
            "Trouver des sorts de taverne peu coûteux et des Pirates à renforcer", "Placez l’attaquant à dégâts adjacents tôt si le risque de Provocation est acceptable.", "Le moteur dont vous déclenchez le plus souvent l’effet", "Achats bon marché et sorts répétés"),
        new("Hurans · grossir la valeur des gemmes", ["Huran"], ["BG33_885", "BG35_431"], ["BG33_883", "BG33_884", "BG23_017", "BG26_867"],
            "Réunir une hausse de valeur et une source répétée de gemmes", "Mettez les cartes de Ralliement en position d’attaquer avant d’être éliminées.", "Raffineur ou Chaman selon la source de gemmes", "Valeur des gemmes et nombre d’applications"),
        new("Morts-vivants · exploiter les places saturées", ["Morts-vivants"], ["BG37_876", "BG30_129"], ["BG30_124", "BG37_039", "BG37_110", "BG37_871", "BG37_042"],
            "Réunir assez d’invocations, de Réincarnations ou de Râles d’agonie", "Adaptez l’ordre des morts pour produire des invocations excédentaires au bon moment.", "Ombre pour l’attaque durable, Fracasseur pour les stats", "Morts et invocations excédentaires"),
        new("Pirates et Élémentaires · chaîne de sorts", ["Pirates", "Élémentaires"], ["BG33_826", "BG28_707"], ["BG37_013", "BG33_821", "BG37_033"],
            "Avoir accès aux deux familles et à des sorts répétables", "Gardez une place de cycle et utilisez les meilleurs renforts immédiats des deux familles.", "Le moteur qui renforce le plus de places", "Plusieurs récompenses pour un même sort"),
        new("Aberrations · défausse et tentacules", ["Aberrations"], ["BG37_049", "BG37_051"], ["BG37_512", "BG37_052", "BG37_050", "BG37_510"],
            "Démarre avec le Nécromancien si tu as des cartes sacrifiables. Utilise l’Ombrefiel sur des cartes de faible valeur.",
            "Place l’Aberration à faire renaître à gauche. Libère des places pour les tentacules.",
            "Tourmenteur si tu invoques souvent. Infestateur si ses tentacules manquent d’attaque.",
            "Les défausses renforcent le Tourmenteur, qui donne ensuite de l’attaque aux Aberrations invoquées."),
        new("Bêtes · sorts sur la Bête lunaire", ["Bêtes"], ["BG37_328", "BG37_325"], ["BG37_326", "BG37_323", "BG37_330"],
            "Garde de quoi cibler la Bête lunaire dès son achat. Jeune Mukla fournit deux sorts de départ.",
            "Garde les Bêtes renforcées qui ont un effet de combat. Laisse une place pour cycler Mukla.",
            "Bête lunaire si tu peux la cibler plusieurs fois à chaque tour.",
            "Les sorts ciblés font grandir toutes tes Bêtes. Le Magicien peut améliorer les sorts qui donnent déjà des stats."),
        new("Démons · capitaliser sur les dégâts subis", ["Démons"], ["BG37_007", "BG37_008"], ["BG37_005", "BG37_006", "BG35_150"],
            "Prends le Partisan comme porteur si ton héros a déjà subi des dégâts. Joue le Diablonarchiste pour sa mission.",
            "Laisse la Provocation au Diablonarchiste et protège ton porteur des premières attaques.",
            "Partisan si son gain actuel couvre une grosse part de tes statistiques.",
            "Le Partisan convertit les dégâts passés en statistiques. Le Diablonarchiste peut livrer un Démon doré."),
        new("Dragons · cycler les Chromadrakes", ["Dragons"], ["BG37_012", "BG37_011"], ["BG37_009", "BG37_304", "BG24_003"],
            "Achète la Voyageuse si tu gardes une place pour jouer les Chromadrakes au tour suivant.",
            "Joue un Dragon entre deux activations du Souverain. Garde une place libre si possible.",
            "Voyageuse si les Chromadrakes sont ta source principale de cartes.",
            "Les Dragons joués réinitialisent le Souverain. La Voyageuse fournit un Dragon à chaque fin de tour."),
        new("Élémentaires · multiplier les mots-clés", ["Élémentaires"], ["BG37_883", "BG37_888"], ["BG37_887", "BG37_886", "BG37_312"],
            "Pars du Djinn ou de la Guetteuse si tu obtiens régulièrement des mots-clés. Le Gardien du temple peut démarrer la boucle.",
            "Répartis les mots-clés entre tes Élémentaires avant la fin du tour. Évite de vendre le seul porteur d’un mot-clé.",
            "Guetteuse si ton plateau est majoritairement Élémentaire. Duelliste si tu déclenches son effet plusieurs fois.",
            "La Guetteuse récompense la diversité de mots-clés. Le Duelliste renforce le plateau à chaque nouveau gain."),
        new("Méca · renouveler les boucliers", ["Méca"], ["BG37_019", "BG37_182"], ["BG37_180", "BG34_175", "BG26_148", "BG37_178"],
            "Achète l’As si tu peux magnétiser ou retirer plusieurs boucliers par combat. Garde une cible sans bouclier pour le Mécanisme.",
            "Place le Mécanisme en Provocation. Protège l’As pour qu’il profite des pertes de bouclier successives.",
            "As du marteau si le Magnétisme est régulier. Mécanisme si ses boucliers protègent tes meilleurs porteurs.",
            "Le Mécanisme recrée des boucliers. L’As récompense chaque perte de bouclier."),
        new("Murlocs · amplifier les sorts ciblés", ["Murlocs"], ["BG37_862", "BG36_704"], ["BG37_864", "BG37_023", "BG26_354"],
            "Prépare des sorts qui confèrent des stats pour Glapie. Vise un Murloc une fois le Mande-flots en jeu.",
            "Si tu joues l’Érudit, place le sort voulu à gauche dans la main avant de terminer le tour.",
            "Mande-flots si tu cibles souvent tes Murlocs. Garde la Chorale pour valoriser la main en combat.",
            "Chaque sort ciblant un Murloc renforce la main et le plateau. Glapie augmente le gain du sort choisi."),
        new("Pirates · achats à prix réduit", ["Pirates"], ["BG37_231", "BG37_033"], ["BG37_031", "BG37_314", "BG37_232", "BG33_826"],
            "Garde assez d’or pour acheter après l’activation du Banquier. Repère les sorts qui passent à 2 or ou moins.",
            "Joue et vends tes Pirates de passage dans un emplacement libre. Protège tes meilleurs attaquants.",
            "Combattant pour la liberté si tu peux enchaîner les achats bon marché.",
            "Le Banquier ouvre des achats à 2 or ou moins. Le Combattant donne alors des stats à tous tes Pirates."),
        new("Hurans · gemmes et mots-clés", ["Huran"], ["BG37_034", "BG37_038"], ["BG37_312", "BG37_035", "BG37_037", "BG35_431"],
            "Développe d’abord la valeur des gemmes. Associe la Géoprêtresse à une source de mots-clés avant de t’engager.",
            "Déclenche les gains de mots-clés pendant le recrutement. Garde la Brute en jeu avant de dépenser l’or.",
            "Géoprêtresse si les gains de mots-clés sont fréquents.",
            "Les gains de mots-clés déclenchent des gemmes sur tout le plateau."),
        new("Morts-vivants · attaque par les morts alliées", ["Morts-vivants"], ["BG37_042", "BG37_876"], ["BG37_039", "BG37_041", "BG37_110", "BG37_871"],
            "Prends la Rôdeuse tôt pour accumuler les morts. Ajoute l’Ombre lorsque tu as plusieurs Râles d’agonie sacrifiables.",
            "Expose les Râles d’agonie faibles en premier. Garde l’Ombre en retrait.",
            "Ombre si tes combats font régulièrement mourir plusieurs serviteurs avec Râle d’agonie.",
            "La mission de la Rôdeuse donne de l’attaque aux Morts-vivants. L’Ombre continue la croissance à chaque mort appropriée."),
        new("Hurans et Élémentaires · récompenses de mots-clés", ["Huran", "Élémentaires"], ["BG37_034", "BG37_888"], ["BG37_038", "BG37_312", "BG37_883", "BG37_887"],
            "Commence avec une source régulière de mots-clés et une des deux récompenses. Ajoute la seconde en montant de niveau.",
            "Déclenche le Gardien seulement après avoir joué tes moteurs. Répartis les mots-clés sur les cartes que tu gardes.",
            "Priorise le moteur qui donne le plus de statistiques selon la valeur de tes gemmes.",
            "Le même gain de mot-clé déclenche des gemmes avec la Géoprêtresse et des statistiques avec le Duelliste.")
    ];

    public static CompositionPath[] Analyse(LiveState state, Catalog catalog, IReadOnlyCollection<string> lobby,
        string patch, CommunityAnalysis? study = null, IEnumerable<CompositionDefinition>? definitions = null, bool confirmedOnly = false)
    {
        bool verifiedPatch = StrategyLibrary.Patch(patch) is { } known && known == patch;
        var board = state.Board ?? [];
        var hand = state.Hand ?? [];
        var shop = state.Shop ?? [];
        var owned = board.Concat(hand).Select(x => catalog.BaseId(x.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var visible = shop.Where(x => !x.SpecialOffer).ToArray();
        var paths = new List<CompositionPath>();
        foreach (var plan in definitions ?? Definitions)
        {
            if ((confirmedOnly || lobby.Count > 0) && plan.Types.Any(type => !lobby.Contains(type))) continue;
            var core = plan.Core.Select(catalog.Find).Where(Available).OfType<Card>().ToArray();
            if (core.Length != plan.Core.Length) continue;
            var flex = plan.Flex.Select(catalog.Find).Where(Available).OfType<Card>().ToArray();
            var missing = core.Where(card => !owned.Contains(card.Id)).ToArray();
            var missingIds = missing.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var held = core.Where(card => hand.Any(x => catalog.BaseId(x.Id) == card.Id) && board.All(x => catalog.BaseId(x.Id) != card.Id)).ToArray();
            var purchase = visible.Where(offer => missingIds.Contains(catalog.BaseId(offer.Id)))
                .GroupBy(offer => catalog.BaseId(offer.Id), StringComparer.OrdinalIgnoreCase)
                .Select(group => group.MinBy(card => card.Price ?? 3)!).ToArray();
            var wanted = core.Concat(flex).Select(card => card.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var temporary = board.Where(unit => !wanted.Contains(catalog.BaseId(unit.Id)))
                .OrderBy(unit => Advisor.Tempo(unit)).ToArray();
            bool needsLevel = state.Tier is int tier && missing.Any(card => card.TechLevel > tier &&
                purchase.All(offer => catalog.BaseId(offer.Id) != card.Id));
            var average = board.Length == 0 ? 0 : board.Average(Advisor.Tempo);
            var replaceable = temporary.Where(unit => Advisor.Tempo(unit) <= average * .8 &&
                board.Concat(hand).Count(x => catalog.BaseId(x.Id) == catalog.BaseId(unit.Id)) < 2).ToArray();
            int fit = Math.Clamp((core.Length - missing.Length) * (80 / core.Length) +
                Math.Min(20, board.Count(unit => catalog.Find(unit.Id)?.Tribes.Any(plan.Types.Contains) == true) * 4) + purchase.Length * 5, 0, 100);
            int budget = missing.Sum(card => purchase.FirstOrDefault(offer => catalog.BaseId(offer.Id) == card.Id)?.Price ?? 3);
            int spaces = Math.Max(0, 7 - board.Length);
            var difficulty = missing.Length == 0 && held.Length == 0 ? TransitionDifficulty.EnPlace :
                needsLevel || spaces + replaceable.Length < missing.Length + held.Length && board.Length >= 7 ? TransitionDifficulty.Difficile :
                missing.Length > purchase.Length || state.Life is <= 12 && missing.Length + held.Length > 1 ? TransitionDifficulty.Moderee :
                TransitionDifficulty.Legere;
            bool planKnown = verifiedPatch && (plan.Patch == patch || plan.Patch == "37.2.0" &&
                patch == StrategyReferences.CurrentPatch && Definitions.Contains(plan));
            var result = !planKnown || study is null || study.Patch != patch || study.Round != state.Round ||
                study.Mode != (state.Mode == "Duo" ? "duo" : state.Mode == "Solo" ? "solo" : null) || state.Tier is not int tavern ? null :
                study.Compositions.Where(item => item.Tier == tavern && item.Pieces.Length == core.Length &&
                    item.Pieces.Select(catalog.BaseId).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(plan.Core))
                    .OrderByDescending(item => item.Observed.Samples).FirstOrDefault();
            paths.Add(new(plan, core, flex, missing, temporary, replaceable, purchase, held, fit, budget, needsLevel, difficulty,
                result, planKnown));
        }
        return paths.OrderByDescending(x => x.Compatibility).ThenBy(x => x.Difficulty).ThenBy(x => x.Definition.Name).ToArray();

        bool Available(Card? card) => card is { IsBattlegroundsPoolMinion: true, TechLevel: >= 1 and <= 7 } &&
            (confirmedOnly ? CompositionLobby.Allows(card, state.Mode, lobby) :
                state.Mode == "Duo" || !card.IsBattlegroundsDuosExclusive);
    }
}
