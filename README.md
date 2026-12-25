# Hardcore Launcher

Launcher para Windows con el que varios amigos intentan pasarse Minecraft en hardcore. Uno aloja la partida desde su PC, los demás entran con el mismo launcher y, cuando alguien muere, empieza un mundo nuevo para todos sin salir del juego.

- **Sin instalar nada:** descarga Minecraft y Java de los servidores de Mojang. Los jugadores usan el juego normal, sin mods.
- **Sin abrir puertos:** los launchers se conectan directamente entre sí con [dumbpipe](https://github.com/n0-computer/dumbpipe). Si sus redes no lo permiten, pasan por un relé público.
- **Relevo de host:** los amigos guardan una copia del mundo. Si quien aloja se cae, la partida sigue en otro PC.
- **Se actualiza solo:** al abrirse mira si hay una release nueva en este repositorio y ofrece instalarla.
- **Sin resource packs:** el juego se abre sin poder cargar ni añadir ninguno, para que nadie use uno de rayos X.
- **En el juego:** `/skin nombre` cambia la skin y `/muertes` vuelve a poner las muertes. Hay marcador de muertes, y vidas y cabezas en el Tab.

## Compilar

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1          # dist\Hardcore Launcher.exe
powershell -ExecutionPolicy Bypass -File mods\build-mods.ps1 # solo si cambian los mods; necesita un JDK 25 o posterior
```

El launcher usa el compilador de C# que trae Windows (C# 5, .NET Framework 4), así que no hace falta instalar nada.

Para publicar una versión: subir el número de `AssemblyVersion` en `launcher/Program.cs`, hacer commit y ejecutar `release.ps1 -Notes "Qué cambia"`.

## Carpetas

| Carpeta | Qué hay |
| --- | --- |
| `launcher/Core` | Rutas, configuración, descargas e invitaciones |
| `launcher/Minecraft` | El juego, el servidor, las skins y el marcador de muertes |
| `launcher/Network` | Conexión directa, router y las dos puertas por las que pasa el juego |
| `launcher/Party` | La partida entre varios PC: copias del mundo y relevo de host |
| `launcher/UI` | La ventana |
| `mods` | Mods propios del servidor: repeticiones y cabezas del Tab |

Los datos de juego van en `%LOCALAPPDATA%\HardcoreLauncher`, fuera de OneDrive a propósito: sincronizar un mundo abierto lo puede estropear.

## Cómo funciona el relevo

1. Quien aloja copia el mundo cada minuto. Los amigos se traen solo los bloques de 64 KB que han cambiado.
2. Los launchers hablan cada segundo. Si el host calla unos 15 s, los demás se preguntan entre ellos. Si alguno aún lo oye, el corte es de una sola conexión y no se hace nada.
3. El primero que tenga la copia al día enciende el servidor, con preferencia para el dueño de la partida. Los demás van detrás.
4. Minecraft no se cierra. Pasa siempre por un puente local (`Relay`) que le da la orden de traslado y lo deja esperando a que haya servidor.
5. Cada encendido lleva su hora. Si dos PC tienen la partida encendida a la vez, manda la más reciente y el otro se pasa a ella.

Se puede perder lo jugado desde la última copia, como mucho alrededor de un minuto.

## Pruebas

`build.ps1 -Define TEST -Out prueba.exe` compila una versión que guarda todo en la carpeta de `HCL_HOME`, así que se pueden abrir varias a la vez en el mismo PC. Se maneja escribiendo órdenes en `cmd.txt` dentro de esa carpeta: las que empiezan por `@` son del launcher (`@stop`, `@cut`, `@snap captura.png`; ver `MainForm.Test.cs`) y el resto van a la consola del servidor.
