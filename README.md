<div align="center">

<img src="docs/icon.png" width="88" alt="">

# Screen Management

**Open your games on the display you choose and manage all your monitors from one place.**

[![Download for Windows](https://img.shields.io/badge/Download_for_Windows-E8833A?style=for-the-badge)](../../releases/latest/download/ScreenManagement.exe)

[![Latest version](https://img.shields.io/github/v/release/FelipexX13/screen-management?label=version&color=5B8DEF)](../../releases/latest)
[![Tests](https://img.shields.io/github/actions/workflow/status/FelipexX13/screen-management/tests.yml?branch=main&label=tests)](../../actions/workflows/tests.yml)
[![MIT license](https://img.shields.io/badge/license-MIT-5B8DEF)](LICENSE)

[Get started](#get-started) | [Displays](#manage-your-displays) | [FAQ](#faq) | [Español](#español)

<img src="docs/play.png" width="820" alt="The Play section: a selected game, a drawing of three displays with the LG selected, the Play on LG ULTRAGEAR button and the game grid.">

</div>

## What it does

- **Each game on its own display.** Click a display, press **Play**, and the app remembers your choice.
- **Your games show up on their own.** It finds the ones from Steam and Epic; add the rest by dragging in the `.exe` or its shortcut.
- **All your monitors at hand.** Orientation, resolution, refresh rate, text size, brightness, HDR and how they are arranged.
- **No fear of a black screen.** If a change doesn't look right, it undoes itself in 15 seconds.
- **English and Spanish.** It starts in the language of your Windows; switch with **EN / ES** at the top (version 2.1 and later).
- **Nothing to install.** It's a single `.exe` that never connects to the internet.

## Get started

You need Windows 10 or 11.

1. **[Download ScreenManagement.exe](../../releases/latest/download/ScreenManagement.exe)** and open it. If you see "Windows protected your PC", choose **More info** and then **Run anyway**: [here's why](#faq).
2. Connect your displays. If Windows is duplicating them, the app offers to extend them.
3. Choose a game, click the display you want it on and press **Play**.

### Shortcuts

| To | Do this |
| --- | --- |
| Send the active window to the next display | `Ctrl + Alt + M`, even with the game already open |
| Search for a game | Type its name at any time |
| Play | `Enter`, or double-click the cover |
| Play on a display right away | Double-click that display |
| Choose a display with the keyboard | `Ctrl + 1`, `Ctrl + 2`, `Ctrl + 3` |
| See each display's number | **Which is which?** |

`Ctrl + Alt + M` works while the app is open or minimized.

## Manage your displays

<div align="center">
<img src="docs/displays.png" width="820" alt="The Displays section, with three monitors and the settings for orientation, resolution, refresh rate, text size, brightness and HDR.">
</div>

In **Displays**, click one and you can:

- Change its orientation, resolution, refresh rate, text and window size, brightness and HDR.
- **Dim the taskbar** on an OLED display, where it can leave a mark. It brightens when you point at it, and hides nothing in full screen.
- **Make it main**, or **turn it off** if you don't use it. The ones that are off wait under the drawing: turn on just one, or all of them.
- Drag it in the drawing, or move it with `Shift` and the arrows, to match your desk.
- Choose how they work together: **Extend**, **Duplicate** or **Only this one**.

Rotating, duplicating, turning off, or changing the resolution or refresh rate can leave you without a picture. That's why the app asks "Does it look right?" and undoes the change if you don't answer in 15 seconds. Everything else applies right away, and it's all saved in Windows. This section is unavailable while you play from the app.

## FAQ

<details>
<summary><b>Why does Windows warn me when I open it?</b></summary>

Because the program has no digital signature, which costs money, and Windows distrusts what it doesn't know. All the code is here: if you prefer, read it and [build the `.exe` yourself](#change-it) with a double-click.

If Windows 11 blocks it and there is no way to open it, that PC has Smart App Control turned on, which allows neither unsigned programs nor exceptions.
</details>

<details>
<summary><b>The game opens on another display</b></summary>

Some games remember their own monitor. Change it once in the game's video settings.
</details>

<details>
<summary><b>The game's window can't be moved</b></summary>

If the game runs as administrator, open the app as administrator too.
</details>

<details>
<summary><b>The main display doesn't come back after closing the game</b></summary>

Some launchers stay open after you leave the game. Open the app and press **Finish**.
</details>

<details>
<summary><b>I can't change a monitor's brightness</b></summary>

Turn on DDC/CI in the monitor's own menu, the one you open with its buttons. Some monitors don't have it.
</details>

<details>
<summary><b>Does a higher refresh rate give me more FPS?</b></summary>

No. The refresh rate (Hz) is how many images per second the display shows: the most FPS you can see. Your FPS depend on the game and your graphics card.
</details>

<details>
<summary><b>What does it save, and how do I remove it?</b></summary>

It saves your settings and the games you added by hand in `%APPDATA%\ScreenManagement`. It sends nothing anywhere.

With **Dim the taskbar** on, a small part of the app stays running and starts with Windows.

To remove it, turn that off if you used it, then delete the `.exe` and that folder. Changes you made in **Displays** stay, because they are Windows settings.
</details>

## How it works

Almost every game opens on the main display of Windows. The app makes your chosen display the main one, opens the game and minimizes itself. When you close the game, it puts the main display back. The taskbar moves to that display too while you play.

**Only move the window** leaves the main display alone. It works for windowed or borderless games, not for exclusive full screen.

It's C# and WPF on .NET Framework 4.8, with no dependencies.

## Change it

1. Clone this repository, or get it with **Code** and **Download ZIP** and extract it.
2. Edit the files with Notepad, VS Code or whatever you use.
3. Close the app and double-click `build.cmd`. The new `ScreenManagement.exe` is ready in a few seconds.

There's nothing to install: it uses the compiler that ships with Windows. If something is wrong, it tells you the file and line, and leaves the previous `.exe` alone.

[`CLAUDE.md`](CLAUDE.md) says what each file does; Claude Code reads it on its own. To check that everything still works, double-click `test.cmd`: it uses simulated monitors and doesn't change yours. Code comments and test messages are in Spanish.

Found a bug or have an idea? [Open an issue](../../issues/new/choose) or see [how to contribute](CONTRIBUTING.md). English and Spanish are both welcome.

## Español

Screen Management abre tus juegos en la pantalla que elijas y te deja manejar todos tus monitores: orientación, resolución, Hz, tamaño de letras, brillo, HDR y cómo están acomodados. Los juegos de Steam y Epic salen solos; los demás se agregan arrastrando el `.exe`.

1. **[Descarga ScreenManagement.exe](../../releases/latest/download/ScreenManagement.exe)** y ábrelo. No se instala nada. Si sale "Windows protegió su PC", dale a **Más información** y a **Ejecutar de todas formas**: pasa porque el programa no tiene firma digital.
2. Elige un juego, haz clic en la pantalla donde lo quieres y dale a **Jugar**.

La app sale en español si tu Windows está en español; se cambia arriba, en **EN / ES** (desde la versión 2.1). Con `Ctrl + Alt + M` pasas la ventana activa a la siguiente pantalla. Si un cambio te deja sin imagen, se deshace solo en 15 segundos.

¿Un fallo o una idea? [Abre un *issue*](../../issues/new/choose), en español también.

## License

Free code under the [MIT](LICENSE) license: use it, change it and share it. It's an independent project, not related to Steam, Epic Games or Microsoft. The games in the images are made up.
