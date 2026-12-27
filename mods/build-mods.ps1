# Recompila los mods del servidor (tabheads.jar, replay.jar y sharedlife.jar), los del juego (speedrun.jar y fullbright.jar) y el buscador de semillas (seedfilter.jar). Solo hace falta si se cambian; necesita un JDK 25 o posterior.
# replay y seedfilter usan clases de Minecraft: compilan contra la versión indicada. sharedlife, speedrun y fullbright, contra la más antigua en la que funcionan.
param([string]$Minecraft = '26.4.1')
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$web = New-Object Net.WebClient
$web.Headers['User-Agent'] = 'HardcoreLauncher/1.0'
function Get-File($url, $name) { if (-not (Test-Path "$lib\$name")) { $web.DownloadFile($url, "$lib\$name") } }
function Expand-Jars($jar, $prefix) {
    $z = [IO.Compression.ZipFile]::OpenRead($jar)
    foreach ($e in $z.Entries) { if ($e.FullName -like "$prefix*.jar") { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$lib\$($e.Name)", $true) } }
    $z.Dispose()
}
# Deja en $lib las librerías de esa versión de Minecraft, que solo se descargan la primera vez.
function Use-Minecraft($version) {
    $script:tmp = Join-Path $env:TEMP "hcl-mods-$version"
    $script:lib = "$tmp\lib"
    if ((Test-Path "$tmp\listo") -and (Test-Path "$lib\server-*.jar")) { return }
    New-Item -ItemType Directory -Force $lib | Out-Null
    $v = ($web.DownloadString('https://piston-meta.mojang.com/mc/game/version_manifest_v2.json') | ConvertFrom-Json).versions | Where-Object id -eq $version
    $web.DownloadFile(($web.DownloadString($v.url) | ConvertFrom-Json).downloads.server.url, "$tmp\server.jar")
    Expand-Jars "$tmp\server.jar" 'META-INF/'
    $q = "https://api.modrinth.com/v2/project/fabric-api/version?loaders=%5B%22fabric%22%5D&game_versions=%5B%22$version%22%5D"
    $web.DownloadFile(($web.DownloadString($q) | ConvertFrom-Json)[0].files[0].url, "$tmp\fabric-api.jar")
    Expand-Jars "$tmp\fabric-api.jar" 'META-INF/jars/'
    Get-File 'https://maven.fabricmc.net/net/fabricmc/fabric-loader/0.20.1/fabric-loader-0.20.1.jar' 'fabric-loader.jar'
    Get-File 'https://maven.fabricmc.net/net/fabricmc/sponge-mixin/0.17.5+mixin.0.8.7/sponge-mixin-0.17.5+mixin.0.8.7.jar' 'mixin.jar'
    Get-File 'https://repo1.maven.org/maven2/io/github/llamalad7/mixinextras-common/0.5.0/mixinextras-common-0.5.0.jar' 'mixinextras.jar'
    New-Item -ItemType File -Force "$tmp\listo" | Out-Null
}
# El del jugador necesita además las clases del propio juego, que van aparte para que los del servidor no las vean.
function Use-Client($version) {
    if (Test-Path "$tmp\client.jar") { return }
    $v = ($web.DownloadString('https://piston-meta.mojang.com/mc/game/version_manifest_v2.json') | ConvertFrom-Json).versions | Where-Object id -eq $version
    $web.DownloadFile(($web.DownloadString($v.url) | ConvertFrom-Json).downloads.client.url, "$tmp\client.jar.tmp")
    Move-Item "$tmp\client.jar.tmp" "$tmp\client.jar"
}
$jar = (Get-ChildItem 'C:\Program Files\Java\*\bin\jar.exe' | Sort-Object { [int]($_.FullName -replace '.*jdk-(\d+).*', '$1' -replace '\D.*', '0') } | Select-Object -Last 1).FullName
foreach ($mod in 'tabheads', 'replay', 'sharedlife', 'speedrun', 'fullbright', 'seedfilter') {
    $version = if ($mod -in 'sharedlife', 'speedrun', 'fullbright') { '26.1' } else { $Minecraft }
    Use-Minecraft $version
    $cp = "$lib\*"
    if ($mod -in 'speedrun', 'fullbright') { Use-Client $version; $cp = "$tmp\client.jar;$cp" }
    $out = "$tmp\$mod"
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    New-Item -ItemType Directory $out | Out-Null
    $src = Get-ChildItem -Recurse "$PSScriptRoot\$mod" -Filter *.java | ForEach-Object FullName
    & (Join-Path (Split-Path $jar) 'javac.exe') --release 25 -proc:none -nowarn -encoding UTF-8 -cp $cp -d $out $src
    if ($LASTEXITCODE) { throw "No ha compilado $mod" }
    Get-Item "$PSScriptRoot\$mod\*.json" -ErrorAction SilentlyContinue | Copy-Item -Destination $out
    & $jar --create --file "$PSScriptRoot\$mod.jar" --no-manifest -C $out .
    if ($LASTEXITCODE) { throw "No se ha creado $mod.jar" }
}
