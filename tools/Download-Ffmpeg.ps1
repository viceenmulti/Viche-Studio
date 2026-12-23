param(
    [Parameter(Mandatory = $true)]
    [string]$Destination
)

$ErrorActionPreference = "Stop"
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("VicheStudio-FFmpeg-" + [guid]::NewGuid())
$archive = Join-Path $tempRoot "ffmpeg.zip"
$extract = Join-Path $tempRoot "extract"

# Stable 9.1 LGPL static asset. The -9.1 suffix is part of the real asset name.
$downloadUrls = @(
    "https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/latest/ffmpeg-n9.1-latest-win64-lgpl-9.1.zip",
    "https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-lgpl.zip"
)

try {
    New-Item -ItemType Directory -Force -Path $tempRoot, $extract, $Destination | Out-Null

    $downloaded = $false
    foreach ($url in $downloadUrls) {
        try {
            Write-Host "Descargando FFmpeg LGPL desde: $url"
            Invoke-WebRequest -Uri $url -OutFile $archive -UseBasicParsing
            if ((Get-Item $archive).Length -lt 10MB) {
                throw "El archivo descargado es demasiado pequeño; probablemente sea una página de error."
            }
            $downloaded = $true
            break
        }
        catch {
            Write-Warning "No se pudo descargar esta variante: $($_.Exception.Message)"
            Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
        }
    }

    if (-not $downloaded) {
        throw "No se pudo descargar ninguna variante de FFmpeg. Revisá la conexión o el acceso a GitHub."
    }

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
catch {
    Write-Error "Error preparando FFmpeg: $($_.Exception.Message)"
    exit 1
}
finally {
    if (Test-Path $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force
    }
}
