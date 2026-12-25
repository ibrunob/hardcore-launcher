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
   ```

   No hay que instalar nada: usa el compilador de C# que trae Windows. Para tocar los mods hace falta un JDK 25 o posterior y ejecutar `mods\build-mods.ps1`. Los `.jar` recompilados van en el mismo commit que su código.
4. Abre un pull request con qué cambia, por qué y qué has probado.

Para probar sin tocar tus mundos, mira [Pruebas](README.md#pruebas).

## Cómo está escrito

- **C# 5 y .NET Framework 4**, sin paquetes externos. El compilador de Windows no conoce lo posterior: nada de `?.`, `$""`, `nameof` ni `out var`.
- **En español**: la ventana, los comentarios y los commits.
- **Comentarios** cortos, para explicar el porqué y no lo que ya se lee en el código.
- **La ventana**, con el mínimo texto. Todo se tiene que poder hacer con el teclado y verse bien al 100 % y al 150 % de escala.
- **Las versiones de Minecraft**: desde la 1.20.5. Si algo no funciona en todas, se comprueba en `Game.cs` (`HasSkins`, `HasReplays`…) y en las demás se juega sin ello.
- **Sin trampas**: nada que deje a un jugador ver o hacer lo que los demás no pueden.
- **Seguridad**: lo que llega de otro PC o de internet se comprueba antes de usarlo.

## Licencia

El proyecto es [MIT](LICENSE). Lo que aportes se publica con la misma licencia. No incluyas código ni recursos de Minecraft ni de otros proyectos con una licencia incompatible.
