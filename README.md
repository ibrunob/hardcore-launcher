# Hardcore Launcher

Un programa para Windows con el que tú y tus amigos jugáis a Minecraft en modo hardcore. Uno abre la partida desde su PC, los demás entran con el mismo programa y, cuando alguien muere, empieza un mundo nuevo para todos sin salir del juego.

**[Descargar](https://github.com/ibrunob/hardcore-launcher/releases/latest)** · [Guía de uso](#guía-de-uso) · [Si algo falla](#si-algo-falla) · [Contribuir](CONTRIBUTING.md)

Está inspirado en las series de Minecraft hardcore de **Peereira** y **Agustin51**.

<p>
  <img src="docs/captura-alojar.png" width="49%" alt="Ventana de quien aloja la partida, con la lista de amigos que pueden entrar y los botones para invitarlos">
  <img src="docs/captura-unirse.png" width="49%" alt="Ventana de quien se une a un amigo, con la dirección ya puesta y su nombre">
</p>
<p>
  <img src="docs/captura-historial.png" width="49%" alt="El historial de intentos, con el tiempo jugado, quién murió y el récord">
  <img src="docs/captura-superado.png" width="49%" alt="La pantalla de un reto superado, con el tiempo total">
</p>

## Lo que tienes que saber

- **No hay que instalar nada más.** El launcher descarga Minecraft y Java por ti. Tampoco tus amigos: cada launcher abre su propio Minecraft, ya listo.
- **No hace falta tocar el router.** Los launchers se buscan solos entre ellos.
- **Si quien aloja se cae, la partida sigue.** Los amigos guardan una copia del mundo y otro puede continuar.
- **Se actualiza solo.** Si hay una versión nueva, el launcher te avisa con un botón para actualizar.
- **Con Sodium.** El juego lleva ya puesto este mod de rendimiento, en todas las versiones. Si en algún PC no funciona, se abre sin él. Se puede apagar abajo, en **«Usar Sodium»**.
- **Con Fullbright.** Ilumina las cuevas, la noche y el Nether/End (desde la 26.1). En el juego se activa y desactiva con la tecla `G` (se puede cambiar en Controles), y abajo en el launcher con **«Fullbright»**.
- **Sin trampas.** No se pueden usar paquetes de texturas (resource packs), ni añadir otros mods, así nadie puede usar uno de rayos X.
- **Elige la versión.** Podéis jugar en la última o en cualquiera desde la 1.20.5. La elige quien aloja, y todos usan la misma.

## Guía de uso

### 1. Antes de empezar

1. Descarga la última versión del launcher [desde aquí](https://github.com/ibrunob/hardcore-launcher/releases/latest): es el archivo `HardcoreLauncher.exe`.
2. Ábrelo. Si Windows dice que ha protegido tu PC, mira [Si algo falla](#si-algo-falla).
3. Elige si vas a alojar o a unirte, pulsa **«Empezar»** y escribe el mismo nombre de Minecraft que usas siempre (de 3 a 16 letras, números o guiones bajos, sin espacios).

La primera vez que lo abres te enseña estos mismos pasos, y puedes volver a verlos en **«Primeros pasos»**, abajo a la izquierda.

<p>
  <img src="docs/captura-guia-alojar.png" width="49%" alt="Los cuatro pasos para alojar una partida, con el botón de cada uno al lado">
  <img src="docs/captura-guia-unirse.png" width="49%" alt="Los cuatro pasos para unirse a la partida de un amigo">
</p>

Solo hace falta que **una persona** aloje la partida. Los demás se unen.

### 2. Si vas a alojar la partida

1. Elige la pestaña **«Alojar partida»**.
2. Pulsa el botón grande **JUGAR**.
   - La primera vez te pedirá aceptar el contrato de Minecraft. Pulsa **«Lo acepto»**.
   - Si Windows pregunta por el firewall, dale permiso para que tus amigos puedan entrar.
   - El launcher descargará el juego la primera vez y luego abrirá Minecraft.
3. Mándales el launcher a tus amigos. Tienes dos opciones:
   - **«Crear launcher para amigos»**: prepara un archivo .zip con tu dirección ya incluida. Se abre la carpeta donde está; mándaselo a tus amigos.
   - **«Copiar mi dirección»**: copia tu dirección para pegarla en el chat, si tus amigos ya tienen el launcher.
4. Cuando un amigo pulse JUGAR, te saldrá **«… quiere entrar»** en el launcher y en el chat del juego (tecla `T`). Pulsa **«Dejar entrar»**. Solo hace falta la primera vez.

<img src="docs/captura-quiere-entrar.png" width="60%" alt="El aviso de que un amigo quiere entrar, con los botones No y Dejar entrar">

Solo entran los de tu lista. Si lo prefieres, en **«Añade a tus amigos»** puedes escribir antes sus nombres de Minecraft, uno o varios separados por comas.

> **Importante:** no cierres el launcher mientras jugáis. Puedes minimizarlo. Si lo cierras, se apaga la partida para todos.

### 3. Si te unes a la partida de un amigo

1. Abre el launcher que te ha pasado tu amigo (el .zip). La dirección de la partida ya viene puesta.
   - Si ya tenías el launcher, abre la pestaña **«Unirme a un amigo»** y pega la dirección en la casilla (o pulsa **«Pegar»**).
2. Pon tu nombre de Minecraft y pulsa **JUGAR**. La primera vez, el launcher descargará el juego.
3. A tu amigo le saldrá un aviso para dejarte entrar. En cuanto lo acepte, se abre Minecraft.

La primera vez que entres te preguntará si quieres guardar una copia del mundo para **seguir jugando si tu amigo se cae**. Si dices que sí, la partida podrá continuar en tu PC si el anfitrión desaparece.

### 4. Ya dentro del juego

<img src="docs/captura-cronometro.png" width="60%" alt="El cronómetro en la esquina superior izquierda del juego, con el tiempo en el que se llegó al Nether debajo">

- Arriba a la izquierda verás el **cronómetro** del intento, el mismo para todos (desde la 26.1). Al cumplir un objetivo, como llegar al Nether, sale debajo con su tiempo. Cuando matéis al dragón se para y el reto queda **superado**.
- El **siguiente objetivo** está en el launcher, debajo del número de intento.
- Si alguien muere y está activado **«Mundo nuevo si muere alguien»**, a todos les aparece automáticamente un mundo nuevo, sin cerrar Minecraft. Se va preparando mientras jugáis, así que se entra en cuanto acaba la repetición. Si el PC de quien aloja va justo de memoria, puede tardar unos segundos más.
- En el chat puedes escribir:
  - `/skin nombre` para cambiar tu skin (desde la 1.21.6).
  - `/muertes` para ver las muertes y las repeticiones guardadas.
- En el marcador y en la lista de jugadores (Tab) verás las muertes, las vidas y las cabezas de cada uno.

### 5. Moverte por el launcher

Arriba están **Partida**, **Historial**, **Registro** (lo que va diciendo el servidor) y **Ayuda**, que abre esta página.

| Tecla | Qué hace |
| --- | --- |
| `F1` | Ayuda |
| `Ctrl+1`, `Ctrl+2`, `Ctrl+3` | Partida, Historial y Registro |
| `Ctrl+F` | Buscar en Historial o filtrar el Registro, sin distinguir mayúsculas ni tildes |
| `Ctrl+C` | Copiar el intento seleccionado en el Historial |
| `Esc` | Limpiar la búsqueda o volver a Partida |

En **Registro**, desactiva **Seguir en directo** para leer y filtrar los mensajes sin que se muevan. Al reactivarlo verás los mensajes recientes que llegaron durante la pausa. **Copiar** incluye solo los mensajes que pasan el filtro.

## Si algo falla

- **Windows dice que protegió el PC:** sale porque el programa no está firmado. Pulsa «Más información» y «Ejecutar de todas formas». Todo el código está aquí, por si quieres revisarlo o [compilarlo tú](CONTRIBUTING.md#mandar-código).
- **No consigues entrar en la partida de tu amigo:** tiene que tenerla encendida (JUGAR), haberte dejado entrar y haber aceptado el aviso del firewall. Si pulsó «No» sin querer, que escriba tu nombre en «Añade a tus amigos». Comprueba también que la dirección es la suya.
- **No deja cambiar la versión ni pasar a «Unirme a un amigo»:** para el servidor y cierra Minecraft.
- **Otra cosa:** en «Registro», pulsa «Copiar» (y si en «Abrir carpeta» hay un archivo `fallos.log`, adjúntalo) y [cuéntalo aquí](https://github.com/ibrunob/hardcore-launcher/issues/new/choose).

## Repeticiones de las muertes

Son como vídeos de lo que pasó justo antes de morir, para verlo aunque estuvieras en la otra punta del mapa. Hacen falta **Minecraft 26.4 o posterior**.

- **Al morir alguien**, si está activado «Mundo nuevo si muere alguien», la repetición se les pone sola a los que estén jugando, y al acabar pasan al mundo nuevo.
- **Más tarde**, escribe `/muertes` en el chat y pulsa **«Ver»** en la muerte que quieras ver.
- Para salir antes de una repetición, agáchate.
- Solo se puede ver con la misma versión de Minecraft con la que se grabó, y cada PC guarda las muertes que ocurrieron mientras alojaba la partida.

## Opciones del mundo

Al crear un mundo (botón **«Empezar otro mundo»** o **«Reglas»**, dentro de «Este mundo») se eligen estas opciones:

| Opción | Qué hace |
| --- | --- |
| **Vidas del equipo** | De 1 a 5. Mientras queden vidas, quien muere pulsa «Observar mundo» y vuelve a la partida. Con la última se acaba el intento. |
| **Vida compartida** | Todos tenéis la misma barra de vida: el daño y las curaciones de uno los notan todos. Necesita Minecraft 26.1 o posterior. |
| **Semillas filtradas (estilo MCSR)** | Con «Semilla» vacía, sortea una salida cerca de una aldea con herrero de armas, un portal en ruinas de superficie, un naufragio, un templo del desierto o un tesoro enterrado (20 % cada una). Busca también un bastión y una fortaleza cerca de la entrada estimada al Nether. Necesita Minecraft 26.4 o posterior. |
| **Semilla** | Vacía es un mundo al azar (o filtrado si está activado). Si escribes una, se repite en cada intento. |

El filtro funciona en tu PC con los datos del servidor de Minecraft. Se inspira en las [salas privadas de MCSR Ranked](https://wiki.mcsrranked.com/gameplay/seed) y no consulta su API. Comprueba las estructuras y, en las aldeas, exige una herrería con cofre. Las distancias se estiman desde el centro del chunk de inicio. El botín, la lava y el punto exacto donde apareces dependen del juego. Si la búsqueda falla o supera los 45 segundos, el launcher lo indica en el registro y usa una semilla al azar.

En **«Versión»** eliges con qué versión de Minecraft se juega. El mundo nuevo que se cree al morir alguien usará estas mismas reglas.

## Historial

En **«Historial»**, arriba, se ven todos los intentos: cuánto duraron, hasta dónde llegasteis, quién murió y de qué, y vuestro récord. Con **«Reiniciar todo»** se borra todo y se vuelve al intento 1. El historial viaja con el mundo, así que no se pierde si la partida cambia de PC.

## Preguntas frecuentes

**¿Y si se desconecta quien aloja?**
Si el resto guardó copias del mundo, la partida se pasa sola al PC de un amigo y Minecraft se conecta de nuevo sin que tengáis que hacer nada. Como mucho se pierde alrededor de un minuto de lo último jugado. Con versiones anteriores a la 26.4, el juego se cierra y se vuelve a abrir solo.

**¿Y si el servidor se cierra solo?**
El launcher lo vuelve a encender con el mismo mundo en cuanto se cae, y los demás esperan sin salir del juego. Puede faltar lo último que hicisteis. Si se cae tres veces en un cuarto de hora, se queda apagado: mira **«Registro»**.

**Me estoy quedando sin sitio en el disco**
Cada mundo perdido se guarda. En **«Registro»**, el botón **«Liberar…»** dice cuánto ocupan y los borra. No toca el mundo actual, los que hayáis superado, el historial ni las repeticiones.

**He cerrado el juego, ¿se apaga la partida?**
No. Quien aloja puede seguir jugando con el resto. Cierra siempre con calma y, si vas a apagar el servidor, el launcher te preguntará antes y guardará el mundo.

**¿Dónde están mis mundos y capturas?**
En **«Registro»**, pulsa **«Abrir carpeta»**. No la muevas a OneDrive ni a otra carpeta que se sincronice: hacerlo mientras se juega puede estropear el mundo.

## Contribuir

Se agradecen los avisos de fallos, las ideas y los pull requests. En [CONTRIBUTING.md](CONTRIBUTING.md) está cómo compilar, probar y mandar cambios, y cómo funciona todo por dentro.

## Licencia

[MIT](LICENSE): puedes usarlo, cambiarlo y compartirlo.

No es un producto oficial de Minecraft ni está aprobado por Mojang o Microsoft. Minecraft, Java, Fabric, Sodium, SkinsRestorer y dumbpipe se descargan de sus sitios oficiales y cada uno tiene su propia licencia.
