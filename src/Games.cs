using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ScreenManagement
{
    public class Game
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Source { get; set; }   // Steam, Epic o Manual
        public string Launch { get; set; }   // .exe o enlace steam:// / epic
        public string Args { get; set; }
        public string StartIn { get; set; }  // "Iniciar en" del acceso directo, si lo tenía
        public string Folder { get; set; }   // para reconocer los procesos del juego
        public string Image { get; set; }    // .exe del que se saca el icono
        // Arte que Steam ya tiene guardado en el PC.
        public string Cover { get; set; }
        public string Hero { get; set; }
        public string Logo { get; set; }
        public string Header { get; set; }
        public long LastPlayed { get; set; } // segundos desde 1970; 0 si no se sabe
        public override string ToString() { return Name; }
    }

    public class GamePrefs
    {
        public string Display { get; set; }
        public bool MoveOnly { get; set; }
        public long LastPlayed { get; set; }
    }

    public class Config
    {
        public List<Game> Manual { get; set; }
        public Dictionary<string, GamePrefs> Prefs { get; set; }
        public string LastDisplay { get; set; }
        public List<string> Dimmed { get; set; } // modelos de monitor con la barra de tareas atenuada
        public string Language { get; set; } // "en" o "es"; vacío, el de Windows
        public bool ByName { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public bool Maximized { get; set; }

        public static string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScreenManagement");
        static string FilePath { get { return Path.Combine(Dir, "config.json"); } }

        /// La app se llamaba PantallaGamer: conserva los ajustes guardados con ese nombre.
        public static void Inherit(string old)
        {
            if (Directory.Exists(Dir) || !Directory.Exists(old)) return;
            try { Directory.Move(old, Dir); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public static Config Load()
        {
            Config c = null;
            // Si está ocupado se espera un poco; si está dañado, sirve la copia del guardado anterior.
            foreach (string f in new[] { FilePath, FilePath + ".bak" })
                for (int i = 0; c == null && i < 10; i++)
                    try { if (File.Exists(f)) c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(f)); break; }
                    catch (IOException) { Thread.Sleep(100); }
                    catch (Exception) { break; }
            if (c == null) c = new Config();
            if (c.Manual == null) c.Manual = new List<Game>();
            if (c.Prefs == null) c.Prefs = new Dictionary<string, GamePrefs>();
            if (c.Dimmed == null) c.Dimmed = new List<string>();
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this));
            if (!File.Exists(FilePath)) { File.Move(tmp, FilePath); return; }
            try { File.Replace(tmp, FilePath, FilePath + ".bak"); }
            catch (Exception) { File.Replace(tmp, FilePath, null); } // la copia es de solo lectura o está ocupada
        }
    }

    public static class Library
    {
        // Solo para pruebas: permite simular otra biblioteca.
        public static Func<List<Game>> Override;

        public static List<Game> Scan()
        {
            if (Override != null) return Override();
            var all = new List<Game>();
            try { all.AddRange(Steam()); } catch (Exception) { }
            try { all.AddRange(Epic()); } catch (Exception) { }
            foreach (var g in all) g.Name = Regex.Replace(Regex.Replace(g.Name, "[\u00AE\u2122\u00A9]", ""), @"\s+", " ").Trim();
            return all;
        }

        public static string Vdf(string text, string key)
        {
            var m = Regex.Match(text, "\"" + key + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") : null;
        }

        /// Lee aunque Steam o Epic tengan el archivo abierto.
        internal static string Read(string file)
        {
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(s)) return r.ReadToEnd();
        }

        static IEnumerable<Game> Steam()
        {
            var list = new List<Game>();
            string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            if (steam == null) return list;
            steam = steam.Replace('/', '\\');
            var libs = new List<string> { steam };
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            try
            {
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(Read(vdf), "\"path\"\\s+\"[^\"]+\""))
                        libs.Add(Vdf(m.Value, "path"));
            }
            catch (Exception) { } // queda al menos la carpeta principal

            foreach (string lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
                try { SteamLibrary(steam, Path.Combine(lib, "steamapps"), list); }
                catch (Exception) { } // un disco que falla no debe esconder los juegos de los demás
            return list;
        }

        static void SteamLibrary(string steam, string apps, List<Game> list)
        {
            if (!Directory.Exists(apps)) return;
            foreach (string file in Directory.GetFiles(apps, "appmanifest_*.acf"))
            {
                string t;
                try { t = Read(file); } catch (Exception) { continue; }
                string id = Vdf(t, "appid"), name = Vdf(t, "name"), dir = Vdf(t, "installdir");
                if (id == null || name == null || dir == null || id == "228980") continue;
                if (name.StartsWith("Proton ") || name.StartsWith("Steam Linux Runtime")) continue;
                if (list.Any(g => g.Id == "steam:" + id) || !Directory.Exists(Path.Combine(apps, "common", dir))) continue;
                var game = new Game
                {
                    Id = "steam:" + id, Name = name, Source = "Steam",
                    Launch = "steam://rungameid/" + id,
                    Folder = Path.Combine(apps, "common", dir)
                };
                long played;
                if (long.TryParse(Vdf(t, "LastPlayed"), out played)) game.LastPlayed = played;
                try { SteamArt(steam, id, game); } catch (Exception) { }
                list.Add(game);
            }
        }

        static void SteamArt(string steam, string id, Game g)
        {
            string cache = Path.Combine(steam, @"appcache\librarycache"), dir = Path.Combine(cache, id);
            var files = new List<FileInfo>();
            if (Directory.Exists(dir)) files.AddRange(new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories));
            // Si hay varias versiones guardadas, la más nueva; las versiones viejas de
            // Steam las guardaban sueltas con el número del juego adelante.
            Func<string[], string> pick = names =>
            {
                foreach (string n in names)
                {
                    var f = files.Where(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
                    if (f != null) return f.FullName;
                    string old = Path.Combine(cache, id + "_" + n);
                    if (File.Exists(old)) return old;
                }
                return null;
            };
            g.Cover = pick(new[] { "library_600x900.jpg", "library_capsule.jpg" });
            g.Hero = pick(new[] { "library_hero.jpg" });
            g.Logo = pick(new[] { "logo.png" });
            g.Header = pick(new[] { "header.jpg", "library_header.jpg" });
        }

        static IEnumerable<Game> Epic()
        {
            var list = new List<Game>();
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return list;
            foreach (string file in Directory.GetFiles(dir, "*.item"))
            {
                try
                {
                    var j = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }
                        .Deserialize<Dictionary<string, object>>(Read(file));
                    string app = Str(j, "AppName"), main = Str(j, "MainGameAppName"), folder = Str(j, "InstallLocation");
                    string exe = Str(j, "LaunchExecutable");
                    // Sin ejecutable, o con otro juego como principal, es un DLC o contenido extra.
                    if (app == "" || folder == "" || exe == "" || (main != "" && main != app)) continue;
                    if (!Directory.Exists(folder) || list.Any(g => g.Id == "epic:" + app)) continue;
                    list.Add(new Game
                    {
                        Id = "epic:" + app, Name = Str(j, "DisplayName"), Source = "Epic",
                        Launch = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(
                            Str(j, "CatalogNamespace") + ":" + Str(j, "CatalogItemId") + ":" + app) + "?action=launch&silent=true",
                        Folder = Path.GetFullPath(folder),
                        Image = Path.Combine(folder, exe)
                    });
                }
                catch (Exception) { } // un manifiesto raro no debe ocultar los demás
            }
            return list;
        }

        static string Str(Dictionary<string, object> j, string k)
        {
            object v; return j.TryGetValue(k, out v) && v is string ? (string)v : "";
        }

        public static Game FromFile(string file)
        {
            string target = file, args = "", startIn = null;
            if (Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                // Ni con WScript.Shell, que rechaza los nombres en japonés, ni con Shell.Application,
                // que no puede leer los del escritorio público.
                var link = (IShellLinkW)new ShellLink(); ((IPersistFile)link).Load(file, 0);
                target = Text((s, n) => link.GetPath(s, n, IntPtr.Zero, 0)); args = Text(link.GetArguments);
                startIn = Environment.ExpandEnvironmentVariables(Text(link.GetWorkingDirectory));
            }
            if (string.IsNullOrEmpty(target) || !File.Exists(target) ||
                !Path.GetExtension(target).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            return new Game
            {
                Id = "manual:" + (target + " " + args).Trim().ToLowerInvariant(),
                Name = Path.GetFileNameWithoutExtension(file), Source = "Manual",
                Launch = target, Args = args, StartIn = startIn, Folder = Path.GetDirectoryName(target), Image = target
            };
        }

        static string Text(Action<StringBuilder, int> read) { var s = new StringBuilder(4096); read(s, s.Capacity); return s.ToString(); }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW // en el orden de Windows, hasta el último que se usa
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, IntPtr data, uint flags);
            void GetIDList(out IntPtr p);
            void SetIDList(IntPtr p);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
        }

        /// Falso para carpetas compartidas (Escritorio, Windows...), donde un proceso
        /// cualquiera se confundiría con el juego.
        public static bool FolderIsSpecific(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            string f = folder.TrimEnd('\\');
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (f.Length <= 2 || (f + "\\").StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var shared = new[] {
                user, Path.Combine(user, "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) };
            return !shared.Any(s => string.Equals(s.TrimEnd('\\'), f, StringComparison.OrdinalIgnoreCase));
        }
    }
}
