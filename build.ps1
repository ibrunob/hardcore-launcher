# Compila el launcher con el compilador de C# que ya trae Windows.
# Uso: powershell -ExecutionPolicy Bypass -File build.ps1
param([string]$Out = "$PSScriptRoot\dist\Hardcore Launcher.exe", [string]$Define = "", [switch]$Tests)
$ErrorActionPreference = 'Stop'

# Icono: el corazon de 7x7 dibujado a 256 px
Add-Type -AssemblyName System.Drawing
$heart = '.XX.XX.', 'XooXooX', 'XwoooeX', 'XooooeX', '.XoooX.', '..XoX..', '...X...'
$colors = @{ X = 70, 6, 10; o = 222, 48, 52; w = 255, 200, 200; e = 150, 16, 22 }
$bmp = New-Object Drawing.Bitmap 256, 256
$g = [Drawing.Graphics]::FromImage($bmp)
for ($r = 0; $r -lt 7; $r++) { for ($c = 0; $c -lt 7; $c++) {
    $k = [string]$heart[$r][$c]
    if ($k -ne '.') { $rgb = $colors[$k]; $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb($rgb[0], $rgb[1], $rgb[2]))), 2 + $c * 36, 2 + $r * 36, 36, 36) }
} }
$png = New-Object IO.MemoryStream
$bmp.Save($png, [Drawing.Imaging.ImageFormat]::Png)
$ico = Join-Path $env:TEMP 'hardcore-launcher.ico'
$w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1)
$w.Write([byte[]](0, 0, 0, 0)); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png.Length); $w.Write([uint32]22)
$w.Write($png.ToArray()); $w.Close()

$opts = '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', "/win32icon:$ico", "/win32manifest:$PSScriptRoot\launcher\app.manifest", "/out:$Out",
    '/r:System.Web.Extensions.dll', '/r:System.Security.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:Microsoft.VisualBasic.dll', "/resource:$PSScriptRoot\mods\tabheads.jar,tabheads.jar", "/resource:$PSScriptRoot\mods\replay.jar,replay.jar", "/resource:$PSScriptRoot\mods\sharedlife.jar,sharedlife.jar", "/resource:$PSScriptRoot\mods\speedrun.jar,speedrun.jar", "/resource:$PSScriptRoot\mods\fullbright.jar,fullbright.jar", "/resource:$PSScriptRoot\mods\seedfilter.jar,seedfilter.jar"
if ($Define) { $opts += "/define:$Define" }
$src = Get-ChildItem -Recurse "$PSScriptRoot\launcher" -Filter *.cs | ForEach-Object FullName
if ($Tests) { $opts = @($opts | Where-Object { $_ -ne '/target:winexe' }) + '/target:exe' + '/main:Tests'; $src += "$PSScriptRoot\tests\Tests.cs" }
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" $opts $src
if ($LASTEXITCODE) { throw 'No ha compilado' }
Write-Host "Creado: $Out"
