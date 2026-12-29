[CmdletBinding()]
param([string]$Catalogue, [string]$Journal, [switch]$SansServeur)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$work = Join-Path $root '.local'
$out = Join-Path $root '.verification'
New-Item -ItemType Directory -Force -Path $work, $out | Out-Null
$env:DOTNET_CLI_HOME = $work
$env:NUGET_PACKAGES = Join-Path $work 'nuget'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
& (Join-Path $PSScriptRoot 'PreparerVision.ps1')
dotnet build (Join-Path $root 'src\Vigie.csproj') --nologo -c Release -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$app = Join-Path $root 'src\bin\Release\net10.0-windows\DifewOverlay.exe'
$argsText = '--verify "{0}"' -f $out
if ($Catalogue) { $argsText += ' "{0}"' -f (Resolve-Path -LiteralPath $Catalogue).Path }
$run = Start-Process -FilePath $app -ArgumentList $argsText -WindowStyle Hidden -Wait -PassThru
Get-Content -LiteralPath (Join-Path $out 'verification.txt')
if ($run.ExitCode -ne 0) { exit $run.ExitCode }
if ($Journal) {
    $result = Join-Path $out 'audit-journal.txt'
    $argsText = '--audit-log "{0}" "{1}"' -f (Resolve-Path -LiteralPath $Journal).Path, $result
    $run = Start-Process -FilePath $app -ArgumentList $argsText -WindowStyle Hidden -Wait -PassThru
    Get-Content -LiteralPath $result
    if ($run.ExitCode -ne 0) { exit $run.ExitCode }
}
if (!$SansServeur) {
    $previous = $env:DIFEW_TEST_WINDOWS_EXE
    try {
        $env:DIFEW_TEST_WINDOWS_EXE = $app
        node --test (Join-Path $root 'communautaire\verification.test.mjs')
        exit $LASTEXITCODE
    }
    finally { $env:DIFEW_TEST_WINDOWS_EXE = $previous }
}
