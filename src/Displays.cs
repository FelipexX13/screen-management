using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenManagement
{
    public class DisplayInfo
    {
        public int Number;
        public string Device;    // \\.\DISPLAY1
        public string Id;        // identificador estable del monitor
        public string Name;
        public bool Internal;    // panel del laptop
        public Rectangle Bounds; // como se ve en el escritorio: en vertical, más alta que ancha
        public bool Primary { get { return Bounds.X == 0 && Bounds.Y == 0; } }
    }

    public static class Displays
    {
        // Solo para pruebas: permite simular varias pantallas.
        public static Func<List<DisplayInfo>> Override;

        public static List<DisplayInfo> GetAll()
        {
            if (Override != null) return Override();
            var list = new List<DisplayInfo>();
            PathInfo[] paths; ModeInfo[] modes;
            if (Query(out paths, out modes) == 0)
            {
                foreach (var p in paths)
                {
                    string name, device = DeviceOf(p);
                    if (device == null || p.srcMode >= modes.Length) continue;
                    var bounds = BoundsOf(device, modes[p.srcMode], p.rotation);
                    // En modo "Duplicar" varios monitores comparten la misma imagen.
                    if (list.Any(d => d.Device == device || d.Bounds.Location == bounds.Location)) continue;
                    var one = new DisplayInfo { Device = device, Bounds = bounds, Id = IdOf(p, out name), Internal = Inside(p.outputTech) };
                    one.Name = name;
                    list.Add(one);
                }
            }
            if (list.Count == 0)
                foreach (var s in Screen.AllScreens)
                    list.Add(new DisplayInfo { Device = s.DeviceName, Id = s.DeviceName, Name = "", Bounds = s.Bounds });

            list = list.OrderBy(d => d.Device.Length).ThenBy(d => d.Device).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                list[i].Number = i + 1;
                if (list[i].Internal) list[i].Name = "Laptop";
                else if (string.IsNullOrEmpty(list[i].Name)) list[i].Name = Lang.Display(i + 1);
            }
            return list;
        }

        static bool Inside(uint tech) { return tech == 0x80000000 || tech == 6 || tech == 11 || tech == 13; }

        /// Los monitores enchufados que están apagados: solo se sabe cuáles son y cómo se llaman.
        internal static List<DisplayInfo> Off()
        {
            var off = new List<DisplayInfo>(); PathInfo[] p; ModeInfo[] m;
            if (Query(1, out p, out m) != 0) return off;
            foreach (var g in p.Where(x => x.available != 0).GroupBy(x => x.tgtAdapter.high + ":" + x.tgtAdapter.low + ":" + x.tgtId))
            {
                if (g.Any(x => (x.flags & 1) != 0)) continue;
                string name, id = IdOf(g.First(), out name);
                if (id != null) off.Add(new DisplayInfo { Id = id, Name = Inside(g.First().outputTech) ? "Laptop" : name });
            }
            return off;
        }

        /// En `modes`, Windows da el ancho y el alto de la pantalla sin girar.
        static Rectangle BoundsOf(string device, ModeInfo m, uint rotation)
        {
            DevMode now;
            if (Now(device, out now) && now.width > 0) return new Rectangle(now.x, now.y, (int)now.width, (int)now.height);
            bool tall = rotation == 2 || rotation == 4;
            return new Rectangle(m.x, m.y, (int)(tall ? m.height : m.width), (int)(tall ? m.width : m.height));
        }

        /// Hace principal la pantalla indicada desplazando todo el escritorio, sin
        /// guardarlo en Windows: al reiniciar vuelve la configuración del usuario.
        public static bool SetPrimary(string id, out string error)
        {
            error = null;
            var target = GetAll().FirstOrDefault(d => d.Id == id);
            if (target == null) { error = Lang.T("That display is no longer connected.", "Esa pantalla ya no está conectada."); return false; }
            if (target.Primary) return true;

            var s = Setup.Active();
            if (s == null) { error = WindowsScreens.Unread; return false; }
            Shift(s.Modes, target.Bounds.X, target.Bounds.Y);
            int r = s.Send(0);
            if (r != 0) error = WindowsScreens.Explain(r, Lang.T("Windows didn't allow changing the main display.", "Windows no dejó cambiar la pantalla principal."));
            return r == 0;
        }

        public static void Shift(ModeInfo[] modes, int dx, int dy)
        {
            for (int i = 0; i < modes.Length; i++)
                if (modes[i].infoType == 1) { modes[i].x -= dx; modes[i].y -= dy; }
        }

        // Solo para pruebas.
        public static bool? OverrideCanExtend;

        /// Hay un monitor conectado que no se está usando aparte (duplicado o apagado).
        public static bool CanExtend()
        {
            return OverrideCanExtend.HasValue ? OverrideCanExtend.Value : Connected() > GetAll().Count;
        }

        /// Monitores enchufados, también los apagados y los duplicados.
        internal static int Connected()
        {
            PathInfo[] p; ModeInfo[] m;
            if (Query(1, out p, out m) != 0) return 0;
            return p.Where(x => x.available != 0).Select(x => x.tgtAdapter.high + ":" + x.tgtAdapter.low + ":" + x.tgtId).Distinct().Count();
        }

        /// Pregunta a Windows si aceptaría la configuración actual, sin aplicar nada.
        public static int ValidateCurrent()
        {
            PathInfo[] paths; ModeInfo[] modes;
            int r = Query(out paths, out modes);
            return r != 0 ? r : SetDisplayConfig((uint)paths.Length, paths, (uint)modes.Length, modes, 0x40 | Supplied);
        }

        // ---------- Consultas ----------

        /// La conexión activa de esa pantalla, para preguntarle a Windows por ella.
        internal static bool PathOf(string id, out PathInfo path)
        {
            path = new PathInfo(); PathInfo[] paths; ModeInfo[] modes; string name;
            if (Query(out paths, out modes) != 0) return false;
            foreach (var p in paths) if (IdOf(p, out name) == id) { path = p; return true; }
            return false;
        }

        /// \\.\DISPLAY1, o null.
        internal static string DeviceOf(PathInfo p)
        {
            var src = new SourceName { type = 1, size = Marshal.SizeOf(typeof(SourceName)), adapter = p.srcAdapter, id = p.srcId };
            return DisplayConfigGetDeviceInfo(ref src) == 0 ? src.device : null;
        }

        /// El identificador del monitor; si no tiene, el de la salida por la que va.
        internal static string IdOf(PathInfo p, out string name)
        {
            var tgt = new TargetName { type = 2, size = Marshal.SizeOf(typeof(TargetName)), adapter = p.tgtAdapter, id = p.tgtId };
            bool ok = DisplayConfigGetDeviceInfo(ref tgt) == 0;
            name = ok ? tgt.name : "";
            return ok && !string.IsNullOrEmpty(tgt.path) ? tgt.path : DeviceOf(p);
        }

        /// Cómo está ahora la pantalla: posición, medidas ya giradas, giro y Hz.
        internal static bool Now(string device, out DevMode m) { m = DevMode.New(); return EnumDisplaySettingsExW(device, -1, ref m, 0); }

        static readonly object listing = new object();

        /// Todos los modos que admiten juntos la gráfica y el monitor.
        internal static List<DevMode> ModesOf(string device)
        {
            var all = new List<DevMode>();
            // Windows guarda la lista entre llamada y llamada: dos hilos a la vez se la cambiarían.
            lock (listing)
            {
                var m = DevMode.New();
                for (int i = 0; EnumDisplaySettingsExW(device, i, ref m, 0); i++) { all.Add(m); m = DevMode.New(); }
            }
            return all;
        }

        /// La resolución nativa que anuncia el monitor.
        internal static Size NativeOf(PathInfo p)
        {
            var t = new Preferred { type = 3, size = Marshal.SizeOf(typeof(Preferred)), adapter = p.tgtAdapter, id = p.tgtId };
            return DisplayConfigGetDeviceInfo(ref t) == 0 ? new Size((int)t.width, (int)t.height) : Size.Empty;
        }

        internal static int Query(out PathInfo[] paths, out ModeInfo[] modes) { return Query(2, out paths, out modes); }

        /// flags: 1 todas las conexiones posibles, 2 las activas, 4 las guardadas en Windows;
        /// más 0x10 y 0x40 (ver Setup).
        internal static int Query(uint flags, out PathInfo[] paths, out ModeInfo[] modes)
        {
            paths = new PathInfo[0]; modes = new ModeInfo[0];
            int r = 0;
            for (int i = 0; i < 5; i++)
            {
                uint np, nm;
                r = GetDisplayConfigBufferSizes(flags, out np, out nm);
                if (r != 0) return r;
                var p = new PathInfo[np]; var m = new ModeInfo[nm];
                uint topology; // no se usa, pero con 4 Windows la exige
                r = (flags & 4) == 0 ? QueryDisplayConfig(flags, ref np, p, ref nm, m, IntPtr.Zero)
                    : QueryDisplayConfig(flags, ref np, p, ref nm, m, out topology);
                if (r == 122) continue; // cambió entre las dos llamadas
                if (r == 0) { paths = p.Take((int)np).ToArray(); modes = m.Take((int)nm).ToArray(); }
                return r;
            }
            return r;
        }

        // ---------- Cambios: todo pasa por Set y Change ----------

        // Sin Store el cambio es temporal: al reiniciar, o con Saved, vuelve lo que estaba guardado.
        internal const uint Supplied = 0x20, Store = 0x200, Allow = 0x400, Remembered = 0x10 | 0x2000, Saved = 0xF;

        internal static bool Touched; // algo cambió de verdad

        /// Con pantallas simuladas tampoco se aplica nada: Windows solo dice si lo aceptaría.
        static bool Rehearsal { get { return WindowsScreens.DryRun || Override != null; } }

        internal static int Set(PathInfo[] p, ModeInfo[] m, uint flags)
        {
            if (m != null && m.Length == 0) m = null;
            bool rehearsal = Rehearsal;
            flags = rehearsal ? flags & ~Store | 0x40 : flags | 0x80; // 0x40 valida, 0x80 aplica
            int r = SetDisplayConfig((uint)(p == null ? 0 : p.Length), p, (uint)(m == null ? 0 : m.Length), m, flags);
            if (r == 0 && !rehearsal) Touched = true;
            return r;
        }

        /// La vía antigua, una pantalla a la vez. Sin CDS_UPDATEREGISTRY tampoco queda guardado.
        internal static int Change(string device, DevMode m)
        {
            int r = ChangeDisplaySettingsExW(device, ref m, IntPtr.Zero, 2, IntPtr.Zero); // 2: solo prueba
            if (r != 0 || Rehearsal) return r;
            r = ChangeDisplaySettingsExW(device, ref m, IntPtr.Zero, 0, IntPtr.Zero);
            if (r == 0) Touched = true;
            return r;
        }

        // ---------- Estructuras de Windows ----------

        [StructLayout(LayoutKind.Sequential)]
        public struct PathInfo
        {
            public Luid srcAdapter; public uint srcId, srcMode, srcStatus;
            public Luid tgtAdapter; public uint tgtId, tgtMode, outputTech, rotation, scaling;
            public uint refreshNum, refreshDen, scanline; public int available; public uint tgtStatus;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Luid { public uint low; public int high; }

        // Unión: los campos u* conservan intactos los datos que no son de "source".
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        public struct ModeInfo
        {
            [FieldOffset(0)] public uint infoType;
            [FieldOffset(4)] public uint id;
            [FieldOffset(8)] public Luid adapter;
            [FieldOffset(16)] public ulong u0;
            [FieldOffset(24)] public ulong u1;
            [FieldOffset(32)] public ulong u2;
            [FieldOffset(40)] public ulong u3;
            [FieldOffset(48)] public ulong u4;
            [FieldOffset(56)] public ulong u5;
            [FieldOffset(16)] public uint width;
            [FieldOffset(20)] public uint height;
            [FieldOffset(28)] public int x;
            [FieldOffset(32)] public int y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device;
            public ushort spec, driver, size, extra; public uint fields; public int x, y; public uint turn, fixedOutput;
            public short color, duplex, yResolution, ttOption, collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form;
            public ushort logPixels; public uint bits, width, height, flags, hz;
            public uint icmMethod, icmIntent, media, dither, reserved1, reserved2, panWidth, panHeight;

            public static DevMode New() { return new DevMode { size = (ushort)Marshal.SizeOf(typeof(DevMode)) }; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SourceName
        {
            public int type, size; public Luid adapter; public uint id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TargetName
        {
            public int type, size; public Luid adapter; public uint id;
            public uint flags, tech; public ushort maker, product; public uint connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string path;
        }

        [StructLayout(LayoutKind.Explicit, Size = 80)]
        struct Preferred
        {
            [FieldOffset(0)] public int type; [FieldOffset(4)] public int size; [FieldOffset(8)] public Luid adapter; [FieldOffset(16)] public uint id;
            [FieldOffset(20)] public uint width; [FieldOffset(24)] public uint height;
        }

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, [Out] PathInfo[] p, ref uint nm, [Out] ModeInfo[] m, IntPtr none);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, [Out] PathInfo[] p, ref uint nm, [Out] ModeInfo[] m, out uint topology);
        [DllImport("user32.dll")] static extern int SetDisplayConfig(uint np, [In] PathInfo[] p, uint nm, [In] ModeInfo[] m, uint flags);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SourceName s);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TargetName s);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref Preferred s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsExW(string device, int n, ref DevMode m, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string device, ref DevMode m, IntPtr h, uint flags, IntPtr p);
    }

    /// Una configuración completa, tal como la entrega Windows: se le cambia algo y se le
    /// devuelve, o se guarda para volver a ella sin perder nada.
    class Setup
    {
        const uint None = 0xffffffff, Boost = 0x10;
        public Displays.PathInfo[] Paths; public Displays.ModeInfo[] Modes;
        uint aware; // lo que hay que decirle a SetDisplayConfig para que entienda estos datos

        public static Setup Active() { return Read(2); }
        public static Setup Everything() { return Read(1); }

        /// Lo guardado en Windows para los monitores que hay, o null si no hay nada con una
        /// principal: entonces Windows elegiría por su cuenta, y en un laptop suele duplicar.
        public static Setup Stored()
        {
            var s = Read(4);
            return s != null && Enumerable.Range(0, s.Paths.Length).Any(s.IsMain) ? s : null;
        }

        static Setup Read(uint which)
        {
            // Los Hz dinámicos de algunos laptops (Windows 11) solo se ven con 0x40: sin eso, mover
            // una pantalla los quitaría. Si nadie los usa, 0x10 (Windows 10), y si no, lo de antes.
            foreach (var kind in new[] { new[] { 0x50u, 0x28000u }, new[] { 0x10u, 0x8000u }, new[] { 0u, 0u } })
            {
                Displays.PathInfo[] p; Displays.ModeInfo[] m;
                if (Displays.Query(which | kind[0], out p, out m) != 0 || p.Length == 0) continue;
                if (kind[0] == 0x50 && !p.Any(x => (x.flags & 1) != 0 && (x.flags & Boost) != 0)) continue;
                return new Setup { Paths = p, Modes = m, aware = kind[1] };
            }
            return null;
        }

        public Setup Copy() { return new Setup { Paths = (Displays.PathInfo[])Paths.Clone(), Modes = (Displays.ModeInfo[])Modes.Clone(), aware = aware }; }

        /// Primero tal cual; si Windows no puede, se le permite ajustar lo que no encaje.
        public int Send(uint extra)
        {
            WindowsScreens.Way = "exacta";
            int r = Displays.Set(Paths, Modes, Displays.Supplied | aware | extra);
            if (r == 0 || r == 5) return r; // 5: ahora no deja cambiar nada
            WindowsScreens.Way = "con ajustes";
            return Displays.Set(Paths, Modes, Displays.Supplied | Displays.Allow | aware | extra);
        }

        /// Con estas pantallas encendidas, como el usuario las tuvo la última vez.
        public int SendRemembered() { return Displays.Set(Paths, null, Displays.Remembered | aware); }

        // Con modos virtuales (bandera 8) cada campo lleva dos números de 16 bits.
        static bool Split(Displays.PathInfo p) { return (p.flags & 8) != 0; }
        int At(uint n) { return n < Modes.Length ? (int)n : -1; }
        public int Source(int i) { var p = Paths[i]; return At(Split(p) ? p.srcMode >> 16 : p.srcMode); }
        public int Target(int i) { var p = Paths[i]; return At(Split(p) ? p.tgtMode >> 16 : p.tgtMode); }
        int Picture(int i) { var p = Paths[i]; return Split(p) ? At(p.tgtMode & 0xffff) : -1; }

        /// La pantalla con ese identificador y las que estén duplicando su imagen.
        public List<int> Of(string id)
        {
            string name; var all = Enumerable.Range(0, Paths.Length).ToList();
            int first = all.FindIndex(i => Displays.IdOf(Paths[i], out name) == id);
            return first < 0 ? new List<int>() : all.Where(i => i == first || SameImage(i, first)).ToList();
        }

        public bool SameImage(int a, int b)
        {
            int x = Source(a), y = Source(b);
            return x >= 0 && y >= 0 && (x == y || Modes[x].x == Modes[y].x && Modes[x].y == Modes[y].y);
        }

        /// Esa resolución, y una frecuencia exacta. Windows arma el resto de la señal.
        public void SetMode(int i, int width, int height, uint num, uint den)
        {
            int s = Source(i); Modes[s].width = (uint)width; Modes[s].height = (uint)height;
            Paths[i].tgtMode = None; Paths[i].flags &= ~Boost;
            Paths[i].refreshNum = num; Paths[i].refreshDen = den; Paths[i].scanline = 1; // progresivo
        }

        /// Solo esas conexiones, con los modos que usan: Windows apaga lo que no venga.
        public void Keep(ICollection<int> which)
        {
            var paths = new List<Displays.PathInfo>(); var modes = new List<Displays.ModeInfo>(); var moved = new Dictionary<int, uint>();
            Func<int, uint> move = n =>
            {
                uint to; if (n < 0) return 0xffff;
                if (!moved.TryGetValue(n, out to)) { moved[n] = to = (uint)modes.Count; modes.Add(Modes[n]); }
                return to;
            };
            for (int i = 0; i < Paths.Length; i++)
            {
                if (!which.Contains(i)) continue;
                var p = Paths[i]; uint t = move(Target(i)), s = move(Source(i)), d = move(Picture(i));
                if (Split(p)) { p.srcMode = s << 16 | p.srcMode & 0xffff; p.tgtMode = t << 16 | d; }
                else { p.srcMode = s == 0xffff ? None : s; p.tgtMode = t == 0xffff ? None : t; }
                paths.Add(p);
            }
            Paths = paths.ToArray(); Modes = modes.ToArray();
        }

        /// A partir de todas las conexiones posibles, una por monitor enchufado: cada uno con su
        /// imagen o todos con la misma. Con `keep`, las que ya van aparte no se tocan; con `want`, solo esos.
        public Setup Lit(bool clone, bool keep, Func<string, bool> want = null)
        {
            var next = Copy(); var chosen = new List<int>(); var used = new HashSet<string>(); string name;
            Func<Displays.PathInfo, string> source = p => p.srcAdapter.high + ":" + p.srcAdapter.low + ":" + p.srcId;
            var monitors = Enumerable.Range(0, Paths.Length).Where(i => Paths[i].available != 0)
                .GroupBy(i => new { Paths[i].tgtAdapter.low, Paths[i].tgtAdapter.high, Paths[i].tgtId })
                .Where(g => want == null || want(Displays.IdOf(Paths[g.First()], out name))).ToList();
            // Primero las encendidas, y entre ellas la principal: así conservan su salida y tienen preferencia.
            foreach (var g in monitors.OrderBy(g => g.Min(i => (Paths[i].flags & 1) == 0 ? 2 : IsMain(i) ? 0 : 1)))
            {
                int on = g.Where(i => (Paths[i].flags & 1) != 0).DefaultIfEmpty(-1).First();
                bool shared = on >= 0 && chosen.Any(o => (Paths[o].flags & 1) != 0 && SameImage(o, on));
                int pick = on >= 0 && !used.Contains(source(Paths[on])) ? on : g.Where(i => !used.Contains(source(Paths[i]))).DefaultIfEmpty(-1).First();
                if (clone && pick >= 0 && !Split(Paths[pick]) && chosen.Count > 0) // sin modos virtuales, duplicar es usar la misma salida
                    pick = g.Where(i => source(Paths[i]) == source(Paths[chosen[0]])).DefaultIfEmpty(pick).First();
                if (pick < 0) continue; // la gráfica no tiene más salidas

                used.Add(source(Paths[pick])); chosen.Add(pick);
                next.Paths[pick].flags |= 1;
                if (keep && !clone && pick == on && !shared) continue;
                // Sin modos: los pone Windows. Los números iguales comparten imagen.
                next.Paths[pick].srcMode = Split(Paths[pick]) ? 0xffff0000 | (uint)(clone ? 0 : chosen.Count) : None;
                next.Paths[pick].tgtMode = None; next.Paths[pick].flags &= ~Boost;
                next.Paths[pick].refreshNum = next.Paths[pick].refreshDen = next.Paths[pick].scanline = 0;
            }
            next.Order(chosen); return next;
        }

        bool IsMain(int i) { int s = Source(i); return s >= 0 && Modes[s].x == 0 && Modes[s].y == 0; }

        void Order(List<int> chosen)
        {
            var first = chosen.Select(i => Paths[i]).ToArray();
            Paths = first; Keep(Enumerable.Range(0, first.Length).ToList());
        }

        /// Mismas pantallas, en el mismo sitio y con la misma señal.
        public bool Same(Setup o)
        {
            Func<Setup, string> text = s => string.Join("|", Enumerable.Range(0, s.Paths.Length).Select(i =>
            {
                var p = s.Paths[i]; int a = s.Source(i), t = s.Target(i);
                return p.tgtAdapter.low + ":" + p.tgtId + " " + p.rotation + " " + (p.flags & Boost) + (a < 0 ? "" : " " + s.Modes[a].width + "x" + s.Modes[a].height + " " + s.Modes[a].x + "," + s.Modes[a].y)
                    + (t < 0 ? "" : " " + s.Modes[t].u2);
            }).OrderBy(x => x));
            return o != null && text(this) == text(o);
        }
    }
}
