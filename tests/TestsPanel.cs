using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rectangle = System.Drawing.Rectangle;

namespace ScreenManagement
{
    /// El panel de Pantallas y la cuenta regresiva, sobre monitores de mentira (FakeScreens).
    static partial class Tests
    {
        static MainWindow m; static FakeScreens f;
        static string reply = "Keep"; // cómo se contesta "¿Se ve bien?": Keep, Undo o null para no responder

        static void Panel(string part)
        {
            int dash = part.IndexOf('-'); string kind = dash < 0 ? part : part.Substring(0, dash), scene = dash < 0 ? "" : part.Substring(dash + 1);
            Trial.Seconds = 2; Trial.Pause = 50; Trial.LeaveAfter = 1500; Trial.Locked = () => false;
            switch (kind)
            {
                case "panel": EachControl(int.Parse(scene)); break;
                case "mono": Monkey(scene); break;
                case "finales": Endings(); break;
                case "choques": Clashes(); break;
                case "carreras": Races(); break;
                case "errores": Errors(); break;
                case "desconectar": Unplugging(); break;
                case "foto": PanelPhotos(scene); break;
                case "prueba": if (scene == "rara") OddTrials(); else Trials(); break;
                case "hoja": Sheets(); break;
                default: Check("conozco la parte " + part, false); break;
            }
            if (m != null) { m.Close(); Pump(100); }
        }

        // ---------- Manejo del panel ----------

        static string gameScreen;
        static void OpenPanel(string scene, double w = 1200, double h = 760)
        {
            Library.Override = () => new[] { "Portal 2", "Hades", "Celeste" }.Select((n, i) => new Game { Id = "falso:" + i, Name = n, Source = "Steam", Launch = "falso://" + i, Folder = @"C:\no\existe\" + i, LastPlayed = 1766000000 - i }).ToList();
            if (Wallpaper.Override == null) Wallpaper.Override = id => null;
            f = FakeScreens.Use(scene); m = Open(w, h);
            Check("abre con la escena " + scene, Until(() => m.Ready, 12000));
            gameScreen = m.Map.SelectedId; m.SetView(true); Settle();
        }

        static T F<T>(string n) where T : class { return m.Find<T>(n); }
        static bool Vis(string n) { var e = F<UIElement>(n); return e != null && e.Visibility == Visibility.Visible; }
        /// Los botones de encender que están a la vista; el de todas va al final.
        static List<Button> DarkButtons() { return !Vis("OffRow") ? new List<Button>() : F<WrapPanel>("OffRow").Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible).ToList(); }
        static string Dark() { return string.Join(", ", DarkButtons().Select(b => b.Content)); }
        static List<RadioButton> TurnButtons() { return F<UniformGrid>("Turns").Children.OfType<RadioButton>().ToList(); }
        static List<RadioButton> RateButtons() { return F<WrapPanel>("Rates").Children.OfType<RadioButton>().ToList(); }
        static string Chosen(string box) { var c = F<ComboBox>(box).SelectedItem as Choice; return c == null ? "nada" : c.Text; }
        static string ToastSays() { return Vis("ToastBox") && F<Grid>("ToastBox").IsHitTestVisible ? F<TextBlock>("ToastText").Text : ""; }

        // Como un clic de verdad, pero sin esperar.
        static void Tap(ButtonBase b) { typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(b, null); }

        // Solo si de verdad se podría tocar.
        static void Poke(ButtonBase b) { if (b != null && b.IsEnabled && b.IsVisible) Tap(b); }
        static void Slide(int level) { var s = F<Slider>("Light"); if (s.IsEnabled && s.IsVisible) s.Value = level; }

        static void Pickup(string box, string text, bool must = true)
        {
            var c = F<ComboBox>(box); if (!must && (!c.IsEnabled || !c.IsVisible || c.Items.Cast<Choice>().All(x => x.Text != text))) return; var item = c.Items.Cast<Choice>().FirstOrDefault(x => x.Text == text);
            if (item == null) { Check("la lista " + box + " ofrece " + text, false, string.Join(", ", c.Items.Cast<Choice>().Select(x => x.Text))); return; }
            bool closed = false; EventHandler h = delegate { closed = true; }; c.DropDownClosed += h;
            c.IsDropDownOpen = true; c.SelectedItem = item; c.IsDropDownOpen = false;
            for (int i = 0; i < 10 && !closed; i++) Pump(10);
            c.DropDownClosed -= h; if (!closed) Check("la lista " + box + " se cierra", false);
        }

        static Dictionary<string, Rectangle> Places() { return Displays.GetAll().ToDictionary(d => d.Id, d => d.Bounds); }
        /// Lo que hace el dibujo al soltar una pantalla.
        static void Drag(string id, int x, int y, Dictionary<string, Rectangle> seen = null)
        {
            var field = typeof(ScreenMap).GetField("Arranged", BindingFlags.Instance | BindingFlags.NonPublic); var h = field == null ? null : field.GetValue(m.Map) as Delegate;
            if (h == null) { Check("el dibujo avisa al soltar (Arranged)", false); return; }
            var where = Layout.Drop(seen ?? Places(), id, new System.Drawing.Point(x, y));
            h.DynamicInvoke(h.Method.GetParameters().Length == 1 ? new object[] { where } : new object[] { id, where });
        }

        static string Words(DependencyObject o) { return string.Join(" ", Descendants<TextBlock>(o).Where(t => t.IsVisible).Select(t => t.Text)); }
        static Button Option(string name) { var q = Trial.Asking; return q == null || !q.IsVisible ? null : (Button)((FrameworkElement)q.Content).FindName(name); }

        /// Contesta la pregunta si sale, y espera a que el panel se ponga al día.
        static void Settle(int max = 900)
        {
            Pump(15); var c = Stopwatch.StartNew();
            while (m.Page.Busy && c.ElapsedMilliseconds < 9000) { var b = reply == null ? null : Option(reply); if (b != null) Tap(b); Pump(15); }
            c.Restart(); while (Mismatch() != null && c.ElapsedMilliseconds < max) Pump(15);
            Pump(15);
        }
        static string Do(Action a) { f.Log.Clear(); a(); Settle(); return string.Join(" | ", f.Log); }
        static void Is(string what, object got, object want) { bool ok = Equals(got, want) || "" + got == "" + want; Check(what, ok, ok ? null : "salió <" + got + ">, esperaba <" + want + ">"); }

        /// Null si el panel dice lo mismo que las pantallas de mentira.
        static string Mismatch()
        {
            var list = Displays.GetAll(); string id = m.Map.SelectedId; var d = list.FirstOrDefault(x => x.Id == id); if (d == null) return "no hay ninguna pantalla elegida (" + id + ")";
            var o = new List<string>(); Action<string, object, object> eq = (n, got, want) => { if ("" + got != "" + want) o.Add(n + " dice <" + got + "> y es <" + want + ">"); };
            eq("título", F<TextBlock>("GameTitle").Text, d.Name); eq("dibujo", m.Map.Displays.Count, list.Count); eq("ocupado", m.Page.Busy, false);
            eq("ajustes activos", F<ScrollViewer>("Settings").IsEnabled, !f.Blind.Contains(id));
            if (f.Blind.Contains(id)) return o.Count == 0 ? null : string.Join("; ", o);
            var i = f.Look(id); bool flat = i.Turn % 180 == 0; var c = i.Current;
            var t = TurnButtons().Where(b => b.IsChecked == true).ToList(); eq("orientación", string.Join("+", t.Select(b => b.Tag)), i.Turn);
            eq("resolución", Chosen("Size"), (flat ? c.Width : c.Height) + " × " + (flat ? c.Height : c.Width));
            eq("Hz", string.Join("+", RateButtons().Where(b => b.IsChecked == true).Select(b => b.Content)), c.Hz);
            eq("se puede cambiar la escala", Vis("Zoom"), i.Scales.Count > 1); if (i.Scales.Count > 1) eq("escala", Chosen("Zoom"), i.Scale + " %");
            eq("tiene HDR", Vis("Hdr"), i.CanHdr); if (i.CanHdr) eq("HDR", F<CheckBox>("Hdr").IsChecked, i.Hdr);
            eq("barra atenuada", F<CheckBox>("Dim").IsChecked, m.Dims(id));
            int light = f.All.First(x => x.D.Id == id).Light; eq("tiene brillo", Vis("LightBox"), light >= 0);
            if (light >= 0) { eq("brillo", F<TextBlock>("LightText").Text, light); eq("barra de brillo", Math.Round(F<Slider>("Light").Value), light); eq("barra de brillo activa", F<DockPanel>("LightBox").IsEnabled, true); }
            eq("es principal", Vis("IsPrimary"), d.Primary); eq("ofrece hacerla principal", Vis("MakePrimary"), !d.Primary); eq("ofrece apagar", Vis("TurnOff"), list.Count > 1);
            if (f.Connected > 1) eq("modo", string.Join("+", new[] { "Extend", "Clone", "Only" }.Where(n => F<RadioButton>("Mode" + n).IsChecked == true)), f.Topology);
            var off = f.Off.Select(x => x.Name).ToList(); if (off.Count > 1) off.Add("Todas");
            eq("ofrece encender", Dark(), string.Join(", ", off));
            return o.Count == 0 ? null : string.Join("; ", o);
        }
        /// Null si todo está sano: reparto válido, planes que Windows aceptaría, panel al día y guardado lo aceptado.
        static string Trouble()
        {
            var bad = new List<string>(f.Broken); bad.AddRange(FakeScreens.Faults(Places()));
            string s = Mismatch(); if (s != null) bad.Add(s); if (f.SavedText != f.Text) bad.Add("lo guardado no es lo aplicado: [" + f.SavedText + "] y [" + f.Text + "]");
            return bad.Count == 0 ? null : string.Join("; ", bad.Distinct().Take(4));
        }
        static void Sane(string when) { string s = Trouble(); Check("todo cuadra " + when, s == null, s); }

        // ---------- Cada control, una vez ----------

        static void EachControl(int n)
        {
            OpenPanel(n.ToString());
            Is("biblioteca escondida", Vis("Library"), false); Is("ajustes a la vista", Vis("Settings"), true); Is("botón jugar escondido", Vis("Play"), false);
            Is("modos solo con varias", Vis("Modes"), n > 1); Is("apagar solo con varias", Vis("TurnOff"), n > 1);
            string id = n > 1 ? "b" : "a"; m.Pick(id); Settle(); Is("título", F<TextBlock>("GameTitle").Text, n > 1 ? "LG ULTRAGEAR" : "Laptop"); Sane("al elegir una pantalla");
            Is("horizontal marcada", TurnButtons()[0].IsChecked, true);
            string s = Do(() => Tap(TurnButtons()[1])); Is("girar pide 90°", s.Contains(id + " ") && s.Contains("90°"), true); Sane("al girar");
            var d = f.All.First(o => o.D.Id == id); Is("quedó vertical", d.D.Bounds.Height > d.D.Bounds.Width, true); Is("vertical marcada", TurnButtons()[1].IsChecked, true);
            Is("resolución girada en la lista", Chosen("Size"), n > 1 ? "1440 × 2560" : "1080 × 1920");
            Is("volver a pulsar la misma no pide nada", Do(() => Tap(TurnButtons()[1])), "");
            Do(() => Tap(TurnButtons()[2])); Sane("volteada"); Do(() => Tap(TurnButtons()[0]));
            s = Do(() => Pickup("Size", "1280 × 720")); Is("resolución con los mismos Hz", s.Contains("1280x720@" + (n > 1 ? 165 : 144)), true); Sane("al bajar la resolución");
            Is("una sola principal en 0,0", f.All.Count(o => o.On && o.D.Bounds.Location.IsEmpty), 1);
            Is("la misma resolución no pide nada", Do(() => Pickup("Size", "1280 × 720")), "");
            Do(() => Pickup("Size", n > 1 ? "2560 × 1440" : "1920 × 1080"));
            s = Do(() => Tap(RateButtons().Last())); Is("60 Hz", s.Contains("@60"), true); Is("60 marcado", RateButtons().Last().IsChecked, true); Sane("al bajar los Hz");
            s = Do(() => Pickup("Zoom", "150 %")); Is("escala", s, "escala " + id + " 150"); Sane("al cambiar la escala");
            s = Do(() => { F<Slider>("Light").Value = 30; F<Slider>("Light").Value = 31; F<Slider>("Light").Value = 80; }); Is("brillo: llega el último", s.EndsWith("brillo " + id + " 80"), true); Is("brillo sin repetir de más", f.Log.Count <= 2, true);
            Is("texto del brillo", F<TextBlock>("LightText").Text, "80"); Sane("al cambiar el brillo");
            Tap(F<CheckBox>("Dim")); Is("barra atenuada, y guardado", string.Join(",", Config.Load().Dimmed), id);
            if (n > 1) { m.Pick("a"); Settle(); Is("la barra de la otra sigue igual", F<CheckBox>("Dim").IsChecked, false); m.Pick(id); Settle(); }
            Is("se acuerda de cuál", F<CheckBox>("Dim").IsChecked, true); Tap(F<CheckBox>("Dim")); Is("barra normal otra vez", Config.Load().Dimmed.Count, 0);
            if (n > 1)
            {
                s = Do(() => Tap(F<CheckBox>("Hdr"))); Is("hdr", s, "hdr b True"); Is("texto hdr", F<CheckBox>("Hdr").Content, "Encendido");
                s = Do(() => Tap(F<Button>("MakePrimary"))); Is("principal se guarda", s.EndsWith("guardar"), true); Is("LG en 0,0", f.All[1].D.Bounds.Location.IsEmpty, true); Is("ya es principal", Vis("IsPrimary") && !Vis("MakePrimary"), true); Sane("al hacerla principal");
                f.FailNext = "Windows dijo que no."; s = Do(() => { m.Pick("a"); Settle(); Tap(F<Button>("MakePrimary")); }); Is("error a la vista", ToastSays(), "Windows dijo que no."); Is("nada guardado con error", s.Contains("guardar"), false); Is("sigue la LG", f.All[1].D.Bounds.Location.IsEmpty, true);
                m.Pick("b"); Settle(); s = Do(() => Tap(F<Button>("TurnOff"))); Is("apagada", f.All[1].On, false); Is("una principal", f.All.Count(o => o.On && o.D.Bounds.Location.IsEmpty), 1); Is("título cambia", F<TextBlock>("GameTitle").Text != "LG ULTRAGEAR", true); Sane("al apagar la principal");
                Is("con una apagada, solo ofrece esa", Dark(), "LG ULTRAGEAR"); s = Do(() => Tap(DarkButtons()[0])); Is("encenderla queda guardado", s, "encender b | guardar"); Is("todas encendidas", f.All.All(o => o.On), true); Is("ya no ofrece encender", Dark(), ""); Sane("al encenderla");
                if (n == 3)
                {
                    m.Pick("a"); Settle(); Do(() => Tap(F<RadioButton>("ModeOnly"))); Is("con dos apagadas ofrece cada una y todas", Dark(), "LG ULTRAGEAR, Samsung, Todas");
                    Do(() => Tap(DarkButtons()[1])); Is("enciende solo esa", string.Join(",", f.All.Where(o => o.On).Select(o => o.D.Id)), "a,c"); Is("dos de tres es extender", F<RadioButton>("ModeExtend").IsChecked, true); Sane("con dos de tres");
                    Do(() => Tap(F<RadioButton>("ModeOnly"))); f.FailNext = "Windows dijo que no."; s = Do(() => Tap(DarkButtons()[0])); Is("si falla lo dice", ToastSays(), "Windows dijo que no."); Is("y no guarda nada", s.Contains("guardar"), false); Sane("tras fallar al encender");
                    Do(() => Tap(F<Button>("AllOn"))); Is("encender todas", f.All.All(o => o.On), true); Is("extender guardado", f.Log.Last(), "guardar"); Sane("al encender todas");
                    m.Pick("b"); Settle();
                }
                m.Pick("b"); Settle(); s = Do(() => Tap(F<RadioButton>("ModeOnly"))); Is("solo esta", f.All.Count(o => o.On), 1); Is("la LG", f.All[1].On, true); Sane("con solo una"); Do(() => Tap(F<RadioButton>("ModeExtend")));
                s = Do(() => Tap(F<RadioButton>("ModeClone"))); Is("duplicar", f.Topology, Topology.Clone); Is("duplicar marcado", F<RadioButton>("ModeClone").IsChecked, true); Sane("duplicadas");
                Do(() => Pickup("Size", "1280 × 720")); Is("duplicadas: cambiar la resolución no apaga la otra ni las separa", f.Topology + ", encendidas " + f.All.Count(o => o.On), "Clone, encendidas " + n);
                Do(() => Tap(F<RadioButton>("ModeExtend"))); Is("extender otra vez", f.Topology, Topology.Extend); Is("y todas encendidas", f.All.All(o => o.On), true);
                m.Pick("b"); Settle(); s = Do(() => Drag("b", -2560, 0)); Is("arrastrar a la izquierda se guarda", s.EndsWith("guardar") && f.All[1].D.Bounds.Right <= f.All[0].D.Bounds.Left, true); Sane("al arrastrar"); Is("la principal no cambia al arrastrar", f.All[0].D.Primary, true);
                string was = f.Text; s = Do(() => Press(m, Key.Right, false, true, Descendants<RadioButton>(m.Map).First(b => b.IsChecked == true))); Is("Mayús + flecha la mueve y se guarda", f.Text != was && s.EndsWith("guardar"), true); Sane("al moverla con el teclado");
            }
            else Is("sin hdr", Vis("NoHdr") && !Vis("Hdr"), true);
            if (n > 2) { m.Pick("c"); Settle(); Is("sin brillo", Vis("NoLight") && !Vis("LightBox"), true); }

            // En Pantallas, Enter no abre el juego ni las letras buscan.
            s = Do(() => { Press(m, Key.Enter, false); Type(m, "x"); }); Is("Enter y las letras no hacen nada aquí", s + "|" + Vis("Stop") + "|" + F<TextBox>("Search").Text, "|False|");
            Press(m, Key.D1, true); Settle(); Is("Ctrl + 1 elige la primera", m.Map.SelectedId, "a");
            m.SetView(false); Pump(150); Is("biblioteca de vuelta", Vis("Library") && !Vis("Settings") && Vis("Play") && !Vis("PrimaryBox"), true);
            Is("la pantalla del juego no cambió", m.Map.SelectedId, gameScreen); Is("título del juego", F<TextBlock>("GameTitle").Text, m.Current == null ? "Agrega un juego" : m.Current.Name);
            m.Show(MainWindow.Stage.Playing); Is("en juego no se entra a Pantallas", F<StackPanel>("Views").IsEnabled, false); m.Show(MainWindow.Stage.Idle);
        }

        /// Los tres finales de cada cambio que pregunta.
        static void Endings()
        {
            OpenPanel("3");
            var tries = new Dictionary<string, Action> { { "girar", () => Tap(TurnButtons()[3]) }, { "la resolución", () => Pickup("Size", "1920 × 1080") }, { "los Hz", () => Tap(RateButtons()[1]) },
                { "apagar", () => Tap(F<Button>("TurnOff")) }, { "duplicar", () => Tap(F<RadioButton>("ModeClone")) }, { "solo esta", () => Tap(F<RadioButton>("ModeOnly")) } };
            foreach (var t in tries)
                foreach (string end in new[] { "Undo", null, "Keep" })
                {
                    Trial.Seconds = end == null ? 1 : 8; // con tiempo de sobra para contestar en un PC lento
                    f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); string was = f.Text; reply = end; string log = Do(t.Value); reply = "Keep"; string say = ToastSays();
                    string name = t.Key + (end == "Undo" ? ", deshacer" : end == null ? ", sin responder" : ", conservar");
                    Check(name, end == "Keep" ? f.Text != was && f.SavedText == f.Text && say == "" : f.Text == was && f.SavedText == was && !log.Contains("guardar") && say != "" && m.Map.SelectedId == "b", "aviso \"" + say + "\", elegida " + m.Map.SelectedId + "; " + log); Sane("tras " + name);
                }
        }

        // ---------- Al azar ----------

        static string Something(Random r)
        {
            string id = m.Map.SelectedId; var on = Displays.GetAll(); ComboBox c; string text;
            switch (r.Next(16))
            {
                case 0: case 1: id = on[r.Next(on.Count)].Id; m.Pick(id); return "elegir " + id;
                case 2: case 3: int t = r.Next(4); Tap(TurnButtons()[t]); return "girar " + id + " a " + t * 90;
                case 4: case 5: c = F<ComboBox>("Size"); text = ((Choice)c.Items[r.Next(c.Items.Count)]).Text; Pickup("Size", text); return id + " a " + text;
                case 6: var b = RateButtons()[r.Next(RateButtons().Count)]; Tap(b); return id + " a " + b.Content + " Hz";
                case 7: if (!Vis("Zoom")) break; c = F<ComboBox>("Zoom"); text = ((Choice)c.Items[r.Next(c.Items.Count)]).Text; Pickup("Zoom", text); return id + " a " + text;
                case 8: if (!Vis("LightBox")) break; int v = r.Next(101); F<Slider>("Light").Value = v; return "brillo de " + id + " a " + v;
                case 9: if (!Vis("Hdr")) break; Tap(F<CheckBox>("Hdr")); return "HDR de " + id;
                case 10: if (!Vis("MakePrimary")) break; Tap(F<Button>("MakePrimary")); return "PRINCIPAL " + id;
                case 11: if (!Vis("TurnOff")) break; Tap(F<Button>("TurnOff")); return "MODO apagar " + id;
                case 12: if (!Vis("Modes")) break; text = new[] { "ModeExtend", "ModeExtend", "ModeClone", "ModeOnly" }[r.Next(4)]; var off = DarkButtons(); if (off.Count > 0 && r.Next(2) == 0) { var one = off[r.Next(off.Count)]; Tap(one); return "MODO encender " + one.Content; } Tap(F<RadioButton>(text)); return "MODO " + text;
                case 13: if (on.Count < 2) break; var k = new[] { Key.Left, Key.Right, Key.Up, Key.Down }[r.Next(4)]; Press(m, k, false, true, Descendants<RadioButton>(m.Map).First(q => q.IsChecked == true)); return "Mayús + " + k + " con " + id;
                case 14: int x = r.Next(-5000, 8000), y = r.Next(-4000, 4000); Drag(id, x, y); return "arrastrar " + id + " a " + x + "," + y;
                default: m.SetView(false); Pump(20); m.SetView(true); return "ir a Jugar y volver";
            }
            return "";
        }

        static void Monkey(string scene)
        {
            OpenPanel(scene); int seed = scene.Length * 7 + scene[0]; var r = new Random(seed); var trail = new List<string>(); var clock = Stopwatch.StartNew(); int n = 0; string bad = null;
            while (clock.ElapsedMilliseconds < 11000 && bad == null)
            {
                Func<Func<FakeScreens.One, string>, string> all = x => string.Join("; ", f.All.Select(x)); bool clone = f.Topology == Topology.Clone;
                string id = m.Map.SelectedId, lit = all(o => o.D.Id + o.On), main = all(o => o.D.Id + (o.On && o.D.Primary));
                Func<string> rest = () => string.Join("; ", f.All.Where(o => o.D.Id != id).Select(o => o.D.Id + " " + o.I.Turn + " " + o.I.Current.Width + "x" + o.I.Current.Height + "@" + o.I.Current.Hz + " " + o.I.Scale + " " + o.I.Hdr + " " + o.Light));
                string others = rest(), before = f.Text; bool fail = r.Next(9) == 0; if (fail) f.FailNext = "Falla de mentira."; reply = r.Next(5) == 0 ? "Undo" : "Keep"; bool undo = reply == "Undo";
                string what = Something(r); if (what == "") { f.FailNext = null; continue; }
                Settle(); n++; trail.Add(what + (fail ? " (falla)" : undo ? " (deshacer)" : "")); bad = Trouble();
                // En un PC lento el panel puede estar releyendo justo ahora: solo es una falla si no se corrige enseguida.
                if (bad != null) { string first = bad; Settle(3000); bad = Trouble(); if (bad == null) Info("se puso al día con retraso: " + first); }
                fail = fail && f.FailNext == null; f.FailNext = null;
                if (bad == null && !what.StartsWith("MODO") && !clone && all(o => o.D.Id + o.On) != lit) bad = "se encendió o apagó una pantalla sin pedirlo";
                if (bad == null && !what.StartsWith("MODO") && !what.StartsWith("PRINCIPAL") && !clone && all(o => o.D.Id + (o.On && o.D.Primary)) != main) bad = "cambió la principal sin pedirlo";
                if (bad == null && rest() != others) bad = "cambiaron los ajustes de otra pantalla: [" + others + "] -> [" + rest() + "]";
                if (bad == null && fail && f.Text != before) bad = "falló y aun así algo cambió: [" + before + "] -> [" + f.Text + "]";
            }
            reply = "Keep"; Check("usar el panel al azar no rompe nada", bad == null, n + " acciones, semilla " + seed + (bad == null ? "" : ", tras [" + string.Join(" > ", trail.Skip(Math.Max(0, trail.Count - 5))) + "]: " + bad));
        }

        // ---------- Choques, errores y desconexiones ----------

        /// Lo más que se quedó pegada la ventana mientras tanto, en ms.
        static long Frozen(Action during)
        {
            long worst = 0, last = 0; var c = Stopwatch.StartNew(); var t = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(10) };
            t.Tick += delegate { long now = c.ElapsedMilliseconds; worst = Math.Max(worst, now - last); last = now; }; t.Start(); during(); t.Stop(); return Math.Max(worst, c.ElapsedMilliseconds - last);
        }

        static void Clashes()
        {
            OpenPanel("3"); m.Pick("b"); Settle();
            f.DelayMs = 400; f.Log.Clear(); Tap(TurnButtons()[1]); Pump(40);
            Check("mientras cambia, lo demás queda quieto", !F<ScrollViewer>("Settings").IsEnabled && !F<Grid>("Top").IsEnabled && !F<StackPanel>("Views").IsEnabled);
            Tap(TurnButtons()[2]); Pickup("Size", "1920 × 1080"); Tap(F<Button>("MakePrimary")); Tap(F<Button>("TurnOff")); m.Pick("a"); Press(m, Key.D1, true); Drag("c", 5000, 0); F<Slider>("Light").Value = 3; Settle();
            Check("varios cambios a la vez: solo entra el primero", f.Log.Count(x => x.StartsWith("aplicar") || x.StartsWith("modo")) == 1 && f.Look("b").Turn == 90 && m.Map.SelectedId == "b", m.Map.SelectedId + "; " + string.Join(" | ", f.Log)); Sane("tras varios cambios a la vez");
            f.DelayMs = 0; Do(() => Tap(TurnButtons()[0]));

            f.DelayMs = 1200; f.ReadDelayMs = 150; long stuck = Frozen(delegate { Tap(TurnButtons()[1]); Settle(2500); }); f.DelayMs = f.ReadDelayMs = 0;
            Check("con un motor lento la ventana no se congela", stuck < 250, "se congeló " + stuck + " ms"); Settle(); Sane("con un motor lento"); Do(() => Tap(TurnButtons()[0]));

            f.DelayMs = 300; F<Slider>("Light").Value = 33; Pump(30); m.Pick("a"); Pump(700); f.DelayMs = 0; Settle();
            Check("el brillo pedido llega a su pantalla aunque elijas otra", f.All[1].Light == 33 && f.All[0].Light == 70, "LG " + f.All[1].Light + ", laptop " + f.All[0].Light); Sane("al elegir otra mientras se envía el brillo");
            m.Pick("c"); Settle(); m.Pick("a"); Settle(); f.DelayMs = 60; f.Log.Clear(); long slow = Frozen(delegate { for (int i = 0; i <= 100; i += 2) { F<Slider>("Light").Value = i; Pump(8); } Settle(); }); f.DelayMs = 0;
            Check("arrastrar la barra de brillo no se atasca y acaba donde la sueltan", f.All[0].Light == 100 && slow < 250, f.Log.Count + " envíos, " + slow + " ms congelada; último " + f.Log.LastOrDefault());

            // Soltar un archivo encima con la pregunta abierta: no se puede jugar a mitad de una prueba.
            reply = null; m.Pick("b"); Settle(); string was = f.Text; Tap(TurnButtons()[1]); Until(() => Trial.Asking != null, 3000); m.AddFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe")); Pump(250);
            Check("agregar un juego con la pregunta abierta no deja jugar todavía", !Trial.Running || !Vis("Play") || !F<Button>("Play").IsEnabled); Settle(); reply = "Keep"; Check("y al terminar vuelve todo", f.Text == was && !Trial.Running, f.Text);
        }

        /// Cambiar de pantalla, o perderla, mientras Windows tarda en contestar.
        static void Races()
        {
            OpenPanel("3"); m.Pick("b"); Settle();
            f.ReadDelayMs = 300; m.Pick("a"); Pump(20); m.Pick("c"); Pump(20); m.Pick("b"); Pump(1300); f.ReadDelayMs = 0; Check("al ir rápido de una a otra queda la última", m.Map.SelectedId == "b" && Mismatch() == null, Mismatch());
            foreach (var t in new Dictionary<string, Action> { { "girar", () => Poke(TurnButtons()[1]) }, { "cambiar los Hz", () => Poke(RateButtons().LastOrDefault()) }, { "cambiar la escala", () => Pickup("Zoom", "175 %", false) }, { "cambiar el brillo", () => Slide(7) }, { "encender el HDR", () => Poke(F<CheckBox>("Hdr")) } })
            {
                f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); Func<string> lg = () => { var i = f.Look("b"); return i.Turn + "° " + i.Current.Hz + " Hz " + i.Scale + " % HDR " + i.Hdr + " brillo " + f.All[1].Light; }; string before = lg();
                f.ReadDelayMs = 350; m.Pick("c"); Pump(40); string crash = null;
                try { t.Value(); } catch (Exception e) { crash = e.GetBaseException().GetType().Name + ": " + e.GetBaseException().Message; }
                Check(t.Key + " justo después de elegir otra no cierra la app", crash == null, crash); Pump(900); f.ReadDelayMs = 0; Settle();
                Check(t.Key + " justo después de elegir otra no cambia la anterior", lg() == before, before + " -> " + lg() + " en la LG, con la Samsung ya elegida; " + string.Join(" | ", f.Log));
            }
            foreach (var t in new Dictionary<string, Action> { { "girar", () => Poke(TurnButtons()[1]) }, { "la resolución", () => Pickup("Size", "1280 × 720", false) }, { "los Hz", () => Poke(RateButtons().LastOrDefault()) }, { "el brillo", () => Slide(7) }, { "apagar", () => Poke(F<Button>("TurnOff")) }, { "duplicar", () => Poke(F<RadioButton>("ModeClone")) }, { "arrastrar", () => Drag("c", 5000, 0) } })
            {
                f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); f.ReadDelayMs = 350; f.Unplug("b"); f.Save(); Announce(); Until(() => m.Map.SelectedId != "b", 2000); string crash = null;
                try { t.Value(); } catch (Exception e) { crash = e.GetBaseException().GetType().Name + ": " + e.GetBaseException().Message; }
                Pump(900); f.ReadDelayMs = 0; Settle(); Check(t.Key + " justo cuando se desconecta la elegida no cierra la app", crash == null, crash);
            }
        }

        static void Errors()
        {
            OpenPanel("3"); const string No = "Windows no dejó hacerlo.";
            var tries = new Dictionary<string, Action> { { "girar", () => Tap(TurnButtons()[1]) }, { "la resolución", () => Pickup("Size", "1920 × 1080") }, { "los Hz", () => Tap(RateButtons().Last()) }, { "la escala", () => Pickup("Zoom", "150 %") },
                { "el HDR", () => Tap(F<CheckBox>("Hdr")) }, { "el brillo", () => F<Slider>("Light").Value = 12 }, { "hacerla principal", () => Tap(F<Button>("MakePrimary")) }, { "apagar", () => Tap(F<Button>("TurnOff")) },
                { "duplicar", () => Tap(F<RadioButton>("ModeClone")) }, { "solo esta", () => Tap(F<RadioButton>("ModeOnly")) }, { "arrastrar", () => Drag("b", -9000, 0) } };
            foreach (var t in tries)
            {
                m.Pick("b"); Settle(); string was = f.Text + f.All[1].Light; f.FailNext = No; string log = Do(t.Value);
                Check("si falla " + t.Key + ": avisa, nada cambia y nada se guarda", ToastSays() == No && f.Text + f.All[1].Light == was && !log.Contains("guardar"), "aviso \"" + ToastSays() + "\"; " + log); Sane("si falla " + t.Key); f.FailNext = null;
            }
            m.Pick("b"); Settle(); f.FailOn = "guardar"; f.FailTimes = 99; Do(() => Tap(F<Button>("MakePrimary"))); Check("si no se puede guardar la principal, avisa", ToastSays().Length > 12, ToastSays());
            Do(() => Tap(TurnButtons()[1])); Check("si no se puede guardar un giro aceptado, avisa y no lo quita", ToastSays().Length > 12 && f.Look("b").Turn == 90, ToastSays()); f.FailOn = null;

            f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); f.FailOn = "volver"; f.FailTimes = 99; reply = "Undo"; Do(() => Tap(TurnButtons()[1])); reply = "Keep";
            Check("si no se puede deshacer, dice qué hacer", ToastSays().Contains("Reinicia"), ToastSays()); f.FailOn = null; Check("y al volver a abrir la app se arregla", Trial.RestorePending() && f.Look("b").Turn == 0, f.Text);

            f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); f.Blind.Add("c"); m.Pick("c"); Settle(); string shown = Chosen("Size") + "; " + string.Join(" ", RateButtons().Select(b => b.Content)) + " Hz";
            Check("si Windows no deja leer una pantalla, lo dice", Mismatch() == null && F<TextBlock>("Meta").Text.Contains("no deja"), F<TextBlock>("Meta").Text + "; " + Mismatch());
            Check("y no muestra los datos de la anterior", !shown.Contains("2560"), "con la Samsung elegida se ve " + shown);
            f.Blind.Clear(); m.Pick("a"); Settle(); m.Pick("c"); Settle(); Sane("al volver a leerla");

            // Visto con un monitor de verdad: al cambiar los Hz pasa un rato sin contestar al brillo.
            f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); ScreensPage.LightRetry = 40; f.Deaf = 5; bool denied = false; var ear = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(5) }; ear.Tick += delegate { denied |= Vis("NoLight"); }; ear.Start();
            Do(() => Tap(RateButtons().Last())); bool heard = Until(() => f.Deaf == 0 && Vis("LightBox") && F<TextBlock>("LightText").Text == "" + f.All[1].Light, 3000); ear.Stop(); ScreensPage.LightRetry = 1000;
            Check("si el monitor calla justo después de un cambio, no dice que no se puede y al rato lee el brillo", heard && !denied, "leído " + heard + ", dijo que no " + denied + ", faltaban " + f.Deaf);
        }

        static void Unplugging()
        {
            OpenPanel("3"); m.Pick("b"); Settle(); f.Unplug("b"); f.Save(); Announce(); Settle();
            Check("si desconectan la elegida, pasa a otra", m.Map.SelectedId != "b" && m.Map.Displays.Count == 2, m.Map.SelectedId); Sane("tras desconectar la elegida");
            f.Unplug("a"); f.Save(); Announce(); Settle(); Check("si queda una sola, ya no ofrece apagarla ni los modos", !Vis("TurnOff") && !Vis("Modes")); Sane("con la que queda");
            f = FakeScreens.Use(3); Announce(); Settle(); Sane("al volver a conectarlas");

            // El controlador se reinicia: por un momento no hay ninguna.
            m.Pick("b"); Settle(); var back = Displays.Override; string lost = null; try { Displays.Override = () => new List<DisplayInfo>(); Announce(); Pump(250); } catch (Exception e) { lost = e.GetBaseException().ToString(); }
            Displays.Override = back; Announce(); Settle(); Check("si por un momento no hay ninguna pantalla, sigue viva", lost == null, lost); Sane("cuando vuelven todas");

            m.Pick("b"); Settle(); f.Unplug("c"); f.Save(); string log = Do(() => Tap(TurnButtons()[1])); // Windows aún no ha avisado
            Check("si otra se desconectó sin avisar, lo explica o lo resuelve", ToastSays().Contains("desconect") || f.Look("b").Turn == 90, ToastSays() + "; " + log); Sane("tras desconectar otra sin aviso");
            f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); f.Unplug("b"); f.Save(); log = Do(() => Tap(TurnButtons()[1])); Check("si la elegida se desconectó sin avisar, no falla", ToastSays() != "" && m.Map.SelectedId != "b", ToastSays() + "; " + log); Sane("tras tocar una desconectada");
            foreach (string gone in new[] { "b", "c" })
            {
                f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); f.During = what => { f.During = null; f.Unplug(gone); }; log = Do(() => Tap(TurnButtons()[1])); Announce(); Settle();
                string s = string.Join(", ", FakeScreens.Faults(Places())), miss = Mismatch(); Check("si desconectan " + (gone == "b" ? "la que se gira" : "otra") + " a mitad del cambio, queda todo en orden", Displays.GetAll().Count == 2 && !m.Page.Busy && s == "" && miss == null, ToastSays() + "; " + s + "; " + miss + "; " + log);
                f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); reply = null; f.Log.Clear(); Tap(TurnButtons()[1]); Until(() => Trial.Asking != null, 3000); f.Unplug(gone); Announce(); Settle(); reply = "Keep";
                s = string.Join(", ", FakeScreens.Faults(Places())); miss = Mismatch(); Check("si desconectan " + (gone == "b" ? "la que se gira" : "otra") + " durante la pregunta, vuelve y no guarda", Displays.GetAll().Count == 2 && s == "" && miss == null && !f.Log.Contains("guardar") && (gone == "b" || f.Look("b").Turn == 0), ToastSays() + "; " + s + "; " + miss + "; " + string.Join(" | ", f.Log));
            }
            f = FakeScreens.Use(3); Announce(); m.Pick("b"); Settle(); var where = Places(); f.Unplug("c"); f.Save();
            log = Do(() => Drag("b", -4000, 0, where)); Check("si desconectan otra mientras arrastras, no falla", !m.Page.Busy, ToastSays() + "; " + log); Sane("tras soltar con una menos");
        }

        // ---------- Cuenta regresiva ----------

        static Window owner; static bool asked; static long askedAt, tookMs; static string question, first;

        static Trial.Result TryOut(string display, Func<string> change, Action answer)
        {
            asked = false; question = ""; var c = Stopwatch.StartNew(); var task = Trial.Run(owner, Palette.Default, display, change);
            while (!task.IsCompleted && c.ElapsedMilliseconds < 12000)
            {
                if (!asked && Trial.Asking != null && Trial.Asking.IsVisible) { asked = true; askedAt = c.ElapsedMilliseconds; question = Words(Trial.Asking); if (answer != null) answer(); }
                Pump(15);
            }
            tookMs = c.ElapsedMilliseconds; Pump(30);
            if (!task.IsCompleted) { Check("la cuenta regresiva termina", false, "sigue abierta tras 12 s"); return new Trial.Result { Problem = "no terminó" }; }
            if (task.IsFaulted) { Check("la cuenta regresiva no revienta", false, task.Exception.GetBaseException().ToString()); return new Trial.Result { Problem = "reventó" }; }
            return task.Result;
        }
        static Action Answer(string name) { return () => Tap(Option(name)); }
        static void Send(Key k, bool release = true)
        {
            var w = Trial.Asking; if (w == null) return; var target = FocusManager.GetFocusedElement(w) ?? w; var force = typeof(KeyboardDevice).GetProperty("ForceTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            if (force != null) force.SetValue(Keyboard.PrimaryDevice, target, null);
            try { foreach (var ev in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent }) if (w.IsVisible && (release || ev == Keyboard.PreviewKeyDownEvent)) InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), Environment.TickCount, k) { RoutedEvent = ev }); }
            finally { if (force != null) force.SetValue(Keyboard.PrimaryDevice, null, null); }
        }
        static string MarkFile { get { return Path.Combine(Config.Dir, "prueba-pantallas.txt"); } }
        static Func<string> TurnB() { return () => ScreenEngine.Now.Apply(PlanOf(Layout.Resize(Places(), "b", new System.Drawing.Size(1440, 2560)), "b", 90, null)); }
        static void Fresh() { f = FakeScreens.Use(3); first = f.Text; File.Delete(MarkFile); Pump(20); }

        /// Al final: aplicado = lo que aceptó la persona, y guardado igual, sin huellas en la carpeta.
        static void End(string name, Trial.Result r, bool accepted, bool? problem = null)
        {
            bool turned = f.Look("b") != null && f.Look("b").Turn == 90; string log = string.Join(" | ", f.Log);
            Check(name + ": queda lo que la persona quiso", accepted ? turned && f.Text != first : f.Text == first, log);
            Check(name + ": solo se guarda con su sí", accepted ? f.SavedText == f.Text : f.SavedText == first && !log.Contains("guardar"), log);
            Check(name + ": lo cuenta bien", r.Kept == accepted && (problem == null || (r.Problem != null) == problem) && (r.Problem == null || BadMessage(r.Problem) == null), "Kept " + r.Kept + ", Problem " + (r.Problem ?? "null"));
            Check(name + ": no deja la pregunta ni la marca", Trial.Asking == null && !Trial.Running && !File.Exists(MarkFile));
        }
        static void OpenOwner()
        {
            if (Application.Current == null) new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            MainWindow.Testing = true; owner = new Window { Left = -8000, Top = 0, Width = 400, Height = 300, ShowActivated = false, ShowInTaskbar = false }; owner.Show(); Pump(50);
        }

        static void Trials()
        {
            OpenOwner(); Trial.Result r = null;
            Fresh(); Check("abrir sin nada pendiente no toca las pantallas", Trial.RestorePending() && f.Log.Count == 0, string.Join(" | ", f.Log));
            Fresh(); End("conservar", TryOut("b", TurnB(), () => { Pump(350); Save((FrameworkElement)Trial.Asking.Content, 96, Path.Combine(dir, "pregunta.png")); Answer("Keep")(); }), true, false); Check("la pregunta sale enseguida", asked && askedAt < 1500, askedAt + " ms: " + question);
            Fresh(); End("deshacer", TryOut("b", TurnB(), Answer("Undo")), false, false);
            Fresh(); r = TryOut("b", TurnB(), null); End("sin respuesta", r, false, false); Check("espera el tiempo que promete y lo cuenta", r.TimedOut && tookMs - askedAt > Trial.Seconds * 1000 - 500 && tookMs - askedAt < Trial.Seconds * 1000 + 1500, (tookMs - askedAt) + " ms");
            Fresh(); f.FailOn = "aplicar"; End("error al aplicar", TryOut("b", TurnB(), null), false, true); Check("si no se aplicó, no pregunta", !asked, question);
            Fresh(); r = TryOut("b", () => { TurnB()(); throw new InvalidOperationException("Fallo de mentira en el controlador."); }, null); End("el cambio revienta a medias", r, false, true);
            Fresh(); f.FailOn = "volver"; f.FailTimes = 3; End("error al volver, unas veces", TryOut("b", TurnB(), Answer("Undo")), false, false);
            Fresh(); f.FailOn = "volver"; f.FailTimes = 999; r = TryOut("b", TurnB(), Answer("Undo")); Check("error al volver siempre: lo dice, no guarda y deja la marca", !r.Kept && BadMessage(r.Problem) == null && f.SavedText == first && !f.Log.Contains("guardar") && File.Exists(MarkFile), r.Problem + "; " + f.Log.Count + " intentos");
            Fresh(); f.FailOn = "guardar"; f.FailTimes = 999; r = TryOut("b", TurnB(), Answer("Keep")); Check("error al guardar: no quita lo aceptado y lo avisa", r.Kept && f.Look("b").Turn == 90 && BadMessage(r.Problem) == null, "Kept " + r.Kept + ", " + r.Problem + "; " + string.Join(" | ", f.Log));
            Fresh(); f.DelayMs = 1300; long stuck = Frozen(() => r = TryOut("b", TurnB(), Answer("Keep"))); f.DelayMs = 0; End("motor lento", r, true, false); Check("motor lento: la ventana no se congela", stuck < 300, stuck + " ms");
            Fresh(); End("Esc a ciegas", TryOut("b", TurnB(), () => { Pump(700); Send(Key.Escape); }), false, false); Check("Esc deshace al momento", tookMs - askedAt < 1500, (tookMs - askedAt) + " ms");
            Fresh(); End("Enter a ciegas", TryOut("b", TurnB(), () => { Pump(700); Send(Key.Enter); }), false, false); Check("Enter deshace al momento", tookMs - askedAt < 1500, (tookMs - askedAt) + " ms");
            Fresh(); End("Espacio a ciegas", TryOut("b", TurnB(), () => { Pump(700); Send(Key.Space); }), false, false);
            Fresh(); End("una tecla que ya venía pulsada no contesta", TryOut("b", TurnB(), () => { for (int i = 0; i < 38; i++) { Send(Key.Enter, false); Pump(25); } bool still = Trial.Asking != null && Trial.Running; Check("con Enter apretado desde antes sigue preguntando", still); Send(Key.Enter); if (still) Answer("Keep")(); }), true, false);
            Fresh(); End("ir a Conservar y pulsar Enter", TryOut("b", TurnB(), () => { Pump(700); Option("Keep").Focus(); FocusManager.SetFocusedElement(Trial.Asking, Option("Keep")); Send(Key.Enter); }), true, false);
        }

        static void OddTrials()
        {
            OpenOwner(); Trial.Result r;
            foreach (string s in new[] { "1", "2", "3" }.Concat(FakeScreens.Scenes))
            {
                FakeScreens.Use(s); foreach (var d in Displays.GetAll()) foreach (double dpi in new[] { 96.0, 144, 288 }) { var q = Trial.Question.Fit(d.Bounds, dpi); if (!d.Bounds.Contains(q) || q.Width < 420) Check("la pregunta cabe en " + d.Name, false, q + " en " + d.Bounds + " a " + dpi + " ppp"); }
            }
            foreach (string gone in new[] { "b", "c", "a" })
            {
                Fresh(); r = TryOut("b", TurnB(), () => f.Unplug(gone)); string s = string.Join(", ", FakeScreens.Faults(Places()));
                Check("si desconectan " + gone + " durante la pregunta: reparto válido, sin girar y sin guardar", !r.Kept && s == "" && !f.Log.Contains("guardar") && (f.Look("b") == null || f.Look("b").Turn == 0) && !File.Exists(MarkFile), s + " " + r.Problem + "; " + f.Text + "; " + string.Join(" | ", f.Log));
            }
            // Dos a la vez: la segunda no entra, y nada se guarda si nadie dijo que sí.
            Fresh(); var one = Trial.Run(owner, Palette.Default, "b", TurnB()); var two = Trial.Run(owner, Palette.Default, "a", () => ScreenEngine.Now.SetTopology(Topology.Only, "a")); var c = Stopwatch.StartNew();
            Check("una segunda prueba no entra y lo explica", two.IsCompleted && !two.Result.Kept && BadMessage(two.Result.Problem) == null, two.IsCompleted ? two.Result.Problem : "quedó en espera");
            while (!(one.IsCompleted && two.IsCompleted) && c.ElapsedMilliseconds < 12000) Pump(20);
            Check("dos pruebas a la vez: vuelve todo y nada se guarda", one.IsCompleted && f.Text == first && !f.Log.Contains("guardar"), f.Text + "; " + string.Join(" | ", f.Log));

            Fresh(); r = TryOut("b", () => ScreenEngine.Now.SetTopology(Topology.Only, "a"), null); End("apagar la pantalla de la pregunta", r, false, false); Check("y aun así pregunta en otra", asked, question);

            // Con el PC bloqueado Windows rechaza todo: ese rato no cuenta como intentos.
            Fresh(); var until = Stopwatch.StartNew(); Trial.Locked = () => until.ElapsedMilliseconds < 2600; f.FailOn = "volver"; f.FailTimes = 40; End("deshacer con el PC bloqueado", TryOut("b", TurnB(), Answer("Undo")), false, false); Trial.Locked = () => false;

            // La app muere a mitad: otra copia la encuentra al abrir.
            Fresh(); bool marked = false; TryOut("b", TurnB(), () => { marked = File.Exists(MarkFile); Answer("Undo")(); }); Check("mientras pregunta deja una marca por si la app muere", marked);
            Action die = () => { Fresh(); TurnB()(); f.Log.Clear(); File.WriteAllText(MarkFile, "x"); };
            die(); Check("al volver a abrir deshace lo que quedó a medias", Trial.RestorePending() && f.Text == first && !File.Exists(MarkFile) && !f.Log.Contains("guardar"), f.Text + "; " + string.Join(" | ", f.Log));
            die(); f.FailOn = "volver"; f.FailTimes = 99; Check("si no puede deshacerlo al abrir, lo dice y lo deja anotado", !Trial.RestorePending() && File.Exists(MarkFile), string.Join(" | ", f.Log));
            foreach (var t in new Dictionary<string, Action> { { "Trial.Abandon", () => Trial.Abandon() }, { "Program.Rescue", () => Program.Rescue() } })
            {
                Fresh(); Trial.Seconds = 8; var task = Trial.Run(owner, Palette.Default, "b", TurnB()); Until(() => Trial.Asking != null, 3000); t.Value();
                Check(t.Key + " a mitad: al volver ya está deshecho", f.Text == first && !Trial.Running && !File.Exists(MarkFile) && !f.Log.Contains("guardar"), f.Text + "; " + string.Join(" | ", f.Log)); Until(() => task.IsCompleted, 2000); Pump(50);
                Fresh(); f.DelayMs = 500; task = Trial.Run(owner, Palette.Default, "b", TurnB()); Pump(60); t.Value(); f.DelayMs = 0;
                Check(t.Key + " mientras se aplica: también", f.Text == first && !Trial.Running && !f.Log.Contains("guardar"), f.Text + "; " + string.Join(" | ", f.Log)); Until(() => task.IsCompleted, 2000); Pump(50);
            }

            // Cerrar la app con la pregunta abierta: la ventana ya no atiende y aun así vuelve.
            Trial.Seconds = 8; File.Delete(MarkFile); OpenPanel("3"); m.Pick("b"); Settle(); string was = f.Text; f.Log.Clear(); Tap(TurnButtons()[1]); Until(() => Trial.Asking != null, 3000); m.Close(); m = null;
            for (var t = Stopwatch.StartNew(); Trial.Running && t.ElapsedMilliseconds < 4000; ) Thread.Sleep(20);
            Check("cerrar la app a mitad: vuelve sin guardar", f.Text == was && !Trial.Running && !f.Log.Contains("guardar"), f.Text + "; " + string.Join(" | ", f.Log)); Pump(100);
        }

        // ---------- Fotos del panel ----------

        static readonly Dictionary<string, BitmapSource> Papers = new Dictionary<string, BitmapSource>();
        static void PanelPhotos(string scene)
        {
            var files = Directory.GetFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper"), "*.jpg", SearchOption.AllDirectories).OrderBy(x => x).ToArray();
            if (files.Length > 0 && scene != "sin-nombre" && scene != "vieja")
                Wallpaper.Override = id => { lock (Papers) { BitmapSource b; if (!Papers.TryGetValue(id, out b)) Papers[id] = b = Pictures.Load(files[(id[0] * 5 + id.Length * 3 + scene.Length) % files.Length], 720, 0); return b; } };
            OpenPanel(scene); bool normal = scene.Length == 1;
            foreach (var z in new[] { new Size(880, 600), new Size(1200, 760), new Size(1920, 1040) })
            {
                m.Width = z.Width; m.Height = z.Height; Pump(250); var bad = new List<string>(); var soft = new List<string>(); string scroll = "";
                foreach (var d in Displays.GetAll())
                {
                    m.Pick(d.Id); Settle(); Pump(60); var labels = new HashSet<string>(Descendants<TextBlock>(m.Map).Select(t => "texto cortado \"" + t.Text + "\""));
                    foreach (string p in Problems(m)) (!normal && labels.Any(p.StartsWith) ? soft : bad).Add(d.Name + ": " + p);
                    var v = F<ScrollViewer>("Settings"); if (v.ScrollableHeight > 1) scroll = "hay que bajar " + (int)v.ScrollableHeight + " px para ver todo";
                }
                Check("a " + z.Width + "x" + z.Height + " nada se corta, se monta ni se pierde", bad.Count == 0, string.Join(" | ", bad.Distinct().Take(8)));
                if (soft.Count > 0) Console.WriteLine("AVISO a " + z.Width + "x" + z.Height + " en el dibujo: " + string.Join(" | ", soft.Select(s => s.Substring(s.IndexOf("texto"))).Distinct().Take(6)));
                if (scroll != "") Console.WriteLine("AVISO a " + z.Width + "x" + z.Height + " " + scroll);
                var pick = Displays.GetAll().OrderByDescending(d => d.Name.Length).First(); m.Pick(pick.Id); Settle(); Pump(500);
                Save(m.Root, 96, Path.Combine(dir, "panel-" + scene + "-" + (int)z.Width + ".png"));
            }
            // Con la pregunta abierta: el aviso y los ajustes apagados también tienen que caber.
            m.Width = 880; m.Height = 600; Pump(150); reply = null; Tap(TurnButtons().First(b => b.IsChecked != true)); Until(() => Trial.Asking != null, 3000); Pump(500);
            var tight = Problems(m).Where(p => !p.StartsWith("casi no se ve")).Where(p => normal || !Descendants<TextBlock>(m.Map).Any(t => p.StartsWith("texto cortado \"" + t.Text + "\""))).ToList(); Check("a 880x600 con la pregunta abierta nada se corta", tight.Count == 0, string.Join(" | ", tight.Take(6)));
            Save(m.Root, 96, Path.Combine(dir, "panel-" + scene + "-pregunta.png")); Answer("Undo")(); Settle(); reply = "Keep";
            foreach (var d in Displays.GetAll()) { m.Pick(d.Id); Settle(); Do(() => Tap(TurnButtons()[1])); Sane("al girar " + d.Name); Do(() => Tap(TurnButtons()[0])); }
            // Con las demás apagadas: los botones de encender tienen que caber debajo del dibujo.
            if (f.Connected < 2) return;
            Do(() => Tap(F<RadioButton>("ModeOnly"))); Is("ofrece encender las " + f.Off.Count + " apagadas", DarkButtons().Count, f.Off.Count + (f.Off.Count > 1 ? 1 : 0));
            foreach (var z in new[] { new Size(880, 600), new Size(1200, 760) })
            {
                m.Width = z.Width; m.Height = z.Height; Pump(500);
                var bad = Problems(m).Where(p => normal || !p.StartsWith("texto cortado")).ToList(); Check("a " + z.Width + "x" + z.Height + " con las demás apagadas todo cabe", bad.Count == 0, string.Join(" | ", bad.Take(6)));
                Save(m.Root, 96, Path.Combine(dir, "panel-" + scene + "-apagadas-" + (int)z.Width + ".png"));
            }
        }

        /// Une las fotos en hojas para mirarlas de un vistazo.
        static void Sheets()
        {
            foreach (int width in new[] { 880, 1200, 1920 })
            {
                var wrap = new WrapPanel { Width = 1560, Background = Brushes.Black };
                foreach (string s in new[] { "1", "2", "3" }.Concat(FakeScreens.Scenes))
                {
                    string file = Path.Combine(dir, "panel-" + s + "-" + width + ".png"); if (!File.Exists(file)) continue;
                    var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(file); b.EndInit();
                    var image = new Image { Source = b, Width = 510, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                    var cell = new StackPanel { Margin = new Thickness(5) }; cell.Children.Add(new TextBlock { Text = s, Foreground = Brushes.White, FontSize = 15 }); cell.Children.Add(image); wrap.Children.Add(cell);
                }
                wrap.Measure(new Size(1560, 9999)); wrap.Arrange(new Rect(wrap.DesiredSize)); wrap.UpdateLayout(); Save(wrap, 96, Path.Combine(dir, "hoja-" + width + ".png"));
            }
            Check("hojas de fotos", true);
        }
    }
}
