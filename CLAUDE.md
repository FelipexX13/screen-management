# Screen Management

App de Windows 10 y 11 que abre los juegos en la pantalla elegida y maneja los monitores conectados. C# y WPF sobre .NET Framework 4.8, en un solo `.exe`.

Quien la usa puede no ser técnico: explícale los cambios en español sencillo y pruébalos tú antes de darlos por hechos.

## Archivos

| Quieres cambiar | Archivo |
| --- | --- |
| Distribución, tamaños, letras, botones y sus estilos | `src/ui.xaml` |
| Lo que hace cada botón, los atajos y los avisos | `src/MainWindow.cs` |
| El panel para manejar las pantallas | `src/ScreensPage.cs` |
| El dibujo de las pantallas y su animación | `src/ScreenMap.cs` |
| Los colores, que salen del arte de cada juego | `src/Palette.cs` |
| Las portadas, los fondos y los iconos | `src/Art.cs` |
| El icono de la app | `src/icono.ico` |
| De dónde salen los juegos y qué se guarda | `src/Games.cs` |
| Abrir el juego, vigilarlo y devolver la pantalla | `src/Session.cs` |
| Mover ventanas y reconocer programas | `src/Windows.cs` |
| Detectar las pantallas y cambiar la principal mientras juegas | `src/Displays.cs` |
| Girar, resolución, Hz, extender y duplicar | `src/Monitors.cs` |
| Tamaño del texto, brillo y HDR | `src/Extras.cs` |
| Dónde cae una pantalla al arrastrarla o girarla | `src/Layout.cs` |
| La cuenta regresiva que deshace un cambio | `src/Trial.cs` |
| El arranque, la versión y el rescate si algo falla | `src/Program.cs` |
| Las pruebas | `tests/` |
| Las imágenes del README | `tests/TestsImagenes.cs` |

Los ajustes de cada persona están en `%APPDATA%\ScreenManagement`. Si la app se usaba cuando se llamaba PantallaGamer, los pasa sola la primera vez.

## Reglas

- Solo C# 5: es lo que entiende el compilador que trae Windows. Nada de `$"..."`, `?.`, `nameof` ni `=>` en propiedades.
- Sin dependencias. Todo lo que haya en `src` se compila: no dejes copias ahí.
- Los `.cmd`, solo con ASCII y con fin de línea CRLF.
- Nadie puede quedarse sin imagen. Lo que pueda apagarla pasa por `Trial`, y si la app falla, `Program.Rescue` deja las pantallas como estaban.
- La app no se conecta a internet. El README lo promete.
- Nunca pongas en `docs` una captura de verdad: muestra la biblioteca de alguien y arte con derechos de autor.

## Compilar y probar

```powershell
.\compilar.cmd /q
.\probar.cmd /q
```

- `probar.cmd` corre todo en paralelo, cerca de un minuto, sobre monitores simulados. A Windows solo se le pregunta, nunca se le aplica nada. El detalle y las fotos de cada caso quedan en `pruebas`, que no se sube.
- `probar.cmd imagenes /q` vuelve a hacer las imágenes del README con juegos inventados. Míralas si cambiaste el aspecto.
- GitHub compila y prueba cada cambio con `.github/workflows/pruebas.yml`. Ahí se salta lo que necesita un monitor de verdad (`gestor windows`), así que corre `probar.cmd` en un PC antes de publicar.

## Publicar una versión

1. Sube `AssemblyVersion` en `src/Program.cs`, compila y prueba.
2. Con los cambios ya en `main`, publica con ese número:

```powershell
gh release create v2.0.1 ScreenManagement.exe --title "Screen Management 2.0.1" --notes "Qué cambió"
```

El archivo tiene que llamarse `ScreenManagement.exe`, porque el enlace del README busca ese nombre.
