# Architecture

| Bloc | Responsabilité | Points d’entrée |
| --- | --- | --- |
| Client WPF | Fenêtres, HUD, raccourcis et stockage local | `src/App.xaml.cs`, `MainWindow.xaml.cs`, `Hud*.cs` |
| Observation | Lecture incrémentale de Power.log, évènements, replays | `Live*.cs`, `Domain.cs`, `Replay*.cs` |
| Simulation et conseil | Compilation des plateaux, simulation stochastique, heuristiques d’achat et de placement | `Combat*.cs`, `Advice.cs`, `TurnPlan.cs`, `Composition*.cs` |
| Pilote communautaire | API HTTP, stockage SQLite, agrégats, évaluations | `communautaire/serveur.mjs`, `verification.test.mjs` |
| Livraison | Build Windows, tests hors jeu, archive autonome, SHA-256 | `scripts/Verifier.ps1`, `scripts/Publier.ps1` |

La lecture locale alimente un instantané de partie et un historique. Le simulateur reçoit un plateau d’entrée explicite et peut opérer sans journal. Les fonctions de conseil transforment ces données en signaux visuels. Les flux externes sont des sources d’information facultatives, avec provenance, cache et dates. Le pilote communautaire est séparé du HUD et de son stockage.

L’édition source utilise un espace de données distinct. La compilation standard laisse le canal historique intact. Le code portable peut vérifier les manifestes de ce canal lorsque la fonctionnalité est activée à la compilation et qu’un fichier de canal est explicitement installé. La CI construit l’édition source et ne signe ni ne publie de mises à jour historiques.
