# Compila las pruebas y las pasa. No necesita Minecraft ni internet, y no toca tus mundos.
# Uso: powershell -ExecutionPolicy Bypass -File test.ps1 [nombre de una prueba…]
$ErrorActionPreference = 'Stop'
$exe = Join-Path $env:TEMP 'HardcoreLauncher\pruebas.exe'
& "$PSScriptRoot\build.ps1" -Out $exe -Define TEST -Tests
& $exe $args
exit $LASTEXITCODE
