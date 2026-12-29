# Construction et tests

Utilisez Windows x64, PowerShell 7, Git, le SDK .NET 10.0.405 et Node.js 26.15.1. Le SDK est fixé par `global.json`. Le pilote utilise les modules intégrés de Node.js, dont `node:sqlite`. Il ne requiert pas `npm install`.

```powershell
git clone https://github.com/fasquelle59-oss/difew-overlay.git
cd difew-overlay
dotnet build .\src\Vigie.csproj -c Release
& .\src\bin\Release\net10.0-windows\DifewOverlay.exe --demo
pwsh -NoProfile -File .\scripts\Verifier.ps1
node --test .\communautaire\verification.test.mjs
pwsh -NoProfile -File .\scripts\Publier.ps1
```

Le test Windows initialise une base fictive dans `.verification/`. Il vérifie le parseur, les replays, le simulateur, les recommandations, la navigation et des images OCR synthétiques. Le script télécharge l’OCR depuis NuGet et GitHub sous versions et empreintes fixées. Le pilote initialise une base éphémère. Le test d’interopérabilité est exécuté par `Verifier.ps1`, qui fournit le chemin de l’EXE.

Pour activer l’OCR dans un build de développement, lancez `scripts/PreparerVision.ps1`, puis reconstruisez. Les DLL natifs peuvent nécessiter le runtime Visual C++ x64 fourni par Microsoft. Le ZIP standard exclut l’OCR et tout catalogue.

Pour le paquet, exécutez le script depuis un clone propre, conservez la version du SDK, restaurez le runtime via NuGet et archivez le ZIP plus `SHA256.txt`. La recette fixe l’ordre et la date des entrées ZIP ainsi que le mappage des chemins du compilateur. Vérifiez le SHA-256 du paquet distribué. Les restaurations et builds doivent utiliser les versions documentées. La publication sur GitHub est une étape manuelle.

Le pilote peut être lancé sur la machine locale avec `node communautaire/serveur.mjs`. Un déploiement partagé nécessite une revue distincte.
