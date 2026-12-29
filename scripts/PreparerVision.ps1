[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$cache = Join-Path $root '.local\ocr'
$target = Join-Path $cache 'vision'
$native = Join-Path $target 'x64'
$lang = Join-Path $target 'tessdata'
New-Item -ItemType Directory -Force -Path $cache,$native,$lang | Out-Null
$revision = '87416418657359cb625c412a48b6e1d6d41c29bd'

function Get-VerifiedFile($name, $url, $hash) {
    $path = Join-Path $cache $name
    if (!(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hash) {
        $temp = "$path.download"
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $temp -TimeoutSec 30
        if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $hash) { throw "Empreinte invalide pour $name." }
        Move-Item -LiteralPath $temp -Destination $path -Force
    }
    return $path
}

$package = Get-VerifiedFile 'tesseract.5.2.0.nupkg' 'https://api.nuget.org/v3-flatcontainer/tesseract/5.2.0/tesseract.5.2.0.nupkg' '202D82FC7C7D8384DF7DA57206D5E1F456CCDABD648C46E67CDFAA3A911D4795'
$base = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/$revision"
$fra = Get-VerifiedFile 'fra.traineddata' "$base/fra.traineddata" 'CED037562E8C80C13122DECE28DD477D399AF80911A28791A66A63AC1E3445CA'
$eng = Get-VerifiedFile 'eng.traineddata' "$base/eng.traineddata" '7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2'
$license = Get-VerifiedFile 'LICENSE' "$base/LICENSE" 'CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30'
$leptonica = Get-VerifiedFile 'Leptonica-LICENSE.txt' 'https://raw.githubusercontent.com/DanBloomberg/leptonica/1.82.0/leptonica-license.txt' '87829ABB5BBB00B55A107365DA89E9A33F86C4250169E5A1E5588505BE7D5806'
Copy-Item -LiteralPath $fra,$eng -Destination $lang
Copy-Item -LiteralPath $license -Destination (Join-Path $target 'Tesseract-Apache-2.0.txt')
Copy-Item -LiteralPath $leptonica -Destination $target
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($package)
try {
    foreach ($dll in @('tesseract50.dll','leptonica-1.82.0.dll')) {
        $entry = $archive.GetEntry("x64/$dll")
        if (!$entry) { throw "Bibliothèque OCR absente : $dll" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $native $dll),$true)
    }
} finally { $archive.Dispose() }
