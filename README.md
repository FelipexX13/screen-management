<div align="center">

<img src="docs/icono.png" width="88" alt="">

# Screen Management

**Abre tus juegos en la pantalla que elijas y maneja todos tus monitores desde un solo lugar.**

[![Descargar para Windows](https://img.shields.io/badge/Descargar_para_Windows-E8833A?style=for-the-badge)](../../releases/latest/download/ScreenManagement.exe)

[![Última versión](https://img.shields.io/github/v/release/FelipexX13/screen-management?label=versi%C3%B3n&color=5B8DEF)](../../releases/latest)
[![Pruebas](https://img.shields.io/github/actions/workflow/status/FelipexX13/screen-management/pruebas.yml?branch=main&label=pruebas)](../../actions/workflows/pruebas.yml)
[![Licencia MIT](https://img.shields.io/badge/licencia-MIT-5B8DEF)](LICENSE)

[Empezar](#empezar) · [Pantallas](#manejar-tus-pantallas) · [Preguntas](#preguntas) · [English](#english)

<img src="docs/jugar.png" width="820" alt="La sección Jugar: un juego elegido, el dibujo de tres pantallas con la LG seleccionada, el botón Jugar en LG ULTRAGEAR y la cuadrícula de juegos.">

</div>

## Qué hace

- **Cada juego en su pantalla.** Haces clic en la pantalla, le das a **Jugar** y la app recuerda cuál usaste.
- **Tus juegos salen solos.** Encuentra los de Steam y Epic; los demás los agregas arrastrando el `.exe` o su acceso directo.
- **Todos tus monitores a la mano.** Orientación, resolución, Hz, tamaño de letras, brillo, HDR y cómo están acomodados.
- **Sin miedo a quedarte sin imagen.** Si un cambio no se ve bien, se deshace solo en 15 segundos.
- **Nada que instalar.** Es un solo `.exe` que no se conecta a internet.

## Empezar

Hace falta Windows 10 u 11.

1. **[Descarga ScreenManagement.exe](../../releases/latest/download/ScreenManagement.exe)** y ábrelo. Si sale "Windows protegió su PC", dale a **Más información** y a **Ejecutar de todas formas**: [por qué pasa](#preguntas).
2. Conecta tus pantallas. Si Windows las tiene duplicadas, la app te ofrece extenderlas.
3. Elige un juego, haz clic en la pantalla donde lo quieres y dale a **Jugar**.

### Atajos

| Para | Haz esto |
| --- | --- |
| Pasar la ventana activa a la siguiente pantalla | `Ctrl + Alt + M`, aunque el juego ya esté abierto |
| Buscar un juego | Escribe su nombre en cualquier momento |
| Jugar | `Enter`, o doble clic en la portada |
| Jugar en una pantalla de una vez | Doble clic en esa pantalla |
| Elegir pantalla con el teclado | `Ctrl + 1`, `Ctrl + 2`, `Ctrl + 3` |
| Saber qué número es cada pantalla | **¿Cuál es cuál?** |

`Ctrl + Alt + M` funciona mientras la app esté abierta o minimizada.

## Manejar tus pantallas

<div align="center">
<img src="docs/pantallas.png" width="820" alt="La sección Pantallas, con tres monitores y los ajustes de orientación, resolución, Hz, tamaño de letras, brillo y HDR.">
</div>

En **Pantallas** haces clic en una y puedes:

- Cambiar su orientación, resolución, Hz, tamaño de letras y ventanas, brillo y HDR.
- **Hacerla principal**, o **apagarla** si no la usas. **Encender todas** trae de vuelta las apagadas.
- Arrastrarla en el dibujo, o moverla con `Mayús` y las flechas, para acomodarla como la tienes en la mesa.
- Elegir cómo se usan juntas: **Extender**, **Duplicar** o **Solo esta**.

Girar, duplicar, apagar o cambiar la resolución o los Hz puede dejarte sin imagen. Por eso la app pregunta "¿Se ve bien?" y, si no respondes en 15 segundos, lo deshace sola. Lo demás se aplica de una vez, y todo queda guardado en Windows. Mientras juegas desde la app, esta sección no se puede usar.

## Preguntas

<details>
<summary><b>¿Por qué Windows me avisa al abrirla?</b></summary>

Porque el programa no tiene firma digital, que se paga, y Windows desconfía de lo que no conoce. El código está completo aquí: si prefieres, lo lees y [creas el `.exe` tú mismo](#cambiarla) con un doble clic.

Si Windows 11 la bloquea y no hay cómo abrirla, ese PC tiene activo el Control inteligente de aplicaciones, que no admite programas sin firma ni excepciones.
</details>

<details>
<summary><b>El juego se abre en otra pantalla</b></summary>

Algunos juegos guardan su propio monitor. Cámbialo una vez en sus opciones de video.
</details>

<details>
<summary><b>La ventana del juego no se puede mover</b></summary>

Si el juego corre como administrador, abre la app también como administrador.
</details>

<details>
<summary><b>La pantalla principal no vuelve al cerrar el juego</b></summary>

Algunos launchers siguen abiertos al salir del juego. Abre la app y dale a **Terminar**.
</details>

<details>
<summary><b>No deja cambiar el brillo de un monitor</b></summary>

Activa DDC/CI en el menú del propio monitor, el de los botones. Algunos no lo traen.
</details>

<details>
<summary><b>¿Subir los Hz me da más FPS?</b></summary>

No. Los Hz son las imágenes por segundo que muestra la pantalla: el máximo de FPS que alcanzas a ver. Los FPS dependen del juego y de tu gráfica.
</details>

<details>
<summary><b>¿Qué guarda y cómo la quito?</b></summary>

Guarda tus ajustes y los juegos que agregaste a mano en `%APPDATA%\ScreenManagement`. No envía nada a ningún lado.

Para quitarla, borra el `.exe` y esa carpeta. Los cambios que hiciste en **Pantallas** se quedan, porque son ajustes de Windows.
</details>

## Cómo funciona

Casi todos los juegos se abren en la pantalla principal de Windows. La app hace principal la que elegiste, abre el juego y se minimiza. Cuando cierras el juego, deja la pantalla principal como estaba. Mientras juegas, la barra de tareas también se pasa a esa pantalla.

Con **Solo mover la ventana** no se toca la pantalla principal. Sirve para juegos en ventana o sin bordes, no para pantalla completa exclusiva.

Es C# y WPF sobre .NET Framework 4.8, sin dependencias.

## Cambiarla

1. Clona este repositorio, o bájalo con **Code** y **Download ZIP** y extráelo.
2. Edita los archivos con el Bloc de notas, VS Code o lo que uses.
3. Cierra la app y dale doble clic a `compilar.cmd`. En unos segundos queda listo el `ScreenManagement.exe` nuevo.

No hay que instalar nada: usa el compilador que ya trae Windows. Si algo quedó mal escrito, dice en qué archivo y en qué línea, y el `.exe` anterior no se toca.

En [`CLAUDE.md`](CLAUDE.md) está qué hace cada archivo; si usas Claude Code, lo lee solo. Para comprobar que todo sigue funcionando, dale doble clic a `probar.cmd`: usa monitores simulados y no cambia los tuyos.

¿Encontraste un fallo o tienes una idea? [Abre un *issue*](../../issues/new/choose) o mira [cómo colaborar](CONTRIBUTING.md).

## English

Screen Management is a small Windows 10/11 app that launches your games on the monitor you pick and lets you manage every display from one place: orientation, resolution, refresh rate, scaling, brightness, HDR and layout. Steam and Epic games show up on their own; add anything else by dragging its `.exe`. Risky display changes undo themselves after 15 seconds unless you confirm them. `Ctrl + Alt + M` sends the active window to the next screen.

[Download the .exe](../../releases/latest/download/ScreenManagement.exe) and open it: no installer, no dependencies, no network access. It is unsigned, so SmartScreen may warn you; choose **More info**, then **Run anyway**. To build it yourself, double-click `compilar.cmd`. The interface is in Spanish.

## Licencia

Código libre con licencia [MIT](LICENSE): puedes usarlo, cambiarlo y compartirlo. Es un proyecto independiente, sin relación con Steam, Epic Games ni Microsoft. Los juegos de las imágenes son inventados.
