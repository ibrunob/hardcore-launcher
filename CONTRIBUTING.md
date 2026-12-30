# Contribuir

Cualquier ayuda vale: avisar de un fallo, proponer una idea o mandar código.

## Avisar de un fallo

Abre un [issue](https://github.com/ibrunob/hardcore-launcher/issues/new/choose). Lo que más ayuda es la versión del launcher (abajo a la derecha), la de Minecraft y el registro: «Registro» → «Copiar». Antes de pegarlo, quita los nombres y direcciones que no quieras que se vean: los issues son públicos.

## Mandar código

1. Si es un cambio grande, cuéntalo antes en un issue.
2. Haz un fork y una rama desde `main`.
3. Compila y pruébalo:

   ```powershell
   powershell -ExecutionPolicy Bypass -File build.ps1
   powershell -ExecutionPolicy Bypass -File test.ps1
   ```

   No hay que instalar nada: usa el compilador de C# que trae Windows. Para tocar los mods hace falta un JDK 25 o posterior y ejecutar `mods\build-mods.ps1`. Los `.jar` recompilados van en el mismo commit que su código.
4. Abre un pull request con qué cambia, por qué y qué has probado.

Para probar sin tocar tus mundos, mira [Pruebas](#pruebas).

## Cómo está escrito

- **C# 5 y .NET Framework 4**, sin paquetes externos. El compilador de Windows no conoce lo posterior: nada de `?.`, `$""`, `nameof` ni `out var`.
- **En español**: la ventana, los comentarios y los commits.
- **Comentarios** cortos, para explicar el porqué y no lo que ya se lee en el código.
- **La ventana**, con el mínimo texto. Todo se tiene que poder hacer con el teclado y verse bien al 100 % y al 150 % de escala.
- **Las versiones de Minecraft**: desde la 1.20.5. Si algo no funciona en todas, se comprueba en `Game.cs` (`HasSkins`, `HasReplays`…) y en las demás se juega sin ello.
- **Sin trampas**: nada que deje a un jugador ver o hacer lo que los demás no pueden.
- **Seguridad**: lo que llega de otro PC o de internet se comprueba antes de usarlo.

## Carpetas

| Carpeta | Qué hay |
| --- | --- |
| `launcher/Core` | Rutas, configuración, descargas e invitaciones |
| `launcher/Minecraft` | El juego, el servidor, las skins y el marcador de muertes |
| `launcher/Network` | Conexión directa, router y las dos puertas por las que pasa el juego |
| `launcher/Party` | La partida entre varios PC: copias del mundo y relevo de host |
| `launcher/UI` | La ventana |
| `tests` | Las pruebas |
| `mods` | Mods propios: repeticiones, cabezas del Tab y vida compartida, que van en el servidor; el cronómetro (`speedrun`) y `fullbright`, que van en el juego de cada uno; y el buscador de semillas (`seedfilter`) |

Los datos de juego van en `%LOCALAPPDATA%\HardcoreLauncher`, fuera de OneDrive a propósito: sincronizar un mundo abierto lo puede estropear.

## Cómo funciona la conexión

Los launchers se conectan directamente entre sí con [dumbpipe](https://github.com/n0-computer/dumbpipe). Si sus redes no lo permiten, pasan por un relé público. Con una IP pública normal, en vez de eso se abre el puerto en el router.

## Cómo se pide entrar

- Solo entran los de la lista de amigos, que es la lista blanca del servidor. El launcher de quien no está lo pide (`knock`) mientras descarga el juego, y espera.
- Quien aloja contesta en su launcher o en el chat del juego, con botones que usan `/trigger` (`ServerHost.AskDoor`).
- Un Minecraft que llegue sin haberlo pedido espera en la puerta (`Proxy.Gate`) si viene por la conexión directa. Con el puerto del router abierto se le echa sin preguntar, para que los robots que buscan servidores no molesten.

## Cómo funciona el relevo

1. Quien aloja copia el mundo cada minuto. Los amigos se traen solo los bloques de 64 KB que han cambiado.
2. Los launchers hablan cada segundo. Si el host calla unos 15 s, los demás se preguntan entre ellos. Si alguno aún lo oye, el corte es de una sola conexión y no se hace nada.
3. El primero que tenga la copia al día enciende el servidor, con preferencia para el dueño de la partida. Los demás van detrás.
4. Minecraft no se cierra. Pasa siempre por un puente local (`Relay`) que le da la orden de traslado y lo deja esperando a que haya servidor. En versiones anteriores a la 26.4 esa orden no se conoce, y el launcher cierra el juego y lo vuelve a abrir.
5. Cada encendido lleva su hora. Si dos PC tienen la partida encendida a la vez, manda la más reciente y el otro se pasa a ella.

Se puede perder lo jugado desde la última copia, como mucho alrededor de un minuto.

## Cómo se prepara el mundo siguiente

- En cuanto hay partida, el launcher enciende un segundo servidor con el próximo mundo (`Spare.cs`), en un solo núcleo y con la prioridad más baja. Crea el terreno que se ve al entrar, se pausa y devuelve la RAM a Windows. Al morir alguien solo hay que pasar a los jugadores.
- Se queda encendido porque lo lento es arrancar el servidor (unos 15 s), no crear el mundo (unos 2 s).
- Solo se enciende si hay memoria de sobra, y se apaga si empieza a faltar. El mundo ya creado queda apuntado en `proximo.json` y sirve para la próxima vez.
- Si alguien muere antes de que esté listo, se termina mientras se ve la repetición. Si no hay memoria para dos servidores, se cierra uno y se abre el otro.
- Cambiar la semilla del próximo mundo tira el que estuviera preparado.

## Si se cae el servidor

- Si algún amigo tiene la copia al día, sigue él (ver [Cómo funciona el relevo](#cómo-funciona-el-relevo)). Si no, el launcher lo vuelve a encender con el mismo mundo (`RiseAgain`), y los demás esperan sin salir del juego.
- A la tercera caída en 15 minutos se deja apagado: algo va mal de verdad.
- Los fallos inesperados del launcher se apuntan en `fallos.log` y no cierran la partida (`Faults`).

## Cómo se guardan los datos

Lo que no se puede perder (la configuración, el historial, las muertes, cuál es el mundo actual) se guarda con `Disk.Save`: el archivo se escribe entero o no se toca, y al lado queda el anterior (`.anterior`) por si el nuevo no se puede leer. No uses `File.WriteAllText` para eso.

## Los mods del juego

- El juego de cada uno se abre con Fabric en todas las versiones, con Sodium y, desde la 26.1, el cronómetro y fullbright (`Game.Launch`).
- Sodium se baja de Modrinth a cada PC (`Game.Sodium`). Su licencia no deja repartirlo, así que no lo incluyas en el repositorio ni en el `.exe`.
- Los mods van en una carpeta cerrada (`Game.LockMods`), donde no se puede añadir nada. La caché de Fabric se borra antes de abrir, para que tampoco se cuele uno por ahí.
- Si el juego se cae al poco de abrirse, se reabre sin Sodium y, si vuelve a caerse, sin ningún mod. Tras dos caídas seguidas, Sodium no se vuelve a intentar hasta que salga otra versión (`sodium-falla.txt`) o hasta que se apague y se encienda «Usar Sodium».

## Cómo funciona el cronómetro

- El tiempo lo cuenta el launcher de quien aloja (`Challenge.cs`) y solo corre con alguien dentro. Cada segundo lo apunta en un marcador que el juego recibe pero no enseña.
- El mod `speedrun` lo lee y lo dibuja. Entre aviso y aviso corre con el reloj de cada PC, corregido poco a poco para que no salte.
- Lo carga Fabric, como a Sodium (ver [Los mods del juego](#los-mods-del-juego)). Sin Fabric no hay cronómetro.

## Cómo funcionan las repeticiones

- Un mod del servidor guarda en memoria los últimos 10 segundos alrededor de cada jugador: criaturas, bloques que cambian, golpes y sonidos. Al morir alguien graba 2 segundos más y lo guarda en disco junto con el trozo de mundo de alrededor.
- Los jugadores no instalan nada. El servidor manda a su Minecraft los mismos mensajes que mandaría si aquello estuviera pasando.
- Se guardan las 100 últimas en la carpeta `repeticiones` del servidor, que no se borra al cambiar de mundo.

## Pruebas

`test.ps1` pasa en unos segundos las de `tests/Tests.cs`, sin Minecraft ni internet. GitHub también las pasa en cada pull request, y `release.ps1` no publica si falla alguna. Si arreglas un fallo, añade una que lo pille.

Para comprobar las cinco salidas del filtro y el rechazo de una aldea sin herrero, usa un JDK 25 o posterior y las librerías de Minecraft 26.4.1 que prepara `mods\build-mods.ps1`. Desde la raíz del proyecto ejecuta

```powershell
$cp = "mods\seedfilter.jar;$env:TEMP\hcl-mods-26.4.1\lib\*"
$out = "$env:TEMP\hcl-mods-26.4.1\tests"
javac --release 25 -proc:none -encoding UTF-8 -cp $cp -d $out tests\SeedFilterTest.java
java -Xmx512M -cp "$out;$cp" hcl.seedfilter.SeedFilterTest
```

### Probar el launcher con Minecraft

`build.ps1 -Define TEST -Out prueba.exe` compila una versión que guarda todo en la carpeta de `HCL_HOME`, así que se pueden abrir varias a la vez en el mismo PC. Se maneja escribiendo órdenes en `cmd.txt` dentro de esa carpeta: las que empiezan por `@` son del launcher (`@stop`, `@cut`, `@free 500` para fingir que falta memoria, `@snap captura.png`; ver `MainForm.Test.cs`) y el resto van a la consola del servidor. Con `HCL_HIDDEN=1` la ventana queda fuera de la pantalla, y con `HCL_NOGAME=1` no se abre el juego. `HCL_HOME` tiene que ser una ruta corta: Windows no pasa de 260 letras.

## Publicar una versión

Solo quien mantiene el repositorio: subir el número de `AssemblyVersion` en `launcher/Program.cs`, hacer commit y ejecutar `release.ps1 -Notes "Qué cambia"`.

## Licencia

El proyecto es [MIT](LICENSE). Lo que aportes se publica con la misma licencia. No incluyas código ni recursos de Minecraft ni de otros proyectos con una licencia incompatible.
