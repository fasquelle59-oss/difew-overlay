# Difew Overlay

Difew is a Windows companion for Hearthstone Battlegrounds with a French interface. It reads local game logs, provides a passive decision-support HUD, and keeps a local match history. The battle simulator and practice tavern work without the game.

[Français](README.md) · [Architecture](docs/ARCHITECTURE.md) · [Known limitations](LIMITATIONS.md) · [Contributing](CONTRIBUTING.md)

![Difew Overlay in demo mode with synthetic data](docs/screenshots/demo.png)

- **Logs and replays** record observable boards, recruiting decisions and combat outcomes.
- **Battle simulator** compares manually entered boards and estimates win, tie and loss probabilities.
- **Planning** includes a wishlist, buy and freeze recommendations, turn planning, lineup comparisons and placement analysis.
- **Community pilot** is a separately hosted Node.js and SQLite service. Sharing requires an explicit action after configuration.

## Run or build

[Windows releases](https://github.com/fasquelle59-oss/difew-overlay/releases) · [GitHub Actions checks](https://github.com/fasquelle59-oss/difew-overlay/actions)

Extract the Windows x64 source-edition package and run **DifewOverlay.exe**. Launch **Mode-demo.cmd** to explore it without Hearthstone. For live use, select your local **Power.log** and use **Cartes → Actualiser** or **Importer cards.json** to load card metadata. Card metadata and artwork are absent from this package. The built-in display uses neutral graphics. Optional external sources require user action or configuration. Source-edition data is stored in `%LOCALAPPDATA%\DifewOverlay.Source`.

Install .NET SDK **10.0.405**, PowerShell 7 and Node.js **26.15.1** on Windows x64. From the repository root, run:

```powershell
dotnet build .\src\Vigie.csproj -c Release
pwsh -NoProfile -File .\scripts\Verifier.ps1
pwsh -NoProfile -File .\scripts\Publier.ps1
```

Tests use synthetic logs and boards. They require no game, private credentials, or community account. The OCR test setup downloads hash-verified public files. The standalone release omits the optional OCR runtime.

The source repository hosts contributions and public-source packages. The existing signed IA distribution uses a separate update feed. [Release history and counts](docs/VERSIONS.md) · [Binary update feed](https://github.com/fasquelle59-oss/difew-overlay-updates/releases)

Difew source is MIT licensed. Hearthstone and associated marks belong to their respective owners. Difew is an independent project. [Third-party notices](THIRD-PARTY-NOTICES.md) · [Security](SECURITY.md)
