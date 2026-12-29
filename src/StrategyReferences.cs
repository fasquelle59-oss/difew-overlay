namespace Vigie;

internal static class StrategyReferences
{
    private const string PatchNotes = "https://hearthstone.blizzard.com/fr-fr/news/24316976";
    private const string Launch = "https://hearthstone.blizzard.com/fr-fr/news/24315645";
    internal const string CurrentPatch = "37.2.2";
    internal static readonly DateTimeOffset BalanceDate = new(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);
    internal const string BalanceNotes = "https://hearthstone.blizzard.com/fr-fr/news/24323167";
    internal const string HotfixDiscussion = "https://www.reddit.com/r/BobsTavern/comments/1yf93d1/3721_hotfix_patch_rolling_out_on_december_7/";
    internal const string ShadyHuranGuide = "https://www.youtube.com/watch?v=Lr34NAcjAK4";
    private static readonly DateTimeOffset NotesDate = new(2026, 11, 23, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LaunchDate = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    internal static readonly DocumentedInteraction[] Interactions =
    [
        new(ShadyHuranGuide, "37.2.0", "Hurans · effets de fin de tour", ["BG35_431", "BG26_ICC_901"], ["Huran"],
            "Garde le Chaman et l’Enchanteur sur le plateau à la fin du tour."),
        new(HotfixDiscussion, "37.2.1", "C’Thun · dégâts de Vengeance", ["BG37_510"], ["Aberrations"],
            "Laisse le Gardien en vie jusqu’à l’éveil de C’Thun pour que son attaque renforcée serve au déclenchement simultané.",
            DeityKind.CThun)
    ];

    private static StrategyEvidence Rule(string title, string summary, bool launch = false) =>
        new(KnowledgeKind.Regle, title, summary, EvidenceOrigin.Editeur, "Blizzard Entertainment", launch ? Launch : PatchNotes,
            "37.2.0", launch ? LaunchDate : NotesDate, "blizzard-37.2");

    private static StrategyEvidence Link(KnowledgeKind kind, string name, string publisher, string url, string note, string key) =>
        new(kind, name, note, EvidenceOrigin.Reference, publisher, url, null, null, key);

    internal static readonly StrategyEvidence[] Published =
    [
        Rule("Résilience", "Réduit de moitié les dégâts d’une attaque reçue. Un dégât impair est arrondi vers le haut."),
        Rule("Mission", "Le serviteur doit atteindre un objectif pour déclencher sa récompense une seule fois."),
        Rule("Taverne chronodistordue", "Les offres spéciales reviennent aux tours 6 et 9 et utilisent une monnaie distincte, les chronons. Les bibelots quittent la rotation.", true),
        Rule("Éveil des Divinités", "Comptez quatre morts d’Aberrations alliées pour C’Thun et Y’Shaarj, trois pour N’Zoth. L’emplacement dépend de la dernière Aberration sacrifiée."),
        new(KnowledgeKind.Regle, "Correctif serveur des Champs de bataille",
            "Le correctif du 7 décembre ajuste notamment le pouvoir d’Eternus découvert par Genn, la disponibilité du pouvoir de Sylvanas et les invocations de l’Abomination tonitruante.",
            EvidenceOrigin.Editeur, "Blizzard Entertainment", "https://us.forums.blizzard.com/en/hearthstone/t/3721-hotfix-patch/168963",
            "37.2.1", new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), "blizzard-37.2.1"),
        new(KnowledgeKind.Synergie, "Morts-vivants et achats à coût réduit",
            "Avec le correctif, les invocations non mortes-vivantes ne renforcent plus l’Abomination. Le Combattant de la liberté demande un achat d’au plus 2 or. Deux pistes distinctes à vérifier selon le plateau.",
            EvidenceOrigin.Editeur, "Blizzard · r/BobsTavern", HotfixDiscussion,
            "37.2.1", new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), "blizzard-37.2.1",
            Cards: ["BG30_124", "BG37_033", "BG37_510"]),
        new(KnowledgeKind.Regle, "Équilibrage de la saison 15",
            "Le patch change les niveaux de plusieurs pièces, les prix et exclusions chronodistordus, les armures des héros et le ciblage de Sin’dorei. Reno peut dorer un serviteur chronodistordu.",
            EvidenceOrigin.Editeur, "Blizzard Entertainment", BalanceNotes, CurrentPatch, BalanceDate, "blizzard-37.2.2"),
        new(KnowledgeKind.Regle, "Armure de Reno Jackson", "Reno commence avec 12 points d’armure en Solo et 10 en Duos sur ce patch.",
            EvidenceOrigin.Editeur, "Blizzard Entertainment", "https://hearthstone.blizzard.com/fr-fr/news/24296231", "36.4.2",
            new DateTimeOffset(2026, 9, 3, 0, 0, 0, TimeSpan.Zero), "blizzard-36.4.2"),
        new(KnowledgeKind.Economie, "Préparer les tours de chronodistorsion", "Planifiez les achats à la taverne ordinaire avec votre or. Réévaluez les pièces de transition quand les offres contre des chronons apparaissent aux tours 6 et 9.",
            EvidenceOrigin.Auteur, "Difew Overlay", Launch, "37.2.0", LaunchDate, "blizzard-37.2"),
        new(KnowledgeKind.StrategieHeros, "Vanessa la meneuse", "Comptez les achats déjà réalisés avant d’évaluer la qualité de la découverte. Le pouvoir bénéficie des achats du tour. Gardez une marge d’or pour l’activer.",
            EvidenceOrigin.Auteur, "Difew Overlay", PatchNotes, "37.2.0", NotesDate, "blizzard-37.2"),
        Link(KnowledgeKind.Regle, "Actualités et notes de mise à jour", "Blizzard Entertainment",
            "https://hearthstone.blizzard.com/fr-fr/news/", "Annonces de saison, rotations et notes d’équilibrage.", "blizzard"),
        Link(KnowledgeKind.Catalogue, "Catalogue de cartes", "HearthstoneJSON",
            "https://hearthstonejson.com/docs/cards.html", "Métadonnées des cartes utilisées par le catalogue français de Difew.", "hearthstonejson"),
        Link(KnowledgeKind.Heros, "Statistiques des héros", "HSReplay.net",
            "https://hsreplay.net/battlegrounds/heroes/", "Statistiques de placement des héros. Vérifiez le patch, l’échantillon et les filtres à la source.", "hsreplay"),
        Link(KnowledgeKind.Compositions, "Guides et compositions de Jeef", "Jeef · HSReplay.net",
            "https://hsreplay.net/battlegrounds/comps/", "Priorités de cartes et compositions commentées. Consultez la version du guide et vérifiez les disponibilités de votre lobby.", "jeef"),
        Link(KnowledgeKind.Heros, "Statistiques et tendances", "Firestone",
            "https://www.firestoneapp.com/", "Agrégats de la communauté Firestone. Vérifiez la période et le mode avant toute comparaison.", "firestone"),
        Link(KnowledgeKind.Compositions, "Compositions partagées", "Amalgadon",
            "https://www.amalgadon.com/community-builds", "Plateaux publiés par des joueurs. La popularité d’un exemple ne mesure pas son taux de victoire.", "amalgadon"),
        Link(KnowledgeKind.Ressource, "Discussions de Bob’s Tavern", "Communauté Reddit",
            "https://www.reddit.com/r/BobsTavern/", "Retours d’expérience et pistes de stratégie. Datez le conseil avant de le réutiliser.", "bobstavern"),
        Link(KnowledgeKind.Ressource, "Guides vidéo de Jeef", "Jeef · YouTube",
            "https://www.youtube.com/@JeefHS", "Exemples commentés. La date de publication et le patch joué figurent au niveau de chaque guide.", "jeef"),
        Link(KnowledgeKind.Montee, "Courbes de montée", "HS Pulse",
            "https://hspulse.net/bg/curves", "Exemples de courbes de recrutement à comparer selon le héros et les options visibles.", "hspulse-editorial"),
        Link(KnowledgeKind.Heros, "Statistiques issues de Firestone", "Battlegrounds Buddy",
            "https://bgbuddy.gg/", "Présentation des données Firestone. Ces résultats partagent la même source de données.", "firestone"),
        new(KnowledgeKind.Ressource, "Présentation de la saison 15", "Vidéo officielle sur la Taverne chronodistordue, les nouveaux héros et mots-clés.",
            EvidenceOrigin.Reference, "Blizzard Entertainment · YouTube", "https://www.youtube.com/watch?v=j50Sy-trOjU", "37.2.0", NotesDate, "blizzard-37.2"),
        new(KnowledgeKind.Compositions, "Exemple de composition avec des effets de fin de tour",
            "Exemple de partie de début de saison. Le joueur indique le patch 37.2. Consultez la vidéo pour vérifier les cartes et le moment de la transition.",
            EvidenceOrigin.Reference, "Sevel · YouTube", "https://www.youtube.com/watch?v=inzOc0voSEg", "37.2.0",
            new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero), "sevel-37.2", Cards: ["BG25_034", "BG36_731"]),
        new(KnowledgeKind.Compositions, "Hurans · gemmes et effets de fin de tour",
            "La partie enregistrée le 4 décembre montre comment la combinaison du Chaman et de l’Enchanteur augmente la valeur de fin de tour. Exemple de lancement de saison.",
            EvidenceOrigin.Reference, "Shadybunny · YouTube", ShadyHuranGuide, "37.2.0",
            new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), "shadybunny-37.2", Cards: ["BG35_431", "BG26_ICC_901"]),
        new(KnowledgeKind.Compositions, "Morts-vivants · surnombre en combat",
            "Piste saison 15. Un moteur de combat qui récompense les invocations excédentaires demande suffisamment de réincarnations ou de râles d’agonie. Vérifiez la disponibilité du moteur et la marge de vie avant de pivoter.",
            EvidenceOrigin.Reference, "Bob’s Tavern · Reddit", "https://www.reddit.com/r/BobsTavern/comments/1yajq6p/", "37.2.0",
            new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), "bobstavern-37.2", Cards: ["BG30_129"]),
        new(KnowledgeKind.Classement, "Mesures de début de saison",
            "Rapport public sur les héros, les plateaux finaux et les courbes de montée de l’échantillon BattleBytes. Les cohortes et intervalles sont consultables à la source.",
            EvidenceOrigin.Reference, "BattleBytes", "https://www.battlebytes.net/stats/", "37.2.0",
            new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), "battlebytes-37.2")
    ];
}
