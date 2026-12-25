# Hardcore Launcher

Launcher para Windows con el que varios amigos intentan pasarse Minecraft en hardcore. Uno aloja la partida desde su PC, los demás entran con el mismo launcher y, cuando alguien muere, empieza un mundo nuevo para todos sin salir del juego.

<p>
  <img src="docs/captura-alojar.png" width="49%" alt="El launcher de quien aloja: intento 4, servidor encendido con tres jugadores dentro, la lista de quién puede entrar con las muertes de cada uno y los botones para invitar a los amigos">
  <img src="docs/captura-unirse.png" width="49%" alt="El launcher de quien se une a un amigo: la dirección ya puesta, un botón para copiar tu nombre y el interruptor para seguir jugando si se cae el host">
</p>
<p>
  <img src="docs/captura-historial.png" width="49%" alt="El historial: cada intento con los objetivos cumplidos, el tiempo jugado, quién murió y de qué, y el récord marcado con una copa">
  <img src="docs/captura-superado.png" width="49%" alt="Un reto superado: el rótulo SUPERADO con el tiempo total y una bandera verde en el paisaje">
</p>

- **Sin instalar nada:** descarga Minecraft y Java de los servidores de Mojang. Los jugadores usan el juego normal, sin mods.
- **Sin abrir puertos:** los launchers se conectan directamente entre sí con [dumbpipe](https://github.com/n0-computer/dumbpipe). Si sus redes no lo permiten, pasan por un relé público.
- **Relevo de host:** los amigos guardan una copia del mundo. Si quien aloja se cae, la partida sigue en otro PC.
- **Se actualiza solo:** al abrirse mira si hay una release nueva en este repositorio y ofrece instalarla.
- **Con la versión que queráis:** la última o cualquiera desde la 1.20.5. La elige quien aloja en «Versión», dentro de «Este mundo», y los demás abren la misma. `/skin` funciona desde la 1.21.6, las cabezas del Tab desde la 26.1 y las repeticiones desde la 26.4.
- **Repeticiones de las muertes:** cuando alguien muere, todos ven cómo ha sido mientras se crea el mundo nuevo. [Cómo funcionan](#repeticiones-de-las-muertes).
- **Historial de intentos:** cuánto durasteis, hasta dónde llegasteis, quién murió y de qué, y vuestro récord. Se puede reiniciar todo a cero.
- **Cronómetro y objetivos:** arriba de la pantalla salen el tiempo del intento y lo siguiente que hay que hacer, del hierro al dragón. Al matarlo, el reto queda superado.
- **Reglas opcionales:** varias vidas para el equipo, vida compartida entre todos (desde la 26.1) y semilla elegida. [Cómo funcionan](#reglas-del-mundo).
- **Sin resource packs:** el juego se abre sin poder cargar ni añadir ninguno, para que nadie use uno de rayos X.
- **En el juego:** `/skin nombre` cambia la skin y `/muertes` vuelve a poner las muertes. Hay marcador de muertes, y vidas y cabezas en el Tab.

## Repeticiones de las muertes

Sirven para ver qué ha pasado cuando se acaba un intento, aunque estuvieras en la otra punta del mapa. Hace falta Minecraft 26.4 o posterior.

**Al morir alguien**, si está activado «Mundo nuevo si muere alguien», la repetición se pone sola a todos los que estén dentro. Primero se ve desde fuera, con la cámara detrás de la víctima. Si el mundo nuevo aún no está listo, se repite por sus ojos y sigue alternando hasta que lo esté.

**Más tarde**, `/muertes` enseña en el chat la lista de las guardadas, con un botón «Ver» en cada una. Se ven las dos tomas, desde fuera y por los ojos de la víctima, y para salir antes basta con agacharse. Solo cambia la pantalla de quien la mira: su personaje se queda donde estaba y no recibe daño. Para que no sirva de escapatoria, no deja empezar con monstruos cerca, en el aire o si te han hecho daño en los últimos 10 segundos.

**Cómo funciona:**

- Un mod del servidor guarda en memoria los últimos 10 segundos alrededor de cada jugador: criaturas, bloques que cambian, golpes y sonidos. Al morir alguien graba 2 segundos más y lo guarda en disco junto con el trozo de mundo de alrededor.
- Los jugadores no instalan nada. El servidor manda a su Minecraft los mismos mensajes que mandaría si aquello estuviera pasando.
- Se guardan las 100 últimas en la carpeta `repeticiones` del servidor, que no se borra al cambiar de mundo.

**Límites:**

- Cada repetición solo se puede ver con la misma versión exacta de Minecraft con la que se grabó. Las demás siguen en la lista, pero sin botón.
- De momento no viajan con el relevo de host: cada PC tiene las de las muertes que ocurrieron mientras llevaba la partida.

## Reglas del mundo

Se eligen al empezar otro mundo y valen también para los siguientes.

- **Vidas del equipo:** de 1 a 5. Mientras queden, quien muere pulsa «Observar mundo» y vuelve a la partida. Con la última se acaba el intento.
- **Vida compartida:** todos tenéis la misma barra. Los golpes y las curas de uno los notan los demás. Si llega a cero muere solo quien recibió el golpe y, si quedan vidas, el resto sigue con la barra llena.
- **Semilla:** vacía es al azar. Si se pone una, se repite en cada intento.

El tiempo solo cuenta con alguien dentro. El historial viaja con la copia del mundo, así que no se pierde si la partida cambia de PC.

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
4. Minecraft no se cierra. Pasa siempre por un puente local (`Relay`) que le da la orden de traslado y lo deja esperando a que haya servidor. En versiones anteriores a la 26.4 esa orden no se conoce, y el launcher cierra el juego y lo vuelve a abrir.
5. Cada encendido lleva su hora. Si dos PC tienen la partida encendida a la vez, manda la más reciente y el otro se pasa a ella.

Se puede perder lo jugado desde la última copia, como mucho alrededor de un minuto.

## Pruebas

`build.ps1 -Define TEST -Out prueba.exe` compila una versión que guarda todo en la carpeta de `HCL_HOME`, así que se pueden abrir varias a la vez en el mismo PC. Se maneja escribiendo órdenes en `cmd.txt` dentro de esa carpeta: las que empiezan por `@` son del launcher (`@stop`, `@cut`, `@snap captura.png`; ver `MainForm.Test.cs`) y el resto van a la consola del servidor.
