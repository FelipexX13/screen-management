using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Rectangle = System.Drawing.Rectangle;

namespace ScreenManagement
{
    /// Pruebas con un solo monitor: las demás pantallas se simulan y las ventanas de la
    /// app se abren fuera de la vista. Cada parte es un proceso aparte, para correrlas a la vez:
    ///
    ///   Tests.exe todo     carpeta              todo en paralelo, con resumen
    ///   Tests.exe app      carpeta              todo menos el gestor de pantallas
    ///   Tests.exe logica   carpeta
    ///   Tests.exe partida  carpeta
    ///   Tests.exe interfaz carpeta [parte]
    ///   Tests.exe foto     carpeta escenario    guarda foto-escenario.png
    ///   Tests.exe gestor   carpeta [parte]      el gestor de pantallas (TestsPantallas.cs)
    ///   Tests.exe imagenes carpeta              las del README (TestsImagenes.cs)
    static partial class Tests
    {
        static readonly string[] Scenarios = {
            "una", "una-duplicada", "dos", "dos-laptop-elegido", "tres", "tres-vertical-elegida", "apiladas", "chica", "chica-tres", "chica-duplicada", "grande", "fondos",
            "busqueda", "sin-resultados", "vacia", "manual", "abriendo", "jugando", "aviso", "arrastrar", "titulo-largo",
            "cruzando", "dos-HD", "paletas" };

        static int failed;
        static string dir;
        static readonly List<string> Crashes = new List<string>();

        static void Check(string name, bool ok, string detail = null)
        {
            Console.WriteLine((ok ? "OK    " : "FALLA ") + name + (string.IsNullOrEmpty(detail) ? "" : "  [" + detail + "]"));
            if (!ok) failed++;
        }
        static void Info(string s) { Console.WriteLine("      " + s); }

        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length > 1 && a[0] == "juego") return FakeGame(a);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            if (a.Length < 2 || (a[0] == "foto" && a.Length < 3))
            {
                Console.WriteLine("Uso: Tests.exe todo|app|logica|partida|interfaz|gestor|imagenes carpeta   o   Tests.exe foto|gestor carpeta cual");
                Console.WriteLine("Escenarios: " + string.Join(", ", Scenarios));
                Console.WriteLine("Partes de interfaz: " + string.Join(", ", InterfaceParts));
                Console.WriteLine("Partes del gestor: " + string.Join(", ", ManagerParts));
                return 2;
            }
            dir = Path.GetFullPath(a[1]); Directory.CreateDirectory(dir);
            var parts = ManagerParts.Select(m => new[] { "gestor", m }); var views = InterfaceParts.Select(m => new[] { "interfaz", m });
            var app = new[] { new[] { "logica" } }.Concat(Scenarios.Select(s => new[] { "foto", s }));
            if (a[0] == "todo") return All(new[] { new[] { "partida" } }.Concat(views).Concat(parts).Concat(app));
            if (a[0] == "app") return All(new[] { new[] { "partida" } }.Concat(views).Concat(app));
            if (a.Length < 3 && (a[0] == "gestor" || a[0] == "interfaz")) return All(a[0] == "gestor" ? parts : views);

            if (a.Length < 3 && a[0] == "imagenes") return All(ImageParts.Select(m => new[] { "imagenes", m }));
            // Las pruebas buscan los textos en español; "idiomas" y las imágenes ponen el otro.
            Lang.Default = "es"; Lang.Use(null);
            string part = a.Length > 2 ? a[0] + "-" + a[2] : a[0];
            Config.Dir = Path.Combine(dir, "ajustes", part);
            if (Directory.Exists(Config.Dir)) Directory.Delete(Config.Dir, true);
            Directory.CreateDirectory(Config.Dir);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Console.WriteLine("FALLA error fuera de la ventana  [" + e.ExceptionObject + "]");
                Environment.Exit(99);
            };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            Dispatcher.CurrentDispatcher.UnhandledException += (s, e) => { Crashes.Add(e.Exception.ToString()); e.Handled = true; };
            try
            {
                if (a[0] == "logica") Logic();
                else if (a[0] == "partida") Matches();
                else if (a[0] == "interfaz") Interface(a[2]);
                else if (a[0] == "foto") Photo(a[2]);
                else if (a[0] == "gestor") Manager(a[2]);
                else if (a[0] == "imagenes") Images(a[2]);
                else { Console.WriteLine("No conozco la prueba " + a[0]); return 2; }
            }
            catch (Exception e) { Check("la prueba llega al final", false, e.ToString()); }
            if (Crashes.Count > 0) Check("sin errores dentro de la ventana", false, Crashes.Count + ": " + string.Join("\n---\n", Crashes.Distinct().Take(4)));
            foreach (string s in BindingErrors.Distinct().Take(8)) Check("sin errores de enlace en el diseño", false, s);
            Console.WriteLine(failed == 0 ? "TODO BIEN" : failed + " FALLAS");
            return failed;
        }

        // ---------- Todo a la vez ----------

        static int All(IEnumerable<string[]> list)
        {
            var clock = Stopwatch.StartNew(); var jobs = new ConcurrentQueue<string[]>(list);
            int bad = 0; var gate = new object();
            var workers = Enumerable.Range(0, Math.Max(4, Math.Min(9, Environment.ProcessorCount * 3 / 4))).Select(i =>
            {
                var t = new Thread(() =>
                {
                    string[] j;
                    while (jobs.TryDequeue(out j))
                    {
                        string name = string.Join("-", j); var own = Stopwatch.StartNew(); string text; int code;
                        using (var p = Process.Start(new ProcessStartInfo(Self, j[0] + " \"" + dir + "\"" + (j.Length > 1 ? " " + j[1] : ""))
                            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 }))
                        {
                            var reading = p.StandardOutput.ReadToEndAsync();
                            bool ended = p.WaitForExit(55000);
                            if (!ended) try { p.Kill(); } catch (InvalidOperationException) { }
                            text = reading.Wait(3000) ? reading.Result : ""; code = ended ? p.ExitCode : -1;
                            if (!ended) text += "FALLA no terminó en 55 segundos\n";
                        }
                        File.WriteAllText(Path.Combine(dir, name + ".txt"), text);
                        lock (gate)
                        {
                            if (code != 0) bad++;
                            Console.WriteLine((code == 0 ? "bien   " : "FALLA  ") + name + "  " + (own.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
                            foreach (string l in text.Split('\n').Where(l => l.StartsWith("FALLA") || l.StartsWith("AVISO"))) Console.WriteLine("         " + l.TrimEnd());
                        }
                    }
                });
                t.Start(); return t;
            }).ToList();
            foreach (var t in workers) t.Join();
            Console.WriteLine((bad == 0 ? "TODO BIEN" : bad + " PARTES CON FALLAS") + " en " + (clock.ElapsedMilliseconds / 1000) + " s. Detalle en " + dir);
            return bad;
        }

        static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

        // ---------- Pantallas y juegos simulados ----------

        static DisplayInfo D(int n, string id, string name, int x, int y, int w, int h, bool laptop = false)
        {
            return new DisplayInfo { Number = n, Id = id, Device = id, Name = name, Internal = laptop, Bounds = new Rectangle(x, y, w, h) };
        }
        static readonly DisplayInfo Laptop = D(1, "a", "Laptop", 0, 0, 1920, 1080, true);
        static readonly DisplayInfo Lg = D(2, "b", "LG ULTRAGEAR", 1920, -200, 2560, 1440);
        static readonly DisplayInfo Portrait = D(3, "c", "Samsung", -1080, -300, 1080, 1920);
        static readonly DisplayInfo Above = D(2, "b", "LG ULTRAGEAR", -320, -1440, 2560, 1440);
        static List<DisplayInfo> List(params DisplayInfo[] d) { return d.ToList(); }

        static List<Game> FakeGames()
        {
            string[] names = { "Hollow Knight", "Overcooked! 2", "Portal 2", "Dead Cells", "Ñandú Racing", "Among Us", "Terraria", "Celeste", "Hades",
                "Stardew Valley", "Cuphead", "Portal", "Rocket League", "20 Minutes Till Dawn", "El Señor de los Anillos: La Batalla por la Tierra Media II" };
            var real = Library.Scan();
            var list = new List<Game>();
            for (int i = 0; i < names.Length; i++)
            {
                var like = real.FirstOrDefault(g => g.Name == names[i]) ?? new Game();
                list.Add(new Game { Id = "falso:" + i, Name = names[i], Source = i % 5 == 1 ? "Epic" : "Steam", Launch = "falso://" + i, Folder = @"C:\no\existe\" + i,
                    Cover = like.Cover, Hero = like.Hero, Logo = like.Logo, Header = like.Header, LastPlayed = i < 10 ? 1766000000 - i * 200000 : 0 });
            }
            return list;
        }

        // ---------- Lógica ----------

        static void Logic()
        {
            var real = Displays.GetAll();
            foreach (var d in real) Info(d.Number + " " + d.Name + " " + d.Bounds + " laptop=" + d.Internal);
            Check("detecta las mismas pantallas que Windows", real.Count == Forms.Screen.AllScreens.Length && real[0].Bounds == Forms.Screen.AllScreens[0].Bounds);
            Check("Windows valida la configuración leída", Displays.ValidateCurrent() == 0);
            Info("hay otra pantalla sin extender: " + Displays.CanExtend());

            var modes = new Displays.ModeInfo[3];
            modes[0].infoType = 1; modes[0].width = 1920;
            modes[1].infoType = 1; modes[1].x = 1920; modes[1].y = -200; modes[1].width = 2560;
            modes[2].infoType = 2; modes[2].u1 = 77; modes[2].u2 = 88;
            Displays.Shift(modes, 1920, -200);
            Check("la elegida queda en 0,0 y la otra a su lado", modes[1].x == 0 && modes[1].y == 0 && modes[0].x == -1920 && modes[0].y == 200);
            Check("no toca los datos de frecuencia", modes[2].u1 == 77 && modes[2].u2 == 88);
            Displays.Shift(modes, -1920, 200);
            Check("al volver queda igual que antes", modes[0].x == 0 && modes[0].y == 0 && modes[1].x == 1920 && modes[1].y == -200);

            var A = new Rectangle(0, 0, 1920, 1080); var B = new Rectangle(1920, -200, 2560, 1440);
            Check("pantalla completa llena la nueva", Win.Place(A, A, B) == B);
            Check("ventana grande se ajusta", B.Contains(Win.Place(new Rectangle(10, 10, 1800, 1000), A, B)) && A.Contains(Win.Place(new Rectangle(2000, 0, 2500, 1300), B, A)));
            var bar = new Rectangle(1920, 1192, 2560, 48); var away = new System.Drawing.Point(500, 500);
            Check("la barra se atenúa solo en su pantalla", Taskbar.Dark(B, bar, away, true) && !Taskbar.Dark(A, bar, away, true));
            Check("se aclara con el ratón encima, tapada por un juego o escondida",
                !Taskbar.Dark(B, bar, new System.Drawing.Point(2000, 1200), true) && !Taskbar.Dark(B, bar, away, false) && !Taskbar.Dark(B, new Rectangle(1920, 1238, 2560, 48), away, true));
            Check("reconoce el monitor aunque cambie de puerto", Taskbar.Model(@"\\?\DISPLAY#AUSAA1D#5&1&0&UID8450#{e6f}") == "AUSAA1D" && Taskbar.Model(@"\\?\DISPLAY#AUSAA1D#4&2&0&UID69#{e6f}") == "AUSAA1D");
            Check("lee rutas de Steam", Library.Vdf("\"path\"\t\t\"D:\\\\Steam Library\"", "path") == "D:\\Steam Library");
            Check("carpetas compartidas no cuentan", !Library.FolderIsSpecific(@"C:\Windows\System32") && !Library.FolderIsSpecific(@"D:\") && Library.FolderIsSpecific(@"D:\Juegos\Halo"));

            Check("la búsqueda ignora signos, tildes y mayúsculas",
                Tile.Normalize("Overcooked! 2") == Tile.Normalize("overcooked 2") && Tile.Normalize("Ñandú") == "nandu" && Tile.Normalize("PORTAL®  2") == "portal2");
            Check("los títulos en otros alfabetos también se buscan", Tile.Normalize("ドキドキ文芸部！").Length > 0 && Tile.Normalize("Ведьмак 3").Length > 0);

            RealLibrary();
            Colors();
            Settings();
            Geometry();

            var clock = Stopwatch.StartNew();
            var papers = Wallpaper.Load(real);
            Info("fondo de escritorio: " + (papers.Count == 0 ? "no encontrado" : string.Join(", ", papers.Values.Select(p => p.PixelWidth + "x" + p.PixelHeight))) + " en " + clock.ElapsedMilliseconds + " ms");
            Check("los fondos se pueden usar desde la ventana", papers.Values.All(p => p.IsFrozen));
        }

        static void RealLibrary()
        {
            var clock = Stopwatch.StartNew();
            var games = Library.Scan();
            var steam = games.Where(g => g.Source == "Steam").ToList();
            Info("juegos: Steam " + steam.Count + ", Epic " + games.Count(g => g.Source == "Epic") + ", en " + clock.ElapsedMilliseconds + " ms");
            Info("con portada " + steam.Count(g => File.Exists(g.Cover)) + ", con fondo " + steam.Count(g => File.Exists(g.Hero)) + ", con logo " + steam.Count(g => File.Exists(g.Logo)) + ", con fecha " + steam.Count(g => g.LastPlayed > 0));
            Info("sin portada: " + string.Join(", ", games.Where(g => !File.Exists(g.Cover)).Select(g => g.Name)));
            var twice = games.GroupBy(g => g.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Check("ningún juego sale dos veces", twice.Count == 0, string.Join(", ", twice));
            var named = games.GroupBy(g => g.Name + "|" + g.Source).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (named.Count > 0) Console.WriteLine("AVISO mismo nombre con distinto id: " + string.Join(", ", named));
            Check("todos tienen nombre, enlace y carpeta", games.All(g => !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrEmpty(g.Launch) && Directory.Exists(g.Folder)));
            Check("los nombres vienen sin marcas registradas", games.All(g => g.Name.IndexOfAny(new[] { '\u00AE', '\u2122', '\u00A9' }) < 0));
            Check("las rutas de arte existen", steam.All(g => new[] { g.Cover, g.Hero, g.Logo, g.Header }.All(f => f == null || File.Exists(f))));
            Check("casi todos los de Steam traen portada y fondo", steam.Count == 0 || (steam.Count(g => g.Cover != null) >= steam.Count * .8 && steam.Count(g => g.Hero != null) >= steam.Count * .8));
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            Check("las fechas de juego tienen sentido", games.All(g => g.LastPlayed == 0 || (g.LastPlayed > 1000000000 && g.LastPlayed <= now + 86400)));
            Info("últimos jugados: " + string.Join(", ", games.OrderByDescending(g => g.LastPlayed).Take(5).Select(g => g.Name)));

            // El arte completo de varios juegos, como lo carga la ventana al elegirlos.
            var some = games.Where((g, i) => i % Math.Max(1, games.Count / 24) == 0).ToList(); long slow = 0; string slowest = "", broken = "";
            clock.Restart();
            foreach (var g in some)
            {
                long t = clock.ElapsedMilliseconds;
                try
                {
                    var art = Art.Load(g);
                    if (art.HaloWide == null || art.HaloTall == null || art.Palette == null || !art.HaloWide.IsFrozen || !art.HaloTall.IsFrozen) broken += g.Name + " (incompleto); ";
                    if (g.Hero != null && art.Wide == null) broken += g.Name + " (fondo ilegible); ";
                }
                catch (Exception e) { broken += g.Name + ": " + e.Message + "; "; }
                t = clock.ElapsedMilliseconds - t; if (t > slow) { slow = t; slowest = g.Name; }
            }
            Check("carga el arte de " + some.Count + " juegos", broken == "", broken);
            if (some.Count > 0) Info("arte: promedio " + clock.ElapsedMilliseconds / some.Count + " ms, el más lento " + slow + " ms (" + slowest + ")");
        }

        static void Colors()
        {
            // Bg 0, Raised 1, Hover 2, Line 3, Soft 4, Text 5, Accent 6, AccentHover 7, OnAccent 8
            var rules = new[] {
                new { Name = "texto sobre fondo", F = 5, B = 0, Min = 4.5 }, new { Name = "texto sobre botón", F = 5, B = 1, Min = 4.5 },
                new { Name = "texto sobre botón señalado", F = 5, B = 2, Min = 4.5 }, new { Name = "texto sobre orden elegido", F = 5, B = 3, Min = 4.5 },
                new { Name = "texto suave sobre fondo", F = 4, B = 0, Min = 4.5 }, new { Name = "texto suave sobre botón", F = 4, B = 1, Min = 4.5 },
                new { Name = "texto suave sobre botón señalado", F = 4, B = 2, Min = 4.5 },
                new { Name = "letra de Jugar", F = 8, B = 6, Min = 4.5 }, new { Name = "letra de Jugar señalado", F = 8, B = 7, Min = 4.5 },
                new { Name = "color del juego sobre fondo", F = 6, B = 0, Min = 3.0 }, new { Name = "color del juego sobre botón", F = 6, B = 1, Min = 3.0 } };
            foreach (var r in rules)
            {
                double worst = 99; string where = "";
                for (int h = 0; h < 360; h += 9)
                    foreach (double s in new[] { 0, .5, 1 })
                    {
                        var c = new Palette(h, s).Colors; double k = Palette.Contrast(c[r.F], c[r.B]);
                        if (k < worst) { worst = k; where = "tono " + h + ", fuerza " + s; }
                    }
                Check("contraste: " + r.Name, worst >= r.Min, worst.ToString("0.0", CultureInfo.InvariantCulture) + " a 1 en " + where);
            }
            Check("un arte de un solo color da ese color", Hue(Palette.From(Flat(200, 30, 30)).Colors[6]) == "rojo" && Hue(Palette.From(Flat(30, 60, 220)).Colors[6]) == "azul" && Hue(Palette.From(Flat(40, 170, 60)).Colors[6]) == "verde");
            var gray = Palette.From(Flat(120, 120, 120)).Colors[6];
            Check("un arte gris no inventa color", Math.Max(gray.R, Math.Max(gray.G, gray.B)) - Math.Min(gray.R, Math.Min(gray.G, gray.B)) < 12, gray.ToString());
        }
        static string Hue(Color c) { return c.R > c.G && c.R > c.B ? "rojo" : c.B > c.R && c.B > c.G ? "azul" : c.G > c.R && c.G > c.B ? "verde" : "otro"; }
        static BitmapSource Flat(byte r, byte g, byte b)
        {
            var px = new byte[80 * 45 * 4]; for (int i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
            var s = BitmapSource.Create(80, 45, 96, 96, PixelFormats.Bgra32, null, px, 320); s.Freeze(); return s;
        }

        static void Settings()
        {
            var c = Config.Load(); c.Manual.Add(new Game { Id = "x", Name = "Ñandú", Source = "Manual" });
            c.Prefs["x"] = new GamePrefs { Display = @"\\?\DISPLAY#GSM", MoveOnly = true, LastPlayed = 1766000000 }; c.ByName = true; c.Width = 1100.5; c.Save(); c.Save();
            var r = Config.Load();
            Check("guarda y lee ajustes", r.Manual[0].Name == "Ñandú" && r.Prefs["x"].Display == @"\\?\DISPLAY#GSM" && r.Prefs["x"].MoveOnly && r.Prefs["x"].LastPlayed == 1766000000 && r.ByName && r.Width == 1100.5);

            string file = Path.Combine(Config.Dir, "config.json");
            File.WriteAllText(file, "{\"Manual\":[{\"Id\":\"manual:c:\\\\juegos\\\\halo.exe\",\"Name\":\"Halo\",\"Source\":\"Manual\",\"Launch\":\"C:\\\\Juegos\\\\Halo.exe\",\"Args\":\"\",\"Folder\":\"C:\\\\Juegos\",\"Image\":\"C:\\\\Juegos\\\\Halo.exe\"}]," +
                "\"Prefs\":{\"steam:620\":{\"Display\":\"\\\\\\\\?\\\\DISPLAY#1\",\"MoveOnly\":true}},\"LastDisplay\":\"\\\\\\\\?\\\\DISPLAY#1\"}");
            r = Config.Load();
            Check("lee los ajustes de la primera versión", r.Manual.Count == 1 && r.Manual[0].Launch == @"C:\Juegos\Halo.exe" && r.Prefs["steam:620"].MoveOnly && r.Prefs["steam:620"].LastPlayed == 0 && r.LastDisplay == @"\\?\DISPLAY#1" && r.Width == 0);
            File.WriteAllText(file, "{\"Manual\":[{"); r = Config.Load();
            Check("un archivo dañado no pierde los juegos: usa la copia anterior", r.Manual.Count == 1 && r.Manual[0].Name == "Ñandú");
            File.WriteAllText(file + ".bak", "{"); r = Config.Load();
            Check("con los dos dañados abre igual, de cero", r.Manual.Count == 0);
            File.Delete(file); File.Delete(file + ".bak");

            string own = Config.Dir, old = own + "-viejo"; Config.Dir = own + "-nuevo";
            foreach (string d in new[] { old, Config.Dir }) if (Directory.Exists(d)) Directory.Delete(d, true);
            Directory.CreateDirectory(old); File.WriteAllText(Path.Combine(old, "config.json"), "{\"ByName\":true}");
            Config.Inherit(old);
            Check("conserva los ajustes del nombre anterior", Config.Load().ByName && !Directory.Exists(old));
            Directory.CreateDirectory(old); File.WriteAllText(Path.Combine(old, "config.json"), "{}"); Config.Inherit(old);
            Check("no pisa los ajustes que ya hay", Config.Load().ByName && Directory.Exists(old));
            Config.Dir = own;
        }

        static void Geometry()
        {
            var layouts = new Dictionary<string, List<DisplayInfo>> {
                { "una", List(Laptop) }, { "dos", List(Laptop, Lg) }, { "tres", List(Portrait, Laptop, Lg) }, { "apiladas", List(Laptop, Above) },
                { "una vertical", List(D(1, "v", "Samsung", 0, 0, 1080, 1920)) },
                { "panorámica con laptop abajo", List(D(1, "p", "Dell", 0, 0, 3440, 1440), D(2, "l", "Laptop", 760, 1440, 1920, 1080, true)) },
                { "cuatro en fila", List(D(1, "1", "Uno", 0, 0, 1920, 1080), D(2, "2", "Dos", 1920, 0, 1920, 1080), D(3, "3", "Tres", 3840, 0, 1920, 1080), D(4, "4", "Laptop", 5760, 300, 1366, 768, true)) },
                { "4K con laptop", List(D(1, "k", "Samsung 4K", 0, 0, 3840, 2160), D(2, "l", "Laptop", 3840, 1080, 1920, 1080, true)) } };
            var sizes = new[] { new Size(440, 170), new Size(480, 210), new Size(620, 260), new Size(774, 300), new Size(900, 420), new Size(1450, 500) };
            foreach (var l in layouts)
            {
                var errors = new List<string>(); double smallest = 9999; string at = "";
                foreach (var s in sizes)
                {
                    var map = new ScreenMap(); map.SetDisplays(l.Value); map.Select(l.Value[0].Id);
                    map.Measure(s); map.Arrange(new Rect(s)); map.UpdateLayout();
                    var boxes = Descendants<RadioButton>(map).Select(b => new Rect(Canvas.GetLeft(b), Canvas.GetTop(b), b.Width, b.Height)).ToList();
                    string size = " a " + s.Width + "x" + s.Height;
                    if (boxes.Count != l.Value.Count) { errors.Add("dibuja " + boxes.Count + size); continue; }
                    var all = new Rect(-.5, -.5, s.Width + 1, s.Height + 1);
                    for (int i = 0; i < boxes.Count; i++)
                    {
                        var b = boxes[i]; var real = l.Value[i].Bounds;
                        if (!all.Contains(b)) errors.Add(l.Value[i].Name + " se sale" + size + ": " + b);
                        if (b.Width < smallest) { smallest = b.Width; at = l.Value[i].Name + size; }
                        double shape = (b.Width / b.Height) / ((double)real.Width / real.Height);
                        if (b.Height > 60 && (shape < .8 || shape > 1.25)) errors.Add(l.Value[i].Name + " deformada" + size + " (" + shape.ToString("0.00") + ")");
                        for (int j = i + 1; j < boxes.Count; j++) if (Area(b, boxes[j]) > 1) errors.Add(l.Value[i].Name + " tapa a " + l.Value[j].Name + size);
                    }
                    // Las bases de los monitores: no se salen por abajo ni tapan otra pantalla.
                    foreach (var e in ((Canvas)map.Children[1]).Children.OfType<Border>())
                    {
                        var r = new Rect(Canvas.GetLeft(e), Canvas.GetTop(e), e.Width, e.Height);
                        if (boxes.Any(b => Math.Abs(b.X - r.X) < .1 && Math.Abs(b.Y - r.Y) < .1)) continue;
                        if (r.Bottom > s.Height + .5 || r.Left < -9.5 || r.Right > s.Width + 9.5) errors.Add("una base se sale" + size + ": " + r);
                        int over = boxes.Count(b => Area(b, r) > 1 && r.Height > 6 ? Rect.Intersect(b, r).Height > 3 : false);
                        if (over > 0) errors.Add("una base tapa una pantalla" + size);
                    }
                }
                Check("dibujo de pantallas: " + l.Key, errors.Count == 0, string.Join("; ", errors.Take(6)) + (errors.Count == 0 ? "la más angosta mide " + smallest + " (" + at + ")" : ""));
            }
        }
        static double Area(Rect a, Rect b) { var i = Rect.Intersect(a, b); return i.IsEmpty ? 0 : i.Width * i.Height; }

        // ---------- Partida con juegos falsos ----------

        class Match
        {
            public Session Session; public int Shown; public string End = ""; public bool Problem; public string Log;
            public readonly ManualResetEvent Done = new ManualResetEvent(false);
            public readonly List<string> Notices = new List<string>();
        }

        static readonly List<string> GameNames = new List<string>();

        /// Copia de este programa que hace de juego, sin consola.
        static Game MakeGame(string name, string args)
        {
            string folder = Path.Combine(dir, "juegos-" + Process.GetCurrentProcess().Id, name); Directory.CreateDirectory(folder);
            string exe = Path.Combine(folder, name + ".exe");
            var data = File.ReadAllBytes(Self); data[BitConverter.ToInt32(data, 0x3C) + 0x5C] = 2; File.WriteAllBytes(exe, data);
            GameNames.Add(name);
            var g = Library.FromFile(exe); g.Args = args.Replace("LOG", "\"" + Path.Combine(folder, "pos.txt") + "\""); return g;
        }

        static Match Begin(Game g, string display, double enforce = 15)
        {
            var m = new Match { Log = Path.Combine(g.Folder ?? dir, "pos.txt") };
            var s = new Session(g, display, true) { GraceClosed = 1.5, GraceNoWindow = 6, EnforceFor = enforce };
            s.Notice += x => { lock (m.Notices) m.Notices.Add(x); };
            s.Shown += h => Interlocked.Increment(ref m.Shown);
            s.Finished += (x, bad) => { m.End = x; m.Problem = bad; m.Done.Set(); };
            m.Session = s; s.Start(); return m;
        }

        static Rectangle ReadPos(string file)
        {
            if (!File.Exists(file)) return Rectangle.Empty;
            var n = File.ReadAllText(file).Split(',').Select(int.Parse).ToArray(); return new Rectangle(n[0], n[1], n[2], n[3]);
        }

        static void Matches()
        {
            // La segunda pantalla es la mitad derecha de la primera; los juegos abren en la izquierda.
            var s = Forms.Screen.PrimaryScreen.Bounds;
            var left = D(1, "L", "Izquierda", 0, 0, s.Width / 2, s.Height); var right = D(2, "R", "Derecha", s.Width / 2, 0, s.Width / 2, s.Height);
            Displays.Override = () => List(left, right);

            var normal = MakeGame("JuegoNormal", "juego lanzador LOG 4500 simple");
            var second = MakeGame("JuegoDosVentanas", "juego ventana LOG 5500 segunda");
            var back = MakeGame("JuegoDevuelto", "juego ventana LOG 6000 vuelve");
            var helped = MakeGame("JuegoConAyudante", "juego ventana LOG 3500 simple");
            var silent = MakeGame("JuegoMudo", "juego mudo 14000");
            var stubborn = MakeGame("JuegoQueNoAbre", "juego mudo 1000");
            using (Process.Start(new ProcessStartInfo(helped.Launch, "juego mudo 14000") { UseShellExecute = true })) { }
            Thread.Sleep(700);

            var mNormal = Begin(normal, "R"); var mSecond = Begin(second, "R"); var mBack = Begin(back, "R", 1.2); var mHelped = Begin(helped, "R");
            var mSilent = Begin(silent, "R"); var mStubborn = Begin(stubborn, "R");
            var mMissing = Begin(new Game { Name = "NoExiste", Source = "Manual", Launch = @"C:\no\existe.exe", Folder = @"C:\no" }, "R");
            var mGone = Begin(normal, "desconectada");

            Check("si no existe, lo avisa como problema", mMissing.Done.WaitOne(8000) && mMissing.Problem && mMissing.End.StartsWith("No se pudo abrir") && mMissing.Shown == 0, mMissing.End);
            Check("si la pantalla ya no está, lo avisa", mGone.Done.WaitOne(3000) && mGone.Problem && mGone.End.Contains("no está conectada"), mGone.End);
            Thread.Sleep(1200);
            var clock = Stopwatch.StartNew(); mSilent.Session.Stop();
            Check("cancelar mientras abre responde enseguida", mSilent.Done.WaitOne(3000) && clock.ElapsedMilliseconds < 1500 && !mSilent.Problem && mSilent.Shown == 0, mSilent.End + " en " + clock.ElapsedMilliseconds + " ms");

            Check("la partida termina sola al cerrar el juego", mNormal.Done.WaitOne(20000) && !mNormal.Problem, mNormal.End);
            var p = ReadPos(mNormal.Log);
            Check("la ventana quedó en la pantalla elegida, aunque la abra otro proceso", Win.IsOn(p, right.Bounds), p.ToString());
            Check("avisa una sola vez que el juego apareció", mNormal.Shown == 1, mNormal.Shown + " veces");

            Check("un juego con una segunda ventana también termina bien", mSecond.Done.WaitOne(20000) && !mSecond.Problem, mSecond.End);
            var p2 = ReadPos(mSecond.Log + ".2");
            Check("la segunda ventana también se pasa", Win.IsOn(ReadPos(mSecond.Log), right.Bounds) && Win.IsOn(p2, right.Bounds), p2.ToString());
            Check("y aun así avisa una sola vez", mSecond.Shown == 1, mSecond.Shown + " veces");

            Check("si la mueves tú después, no la devuelve", mBack.Done.WaitOne(20000) && Win.IsOn(ReadPos(mBack.Log + ".antes"), right.Bounds) && Win.IsOn(ReadPos(mBack.Log), left.Bounds),
                "antes " + ReadPos(mBack.Log + ".antes") + ", al final " + ReadPos(mBack.Log));
            Check("un ayudante que ya corría no alarga la partida", mHelped.Done.WaitOne(20000) && !mHelped.Problem && mHelped.Shown == 1, mHelped.End);
            Check("si el juego se cierra sin mostrar ventana, la partida acaba", mStubborn.Done.WaitOne(15000) && mStubborn.Shown == 0, mStubborn.End + (mStubborn.Problem ? " (como problema)" : " (sin marcarlo como problema)"));
            Check("ningún aviso inesperado", new[] { mNormal, mSecond, mBack, mHelped }.All(m => m.Notices.Count == 0), string.Join(" | ", new[] { mNormal, mSecond, mBack, mHelped }.SelectMany(m => m.Notices)));
            Check("no queda pendiente devolver ninguna pantalla", !File.Exists(Path.Combine(Config.Dir, "pantalla-original.txt")));

            // Solo los procesos que abrió esta prueba.
            string mine = Path.Combine(dir, "juegos-" + Process.GetCurrentProcess().Id) + "\\";
            foreach (string n in GameNames.Distinct())
                foreach (var x in Process.GetProcessesByName(n))
                    using (x) if (Win.PathOf(x.Id).StartsWith(mine, StringComparison.OrdinalIgnoreCase)) try { x.Kill(); x.WaitForExit(2000); } catch (Exception) { }
            try { Directory.Delete(mine, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // No roba el foco: quien usa el PC puede seguir escribiendo.
        class QuietForm : Forms.Form { protected override bool ShowWithoutActivation { get { return true; } } }

        static int FakeGame(string[] a)
        {
            if (a[1] == "mudo") { Thread.Sleep(int.Parse(a[2])); return 0; }
            if (a[1] == "lanzador")
            {
                using (Process.Start(new ProcessStartInfo(Self, "juego ventana \"" + a[2] + "\" " + a[3] + " " + a[4]) { UseShellExecute = true })) { }
                return 0;
            }
            string log = a[2]; int life = int.Parse(a[3]); string kind = a[4];
            Func<Forms.Form, string> pos = x => x.Left + "," + x.Top + "," + x.Width + "," + x.Height;
            Action<int, Action> after = (ms, act) => { var t = new Forms.Timer { Interval = ms }; t.Tick += delegate { t.Dispose(); act(); }; t.Start(); };
            var f = new QuietForm { Text = "Juego falso", StartPosition = Forms.FormStartPosition.Manual, Bounds = new Rectangle(20, 20, 420, 260) };
            if (kind == "segunda") after(1800, delegate
            {
                var g = new QuietForm { Text = "Juego falso 2", StartPosition = Forms.FormStartPosition.Manual, Bounds = new Rectangle(60, 340, 420, 260) };
                g.Show(); after(life - 2000, delegate { File.WriteAllText(log + ".2", pos(g)); });
            });
            if (kind == "vuelve") after(3000, delegate { File.WriteAllText(log + ".antes", pos(f)); f.Location = new System.Drawing.Point(20, 20); });
            after(life, delegate { File.WriteAllText(log, pos(f)); f.Close(); });
            Forms.Application.Run(f); return 0;
        }

        // ---------- Manejo de la ventana ----------

        static readonly List<string> BindingErrors = new List<string>();
        class BindingListener : TraceListener
        {
            readonly StringBuilder line = new StringBuilder();
            public override void Write(string s) { line.Append(s); }
            public override void WriteLine(string s) { line.Append(s); lock (BindingErrors) BindingErrors.Add(line.ToString()); line.Length = 0; }
        }

        static MainWindow Open(double w, double h)
        {
            if (Application.Current == null)
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                PresentationTraceSources.Refresh();
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
                PresentationTraceSources.DataBindingSource.Listeners.Add(new BindingListener());
            }
            MainWindow.Testing = true;
            var m = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 60, Width = w, Height = h, ShowActivated = false, ShowInTaskbar = false };
            m.Show(); return m;
        }

        static void Pump(int ms)
        {
            var f = new DispatcherFrame(); var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
        }
        static bool Until(Func<bool> ok, int ms)
        {
            var c = Stopwatch.StartNew();
            while (!ok()) { if (c.ElapsedMilliseconds > ms) return false; Pump(25); }
            return true;
        }

        static IEnumerable<T> Descendants<T>(DependencyObject o) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var c = VisualTreeHelper.GetChild(o, i);
                if (c is T) yield return (T)c;
                foreach (var x in Descendants<T>(c)) yield return x;
            }
        }

        // Igual que un clic de verdad: cambia el estado y avisa.
        static void Click(ButtonBase b) { typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(b, null); Pump(60); }

        // Teclas solo para esta ventana: el teclado real no se toca.
        static void Press(MainWindow w, Key k, bool ctrl, bool shift = false, UIElement on = null)
        {
            var old = new byte[256]; GetKeyboardState(old);
            var st = new byte[256]; if (ctrl) { st[0x11] = 0x80; st[0xA2] = 0x80; } if (shift) { st[0x10] = 0x80; st[0xA0] = 0x80; }
            SetKeyboardState(st);
            try
            {
                var target = on ?? Keyboard.FocusedElement as UIElement; if (target == null || Window.GetWindow(target) != w) target = w;
                foreach (var ev in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                {
                    var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), Environment.TickCount, k) { RoutedEvent = ev };
                    target.RaiseEvent(e); if (e.Handled) break;
                }
            }
            finally { SetKeyboardState(old); }
            Pump(60);
        }
        static void Type(MainWindow w, string text)
        {
            foreach (char c in text)
            {
                var target = Keyboard.FocusedElement as UIElement; if (target == null || Window.GetWindow(target) != w) target = w.Find<ListBox>("Games");
                TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, target, c.ToString()));
                Pump(20);
            }
            Pump(60);
        }

        /// Avisa a la app que Windows cambió las pantallas, sin cambiarlas.
        static void Replug(List<DisplayInfo> now) { Displays.Override = () => now; Announce(); }
        static void Announce()
        {
            const BindingFlags f = BindingFlags.Static | BindingFlags.NonPublic;
            var t = typeof(SystemEvents); var key = t.GetFields(f).First(x => x.Name.IndexOf("OnDisplaySettingsChangedEvent", StringComparison.OrdinalIgnoreCase) >= 0).GetValue(null);
            t.GetMethods(f).First(m => m.Name == "RaiseEvent" && m.GetParameters().Length == 3).Invoke(null, new[] { false, key, new object[] { null, EventArgs.Empty } });
            Pump(300);
        }

        static List<string> Shown(MainWindow w) { return w.Find<ListBox>("Games").Items.Cast<Tile>().Where(t => t.Shown).Select(t => t.Name).ToList(); }
        static string PlayText(MainWindow w) { return w.Find<TextBlock>("PlayText").Text; }
        static bool Seen(FrameworkElement e) { return e.Visibility == Visibility.Visible; }

        static readonly string[] InterfaceParts = { "elegir", "buscar", "lista", "pantallas", "tamanos-1", "tamanos-2", "tamanos-3", "idiomas" };
        static List<Game> fake;
        static string IdOf(string game) { return fake.First(g => g.Name == game).Id; }

        static void Interface(string part)
        {
            fake = FakeGames(); Library.Override = () => fake.ToList(); Displays.OverrideCanExtend = false; Displays.Override = () => List(Laptop, Lg);
            var clock = Stopwatch.StartNew(); var w = Open(1200, 760);
            Check("abre y queda lista", Until(() => w.Ready, 12000), clock.ElapsedMilliseconds + " ms"); Pump(300);
            var sizes = new[] { new Size(880, 600), new Size(960, 640), new Size(1024, 700), new Size(1200, 672), new Size(1280, 672), new Size(1366, 728), new Size(1600, 860), new Size(1920, 1040), new Size(880, 600) };
            switch (part)
            {
                case "elegir": Choosing(w); break;
                case "buscar": Searching(w); break;
                case "lista": w = Listing(w); break;
                case "pantallas": Plugging(w); break;
                case "tamanos-1": case "tamanos-2": case "tamanos-3":
                    int n = part[part.Length - 1] - '1'; Fitting(w, sizes.Skip(n * 3).Take(3), n == 2); break;
                case "idiomas": Languages(w); break;
                default: Check("conozco la parte " + part, false); break;
            }
            w.Close(); Pump(200);
        }

        static void Choosing(MainWindow w)
        {
            var play = w.Find<Button>("Play"); int total = fake.Count;
            Check("muestra todos los juegos", Shown(w).Count == total, Shown(w).Count + " de " + total);
            Check("empieza en el último jugado", w.Current != null && w.Current.Name == "Hollow Knight", w.Current == null ? "ninguno" : w.Current.Name);
            Check("ordena por recientes", Shown(w).Take(4).SequenceEqual(fake.Take(4).Select(g => g.Name)), string.Join(", ", Shown(w).Take(5)));
            Check("propone la pantalla externa", w.Map.SelectedId == "b" && PlayText(w).Contains("LG ULTRAGEAR") && play.IsEnabled, PlayText(w));

            // Recordar la pantalla de cada juego.
            w.Pick("a"); Pump(100);
            Check("elegir otra pantalla cambia el botón", w.Map.SelectedId == "a" && PlayText(w).IndexOf("laptop", StringComparison.OrdinalIgnoreCase) >= 0, PlayText(w));
            w.Choose(IdOf("Portal 2")); Until(() => w.Ready, 4000);
            Check("un juego nuevo propone la última pantalla usada", w.Map.SelectedId == "a" && w.Current.Name == "Portal 2");
            w.Pick("b"); w.Choose(IdOf("Hollow Knight")); Until(() => w.Ready, 4000);
            Check("cada juego recuerda su pantalla", w.Map.SelectedId == "a");
            w.Choose(IdOf("Portal 2")); Pump(100); Check("y el otro la suya", w.Map.SelectedId == "b");
            Check("el título es el del juego elegido", w.Find<TextBlock>("GameTitle").Text == "Portal 2", w.Find<TextBlock>("GameTitle").Text);

            Press(w, Key.D1, true); Check("Ctrl + 1 elige la pantalla 1", w.Map.SelectedId == "a", w.Map.SelectedId);
            Press(w, Key.D2, true); Check("Ctrl + 2 elige la pantalla 2", w.Map.SelectedId == "b", w.Map.SelectedId);
            Press(w, Key.D3, true); Check("Ctrl + 3 no hace nada si no existe", w.Map.SelectedId == "b", w.Map.SelectedId);
            var radios = Descendants<RadioButton>(w.Map).ToList();
            Click(radios[0]); Check("clic en el dibujo elige esa pantalla", w.Map.SelectedId == "a" && radios[0].IsChecked == true && radios[1].IsChecked == false);
            Click(radios[0]); Check("un segundo clic no la suelta", w.Map.SelectedId == "a" && radios[0].IsChecked == true);
        }

        static void Searching(MainWindow w)
        {
            var search = w.Find<TextBox>("Search"); var play = w.Find<Button>("Play"); int total = fake.Count;
            search.Text = "overcooked 2"; Pump(120);
            Check("buscar filtra y elige", Shown(w).Count == 1 && w.Current != null && w.Current.Name == "Overcooked! 2", string.Join(", ", Shown(w)));
            search.Text = "nandu"; Pump(120); Check("buscar sin tildes ni eñes", w.Current != null && w.Current.Name == "Ñandú Racing");
            search.Text = "cells"; Pump(120); Check("busca también en medio del nombre", w.Current != null && w.Current.Name == "Dead Cells");
            search.Text = "e"; Pump(120); Check("al buscar prefiere el que empieza así", w.Current != null && w.Current.Name.StartsWith("El Señor"), w.Current == null ? "ninguno" : w.Current.Name);
            search.Text = "zzzz"; Pump(120);
            Check("sin resultados lo dice", Shown(w).Count == 0 && Seen(w.Find<FrameworkElement>("Empty")) && w.Find<TextBlock>("EmptyTitle").Text.Length > 0, w.Find<TextBlock>("EmptyTitle").Text);
            Check("sin resultados no deja jugar a ciegas", w.Current == null || !play.IsEnabled, "elegido: " + (w.Current == null ? "ninguno" : w.Current.Name) + ", Jugar activo: " + play.IsEnabled);
            Click(w.Find<Button>("EmptyButton"));
            Check("el botón de sin resultados borra la búsqueda", search.Text == "" && Shown(w).Count == total && !Seen(w.Find<FrameworkElement>("Empty")));
            Check("al volver hay un juego elegido", w.Current != null && play.IsEnabled);

            w.Choose(IdOf("Celeste")); Until(() => w.Ready, 4000);
            var games = w.Find<ListBox>("Games"); games.Focus(); Pump(50);
            Type(w, "had"); Check("escribir en cualquier parte busca", search.Text == "had" && w.Current != null && w.Current.Name == "Hades", "\"" + search.Text + "\"");
            Press(w, Key.Escape, false); Check("Escape borra la búsqueda y conserva el juego", search.Text == "" && Shown(w).Count == total && w.Current != null && w.Current.Name == "Hades");
            search.Text = "portal"; Pump(100); Check("aparece la equis de borrar", Seen(w.Find<FrameworkElement>("Clear")));
            Click(w.Find<Button>("Clear")); Check("la equis borra", search.Text == "" && !Seen(w.Find<FrameworkElement>("Clear")));
        }

        static MainWindow Listing(MainWindow w)
        {
            var search = w.Find<TextBox>("Search"); int total = fake.Count;
            w.Choose(IdOf("Hollow Knight")); w.Pick("a"); w.Choose(IdOf("Portal 2")); w.Pick("b"); Until(() => w.Ready, 4000);
            Click(w.Find<RadioButton>("ByName")); Pump(200);
            Check("ordena de la A a la Z", Shown(w).SequenceEqual(fake.Select(g => g.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)), string.Join(", ", Shown(w).Take(4)));
            Check("ordenar conserva el juego", w.Current != null && w.Current.Name.StartsWith("Portal"), w.Current == null ? "ninguno" : w.Current.Name);

            // Agregar y quitar.
            string txt = Path.Combine(Config.Dir, "nota.txt"); File.WriteAllText(txt, "x"); w.AddFile(txt); Pump(200);
            Check("un archivo que no es juego se rechaza con aviso", Shown(w).Count == total && Seen(w.Find<FrameworkElement>("ToastBox")), w.Find<TextBlock>("ToastText").Text);
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe");
            search.Text = "portal"; Pump(80); w.AddFile(exe); Until(() => w.Ready, 4000); Pump(150);
            Check("agrega un juego y lo deja elegido", Shown(w).Count == total + 1 && w.Current != null && w.Current.Name == "regedit" && search.Text == "", w.Current == null ? "ninguno" : w.Current.Name);
            Check("solo los agregados se pueden quitar", Seen(w.Find<FrameworkElement>("Remove")));
            w.AddFile(exe); Pump(200); Check("agregarlo otra vez no lo repite", Shown(w).Count == total + 1);
            w.Pick("a"); Pump(60);

            // Cerrar y volver a abrir.
            w.Close(); Pump(100); w = Open(1200, 760);
            Check("vuelve a abrir", Until(() => w.Ready, 12000)); Pump(150);
            Check("recuerda el juego agregado y el orden", Shown(w).Contains("regedit") && w.Find<RadioButton>("ByName").IsChecked == true && Shown(w)[0].StartsWith("20 "), string.Join(", ", Shown(w).Take(3)));
            w.Choose(IdOf("Hollow Knight")); Pump(100); string one = w.Map.SelectedId; w.Choose(IdOf("Portal 2")); Pump(100);
            Check("recuerda la pantalla de cada juego al reabrir", one == "a" && w.Map.SelectedId == "b", one + ", " + w.Map.SelectedId);
            Check("los de tienda no muestran Quitar", !Seen(w.Find<FrameworkElement>("Remove")));
            var manual = w.Tiles.First(t => t.Name == "regedit"); w.Choose(manual.Game.Id); Pump(100);
            Click(w.Find<Button>("Remove")); Pump(200);
            Check("quita el juego agregado", !Shown(w).Contains("regedit") && w.Current != null && Config.Load().Manual.Count == 0, w.Current == null ? "ninguno elegido" : w.Current.Name);
            Click(w.Find<RadioButton>("Recent")); Pump(150); Check("vuelve a recientes", Shown(w)[0] == "Hollow Knight");
            return w;
        }

        static void Plugging(MainWindow w)
        {
            // Desconectar y conectar pantallas con la app abierta.
            w.Choose(IdOf("Portal 2")); w.Pick("b"); Pump(100);
            Replug(List(Laptop));
            Check("al desconectar la elegida pasa a la que queda", w.Map.Displays.Count == 1 && w.Map.SelectedId == "a" && PlayText(w).IndexOf("laptop", StringComparison.OrdinalIgnoreCase) >= 0, w.Map.SelectedId + ", " + PlayText(w));
            Info("con una pantalla dice: " + w.Find<TextBlock>("Ask").Text + " | enlace: " + (Seen(w.Find<Button>("Which")) ? w.Find<Button>("Which").Content : "oculto"));
            Replug(List(Laptop, Lg, Portrait));
            Check("al conectarla otra vez vuelve a la del juego", w.Map.Displays.Count == 3 && w.Map.SelectedId == "b", w.Map.SelectedId);
            Displays.OverrideCanExtend = true; Replug(List(Laptop));
            Info("con otra duplicada dice: " + w.Find<TextBlock>("Ask").Text + " | enlace: " + (Seen(w.Find<Button>("Which")) ? w.Find<Button>("Which").Content : "oculto"));
            Check("si hay otra sin extender ofrece un botón", Seen(w.Find<Button>("Which")));
            Displays.OverrideCanExtend = false; Replug(List(Laptop, Lg));

            // Estados de la partida.
            var play = w.Find<Button>("Play"); var search = w.Find<TextBox>("Search"); var games = w.Find<ListBox>("Games");
            w.Show(MainWindow.Stage.Opening); Pump(100);
            Check("abriendo: cambia Jugar por Cancelar", !Seen(play) && Seen(w.Find<Button>("Stop")), "" + w.Find<Button>("Stop").Content + " | " + w.Find<TextBlock>("Meta").Text);
            Check("abriendo: no deja cambiar de juego", !games.IsEnabled && !search.IsEnabled && !w.Map.IsEnabled);
            w.Show(MainWindow.Stage.Playing); Pump(100);
            Check("jugando: ofrece terminar", Seen(w.Find<Button>("Stop")), "" + w.Find<Button>("Stop").Content + " | " + w.Find<TextBlock>("Meta").Text);
            w.Show(MainWindow.Stage.Idle); Pump(100);
            Check("al terminar vuelve a la normalidad", Seen(play) && !Seen(w.Find<Button>("Stop")) && games.IsEnabled && search.IsEnabled && w.Map.IsEnabled);

            // Avisos.
            w.Toast("Prueba", true); Pump(400); Check("muestra avisos", Seen(w.Find<FrameworkElement>("ToastBox")) && w.Find<TextBlock>("ToastText").Text == "Prueba");
            var faint = Problems(w).Where(p => p.StartsWith("casi no se ve")).ToList();
            Check("textos e iconos se distinguen del fondo", faint.Count == 0, string.Join(" | ", faint));
            Click(w.Find<Button>("ToastClose")); Pump(500); Check("el aviso se puede cerrar", !Seen(w.Find<FrameworkElement>("ToastBox")) || w.Find<FrameworkElement>("ToastBox").Opacity < .05);
        }

        static void Fitting(MainWindow w, IEnumerable<Size> sizes, bool last)
        {
            Replug(List(Portrait, Laptop, Lg));
            var bad = new List<string>(); string longest = fake.OrderByDescending(g => g.Name.Length).First().Id;
            w.AddFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe")); Click(w.Find<Button>("ToastClose")); string added = w.Current.Game.Id;
            foreach (var z in sizes)
            {
                w.Width = z.Width; w.Height = z.Height; w.Choose(added); Pump(160);
                Action look = () => { foreach (string p in Problems(w)) if (!p.StartsWith("casi no se ve")) bad.Add(z.Width + "x" + z.Height + ": " + p); };
                look(); w.Choose(longest); Pump(120); look(); if (z == sizes.First()) Save(w.Root, 96, Path.Combine(dir, "titulo-" + (int)z.Width + ".png"));
                w.Show(MainWindow.Stage.Opening); Pump(80); look(); w.Show(MainWindow.Stage.Idle); Pump(40);
            }
            if (last)
            {
                Displays.OverrideCanExtend = true; Replug(List(Laptop)); Pump(100);
                foreach (string p in Problems(w)) if (!p.StartsWith("casi no se ve")) bad.Add("880x600 duplicada: " + p);
            }
            Check("nada se corta ni se monta de " + sizes.First() + " a " + sizes.Last(), bad.Count == 0, string.Join(" | ", bad.Distinct().Take(20)));
        }

        /// Textos cortados y bloques que se salen o se montan, en lo que se ve ahora mismo.
        static List<string> Problems(MainWindow w)
        {
            var list = new List<string>(); var root = w.Root;
            foreach (var t in Descendants<TextBlock>(root))
            {
                if (!t.IsVisible || t.Text == "" || Inside<ListBox>(t)) continue; // en la cuadrícula: ver Shortened
                bool icon = t.FontFamily.Source.Contains("Icons");
                var ink = Solid(t.Foreground); var paper = Inside<ScreenMap>(t) || !t.IsEnabled ? null : Behind(t);
                if (ink != null && paper != null && Palette.Contrast(ink.Value, paper.Value) < (icon ? 3 : 4.5))
                {
                    var owner = t.TemplatedParent as FrameworkElement;
                    list.Add("casi no se ve " + (icon ? "el icono" + (owner != null && owner.Name != "" ? " de " + owner.Name : "") : "\"" + t.Text + "\"")
                        + " (" + Hex(ink.Value) + " sobre " + Hex(paper.Value) + ", " + Palette.Contrast(ink.Value, paper.Value).ToString("0.0", CultureInfo.InvariantCulture) + " a 1)");
                }
                if (icon) continue;
                var f = new FormattedText(t.Text, CultureInfo.CurrentUICulture, t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black, 1);
                double aw = t.ActualWidth - t.Padding.Left - t.Padding.Right, ah = t.ActualHeight - t.Padding.Top - t.Padding.Bottom;
                var clip = LayoutInformation.GetLayoutClip(t);
                if (clip != null) { aw = Math.Min(aw, clip.Bounds.Width); ah = Math.Min(ah, clip.Bounds.Height); }
                if (t.TextWrapping == TextWrapping.NoWrap) { if (f.Width > aw + 1.5) list.Add("texto cortado \"" + t.Text + "\" (" + (int)f.Width + " en " + (int)aw + ")"); }
                else if (aw > 0)
                {
                    f.MaxTextWidth = aw + 4; if (!double.IsNaN(t.LineHeight)) f.LineHeight = t.LineHeight;
                    if (f.Height > ah + 3) list.Add("texto cortado \"" + t.Text + "\" (alto " + (int)f.Height + " en " + (int)ah + ")");
                    if (f.MinWidth > aw + 1.5) list.Add("palabra partida en \"" + t.Text + "\"");
                }
            }
            foreach (var e in Descendants<FrameworkElement>(root))
            {
                if (!e.IsVisible || e is TextBlock || Inside<ScreenMap>(e) || Inside<ListBox>(e) || Under(e, "Hints") || Inside<ScrollBar>(e)) continue;
                var clip = LayoutInformation.GetLayoutClip(e); if (clip == null) continue;
                if (e.Name == "Hints") continue; // esconde a propósito los atajos que no caben
                if (clip.Bounds.Width < e.RenderSize.Width - 1.5 || clip.Bounds.Height < e.RenderSize.Height - 1.5)
                    list.Add("bloque cortado " + (e.Name != "" ? e.Name : e.GetType().Name) + " (se ve " + (int)clip.Bounds.Width + "x" + (int)clip.Bounds.Height + " de " + (int)e.RenderSize.Width + "x" + (int)e.RenderSize.Height + ")");
            }
            var names = new[] { "Heading", "Play", "Stop", "Note", "Only", "Remove", "MapHost", "Ask", "Which", "Tools", "Games", "Views", "Modes", "OffRow",
                "MakePrimary", "IsPrimary", "TurnOff", "Turns", "Size", "SizeTip", "Rates", "Zoom", "NoZoom", "LightBox", "NoLight", "Dim", "Hdr", "NoHdr" };
            var view = w.Find<FrameworkElement>("Settings"); var port = view != null && view.IsVisible ? view.TransformToAncestor(root).TransformBounds(new Rect(view.RenderSize)) : Rect.Empty;
            var boxes = names.Select(n => new { Name = n, E = w.Find<FrameworkElement>(n) }).Where(x => x.E != null && x.E.IsVisible)
                .Select(x => new { x.Name, x.E, R = x.E.TransformToAncestor(root).TransformBounds(new Rect(x.E.RenderSize)) })
                .Select(x => new { x.Name, x.E, R = view != null && view.IsAncestorOf(x.E) ? Rect.Intersect(x.R, port) : x.R }).Where(x => !x.R.IsEmpty).ToList();
            var all = new Rect(-1, -1, root.ActualWidth + 2, root.ActualHeight + 2);
            for (int i = 0; i < boxes.Count; i++)
            {
                if (!all.Contains(boxes[i].R)) list.Add(boxes[i].Name + " se sale de la ventana");
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    if (boxes[i].E.IsAncestorOf(boxes[j].E) || boxes[j].E.IsAncestorOf(boxes[i].E)) continue;
                    var x = Rect.Intersect(boxes[i].R, boxes[j].R);
                    if (!x.IsEmpty && x.Width > 2 && x.Height > 2) list.Add(boxes[i].Name + " se monta con " + boxes[j].Name + " (" + (int)x.Width + "x" + (int)x.Height + ")");
                }
            }
            return list;
        }
        /// El fondo liso que queda justo detrás de algo, o null si es una imagen.
        static Color? Behind(DependencyObject o)
        {
            for (var p = VisualTreeHelper.GetParent(o); p != null; o = p, p = VisualTreeHelper.GetParent(p))
            {
                var panel = p as Panel; Color? c = null;
                for (int i = panel == null || !(o is UIElement) ? -1 : panel.Children.IndexOf((UIElement)o) - 1; i >= 0 && c == null; i--)
                {
                    var b = panel.Children[i] as Border; if (b != null && b.IsVisible && b.Opacity > .5) c = Solid(b.Background);
                }
                if (c == null) c = p is Border ? Solid(((Border)p).Background) : panel != null ? Solid(panel.Background) : null;
                if (c != null) return c;
            }
            return null;
        }
        static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        static Color? Solid(Brush b) { var s = b as SolidColorBrush; return s != null && s.Color.A == 255 ? (Color?)s.Color : null; }

        /// Juegos sin portada cuyo nombre no cabe entero en la cuadrícula (el completo sale al señalarlos).
        static List<string> Shortened(MainWindow w)
        {
            var list = new List<string>();
            foreach (var t in Descendants<TextBlock>(w.Find<ListBox>("Games")))
            {
                var tile = t.DataContext as Tile; if (tile == null || tile.HasCover || !t.IsVisible || t.ActualWidth < 1) continue;
                var f = new FormattedText(t.Text, CultureInfo.CurrentUICulture, t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black, 1) { MaxTextWidth = t.ActualWidth };
                if (f.Height > t.ActualHeight + 3) list.Add(t.Text);
            }
            return list;
        }

        static bool Under(DependencyObject o, string name)
        {
            for (; o != null; o = VisualTreeHelper.GetParent(o)) { var e = o as FrameworkElement; if (e != null && e.Name == name) return true; }
            return false;
        }
        static bool Inside<T>(DependencyObject o) where T : DependencyObject
        {
            for (o = VisualTreeHelper.GetParent(o); o != null; o = VisualTreeHelper.GetParent(o)) if (o is T) return true;
            return false;
        }

        // ---------- Fotos ----------

        static void Photo(string scenario)
        {
            if (scenario == "paletas") { Palettes(); return; }
            double width = 1200, height = 760, dpi = 96; int settle = 700;
            string game = "Portal 2", pick = "b"; var screens = List(Laptop, Lg); Action<MainWindow> act = null;
            Displays.OverrideCanExtend = false;
            switch (scenario)
            {
                case "una": screens = List(Laptop); pick = "a"; game = "Terraria"; break;
                case "una-duplicada": screens = List(Laptop); pick = "a"; game = "Among Us"; Displays.OverrideCanExtend = true; break;
                case "dos": break;
                case "dos-laptop-elegido": pick = "a"; game = "Among Us"; break;
                case "tres": screens = List(Portrait, Laptop, Lg); game = "Terraria"; break;
                case "tres-vertical-elegida": screens = List(Portrait, Laptop, Lg); pick = "c"; game = "Portal 2"; break;
                case "apiladas": screens = List(Laptop, Above); game = "A Way Out"; break;
                case "chica": width = 880; height = 600; game = "20 Minutes Till Dawn"; break;
                case "grande": width = 1920; height = 1040; game = null; break;
                case "busqueda": game = null; act = w => w.Find<TextBox>("Search").Text = "por"; break;
                case "sin-resultados": act = w => w.Find<TextBox>("Search").Text = "zzzz"; break;
                case "vacia": Library.Override = () => new List<Game>(); game = null; pick = null; break;
                case "manual": game = null; act = w => w.AddFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe")); break;
                case "abriendo": act = w => w.Show(MainWindow.Stage.Opening); break;
                case "jugando": game = "Terraria"; act = w => w.Show(MainWindow.Stage.Playing); break;
                case "aviso": act = w => w.Toast(Win.AdminHint, true); break;
                case "arrastrar": act = w => w.Find<FrameworkElement>("Drop").Visibility = Visibility.Visible; break;
                case "titulo-largo": game = "*largo"; break;
                case "chica-tres": width = 880; height = 600; screens = List(Portrait, Laptop, Lg); pick = "c"; break;
                case "chica-duplicada": width = 880; height = 600; screens = List(Laptop); pick = "a"; game = "Terraria"; Displays.OverrideCanExtend = true; break;
                case "fondos": // con fondo de escritorio claro, el peor caso para leer el nombre de la pantalla
                    screens = List(Portrait, Laptop, Lg);
                    act = w =>
                    {
                        var paper = Pictures.Load(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper\Windows\img0.jpg"), 800, 0) ?? Flat(235, 240, 250);
                        w.Map.SetWallpapers(screens.ToDictionary(d => d.Id, d => paper));
                    };
                    break;
                case "cruzando": pick = "a"; act = w => { Pump(900); w.Pick("b"); }; settle = 150; break;
                case "dos-HD": dpi = 144; game = "Among Us"; break;
                default: Check("conozco el escenario " + scenario, false); return;
            }
            Displays.Override = () => screens;

            var clock = Stopwatch.StartNew(); var win = Open(width, height); long shown = clock.ElapsedMilliseconds;
            bool ready = Until(() => win.Ready, 15000);
            Check("queda lista", ready, "ventana en " + shown + " ms, lista en " + clock.ElapsedMilliseconds + " ms, " + win.Tiles.Count + " juegos");
            if (game != null)
            {
                var t = game == "*largo" ? win.Tiles.OrderByDescending(x => x.Name.Length).FirstOrDefault()
                    : win.Tiles.FirstOrDefault(x => x.Name == game) ?? win.Tiles.FirstOrDefault(x => x.Game.Hero != null);
                if (t != null) { win.Choose(t.Game.Id); Info("juego: " + t.Name); }
            }
            if (pick != null) win.Pick(pick);
            Until(() => win.Ready, 5000);
            if (act != null) act(win);
            if (scenario != "cruzando") Until(() => win.Ready, 5000);
            Pump(settle);
            string file = Path.Combine(dir, "foto-" + scenario + ".png"); Save(win.Root, dpi, file);
            Info("guardada " + file + " (" + (int)win.Root.ActualWidth + "x" + (int)win.Root.ActualHeight + ")");
            if (scenario != "cruzando") foreach (string p in Problems(win)) Console.WriteLine("AVISO " + p);
            var cut = Shortened(win); if (cut.Count > 0) Info("nombres recortados en la cuadrícula: " + string.Join(", ", cut));
            Info("memoria " + Process.GetCurrentProcess().PrivateMemorySize64 / 1048576 + " MB");
            win.Close(); Pump(100);
        }

        /// Muestrario: los colores que salen del arte de varios juegos.
        static void Palettes()
        {
            var games = Library.Scan().Where(g => g.Hero != null).ToList();
            if (games.Count == 0) { Console.WriteLine("AVISO sin juegos de Steam en este PC: el muestrario se salta"); return; }
            var some = games.Where((g, i) => i % Math.Max(1, games.Count / 40) == 0).Take(40).ToList();
            var arts = new Art[some.Count]; Parallel.For(0, some.Count, i => arts[i] = Art.Load(some[i]));
            var wrap = new WrapPanel { Width = 1240, Background = Brushes.Black };
            for (int i = 0; i < some.Count; i++)
            {
                var c = arts[i].Palette.Colors; Func<int, Brush> b = k => new SolidColorBrush(c[k]);
                var card = new StackPanel { Width = 230, Margin = new Thickness(9), Background = b(0) };
                card.Children.Add(new Border { Height = 74, Background = new ImageBrush(arts[i].Wide) { Stretch = Stretch.UniformToFill } });
                card.Children.Add(new TextBlock { Text = some[i].Name, Foreground = b(5), Margin = new Thickness(9, 6, 9, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                card.Children.Add(new TextBlock { Text = "Steam, jugado ayer", Foreground = b(4), FontSize = 11, Margin = new Thickness(9, 0, 9, 5) });
                var row = new DockPanel { Margin = new Thickness(9, 0, 9, 9) };
                row.Children.Add(new Border { Background = b(6), CornerRadius = new CornerRadius(5), Padding = new Thickness(12, 5, 12, 5), Child = new TextBlock { Text = "Jugar", Foreground = b(8), FontWeight = FontWeights.SemiBold } });
                row.Children.Add(new Border { Background = b(1), CornerRadius = new CornerRadius(5), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 5, 8, 5), Child = new TextBlock { Text = "Buscar", Foreground = b(4) } });
                row.Children.Add(new Border { Background = b(3), CornerRadius = new CornerRadius(5), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 5, 8, 5), Child = new TextBlock { Text = "Orden", Foreground = b(5) } });
                card.Children.Add(row); wrap.Children.Add(card);
            }
            wrap.Measure(new Size(1240, 9999)); wrap.Arrange(new Rect(wrap.DesiredSize)); wrap.UpdateLayout();
            Save(wrap, 96, Path.Combine(dir, "foto-paletas.png")); Check("muestrario de colores", some.Count > 0, some.Count + " juegos");
        }

        static void Save(FrameworkElement e, double dpi, string file)
        {
            var b = new RenderTargetBitmap((int)Math.Ceiling(e.ActualWidth * dpi / 96), (int)Math.Ceiling(e.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
            b.Render(e);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b));
            using (var s = File.Create(file)) png.Save(s);
        }

        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
    }
}
