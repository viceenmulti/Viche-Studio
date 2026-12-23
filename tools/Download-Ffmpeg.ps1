param(
    [Parameter(Mandatory = $true)]
    [string]$Destination
)

$ErrorActionPreference = "Stop"

# FFmpeg 9.1 LGPL static build for Windows x64.
# LGPL is selected to avoid bundling GPL-only components.
$downloadUrl = "https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/latest/ffmpeg-n9.1-latest-win64-lgpl.zip"
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("VicheStudio-FFmpeg-" + [guid]::NewGuid())
$archive = Join-Path $tempRoot "ffmpeg.zip"
$extract = Join-Path $tempRoot "extract"

try {
    New-Item -ItemType Directory -Force -Path $tempRoot, $extract, $Destination | Out-Null
    Write-Host "Descargando FFmpeg LGPL para Windows x64..."
    Invoke-WebRequest -Uri $downloadUrl -OutFile $archive
    Write-Host "Extrayendo FFmpeg..."
    Expand-Archive -LiteralPath $archive -DestinationPath $extract -Force

    $ffmpeg = Get-ChildItem -Path $extract -Filter "ffmpeg.exe" -File -Recurse | Select-Object -First 1
    if (-not $ffmpeg) {
        throw "El paquete descargado no contiene ffmpeg.exe."
    }

    Copy-Item -LiteralPath $ffmpeg.FullName -Destination (Join-Path $Destination "ffmpeg.exe") -Force

    $ffprobe = Get-ChildItem -Path $extract -Filter "ffprobe.exe" -File -Recurse | Select-Object -First 1
    if ($ffprobe) {
        Copy-Item -LiteralPath $ffprobe.FullName -Destination (Join-Path $Destination "ffprobe.exe") -Force
    }

    $licenseFiles = Get-ChildItem -Path $extract -File -Recurse |
        Where-Object { $_.Name -match '^(LICENSE|COPYING|README|.*\.txt)$' }
    foreach ($file in $licenseFiles) {
        $target = Join-Path $Destination $file.Name
        if (-not (Test-Path $target)) {
            Copy-Item -LiteralPath $file.FullName -Destination $target
        }
    }

    Write-Host "FFmpeg integrado correctamente en: $Destination"
}
finally {
    if (Test-Path $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force
    }
}
