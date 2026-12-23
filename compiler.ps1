# Compile PlaceNette.exe avec le compilateur deja present dans Windows (rien a installer).
$ErrorActionPreference = 'Stop'
$ici = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$ico = "$ici\src\icone.ico"

if (-not (Test-Path $ico)) {
    # Dessine l'icone : un disque dont une part est liberee.
    Add-Type -AssemblyName System.Drawing
    $b = New-Object Drawing.Bitmap 64, 64
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(24, 38, 48))), 2, 2, 60, 60)
    $g.FillPie((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0, 190, 165))), 2, 2, 60, 60, -90, 120)
    $g.FillEllipse([Drawing.Brushes]::White, 22, 22, 20, 20)
    $g.Dispose()
    $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $png = $m.ToArray()
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
    foreach ($v in 0, 1, 1) { $w.Write([uint16]$v) }
    foreach ($v in 64, 64, 0, 0) { $w.Write([byte]$v) }
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png.Length); $w.Write([uint32]22); $w.Write($png)
    $w.Close()
}

# Version et depot GitHub (pour les mises a jour)
$version = (Get-Content "$ici\version.txt" -TotalCount 1).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'version.txt doit contenir une version comme 1.2.0' }
$depot = $env:GITHUB_REPOSITORY
if (-not $depot -and (Test-Path "$ici\depot.txt")) { $depot = (Get-Content "$ici\depot.txt" -TotalCount 1).Trim() }
$api = ''; $prefixe = ''
if ($depot) {
    if ($depot -notmatch '^[\w.-]+/[\w.-]+$') { throw "Depot GitHub invalide : $depot" }
    $api = "https://api.github.com/repos/$depot/releases/latest"
    $prefixe = "https://github.com/$depot/releases/download/"
}
if ($env:PLACENETTE_TEST_SERVEUR) { $api = "$env:PLACENETTE_TEST_SERVEUR/latest"; $prefixe = "$env:PLACENETTE_TEST_SERVEUR/" }
New-Item -ItemType Directory -Force "$ici\build" | Out-Null
@"
[assembly: System.Reflection.AssemblyVersion("$version.0")]
[assembly: System.Reflection.AssemblyFileVersion("$version.0")]
[assembly: System.Reflection.AssemblyCopyright("$(if ($depot) { "https://github.com/$depot" })")]
namespace PlaceNette
{
    static class Infos { public static readonly string Version = "$version", Api = "$api", Telechargement = "$prefixe"; }
}
"@ | Set-Content "$ici\build\Infos.cs" -Encoding UTF8

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /codepage:65001 "/out:$ici\PlaceNette.exe" `
    "/win32icon:$ico" "/win32manifest:$ici\src\app.manifest" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "$ici\src\Moteur.cs" "$ici\src\Systeme.cs" "$ici\src\Fenetre.cs" "$ici\src\MiseAJour.cs" "$ici\build\Infos.cs"
if ($LASTEXITCODE -ne 0) { throw 'Echec de la compilation' }
Get-Item "$ici\PlaceNette.exe" | Select-Object Name, Length
