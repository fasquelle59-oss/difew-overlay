#requires -Version 7.0
[CmdletBinding()]
param([string]$DossierPublication)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$output = if ($DossierPublication) { [IO.Path]::GetFullPath($DossierPublication) } else { Join-Path $root 'publication' }
$work = Join-Path $root '.local'
$stage = Join-Path $work "paquet-$([Guid]::NewGuid().ToString('N'))"
$bundle = Join-Path $stage 'DifewOverlay-win-x64'
New-Item -ItemType Directory -Force -Path $bundle, $output | Out-Null
$env:DOTNET_CLI_HOME = $work
$env:NUGET_PACKAGES = Join-Path $work 'nuget'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
Push-Location $root
try {
    dotnet publish src/Vigie.csproj --nologo -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeVision=false `
        -p:DebugType=none -p:ContinuousIntegrationBuild=true "-p:PathMap=$root=/_/" -o $bundle
    if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation Windows x64.' }

    foreach ($name in @('LICENSE','THIRD-PARTY-NOTICES.md','README.md','README.en.md','LIMITATIONS.md','CHANGELOG.md','CONTRIBUTING.md','SECURITY.md','ROADMAP.md')) {
        Copy-Item -LiteralPath (Join-Path $root $name) -Destination $bundle
    }
    Copy-Item -LiteralPath (Join-Path $root 'docs') -Destination $bundle -Recurse
    foreach ($name in @('Mode-demo.cmd','Macro.cmd')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $bundle
    }
    $licenses = New-Item -Type Directory -Path (Join-Path $bundle 'Licences')
    $assets = Get-Content src/obj/project.assets.json -Raw | ConvertFrom-Json
    $downloads = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
    foreach ($id in @('Microsoft.NETCore.App.Runtime.win-x64', 'Microsoft.WindowsDesktop.App.Runtime.win-x64')) {
        $pin = $downloads | Where-Object name -eq $id
        if (!$pin) { throw "Runtime absent du verrou SDK : $id" }
        $version = [regex]::Match($pin.version, '[0-9]+\.[0-9]+\.[0-9]+').Value
        $location = Join-Path $env:NUGET_PACKAGES "$($id.ToLowerInvariant())/$version"
        $notices = @(Get-ChildItem -LiteralPath $location -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)')
        if ($notices.Count -eq 0) { throw "Notices du runtime introuvables : $id" }
        foreach ($notice in $notices) { Copy-Item $notice.FullName (Join-Path $licenses.FullName "$id-$($notice.Name)") }
    }

    $zip = Join-Path $output 'DifewOverlay-source-win-x64-0.62.31-oss.1.zip'
    $archive = [IO.Compression.ZipArchive]::new([IO.File]::Create($zip), [IO.Compression.ZipArchiveMode]::Create)
    try {
        $names = [string[]]@(Get-ChildItem $bundle -Recurse -File | Select-Object -ExpandProperty FullName)
        [Array]::Sort($names,[StringComparer]::Ordinal)
        foreach ($file in $names) {
            $name = [IO.Path]::GetRelativePath($bundle,$file).Replace('\','/')
            $entry = $archive.CreateEntry("DifewOverlay-win-x64/$name", [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $input = [IO.File]::OpenRead($file)
            try {
                $destination = $entry.Open()
                try { $input.CopyTo($destination) } finally { $destination.Dispose() }
            } finally { $input.Dispose() }
        }
    } finally { $archive.Dispose() }
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($zip))" | Set-Content (Join-Path $output 'SHA256.txt') -Encoding ascii
    $smoke = Join-Path $stage 'verification'
    Expand-Archive -LiteralPath $zip -DestinationPath $smoke
    $report = Join-Path $smoke 'resultats'
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $stage 'dotnet'
    $exe = Join-Path $smoke 'DifewOverlay-win-x64/DifewOverlay.exe'
    $run = Start-Process -FilePath $exe -ArgumentList ('--verify-no-ocr "{0}"' -f $report) -WindowStyle Hidden -Wait -PassThru
    if ($run.ExitCode -ne 0) {
        Get-Content (Join-Path $report 'verification.txt')
        throw "Échec des tests du ZIP ($($run.ExitCode))."
    }
    Write-Output $zip
} finally { Pop-Location }


