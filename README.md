# Difew Overlay

Compagnon Windows en français pour Hearthstone Champs de bataille. Difew lit les journaux locaux pour suivre la partie, afficher un HUD d’aide à la décision et conserver un historique consultable. Le simulateur et la taverne d’entraînement fonctionnent hors jeu.

[English README](README.en.md) · [Architecture](docs/ARCHITECTURE.md) · [Limites](LIMITATIONS.md) · [Contribuer](CONTRIBUTING.md)

![Accueil en mode démonstration avec des données fictives](docs/screenshots/demo.png)

## Ce que Difew fait

- Historique et replays en local, avec plateaux, décisions de recrutement et résultats observables dans le journal.
- Simulateur de combats avec plateaux saisis à la main, probabilités de victoire, égalité et défaite, et bilan sur les combats comparables.
- Wishlist, conseils d’achat et de gel, plan du tour, comparaison de compositions et essai de placement. L’Overlay affiche les suggestions et le joueur agit lui-même.
- Pilote communautaire Node.js et SQLite à héberger soi-même. Le partage se fait sur action explicite après configuration.

## Installer et essayer

[Releases Windows](https://github.com/fasquelle59-oss/difew-overlay/releases) · [Vérifications GitHub Actions](https://github.com/fasquelle59-oss/difew-overlay/actions)

1. Extrayez le paquet Windows x64 de la version source et ouvrez **DifewOverlay.exe**. Il inclut le runtime .NET.
2. Pour essayer sans le jeu, lancez **Mode-demo.cmd** ou ouvrez le **Simulateur** et saisissez deux plateaux.
3. En jeu, pointez les réglages vers votre journal local **Power.log**. Dans **Cartes**, utilisez **Actualiser** ou **Importer cards.json** pour obtenir le catalogue. Le paquet source démarre avec un catalogue vide et des illustrations neutres. La veille externe est facultative.
4. Les données de cette édition sont enregistrées dans `%LOCALAPPDATA%\DifewOverlay.Source`. Ce dossier est distinct des réglages de l’édition de distribution.

## Compiler et tester

Windows 10/11 x64, SDK .NET **10.0.404** et PowerShell 7. Node.js **26.13.1** est requis pour les tests du pilote. La préparation OCR et la restauration .NET utilisent des sources publiques. Aucun compte de jeu, jeton GitHub ni identifiant tiers n’est requis.

```powershell
dotnet build .\src\Vigie.csproj -c Release
pwsh -NoProfile -File .\scripts\Verifier.ps1
pwsh -NoProfile -File .\scripts\Publier.ps1
```

[Premiers pas et fabrication du paquet](docs/DEVELOPPEMENT.md)

## Deux canaux

Le dépôt source **difew-overlay** accueille le code, la CI, les contributions et les paquets issus du code public. Le canal **difew-overlay-updates** distribue les mises à jour signées de l’édition IA existante. [Versions et méthode de comptage](docs/VERSIONS.md) · [Canal de mises à jour](https://github.com/fasquelle59-oss/difew-overlay-updates/releases)

Le code de Difew est sous licence MIT. Hearthstone et ses marques appartiennent à leurs titulaires. Difew est un projet indépendant. [Notices tierces](THIRD-PARTY-NOTICES.md) · [Signaler un problème de sécurité](SECURITY.md)
