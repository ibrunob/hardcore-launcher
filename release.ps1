# Publica en GitHub la versión que pone en launcher\Program.cs. Los launchers de los jugadores la ofrecen al abrirse.
# Uso: sube el número en AssemblyVersion, haz commit y ejecuta:
#   powershell -ExecutionPolicy Bypass -File release.ps1 -Notes "Qué cambia"
param([Parameter(Mandatory = $true)][string]$Notes)
$ErrorActionPreference = 'Stop'
$repo = 'ibrunob/hardcore-launcher'
Set-Location $PSScriptRoot
if (git status --porcelain) { throw 'Hay cambios sin guardar en git.' }
# Lo que se publica llega solo a todos los jugadores: si falla una prueba, no sale.
& "$PSScriptRoot\test.ps1"
if ($LASTEXITCODE) { throw 'Hay pruebas que fallan.' }
$exe = Join-Path $env:TEMP 'HardcoreLauncher\Hardcore Launcher.exe'
& "$PSScriptRoot\build.ps1" -Out $exe
# La etiqueta sale del propio .exe: si no coincidieran, los launchers ofrecerían la misma versión una y otra vez.
$version = [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$asset = Join-Path (Split-Path $exe) 'HardcoreLauncher.exe' # Updater.Asset
Copy-Item $exe $asset -Force
$text = Join-Path (Split-Path $exe) 'notas.md'
[IO.File]::WriteAllText($text, $Notes)
git push origin main
if ($LASTEXITCODE) { throw 'No se ha podido subir el código.' }
gh release create "v$version" $asset --repo $repo --target (git rev-parse HEAD) --title "Hardcore Launcher $version" --notes-file $text
if ($LASTEXITCODE) { throw 'No se ha podido publicar.' }
