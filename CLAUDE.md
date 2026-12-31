# Screen Management

Windows 10 and 11 app that opens games on the chosen display and manages the connected monitors. C# and WPF on .NET Framework 4.8, in a single `.exe`. The interface is in English and Spanish.

People who use it may not be technical: explain changes in plain words, in their language, and try them yourself before calling them done.

## Files

| To change | File |
| --- | --- |
| Layout, sizes, fonts, buttons and their styles | `src/ui.xaml` |
| The fixed texts, in both languages, and the language switch | `src/Lang.cs` |
| What each button does, shortcuts and messages | `src/MainWindow.cs` |
| The panel that manages the displays | `src/ScreensPage.cs` |
| The drawing of the displays and its animation | `src/ScreenMap.cs` |
| The language wave and the marks that slide between options | `src/Transitions.cs` |
| The colors, taken from each game's art | `src/Palette.cs` |
| Covers, backgrounds and icons | `src/Art.cs` |
| The app icon | `src/icono.ico` |
| Where games come from and what is saved | `src/Games.cs` |
| Opening the game, watching it and restoring the display | `src/Session.cs` |
| Moving windows and recognizing programs | `src/Windows.cs` |
| Detecting displays and changing the main one while playing | `src/Displays.cs` |
| Rotation, resolution, refresh rate, extend and duplicate | `src/Monitors.cs` |
| Text size, brightness and HDR | `src/Extras.cs` |
| Dimming the taskbar, in its own process that starts with Windows | `src/Taskbar.cs` |
| Where a display lands when dragged or rotated | `src/Layout.cs` |
| The countdown that undoes a change | `src/Trial.cs` |
| Startup, version and rescue if something fails | `src/Program.cs` |
| The tests | `tests/` |
| The README images | `tests/TestsImagenes.cs` |

Each person's settings are in `%APPDATA%\ScreenManagement`. If they used the app when it was called PantallaGamer, it moves them the first time.

## Rules

- Every text a person sees needs both languages. In code: `Lang.T("English", "Español")`. In `ui.xaml`: `{DynamicResource L.Key}`, with the key in the table in `Lang.cs`. Never keep one in a `const` or `static` field: it would not change with the language.
- C# 5 only: it's what the compiler in Windows understands. No `$"..."`, `?.`, `nameof` or `=>` properties.
- No dependencies. Everything in `src` gets compiled: don't leave copies there.
- `.cmd` files: ASCII only, with CRLF line endings.
- Nobody may be left without a picture. Anything that could cause it goes through `Trial`, and if the app fails, `Program.Rescue` leaves the displays as they were.
- The app never connects to the internet. The README promises it.
- The frosted window (`MainWindow.Frost`) only exists on Windows 11 22H2 or later, and never in the tests unless they ask for it. Anywhere else the background is solid: check both.
- Never put a real screenshot in `docs`: it shows someone's library and copyrighted art.
- README, guides and forms are in English, with one short Spanish section in the README. Code comments and test messages are in Spanish; follow the file you're in.

## Build and test

```powershell
.\build.cmd /q
.\test.cmd /q
```

- `test.cmd` runs everything in parallel, in about a minute, on simulated monitors. It only asks Windows things and never applies anything. Details and pictures of each case go to `pruebas`, which is not committed.
- The tests look for the Spanish texts. `interfaz idiomas` checks the switch, that nothing stays in Spanish and that the English fits.
- `test.cmd images /q` redraws the README images, in English and with made-up games. Look at them if you changed the design.
- GitHub builds and tests every change with `.github/workflows/tests.yml`. It skips what needs a real monitor (`gestor windows`), so run `test.cmd` on a PC before publishing.

## Publish a version

1. Raise `AssemblyVersion` in `src/Program.cs`, build and test.
2. With the changes already on `main`, publish with that number:

```powershell
gh release create v2.1.1 ScreenManagement.exe --title "Screen Management 2.1.1" --notes "What changed"
```

The file must be called `ScreenManagement.exe`, because the README link looks for that name.
