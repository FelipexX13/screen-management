using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace ScreenManagement
{
    /// Una resolución con su frecuencia. Ancho y alto son los de la pantalla sin girar.
    public class ScreenMode
    {
        public int Width, Height, Hz;
        public bool SameSize(ScreenMode o) { return o != null && o.Width == Width && o.Height == Height; }
    }

    /// Lo que Windows dice de una pantalla y lo que se le puede cambiar.
    public class ScreenInfo
    {
        public string Id;                 // el mismo de DisplayInfo
        public string Connection = "";    // "HDMI", "DisplayPort", "USB-C"...; vacío si no se sabe
        public double Inches;             // diagonal; 0 si el monitor no la dice
        public int Turn;                  // 0, 90, 180 o 270 grados
        public ScreenMode Current, Best;  // Best: la recomendada, con su frecuencia más alta
        public List<ScreenMode> Modes = new List<ScreenMode>(); // sin repetir, de mayor a menor
        public int Scale, BestScale;      // en %
        public List<int> Scales = new List<int>(); // vacía si no se puede cambiar
        public bool CanHdr, Hdr;
    }

    /// Cómo debe quedar una pantalla. Con Mode en null conserva su resolución y su frecuencia.
    public class ScreenPlan
    {
        public string Id; public Point At; public int Turn; public ScreenMode Mode;
    }

    public enum Topology { Extend, Clone, Only }

    /// Lo que la ventana le pide a Windows; las pruebas ponen otro en Now.
    /// Los cambios devuelven null si salieron bien, o el mensaje para el usuario.
    public abstract class ScreenEngine
    {
        public static ScreenEngine Now = new WindowsScreens();

        public abstract int Connected { get; }       // monitores enchufados, también los apagados o duplicados
        public abstract Topology Topology { get; }
        public abstract List<DisplayInfo> Off { get; } // enchufados y apagados; duplicando no cuenta ninguno
        public abstract ScreenInfo Read(string id);  // null si ya no está

        // Nada de esto queda guardado hasta llamar a Save: al reiniciar, Windows vuelve a lo anterior.
        /// Deja encendidas solo las de la lista, de una vez: las que no vengan se apagan.
        /// Con la lista vacía devuelve un error y no toca nada.
        public abstract string Apply(List<ScreenPlan> all);
        /// Extend enciende todas las conectadas; Only deja una sola (`only`), igual que Apply con una.
        /// Topology solo es Only si queda una encendida: con 2 de 3 sigue siendo Extend.
        public abstract string SetTopology(Topology t, string only);
        /// Enciende solo esa; las demás siguen como están, también las apagadas.
        public abstract string TurnOn(string id);
        public abstract string Save();
        public abstract object Capture();
        public abstract string Restore(object before);                // con null, lo último que quedó guardado

        public abstract string SetScale(string id, int percent);
        public abstract string SetHdr(string id, bool on);
        public abstract int ReadBrightness(string id);                // 0 a 100, o -1 si no se puede; puede tardar
        public abstract string SetBrightness(string id, int percent);
    }

    /// Los cambios son todo o nada: si dan error, las pantallas quedan como estaban.
    public class WindowsScreens : ScreenEngine
    {
        /// Con esto nada se aplica: Windows solo dice si lo aceptaría. Para pruebas.
        internal static bool DryRun { get { return dry || MainWindow.Testing; } set { dry = value; } }
        static bool dry;
        internal static string Way; // para pruebas: cómo aceptó Windows el último cambio

        readonly object gate = new object(); // un cambio a la vez
        bool noted; // Extender y Duplicar los anota Windows por su cuenta, sin esperar a Save

        // ---------- Leer ----------

        public override int Connected
        {
            get { return Displays.Override == null ? Displays.Connected() : Displays.GetAll().Count + (Displays.CanExtend() ? 1 : 0); }
        }

        public override Topology Topology
        {
            get
            {
                int images = Displays.GetAll().Count;
                if (Displays.Override == null) { var s = Setup.Active(); if (s != null && s.Paths.Length > images) return Topology.Clone; }
                return images == 1 && Connected > 1 ? Topology.Only : Topology.Extend;
            }
        }

        public override List<DisplayInfo> Off
        {
            get { return Displays.Override != null || Topology == Topology.Clone ? new List<DisplayInfo>() : Displays.Off(); }
        }

        public override ScreenInfo Read(string id)
        {
            Displays.PathInfo path; Displays.DevMode now;
            if (!Displays.PathOf(id, out path)) return null;
            string device = Displays.DeviceOf(path);
            if (device == null || !Displays.Now(device, out now)) return null;

            var s = new ScreenInfo { Id = id, Turn = (int)now.turn * 90, Connection = Wire(path.outputTech), Inches = Inches(id) };
            s.Modes = Useful(Displays.ModesOf(device).Where(m => m.bits == 32 && (m.flags & 2) == 0).Select(Flat), Flat(now)); // 2: entrelazado
            s.Current = s.Modes.First(m => Equal(m, Flat(now)));
            var native = Displays.NativeOf(path);
            s.Best = s.Modes.FirstOrDefault(m => m.Width == native.Width && m.Height == native.Height) ?? s.Modes[0];
            Extras.Read(s);
            return s;
        }

        /// Con la pantalla en vertical, Windows da los modos con el ancho y el alto cruzados.
        static ScreenMode Flat(Displays.DevMode m)
        {
            bool tall = m.turn % 2 == 1;
            return new ScreenMode { Width = (int)(tall ? m.height : m.width), Height = (int)(tall ? m.width : m.height), Hz = (int)m.hz };
        }

        static bool Equal(ScreenMode a, ScreenMode b) { return a.SameSize(b) && a.Hz == b.Hz; }

        /// Sin repetidos ni rarezas: fuera lo menor que 800 x 600 y los 59, 119, 143 o 164 Hz
        /// que acompañan a 60, 120, 144 o 165. La actual sale siempre.
        internal static List<ScreenMode> Useful(IEnumerable<ScreenMode> all, ScreenMode now)
        {
            var list = all.Concat(new[] { now }).GroupBy(m => new { m.Width, m.Height, m.Hz }).Select(g => g.First()).ToList();
            return list.Where(m => Equal(m, now) || m.Width >= 800 && m.Height >= 600 && m.Hz > 1
                    && (m.Hz % 5 == 0 || m.Hz % 12 == 0 || !list.Any(o => o.SameSize(m) && o.Hz == m.Hz + 1)))
                .OrderByDescending(m => m.Width).ThenByDescending(m => m.Height).ThenByDescending(m => m.Hz).ToList();
        }

        static string Wire(uint tech)
        {
            switch (tech)
            {
                case 0: return "VGA";
                case 4: return "DVI";
                case 5: return "HDMI";
                case 10: return "DisplayPort"; // también USB-C a monitor: por dentro es DisplayPort
                case 15: return Lang.T("wireless", "inalámbrica");
                case 16: return "USB";         // adaptadores y bases DisplayLink
                case 18: return "USB-C";
            }
            return "";
        }

        /// La diagonal según el propio monitor (su EDID, que Windows deja en el registro).
        static double Inches(string id)
        {
            var part = id.Split('#'); if (part.Length < 3) return 0; // \\?\DISPLAY#modelo#conexión#{...}
            using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\" + part[1] + "\\" + part[2] + @"\Device Parameters"))
                return Inches(k == null ? null : k.GetValue("EDID") as byte[]);
        }

        internal static double Inches(byte[] e)
        {
            if (e == null || e.Length < 128) return 0;
            double w = e[21] * 10, h = e[22] * 10; // en centímetros
            if ((e[54] | e[55]) != 0)              // y en milímetros, si el primer bloque describe un modo
            {
                int mw = e[66] | (e[68] & 0xf0) << 4, mh = e[67] | (e[68] & 0x0f) << 8;
                if (mw > 0 && mh > 0 && (w == 0 || Math.Abs(mw - w) <= 20 && Math.Abs(mh - h) <= 20)) { w = mw; h = mh; }
            }
            // Muchos televisores ponen solo la proporción: 16 x 9, 160 x 90 o 1600 x 900.
            foreach (var r in new[] { new[] { 16, 9 }, new[] { 16, 10 }, new[] { 4, 3 } })
                foreach (int x in new[] { 1, 10, 100 }) if (w == r[0] * x && h == r[1] * x) return 0;
            double d = Math.Round(Math.Sqrt(w * w + h * h) / 25.4, 1);
            return h > 0 && d >= 6 && d <= 130 ? d : 0;
        }

        // ---------- Cambiar ----------

        public override string Apply(List<ScreenPlan> all)
        {
            if (all == null || all.Count == 0) return Lang.T("At least one display has to stay on.", "Tiene que quedar al menos una pantalla encendida.");
            return Safely(delegate
            {
                var had = new Dictionary<string, ScreenMode>(); // el modo que conservan las que no lo cambian
                foreach (var p in all)
                {
                    string device; Displays.DevMode now;
                    if (!Look(p.Id, out device, out now)) return Gone;
                    had[p.Id] = Flat(now);
                }
                string error = Arrange(all, had);
                // La vía antigua pide la resolución y los Hz tal como salen en la lista de Windows.
                if (error == null || !Legacy(all, had)) return error;
                return DryRun ? null : Arrange(all, had);
            });
        }

        public override string SetTopology(Topology t, string only)
        {
            return Safely(delegate
            {
                if (t == Topology.Only) return Alone(only);
                if (Connected < 2) return Lang.T("Only one display is connected.", "Solo hay una pantalla conectada.");
                return Is(t) ? null : t == Topology.Clone ? Mirror() : LightAll();
            });
        }

        public override string TurnOn(string id)
        {
            return Safely(delegate
            {
                var now = Setup.Active(); var all = Setup.Everything(); if (now == null || all == null) return Unread;
                string name; var want = new HashSet<string>(now.Paths.Select(p => Displays.IdOf(p, out name))) { id };
                if (!all.Paths.Any(p => p.available != 0 && Displays.IdOf(p, out name) == id)) return Lang.T("That display is no longer connected.", "Esa pantalla ya no está conectada.");
                return Try(() => { var s = Setup.Active(); return s != null && s.Paths.Length == want.Count && s.Of(id).Count == 1; },
                    Lang.T("Windows couldn't turn on that display. Check its power and its cable, or lower the resolution or refresh rate of another: the graphics card has a limit.", "Windows no pudo encender esa pantalla. Revisa que tenga corriente y el cable, o baja la resolución o los Hz de otra: la gráfica tiene un límite."),
                    // Las mismas maneras que en LightAll.
                    () => Noted(all.Lit(false, false, want.Contains).SendRemembered()),
                    () => all.Lit(false, true, want.Contains).Send(0),
                    () => all.Lit(false, false, want.Contains).Send(0));
            });
        }

        public override string Save()
        {
            lock (gate)
            {
                var s = Setup.Active(); if (s == null) return Unread;
                int r = s.Send(Displays.Store);
                if (r != 0) return Explain(r, Lang.T("The change is applied, but Windows didn't save it: it will go back after a restart.", "El cambio está puesto, pero Windows no lo guardó: al reiniciar volverá a como estaba."));
                noted = false; return null;
            }
        }

        public override object Capture() { return Setup.Active(); }

        public override string Restore(object before)
        {
            lock (gate)
            {
                var s = before as Setup; int r = -1;
                if (s != null && !noted && s.Same(Setup.Active())) return null; // no llegó a cambiar nada
                // Si Windows ya anotó otro modo, además de volver hay que dejar anotado el de antes.
                if (s != null) r = s.Send(noted ? Displays.Store : 0);
                if (r != 0) // no hay a qué volver, o ese monitor ya no está: lo guardado para los que hay
                {
                    var saved = Setup.Stored();
                    if (saved == null) return Lang.T("Windows has no saved layout for these displays, so I didn't touch anything. Arrange them in Settings > System > Display.", "Windows no tiene guardado cómo iban estas pantallas, así que no toqué nada. Acomódalas en Configuración > Pantalla.");
                    r = saved.Same(Setup.Active()) ? 0 : Displays.Set(null, null, Displays.Saved);
                }
                if (r != 0) return Explain(r, Lang.T("Couldn't put the displays back to how they were. Change them in Settings > System > Display or restart the PC.", "No pude devolver las pantallas a como estaban. Cámbialas en Configuración > Pantalla o reinicia el PC."));
                noted = false; return null;
            }
        }

        /// Todo o nada: si algo sale mal a medio camino, deshace lo que alcanzó a cambiar.
        string Safely(Func<string> work)
        {
            lock (gate)
            {
                var before = Setup.Active(); Displays.Touched = false; string error;
                try { error = work(); } catch (Exception e) { error = Lang.T("Something went wrong while changing the displays: ", "Algo falló al cambiar las pantallas: ") + e.Message; }
                if (error == null || !Displays.Touched) return error;
                string worse = Restore(before);
                return worse == null ? error : error + " " + worse;
            }
        }

        static string Arrange(List<ScreenPlan> all, Dictionary<string, ScreenMode> had)
        {
            var now = Setup.Active(); if (now == null) return Unread;
            // La principal es la que queda en (0, 0): si no hay ninguna, la primera de la lista.
            var zero = all.Any(p => p.At.IsEmpty) ? Point.Empty : all[0].At;
            var next = now.Copy(); var keep = new HashSet<int>(); bool place = false, look = false; string denied = Apart;
            foreach (var p in all)
            {
                Displays.DevMode mode; string device; if (!Look(p.Id, out device, out mode)) return Gone;
                var want = p.Mode ?? had[p.Id]; bool resize = !Equal(want, Flat(mode)); uint num = 0, den = 1;
                if (resize) ExactRate.Find(device, want, out num, out den);
                uint rotation = (uint)Quarter(p.Turn) + 1;
                foreach (int i in now.Of(p.Id))
                {
                    int s = now.Source(i); if (s < 0 || !keep.Add(i)) continue;
                    int x = p.At.X - zero.X, y = p.At.Y - zero.Y;
                    if (now.Modes[s].x != x || now.Modes[s].y != y) { next.Modes[s].x = x; next.Modes[s].y = y; place = true; }
                    if (now.Paths[i].rotation != rotation) { next.Paths[i].rotation = rotation; look = true; denied = Name(p.Id) + Lang.T(" can't be rotated that way.", " no se deja girar así."); }
                    if (resize) { next.SetMode(i, want.Width, want.Height, num, den); look = true; denied = null; }
                }
            }
            if (keep.Count < now.Paths.Length) { next.Keep(keep); place = true; if (!look) denied = NotOff; }
            if (!place && !look) return null;
            int r = next.Send(0);
            return r != 0 ? Explain(r, denied) : Settled(() => Mismatch(all, had, zero, !look));
        }

        /// Windows puede decir que sí y dejar otra cosa, por ejemplo menos Hz: se mira cómo quedó.
        /// `places`: solo se movieron de sitio. Al girar o cambiar de tamaño, Windows puede correr un poco las demás.
        static string Mismatch(List<ScreenPlan> all, Dictionary<string, ScreenMode> had, Point zero, bool places)
        {
            foreach (var p in all)
            {
                Displays.DevMode now; string device; if (!Look(p.Id, out device, out now)) return Lang.T("One of your displays turned off with that change.", "Una de tus pantallas se apagó con ese cambio.");
                if (now.turn != Quarter(p.Turn)) return Name(p.Id) + Lang.T(" can't be rotated that way.", " no se deja girar así.");
                var m = Flat(now); var want = p.Mode ?? had[p.Id]; string size = want.Width + " × " + want.Height;
                if (!m.SameSize(want)) return Name(p.Id) + (p.Mode != null ? Lang.T(" doesn't accept ", " no acepta ") + size + "." : Lang.T(" can't stay at ", " no puede seguir en ") + size + Lang.T(" with that change.", " con ese cambio."));
                if (p.Mode != null && Math.Abs(m.Hz - want.Hz) > 1) // 59,94 Hz sale como 59 o como 60
                    return Name(p.Id) + Lang.T(" stays at ", " se queda en ") + m.Hz + Lang.T(" Hz even if you ask for ", " Hz aunque pidas ") + want.Hz + Lang.T(". It's usually the cable or the resolution.", ". Suele ser por el cable o por la resolución.");
                if (p.Mode == null && m.Hz < want.Hz - 1)
                    return Name(p.Id) + Lang.T(" would drop from ", " bajaría de ") + want.Hz + " a " + m.Hz + Lang.T(" Hz with that change: your graphics card can't drive everything at once. Lower the resolution or refresh rate of another display.", " Hz con ese cambio: tu gráfica no da para todo a la vez. Baja la resolución o los Hz de otra pantalla.");
                if (places && (now.x != p.At.X - zero.X || now.y != p.At.Y - zero.Y)) return Apart;
            }
            return Displays.GetAll().Count == all.Count ? null : NotOff;
        }

        static bool Legacy(List<ScreenPlan> all, Dictionary<string, ScreenMode> had)
        {
            bool any = false;
            foreach (var p in all)
            {
                Displays.DevMode m; string device; if (!Look(p.Id, out device, out m)) return false;
                var want = p.Mode ?? had[p.Id]; uint quarter = (uint)Quarter(p.Turn); bool tall = quarter % 2 == 1;
                if (Equal(want, Flat(m)) && m.turn == quarter) continue;
                m.turn = quarter; m.width = (uint)(tall ? want.Height : want.Width); m.height = (uint)(tall ? want.Width : want.Height); m.hz = (uint)want.Hz;
                m.fields = 0x80 | 0x80000 | 0x100000 | 0x400000; // giro, ancho, alto y Hz
                if (Displays.Change(device, m) != 0) return false;
                any = true; Way = "antigua";
            }
            return any;
        }

        // ---------- Encender, apagar y duplicar ----------

        static bool Is(Topology t)
        {
            var s = Setup.Active(); int images = Displays.GetAll().Count;
            return s != null && (t == Topology.Clone ? images == 1 && s.Paths.Length > 1 : images >= Displays.Connected());
        }

        string LightAll()
        {
            var all = Setup.Everything(); if (all == null) return Unread;
            int before = Displays.GetAll().Count;
            string error = Try(() => Is(Topology.Extend), Lang.T("Windows couldn't turn on all the displays at once. Check the cables, or lower the resolution or refresh rate of one: the graphics card has a limit.", "Windows no pudo encender todas las pantallas a la vez. Revisa los cables, o baja la resolución o los Hz de alguna: la gráfica tiene un límite."),
                // Si alguna vez estuvieron todas encendidas, Windows recuerda cómo: vuelven a su sitio y con sus Hz.
                () => Noted(all.Lit(false, false).SendRemembered()),
                // Si no, las que ya van aparte se quedan igual y Windows ubica las otras.
                () => all.Lit(false, true).Send(0),
                () => all.Lit(false, false).Send(0),
                () => Noted(Displays.Set(null, null, 0x4))); // Windows + P, Extender
            // Con la tapa cerrada, la del laptop puede contar como conectada sin poder encender: vale si hay más que antes.
            return error != null && !DryRun && Displays.GetAll().Count > before ? null : error;
        }

        string Mirror()
        {
            var all = Setup.Everything(); if (all == null) return Unread;
            return Try(() => Is(Topology.Clone), Lang.T("Windows can't duplicate these displays. It happens when they use different graphics cards or share no resolution. Use Extend.", "Windows no puede duplicar estas pantallas. Pasa cuando cada una va por una gráfica distinta o no tienen una resolución en común. Usa Extender."),
                () => all.Lit(true, false).Send(0),
                () => Noted(Displays.Set(null, null, 0x2))); // Windows + P, Duplicar
        }

        string Alone(string id)
        {
            var now = Setup.Active(); if (now == null) return Unread;
            var mine = now.Of(id);
            if (mine.Count == 1) // encendida y sin duplicar: sigue con la resolución y los Hz que tiene
                return Apply(new List<ScreenPlan> { new ScreenPlan { Id = id, Turn = (int)(now.Paths[mine[0]].rotation - 1) * 90 } });
            var all = Setup.Everything(); if (all == null) return Unread;
            string name; var one = all.Lit(false, false); int i = Array.FindIndex(one.Paths, p => Displays.IdOf(p, out name) == id);
            if (i < 0) return Lang.T("That display is no longer connected.", "Esa pantalla ya no está conectada.");
            one.Keep(new[] { i }); int r = one.Send(0);
            return r != 0 ? Explain(r, NotOff) : Settled(delegate
            {
                var s = Setup.Active();
                return s != null && s.Paths.Length == 1 && s.Of(id).Count == 1 ? null : NotOff;
            });
        }

        /// Va probando maneras hasta que las pantallas quedan de verdad como se pidió.
        static string Try(Func<bool> done, string failed, params Func<int>[] ways)
        {
            foreach (var way in ways)
            {
                int r = way();
                if (r == 5) return Explain(r);
                if (r == 0 && Settled(() => done() ? null : failed) == null) return null;
            }
            return failed;
        }

        int Noted(int r) { if (r == 0 && !DryRun) noted = true; return r; }

        /// Les da a Windows y a los monitores un momento para terminar antes de decir que no quedó.
        static string Settled(Func<string> problem)
        {
            if (DryRun) return null;
            string p = null;
            for (int i = 0; i < 15 && (p = problem()) != null; i++) Thread.Sleep(100);
            return p;
        }

        // ---------- Ayudas ----------

        static bool Look(string id, out string device, out Displays.DevMode now)
        {
            now = new Displays.DevMode(); device = null; Displays.PathInfo path;
            return Displays.PathOf(id, out path) && (device = Displays.DeviceOf(path)) != null && Displays.Now(device, out now);
        }

        static int Quarter(int degrees) { return (degrees / 90 % 4 + 4) % 4; }

        static string Name(string id)
        {
            var all = Displays.GetAll(); var d = all.FirstOrDefault(x => x.Id == id);
            if (d == null) return Lang.T("That display", "Esa pantalla");
            if (d.Internal) return Lang.T("The laptop display", "La pantalla del laptop");
            return all.Count(x => x.Name == d.Name) > 1 ? d.Name + Lang.T(" (display ", " (pantalla ") + d.Number + ")" : d.Name;
        }

        internal static string Unread { get { return Lang.T("Couldn't read your displays. Try again in a moment.", "No pude leer tus pantallas. Vuelve a intentarlo en un momento."); } }
        static string Gone { get { return Lang.T("That display is off or no longer connected.", "Esa pantalla está apagada o ya no está conectada."); } }
        static string Apart { get { return Lang.T("Windows didn't allow that arrangement. Keep the displays touching, with no gaps.", "Windows no dejó acomodar así las pantallas. Ponlas pegadas, sin huecos entre ellas."); } }
        static string NotOff { get { return Lang.T("Windows couldn't turn off the other displays. Try Windows + P.", "Windows no pudo apagar las demás pantallas. Prueba con Windows + P."); } }

        internal static string Explain(int r, string denied = null)
        {
            if (r == 5) return Lang.T("Windows doesn't allow changing displays while the PC is locked or an administrator prompt is open. It's temporary: try again in a moment.", "Windows no deja cambiar las pantallas mientras el PC está bloqueado o hay un aviso de administrador abierto. Es pasajero: vuelve a intentarlo en un momento.");
            if (r == 50) return Lang.T("Your graphics driver doesn't allow this change. Update it from the NVIDIA, AMD or Intel website.", "El controlador de tu gráfica no permite este cambio. Actualízalo desde la página de NVIDIA, AMD o Intel.");
            return (denied ?? Lang.T("Your graphics card doesn't accept that combination. Try a lower refresh rate or resolution.", "Tu gráfica no acepta esa combinación. Prueba con menos Hz o con una resolución más baja."))
                + (r == 31 || r == 1610 ? "" : " (error " + r + ")"); // esos dos solo dicen que no se puede
        }

        public override string SetScale(string id, int percent) { return Extras.SetScale(id, percent); }
        public override string SetHdr(string id, bool on) { return Extras.SetHdr(id, on); }
        public override int ReadBrightness(string id) { return Extras.ReadBrightness(id); }
        public override string SetBrightness(string id, int percent) { return Extras.SetBrightness(id, percent); }
    }

    /// Los Hz de la lista van redondeados: 59 es 59,94 y 144 puede ser 143,97. Windows quiere
    /// la fracción exacta del monitor, y DXGI la sabe.
    static class ExactRate
    {
        public static void Find(string device, ScreenMode m, out uint num, out uint den)
        {
            num = (uint)m.Hz; den = 1;
            try
            {
                IFactory factory; IAdapter adapter; IOutput output; var id = typeof(IFactory).GUID;
                if (CreateDXGIFactory(ref id, out factory) != 0) return;
                for (uint a = 0; factory.EnumAdapters(a, out adapter) == 0; a++)
                    for (uint o = 0; adapter.EnumOutputs(o, out output) == 0; o++)
                    {
                        Output d; if (output.GetDesc(out d) != 0 || d.device != device) continue;
                        // Con la pantalla girada, según el controlador, el ancho y el alto pueden venir cruzados.
                        foreach (bool cross in new[] { false, true })
                        {
                            uint w = (uint)(cross ? m.Height : m.Width), h = (uint)(cross ? m.Width : m.Height);
                            var want = new Mode { width = w, height = h, num = (uint)m.Hz, den = 1, format = 28 }; Mode best;
                            if (output.FindClosestMatchingMode(ref want, out best, IntPtr.Zero) != 0 || best.den == 0) continue;
                            if (best.width != w || best.height != h || Math.Abs(best.num / (double)best.den - m.Hz) >= 1) continue;
                            num = best.num; den = best.den; return;
                        }
                        return;
                    }
            }
            catch (Exception) { } // sin DXGI, el número redondo: Windows busca el más parecido
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Mode { public uint width, height, num, den, format, scanline, scaling; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Output
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device;
            public int left, top, right, bottom, attached, rotation; public IntPtr monitor;
        }

        // Solo se nombran las funciones que se usan; las otras guardan el orden.
        [ComImport, Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFactory { void _1(); void _2(); void _3(); void _4(); [PreserveSig] int EnumAdapters(uint i, out IAdapter a); }

        [ComImport, Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAdapter { void _1(); void _2(); void _3(); void _4(); [PreserveSig] int EnumOutputs(uint i, out IOutput o); }

        [ComImport, Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOutput
        {
            void _1(); void _2(); void _3(); void _4(); [PreserveSig] int GetDesc(out Output d); void _5();
            [PreserveSig] int FindClosestMatchingMode(ref Mode want, out Mode best, IntPtr device);
        }

        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory(ref Guid id, out IFactory factory);
    }
}
