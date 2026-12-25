# Hardcore Launcher

Un programa para Windows con el que tú y tus amigos jugáis a Minecraft en modo hardcore. Uno abre la partida desde su PC, los demás entran con el mismo programa y, cuando alguien muere, empieza un mundo nuevo para todos sin salir del juego.

**[Descargar](https://github.com/ibrunob/hardcore-launcher/releases/latest)** · [Guía de uso](#guía-de-uso) · [Si algo falla](#si-algo-falla) · [Contribuir](CONTRIBUTING.md)

Está inspirado en las series de Minecraft hardcore de **Peereira** y **Agustin51**.

<p>
  <img src="docs/captura-alojar.png" width="49%" alt="Ventana de quien aloja la partida, con la lista de amigos que pueden entrar y los botones para invitarlos">
  <img src="docs/captura-unirse.png" width="49%" alt="Ventana de quien se une a un amigo, con la dirección ya puesta y el botón para copiar su nombre">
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
- **Sin trampas.** No se pueden usar paquetes de texturas (resource packs), ni añadir mods, así nadie puede usar uno de rayos X.
- **Elige la versión.** Podéis jugar en la última o en cualquiera desde la 1.20.5. La elige quien aloja, y todos usan la misma.

## Guía de uso

### 1. Antes de empezar

1. Descarga la última versión del launcher [desde aquí](https://github.com/ibrunob/hardcore-launcher/releases/latest): es el archivo `HardcoreLauncher.exe`.
2. Ábrelo. Si Windows dice que ha protegido tu PC, mira [Si algo falla](#si-algo-falla).
3. Arriba a la derecha pone **«Pon tu nombre»**: pulsa ahí y escribe el mismo nombre de Minecraft que usas siempre (de 3 a 16 letras, números o guiones bajos, sin espacios).

Solo hace falta que **una persona** aloje la partida. Los demás se unen.

### 2. Si vas a alojar la partida

1. Elige la pestaña **«Alojar partida»**.
2. En **«Quién puede entrar»**, escribe el nombre de Minecraft de tus amigos y pulsa **«Añadir»**. Puedes añadir varios a la vez separados por comas.
3. Pulsa el botón grande **JUGAR**.
   - La primera vez te pedirá aceptar el contrato de Minecraft. Pulsa **«Lo acepto»**.
   - Si Windows pregunta por el firewall, dale permiso para que tus amigos puedan entrar.
   - El launcher descargará el juego la primera vez y luego abrirá Minecraft.
4. Para invitar a tus amigos tienes dos opciones:
   - **«Crear launcher para amigos»**: prepara un archivo .zip con tu dirección ya incluida. Se abre la carpeta donde está; mándaselo a tus amigos.
   - **«Copiar mi dirección»**: copia tu dirección para pegarla en el chat, si tus amigos ya tienen el launcher.

> **Importante:** no cierres el launcher mientras jugáis. Puedes minimizarlo. Si lo cierras, se apaga la partida para todos.

### 3. Si te unes a la partida de un amigo

1. Abre el launcher que te ha pasado tu amigo (el .zip). La dirección de la partida ya viene puesta.
   - Si ya tenías el launcher, abre la pestaña **«Unirme a un amigo»** y pega la dirección en la casilla (o pulsa **«Pegar»**).
2. Pon tu nombre, pulsa el botón **«Copiar»** que lo lleva y mándaselo a tu amigo, para que te añada a la lista.
3. Pulsa **JUGAR**. El launcher descargará el juego la primera vez y abrirá Minecraft.

La primera vez que entres te preguntará si quieres guardar una copia del mundo para **seguir jugando si tu amigo se cae**. Si dices que sí, la partida podrá continuar en tu PC si el anfitrión desaparece.

### 4. Ya dentro del juego

<img src="docs/captura-cronometro.png" width="60%" alt="El cronómetro en la esquina superior izquierda del juego, con el tiempo en el que se llegó al Nether debajo">

- Arriba a la izquierda verás el **cronómetro** del intento, el mismo para todos (desde la 26.1). Al cumplir un objetivo, como llegar al Nether, sale debajo con su tiempo. Cuando matéis al dragón se para y el reto queda **superado**.
- El **siguiente objetivo** está en el launcher, debajo del número de intento.
- Si alguien muere y está activado **«Mundo nuevo si muere alguien»**, a todos les aparece automáticamente un mundo nuevo, sin cerrar Minecraft.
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
| `Esc` | Volver a Partida |

## Si algo falla

- **Windows dice que protegió el PC:** sale porque el programa no está firmado. Pulsa «Más información» y «Ejecutar de todas formas». Todo el código está aquí, por si quieres revisarlo o [compilarlo tú](CONTRIBUTING.md#mandar-código).
- **No consigues entrar en la partida de tu amigo:** tiene que tenerla encendida (JUGAR), haber añadido tu nombre tal como lo has escrito y haber aceptado el aviso del firewall. Comprueba también que la dirección es la suya.
- **No deja cambiar la versión ni pasar a «Unirme a un amigo»:** para el servidor y cierra Minecraft.
- **Otra cosa:** en «Registro», pulsa «Copiar» y [cuéntalo aquí](https://github.com/ibrunob/hardcore-launcher/issues/new/choose).

## Repeticiones de las muertes

Son como vídeos de lo que pasó justo antes de morir, para verlo aunque estuvieras en la otra punta del mapa. Hacen falta **Minecraft 26.4 o posterior**.

- **Al morir alguien**, si está activado «Mundo nuevo si muere alguien», la repetición se les pone sola a los que estén jugando, mientras se prepara el mundo nuevo.
- **Más tarde**, escribe `/muertes` en el chat y pulsa **«Ver»** en la muerte que quieras ver.
- Para salir antes de una repetición, agáchate.
- Solo se puede ver con la misma versión de Minecraft con la que se grabó, y cada PC guarda las muertes que ocurrieron mientras alojaba la partida.

## Opciones del mundo

Al crear un mundo (botón **«Empezar otro mundo»** o **«Reglas»**, dentro de «Este mundo») se eligen estas opciones:

| Opción | Qué hace |
| --- | --- |
| **Vidas del equipo** | De 1 a 5. Mientras queden vidas, quien muere pulsa «Observar mundo» y vuelve a la partida. Con la última se acaba el intento. |
| **Vida compartida** | Todos tenéis la misma barra de vida: el daño y las curaciones de uno los notan todos. Necesita Minecraft 26.1 o posterior. |
| **Semilla** | Vacía es un mundo al azar. Si escribes una, se repite en cada intento. |

En **«Versión»** eliges con qué versión de Minecraft se juega. El mundo nuevo que se cree al morir alguien usará estas mismas reglas.

## Historial

En **«Historial»**, arriba, se ven todos los intentos: cuánto duraron, hasta dónde llegasteis, quién murió y de qué, y vuestro récord. Con **«Reiniciar todo»** se borra todo y se vuelve al intento 1. El historial viaja con el mundo, así que no se pierde si la partida cambia de PC.

## Preguntas frecuentes

**¿Y si se desconecta quien aloja?**
Si el resto guardó copias del mundo, la partida se pasa sola al PC de un amigo y Minecraft se conecta de nuevo sin que tengáis que hacer nada. Como mucho se pierde alrededor de un minuto de lo último jugado. Con versiones anteriores a la 26.4, el juego se cierra y se vuelve a abrir solo.

**He cerrado el juego, ¿se apaga la partida?**
No. Quien aloja puede seguir jugando con el resto. Cierra siempre con calma y, si vas a apagar el servidor, el launcher te preguntará antes y guardará el mundo.

**¿Dónde están mis mundos y capturas?**
En **«Registro»**, pulsa **«Abrir carpeta»**. No la muevas a OneDrive ni a otra carpeta que se sincronice: hacerlo mientras se juega puede estropear el mundo.

## Contribuir

Se agradecen los avisos de fallos, las ideas y los pull requests. En [CONTRIBUTING.md](CONTRIBUTING.md) está cómo compilar, probar y mandar cambios, y cómo funciona todo por dentro.

## Licencia

[MIT](LICENSE): puedes usarlo, cambiarlo y compartirlo.

No es un producto oficial de Minecraft ni está aprobado por Mojang o Microsoft. Minecraft, Java, Fabric, SkinsRestorer y dumbpipe se descargan de sus sitios oficiales y cada uno tiene su propia licencia.
