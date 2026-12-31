using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace ScreenManagement
{
    /// Monitores de mentira: sirven para probar la app y sacar capturas sin tocar los de verdad.
    public class FakeScreens : ScreenEngine
    {
        public class One
        {
            public DisplayInfo D; public ScreenInfo I; public bool On = true; public int Light = -1;
            public One Copy()
            {
                return new One { On = On, Light = Light,
                    D = new DisplayInfo { Number = D.Number, Device = D.Device, Id = D.Id, Name = D.Name, Internal = D.Internal, Bounds = D.Bounds },
                    I = new ScreenInfo { Id = I.Id, Connection = I.Connection, Inches = I.Inches, Turn = I.Turn, Current = I.Current, Best = I.Best, Modes = I.Modes.ToList(),
                        Scale = I.Scale, BestScale = I.BestScale, Scales = I.Scales.ToList(), CanHdr = I.CanHdr, Hdr = I.Hdr } };
            }
        }
        class State { public List<One> All; public Topology Mode; }

        public List<One> All = new List<One>(); public Topology Mode = Topology.Extend;
        public readonly List<string> Log = new List<string>();
        /// Lo que Windows no habría aceptado tal cual: pantallas montadas, separadas, sin principal...
        public readonly List<string> Broken = new List<string>();
        public string FailNext; public int DelayMs, ReadDelayMs;
        public int Deaf; // cuántas veces más el monitor no contesta al leer el brillo
        /// Encendidas, pero que Windows no deja leer.
        public readonly HashSet<string> Blind = new HashSet<string>();
        /// Falla todo lo que empiece así (por ejemplo "volver"), tantas veces como diga FailTimes.
        public string FailOn; public int FailTimes = 1;
        /// Se llama en mitad de un cambio, antes de aplicarlo: para desconectar algo justo ahí.
        public Action<string> During;
        State saved;

        // ---------- Escenas ----------

        public static readonly string[] Scenes = { "cuatro", "seis", "gemelos", "sin-nombre", "4k", "vieja", "un-modo", "nombres-largos", "muchos-hz", "vertical-sola" };

        /// 1: laptop. 2: además un LG de 165 Hz. 3: además un Samsung en vertical a la izquierda.
        public static FakeScreens Use(int count)
        {
            var f = new FakeScreens();
            f.Add("a", "Laptop", true, "", 15.6, 0, 1920, 1080, new[] { 144, 60 }, 0, 0, 125, false, 70);
            if (count > 1) f.Add("b", "LG ULTRAGEAR", false, "DisplayPort", 27, 0, 2560, 1440, new[] { 165, 144, 120, 60 }, 1920, -200, 100, true, 45);
            if (count > 2) f.Add("c", "Samsung", false, "HDMI", 24, 90, 1920, 1080, new[] { 75, 60 }, -1080, -400, 100, false, -1);
            return f.Start();
        }

        /// Un número (1, 2 o 3) o un caso raro de Scenes.
        public static FakeScreens Use(string scene)
        {
            int n; if (int.TryParse(scene, out n)) return Use(n);
            var f = new FakeScreens(); int[] office = { 75, 60 };
            switch (scene)
            {
                case "cuatro":
                    f = Use(3); f.Add("d", "DELL U2720Q", false, "USB-C", 27, 0, 3840, 2160, new[] { 60, 30 }, 1920, -2360, 150, true, 30); break;
                case "seis":
                    f.Add("a", "Laptop", true, "", 14, 0, 1920, 1080, new[] { 60 }, 0, 0, 125, false, 70);
                    for (int i = 0; i < 5; i++) f.Add("m" + i, "ASUS VG249", false, i == 0 ? "HDMI" : "DisplayPort", 24, 0, 1920, 1080, new[] { 144, 60 }, i < 3 ? (i - 1) * 1920 : (i - 3) * 1920 - 960, i < 3 ? -1080 : -2160, 100, false, 50);
                    break;
                case "gemelos":
                    f.Add("a", "Laptop", true, "", 15.6, 0, 1920, 1080, new[] { 60 }, 0, 0, 125, false, 70);
                    f.Add("g1", "DELL P2419H", false, "DisplayPort", 24, 0, 1920, 1080, office, 1920, 0, 100, false, 60);
                    f.Add("g2", "DELL P2419H", false, "DisplayPort", 24, 0, 1920, 1080, office, 3840, 0, 100, false, 60); break;
                case "sin-nombre":
                    f.Add("a", "Laptop", true, "", 0, 0, 1366, 768, new[] { 60 }, 0, 0, 100, false, 70);
                    f.Add("x", "Pantalla 2", false, "", 0, 0, 1920, 1080, new[] { 60 }, 1366, 0, 0, false, -1); break;
                case "4k":
                    f.Add("t", "SAMSUNG", false, "HDMI", 55, 0, 3840, 2160, new[] { 120, 60, 30, 24 }, 0, 0, 300, true, -1);
                    f.Add("a", "Laptop", true, "", 15.6, 0, 1920, 1080, new[] { 144, 60 }, 3840, 1080, 125, false, 70); break;
                case "vieja":
                    f.Add("a", "Laptop", true, "", 15.6, 0, 1920, 1080, new[] { 60 }, 0, 0, 125, false, 70);
                    f.Add("p", "EPSON PJ", false, "VGA", 0, 0, 800, 600, new[] { 60 }, 1920, 0, 0, false, -1); break;
                case "un-modo":
                    f.Add("u", "Pantalla 1", false, "", 0, 0, 1024, 768, new[] { 60 }, 0, 0, 0, false, -1); break;
                case "nombres-largos":
                    f.Add("a", "Laptop", true, "", 17.3, 0, 1920, 1080, new[] { 144, 60 }, 0, 0, 125, false, 70);
                    f.Add("n", "Samsung Odyssey Neo G9 S57CG952NU de la sala", false, "DisplayPort", 57, 0, 5120, 1440, new[] { 240, 120, 60 }, 1920, 0, 100, true, 80);
                    f.Add("v", "BenQ ZOWIE XL2546K DyAc+ vertical", false, "Inalámbrica", 24.5, 270, 1920, 1080, new[] { 240, 60 }, -1080, 0, 100, false, 20); break;
                case "muchos-hz":
                    f.Add("z", "ALIENWARE AW2524H", false, "DisplayPort", 24.5, 0, 1920, 1080, new[] { 500, 480, 360, 300, 240, 200, 165, 144, 120, 100, 85, 75, 60, 50 }, 0, 0, 100, true, 90);
                    f.Add("a", "Laptop", true, "", 15.6, 0, 2560, 1600, new[] { 240, 60 }, -2560, 0, 150, true, 70); break;
                case "vertical-sola":
                    f.Add("c", "Samsung", false, "HDMI", 24, 90, 1920, 1080, office, 0, 0, 100, false, 55); break;
                default: throw new ArgumentException("No conozco la escena " + scene);
            }
            return f.Start();
        }

        FakeScreens Start()
        {
            saved = Now2(); Log.Clear(); Broken.Clear();
            ScreenEngine.Now = this; Displays.Override = List; Displays.OverrideCanExtend = null; return this;
        }

        static readonly int[][] Sizes = { new[] { 5120, 1440 }, new[] { 3840, 2160 }, new[] { 2560, 1600 }, new[] { 2560, 1440 }, new[] { 1920, 1200 }, new[] { 1920, 1080 }, new[] { 1680, 1050 },
            new[] { 1600, 900 }, new[] { 1366, 768 }, new[] { 1280, 720 }, new[] { 1024, 768 }, new[] { 800, 600 } };

        void Add(string id, string name, bool inside, string wire, double inches, int turn, int w, int h, int[] hz, int x, int y, int scale, bool hdr, int light)
        {
            var i = new ScreenInfo { Id = id, Connection = wire, Inches = inches, Turn = turn, Scale = scale, BestScale = scale, CanHdr = hdr };
            if (scale > 0) i.Scales = new[] { 100, 125, 150, 175, 200, 225, 250, 300, 350 }.Where(s => s <= Math.Max(175, scale + 50)).ToList();
            foreach (var s in Sizes)
                if (s[0] == w && s[1] == h || hz.Length > 1 && s[0] < w && s[1] <= h && s[0] >= 1280) foreach (int z in hz) i.Modes.Add(new ScreenMode { Width = s[0], Height = s[1], Hz = z });
            i.Current = i.Best = i.Modes[0];
            All.Add(new One { I = i, Light = light, D = new DisplayInfo { Number = All.Count + 1, Device = @"\\.\DISPLAY" + (All.Count + 1), Id = id, Name = name, Internal = inside,
                Bounds = new Rectangle(x, y, turn % 180 == 0 ? w : h, turn % 180 == 0 ? h : w) } });
        }

        // ---------- Estado ----------

        List<DisplayInfo> List() { lock (this) return Lit().Select(o => o.Copy().D).ToList(); }
        List<One> Lit() { return (Mode == Topology.Clone ? All.Take(1) : All.Where(o => o.On)).ToList(); }
        State Now2() { return new State { All = All.Select(o => o.Copy()).ToList(), Mode = Mode }; }
        void Put(State s) { All = s.All.Select(o => o.Copy()).ToList(); Mode = s.Mode; }
        One Get(string id) { return All.FirstOrDefault(o => o.D.Id == id && o.On); }

        static string Describe(State s)
        {
            return s.Mode + ": " + string.Join("; ", s.All.Select(o => o.D.Id + (o.On ? "" : " apagada") + " " + o.D.Bounds.X + "," + o.D.Bounds.Y + " " + o.D.Bounds.Width + "x" + o.D.Bounds.Height
                + " " + o.I.Turn + "° " + o.I.Current.Width + "x" + o.I.Current.Height + "@" + o.I.Current.Hz + " " + o.I.Scale + "%" + (o.I.Hdr ? " HDR" : "")));
        }
        /// Cómo están ahora y cómo quedarían después de reiniciar, para comparar.
        public string Text { get { lock (this) return Describe(Now2()); } }
        public string SavedText { get { lock (this) return Describe(saved); } }

        /// Desenchufa un monitor: Windows apaga esa salida y acomoda las demás desde (0, 0).
        public void Unplug(string id)
        {
            lock (this)
            {
                bool wasPrimary = All.Any(o => o.D.Id == id && o.D.Primary); All.RemoveAll(o => o.D.Id == id);
                if (All.Count > 0 && !All.Any(o => o.On)) All[0].On = true;
                if (wasPrimary && All.Count > 0) { var p = All.First(o => o.On).D.Bounds.Location; foreach (var o in All) o.D.Bounds = new Rectangle(o.D.Bounds.X - p.X, o.D.Bounds.Y - p.Y, o.D.Bounds.Width, o.D.Bounds.Height); }
                Tidy();
                Log.Add("desconectada " + id);
            }
        }

        /// Problemas de un reparto de pantallas: montadas, sueltas o sin una sola principal en (0, 0).
        public static List<string> Faults(IEnumerable<KeyValuePair<string, Rectangle>> where)
        {
            var bad = new List<string>(); var all = where.ToList();
            int main = all.Count(x => x.Value.Location == Point.Empty);
            if (main != 1) bad.Add(main == 0 ? "ninguna en (0, 0)" : main + " en (0, 0)");
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    var x = Rectangle.Intersect(all[i].Value, all[j].Value);
                    if (x.Width > 0 && x.Height > 0) bad.Add(all[i].Key + " se monta con " + all[j].Key + " (" + x.Width + "x" + x.Height + ")");
                }
            if (all.Count > 1)
            {
                var seen = new HashSet<int> { 0 }; var next = new Queue<int>(seen);
                while (next.Count > 0) { int i = next.Dequeue(); for (int j = 0; j < all.Count; j++) if (!seen.Contains(j) && Touch(all[i].Value, all[j].Value)) { seen.Add(j); next.Enqueue(j); } }
                if (seen.Count < all.Count) bad.Add("sueltas: " + string.Join(", ", all.Where((x, i) => !seen.Contains(i)).Select(x => x.Key)));
            }
            return bad;
        }
        /// Se tocan por un lado, no solo por la esquina: por ahí pasa el ratón.
        public static bool Touch(Rectangle a, Rectangle b)
        {
            bool side = (a.Right == b.Left || b.Right == a.Left) && Math.Min(a.Bottom, b.Bottom) > Math.Max(a.Top, b.Top);
            return side || (a.Bottom == b.Top || b.Bottom == a.Top) && Math.Min(a.Right, b.Right) > Math.Max(a.Left, b.Left);
        }

        // ---------- Lo que pide la app ----------

        string Do(string what, Func<string> a)
        {
            if (DelayMs > 0) Thread.Sleep(DelayMs);
            var d = During; if (d != null) d(what);
            lock (this)
            {
                Log.Add(what);
                if (FailNext != null) { string f = FailNext; FailNext = null; return f; }
                if (FailOn != null && FailTimes > 0 && what.StartsWith(FailOn)) { FailTimes--; return "Windows no dejó hacerlo (falla de mentira)."; }
                return a();
            }
        }
        const string Gone = "Esa pantalla ya no está conectada.";

        public override int Connected { get { lock (this) return All.Count; } }
        public override Topology Topology { get { lock (this) return Mode == Topology.Clone ? Mode : All.Count > 1 && All.Count(o => o.On) == 1 ? Topology.Only : Topology.Extend; } }
        public override List<DisplayInfo> Off { get { lock (this) return Mode == Topology.Clone ? new List<DisplayInfo>() : All.Where(o => !o.On).Select(o => o.Copy().D).ToList(); } }
        public override ScreenInfo Read(string id) { if (ReadDelayMs > 0) Thread.Sleep(ReadDelayMs); return Blind.Contains(id) ? null : Look(id); }
        /// Lo mismo que Read, pero sin demoras: para que las pruebas comparen.
        public ScreenInfo Look(string id) { lock (this) { var o = Lit().FirstOrDefault(x => x.D.Id == id); return o == null ? null : o.Copy().I; } }
        public override string Apply(List<ScreenPlan> all)
        {
            if (all == null || all.Count == 0) return "No hay ninguna pantalla que dejar encendida.";
            return Do("aplicar " + string.Join("; ", all.Select(p => p.Id + " " + p.At.X + "," + p.At.Y + " " + p.Turn + "°" + (p.Mode == null ? "" : " " + p.Mode.Width + "x" + p.Mode.Height + "@" + p.Mode.Hz))), delegate
            {
                if (all.Any(p => Get(p.Id) == null)) return Gone;
                string text = Log.Last(); var where = new Dictionary<string, Rectangle>();
                foreach (var p in all)
                {
                    var o = Get(p.Id); var m = p.Mode ?? o.I.Current; bool flat = p.Turn % 180 == 0;
                    if (p.Turn != 0 && p.Turn != 90 && p.Turn != 180 && p.Turn != 270) Broken.Add("giro de " + p.Turn + "°: " + text);
                    if (!o.I.Modes.Any(x => x.SameSize(m) && x.Hz == m.Hz)) Broken.Add(p.Id + " no tiene " + m.Width + "x" + m.Height + "@" + m.Hz + ": " + text);
                    if (where.ContainsKey(p.Id)) Broken.Add(p.Id + " viene dos veces: " + text);
                    where[p.Id] = new Rectangle(p.At, new Size(flat ? m.Width : m.Height, flat ? m.Height : m.Width));
                }
                foreach (string s in Faults(where)) Broken.Add(s + ": " + text);
                if (Mode != Topology.Clone) // las duplicadas muestran la misma imagen y van juntas: no se apagan
                {
                    foreach (var o in All) o.On = where.ContainsKey(o.D.Id); // las que no vienen se apagan
                    if (All.Count > 1) Mode = where.Count == 1 ? Topology.Only : Topology.Extend;
                }
                foreach (var p in all) { var o = Get(p.Id); if (p.Mode != null) o.I.Current = p.Mode; o.I.Turn = p.Turn; o.D.Bounds = where[p.Id]; }
                return null;
            });
        }
        public override string SetTopology(Topology t, string only)
        {
            return Do("modo " + t + (t == Topology.Only ? " " + only : ""), delegate
            {
                if (t == Topology.Only && All.All(o => o.D.Id != only)) return Gone;
                Mode = t; foreach (var o in All) o.On = t != Topology.Only || o.D.Id == only;
                if (t == Topology.Only) { var o = Get(only); o.D.Bounds = new Rectangle(Point.Empty, o.D.Bounds.Size); }
                else if (t == Topology.Clone) All[0].D.Bounds = new Rectangle(Point.Empty, All[0].D.Bounds.Size);
                else { int x = 0; foreach (var o in All) { o.D.Bounds = new Rectangle(new Point(x, 0), o.D.Bounds.Size); x += o.D.Bounds.Width; } }
                return null;
            });
        }
        public override string TurnOn(string id)
        {
            return Do("encender " + id, delegate
            {
                var o = All.FirstOrDefault(x => x.D.Id == id); if (o == null) return Gone;
                o.On = true; Mode = Topology.Extend; Tidy(); return null;
            });
        }
        public override string Save() { return Do("guardar", delegate { saved = Now2(); return null; }); }
        public override object Capture() { lock (this) return Now2(); }
        public override string Restore(object before)
        {
            return Do(before == null ? "volver a lo guardado" : "volver", delegate
            {
                var s = before as State ?? saved;
                if (before == null) // Windows usa lo guardado para los monitores que siguen ahí
                {
                    var left = s.All.Where(o => All.Any(x => x.D.Id == o.D.Id)).Select(o => o.Copy()).ToList();
                    if (left.Count < s.All.Count) { if (left.Count > 0 && !left.Any(o => o.On)) left[0].On = true; Put(new State { All = left, Mode = Topology.Extend }); Tidy(); return null; }
                }
                else if (s.All.Any(o => o.On && All.All(x => x.D.Id != o.D.Id))) return Gone;
                Put(s); return null;
            });
        }
        /// Windows nunca deja un reparto imposible: si falta una, junta las que quedan.
        void Tidy()
        {
            var on = All.Where(o => o.On).ToList(); int x = 0;
            if (Faults(on.Select(o => new KeyValuePair<string, Rectangle>(o.D.Id, o.D.Bounds))).Count == 0) return;
            foreach (var o in on.OrderBy(o => o.D.Primary ? 0 : 1)) { o.D.Bounds = new Rectangle(new Point(x, 0), o.D.Bounds.Size); x += o.D.Bounds.Width; }
        }
        // La escala y el HDR quedan guardados al momento, igual que en Windows.
        string With(string what, string id, Action<One> a)
        {
            return Do(what, delegate { var o = Get(id); if (o == null) return Gone; a(o); foreach (var x in saved.All.Where(x => x.D.Id == id)) a(x); return null; });
        }
        public override string SetScale(string id, int percent)
        {
            return With("escala " + id + " " + percent, id, o => { if (!o.I.Scales.Contains(percent)) Broken.Add(id + " no admite " + percent + " %"); o.I.Scale = percent; });
        }
        public override string SetHdr(string id, bool on) { return With("hdr " + id + " " + on, id, o => { if (!o.I.CanHdr) Broken.Add(id + " no tiene HDR"); o.I.Hdr = on; }); }
        public override int ReadBrightness(string id) { if (ReadDelayMs > 0) Thread.Sleep(ReadDelayMs); lock (this) { if (Deaf > 0) { Deaf--; return -1; } var o = Get(id); return o == null ? -1 : o.Light; } }
        public override string SetBrightness(string id, int percent) { return With("brillo " + id + " " + percent, id, o => { if (percent < 0 || percent > 100) Broken.Add("brillo de " + percent); o.Light = percent; }); }
    }
}
