# Notices tierces / Third-party notices

La licence MIT de ce dépôt couvre le code et les éléments originaux de Difew. Les composants et marques tiers gardent leurs propres conditions.

| Composant | Usage | Licence ou conditions |
| --- | --- | --- |
| .NET et WPF | Framework et runtime du paquet Windows | MIT et notices des dépendances des packs runtime, fournies dans `Licences/` dans le ZIP. [WPF](https://github.com/dotnet/wpf/blob/main/LICENSE.TXT) · [.NET runtime](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) |
| Node.js et SQLite | Pilote local et tests, fournis par l’installation Node | Node.js MIT avec notices de composants. SQLite est dédié au domaine public par son projet. [Node.js](https://github.com/nodejs/node/blob/main/LICENSE) · [SQLite](https://www.sqlite.org/copyright.html) |
| Tesseract et tessdata_fast | OCR optionnel du build de développement et des tests | Apache-2.0. Le script récupère Tesseract 5.2.0 via le paquet NuGet `Tesseract`, ainsi que les modèles FRA/ENG épinglés. [Tesseract](https://www.nuget.org/packages/Tesseract/5.2.0) · [Modèles](https://github.com/tesseract-ocr/tessdata_fast/blob/main/LICENSE) |
| Leptonica 1.82.0 | Dépendance native de l’OCR optionnel | BSD-2-Clause. Le script conserve sa notice. [Licence Leptonica](https://github.com/DanBloomberg/leptonica/blob/1.82.0/leptonica-license.txt) |
| GitHub Actions | Orchestration de CI, hors paquet | Révisions épinglées dans le workflow. [Checkout](https://github.com/actions/checkout) · [Setup .NET](https://github.com/actions/setup-dotnet) · [Setup Node](https://github.com/actions/setup-node) · [Upload Artifact](https://github.com/actions/upload-artifact) |
| HearthstoneJSON | Récupération ou import local des métadonnées sur demande | Le site distingue sa licence CC0 du copyright de Blizzard sur les fichiers JSON. Aucun fichier de cartes ou dessin n’est livré. [HearthstoneJSON](https://hearthstonejson.com/) |
| BattleBytes, Reddit, YouTube, GitHub | Sources externes facultatives | Leurs conditions s’appliquent aux données et API. Aucun instantané, contenu vidéo ou jeu de données tiers n’est fourni dans cette édition. |

Les nouveaux visuels géométriques et captures du mode démo proviennent de ce projet et de ses données fictives. Les comparateurs et dépendances d’audit Firestone de l’ancien espace de travail sont hors périmètre.
