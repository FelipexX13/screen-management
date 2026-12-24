# Screen Management

App para Windows 10 y 11 que abre tus juegos en la pantalla que elijas y te deja manejar todas las que tengas conectadas.

![La sección Pantallas, con tres monitores](docs/pantallas.png)

## Usarla

1. Baja `ScreenManagement.exe` de la [última versión](https://github.com/FelipexX13/screen-management/releases/latest) y ábrelo. No se instala nada.
2. Conecta tus pantallas. Si Windows las tiene duplicadas, la app te ofrece extenderlas.
3. Elige un juego, haz clic en la pantalla donde lo quieres y dale a **Jugar**.

Si al abrir la app sale "Windows protegió su PC", dale a **Más información** y a **Ejecutar de todas formas**: pasa con cualquier programa nuevo que Windows no conoce.

En **Jugar** ves tus pantallas acomodadas como en Windows. El juego aparece en la que elegiste y, si haces clic en otra, se pasa a ella. Cada juego recuerda su pantalla.

Los juegos de Steam y Epic salen solos, con los últimos que jugaste primero. Los demás se agregan con **Agregar juego** o arrastrando el `.exe` o su acceso directo a la ventana.

| Para | Haz esto |
| --- | --- |
| Buscar un juego | Escribe su nombre en cualquier momento |
| Jugar | `Enter`, o doble clic en la portada |
| Jugar en una pantalla de una vez | Doble clic en esa pantalla |
| Elegir pantalla con el teclado | `Ctrl + 1`, `Ctrl + 2`, `Ctrl + 3` |
| Saber qué número es cada pantalla | **¿Cuál es cuál?** |
| Pasar la ventana activa a la siguiente pantalla | `Ctrl + Alt + M`, aunque el juego ya esté abierto |

`Ctrl + Alt + M` funciona mientras la app esté abierta o minimizada.

## Manejar tus pantallas

Arriba, junto al nombre de la app, pasas de **Jugar** a **Pantallas**. Ahí haces clic en una pantalla y puedes:

- Cambiar su **Orientación**: horizontal, vertical o cualquiera de las dos volteada.
- Cambiar su **Resolución**, sus **Hz**, el **Tamaño de letras y ventanas**, el **Brillo** y el **HDR**.
- **Hacer principal** esa pantalla, o **Apagar** la que no uses.
- Llegar de un clic a lo que Windows no deja cambiar desde otra app, como la luz nocturna.

Para acomodarlas como las tienes en la mesa, arrástralas en el dibujo o muévelas con `Mayús` y las flechas. Con **Extender**, **Duplicar** y **Solo esta** decides cómo se usan juntas. **Encender todas** trae de vuelta las apagadas.

Girar, duplicar, apagar o cambiar la resolución o los Hz puede dejarte sin imagen. Por eso la app pregunta "¿Se ve bien?" y, si no respondes en 15 segundos, lo deshace sola. Lo demás se aplica de una vez. Todo queda guardado en Windows. Mientras juegas desde la app, **Pantallas** no se puede usar.

Los Hz son las imágenes por segundo que muestra la pantalla: el máximo de FPS que alcanzas a ver. Los FPS del juego dependen del juego y de tu gráfica.

## Cómo funciona

Casi todos los juegos se abren en la pantalla principal de Windows. La app hace principal la que elegiste, abre el juego y se minimiza. Cuando cierras el juego, deja la pantalla principal como estaba. Mientras juegas, la barra de tareas también se pasa a esa pantalla.

Con **Solo mover la ventana** no se toca la pantalla principal. Sirve para juegos en ventana o sin bordes, no para pantalla completa exclusiva.

## Si algo no sale

- **El juego se abre en otra pantalla:** algunos guardan su propio monitor. Cámbialo una vez en sus opciones de video.
- **No se puede mover:** si el juego corre como administrador, abre la app también como administrador.
- **La pantalla principal no vuelve:** algunos launchers siguen abiertos al salir del juego. Abre la app y dale a **Terminar**.
- **No deja cambiar el brillo de un monitor:** activa DDC/CI en el menú del propio monitor, el de los botones. Algunos no lo traen.
- **Windows 11 la bloquea y no hay cómo abrirla:** ese PC tiene activo el Control inteligente de aplicaciones, que no admite programas sin firma ni excepciones.

## Cambiarla

1. Clona este repositorio, o bájalo con **Code** y **Download ZIP** y extráelo. Con solo el `.exe` no se puede.
2. Edita los archivos con el Bloc de notas, VS Code o lo que uses.
3. Cierra la app y dale doble clic a `compilar.cmd`. Si Windows pregunta, elige **Ejecutar**. En unos segundos queda listo el `ScreenManagement.exe` nuevo.

No hay que instalar nada: usa el compilador que ya trae Windows. Si algo quedó mal escrito, dice en qué archivo y en qué línea, y el `.exe` anterior no se toca. Si guardas copias de un archivo, déjalas fuera de `src`: todo lo que haya ahí se compila.

| Quieres cambiar | Archivo |
| --- | --- |
| Distribución, tamaños, letras, botones y sus estilos | `src\ui.xaml` |
| Lo que hace cada botón, los atajos y los avisos | `src\MainWindow.cs` |
| El panel para manejar las pantallas | `src\ScreensPage.cs` |
| El dibujo de las pantallas y su animación | `src\ScreenMap.cs` |
| Los colores, que salen del arte de cada juego | `src\Palette.cs` |
| Las portadas, los fondos y los iconos | `src\Art.cs` |
| El icono de la app | `src\icono.ico` |
| De dónde salen los juegos y qué se guarda | `src\Games.cs` |
| Abrir el juego, vigilarlo y devolver la pantalla | `src\Session.cs` |
| Mover ventanas y reconocer programas | `src\Windows.cs` |
| Detectar las pantallas y cambiar la principal mientras juegas | `src\Displays.cs` |
| Girar, resolución, Hz, extender y duplicar | `src\Monitors.cs` |
| Tamaño del texto, brillo y HDR | `src\Extras.cs` |
| Dónde cae una pantalla al arrastrarla o girarla | `src\Layout.cs` |
| La cuenta regresiva que deshace un cambio | `src\Trial.cs` |
| Pruebas automáticas, no hacen falta para usar la app | carpeta `tests` |

Tus ajustes y los juegos que agregaste a mano se guardan en cada PC, en `%APPDATA%\ScreenManagement`, no en esta carpeta. Si usabas la app cuando se llamaba PantallaGamer, los pasa sola la primera vez que la abres.

## Licencia

[MIT](LICENSE). Puedes usarla, cambiarla y compartirla.

