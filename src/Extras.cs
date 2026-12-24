using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace ScreenManagement
{
    /// Escala, HDR y brillo: Windows los maneja aparte de la resolución y los guarda por su cuenta.
    public static class Extras
    {
        /// En las pruebas: hace todo menos el cambio.
        internal static bool DryRun { get { return dry || MainWindow.Testing; } set { dry = value; } }
        static bool dry;
        static string Gone { get { return Lang.T("That display is no longer connected.", "Esa pantalla ya no está conectada."); } }

        /// Llena Scale, BestScale, Scales, CanHdr y Hdr. Lo que Windows no diga queda sin opciones.
        public static void Read(ScreenInfo s)
        {
            Displays.PathInfo p; if (!Displays.PathOf(s.Id, out p)) return;
            ReadScale(s, p); ReadHdr(s, p);
        }

        // ---------- Escala (el tamaño del texto y las apps) ----------

        // Windows la cuenta en pasos de esta lista a partir de la recomendada: -1 es un paso menos.
        static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

        static void ReadScale(ScreenInfo s, Displays.PathInfo p)
        {
            // Los mensajes -3 (leer) y -4 (cambiar) no están documentados; son los de Configuración.
            var q = Packet(-3, 3, p.srcAdapter, p.srcId);
            if (DisplayConfigGetDeviceInfo(q) == 0) FillScale(s, q[5], q[6], q[7], RealScale(p));
        }

        /// `real` es la escala que se ve ahora mismo, o 0 si no se sabe.
        internal static void FillScale(ScreenInfo s, int min, int now, int max, int real)
        {
            s.Scale = real; s.BestScale = 0; s.Scales = new List<int>();
            if (min > 0 || max < 0 || max == min || max - min >= Steps.Length) return;
            // Si no coincide con lo que se ve, hay una escala personalizada: mejor no ofrecer cambios.
            if (Steps[Math.Max(min, Math.Min(max, now)) - min] != real) return;
            s.BestScale = Steps[-min]; s.Scales = Steps.Take(max - min + 1).ToList();
        }

        public static string SetScale(string id, int percent)
        {
            Displays.PathInfo p; if (!Displays.PathOf(id, out p)) return Gone;
            var now = new ScreenInfo(); ReadScale(now, p);
            if (now.Scales.Count == 0) return Lang.T("Windows doesn't allow changing the size from here. If you set a custom scale, remove it in Settings > System > Display > Scale.", "Windows no deja cambiar el tamaño desde aquí. Si pusiste una escala personalizada, quítala en Configuración > Sistema > Pantalla > Escala.");
            if (!now.Scales.Contains(percent)) return Lang.T("This display doesn't support a size of ", "Esta pantalla no admite un tamaño de ") + percent + " %.";
            if (percent == now.Scale || DryRun) return null;

            var q = Packet(-4, 1, p.srcAdapter, p.srcId);
            q[5] = now.Scales.IndexOf(percent) - now.Scales.IndexOf(now.BestScale);
            if (DisplayConfigSetDeviceInfo(q) != 0) return Lang.T("Windows didn't allow changing the size. Try Settings > System > Display > Scale.", "Windows no dejó cambiar el tamaño. Prueba en Configuración > Sistema > Pantalla > Escala.");
            for (int i = 0; i < 40 && RealScale(p) != percent; i++) Thread.Sleep(50); // tarda un momento en notarse
            return null;
        }

        static int RealScale(Displays.PathInfo p)
        {
            uint x, y; IntPtr screen = ScreenOf(DeviceOf(p));
            return screen != IntPtr.Zero && GetDpiForMonitor(screen, 0, out x, out y) == 0 ? (int)Math.Round(x * 100 / 96.0) : 0;
        }

        // ---------- HDR ----------

        // Desde Windows 11 24H2 se pregunta por el HDR solo. Antes venía mezclado con la administración
        // automática de color: si está encendida, no se sabe si el monitor tiene HDR y no se ofrece.
        static readonly bool Modern = Environment.OSVersion.Version.Build >= 26100;

        static void ReadHdr(ScreenInfo s, Displays.PathInfo p)
        {
            var q = Packet(Modern ? 15 : 9, Modern ? 4 : 3, p.tgtAdapter, p.tgtId);
            if (DisplayConfigGetDeviceInfo(q) == 0) FillHdr(s, Modern, q[5], q[q.Length - 1]);
        }

        internal static void FillHdr(ScreenInfo s, bool modern, int flags, int mode)
        {
            // Nuevo: 16 = tiene HDR; modo 2 = encendido. Viejo: 1 = compatible, 2 = encendido, 4 = color automático, 8 = bloqueado.
            s.CanHdr = modern ? (flags & 16) != 0 : (flags & 13) == 1;
            s.Hdr = s.CanHdr && (modern ? mode == 2 : (flags & 2) != 0);
        }

        public static string SetHdr(string id, bool on)
        {
            Displays.PathInfo p; if (!Displays.PathOf(id, out p)) return Gone;
            var now = new ScreenInfo(); ReadHdr(now, p);
            if (!now.CanHdr) return Lang.T("This display doesn't have HDR, or Windows doesn't detect it with this cable.", "Esta pantalla no tiene HDR, o Windows no lo reconoce con este cable.");
            if (now.Hdr == on || DryRun) return null;

            var q = Packet(Modern ? 16 : 10, 1, p.tgtAdapter, p.tgtId); q[5] = on ? 1 : 0;
            if (DisplayConfigSetDeviceInfo(q) != 0) return Lang.T("Windows didn't allow turning HDR " + (on ? "on" : "off") + ". Try Settings > System > Display > HDR.", "Windows no dejó " + (on ? "encender" : "apagar") + " el HDR. Prueba en Configuración > Sistema > Pantalla > HDR.");
            for (int i = 0; i < 40; i++) // la pantalla parpadea mientras cambia
            {
                ReadHdr(now, p); if (now.Hdr == on) return null;
                Thread.Sleep(100);
            }
            return on ? Lang.T("HDR didn't turn on. Windows may limit it on battery: check Settings > System > Display > HDR.", "El HDR no llegó a encender. Con batería Windows lo puede limitar: míralo en Configuración > Sistema > Pantalla > HDR.")
                : Lang.T("HDR is still on. Turn it off in Settings > System > Display > HDR.", "El HDR sigue encendido. Apágalo en Configuración > Sistema > Pantalla > HDR.");
        }

        // ---------- Brillo ----------

        /// Lo que se recuerda de cada monitor. Con cada uno se habla por turnos.
        class Line { public int Turn; public uint Min, Max; public int[] Levels = new int[0]; }
        static readonly ConcurrentDictionary<string, Line> lines = new ConcurrentDictionary<string, Line>();

        /// De 0 a 100, o -1 si no se puede. Tarda: no llamar desde el hilo de la ventana.
        public static int ReadBrightness(string id)
        {
            var line = lines.GetOrAdd(id, k => new Line());
            lock (line)
                try
                {
                    Displays.PathInfo p; if (!Displays.PathOf(id, out p)) return -1;
                    return Inside(p) ? ReadPanel(id, line) : Talk(id, p, -1, h => ReadMonitor(h, line));
                }
                catch (Exception) { return -1; } // es un extra: sin él, lo demás funciona igual
        }

        public static string SetBrightness(string id, int percent)
        {
            percent = Math.Max(0, Math.Min(100, percent)); bool inside = false;
            var line = lines.GetOrAdd(id, k => new Line());
            int turn = Interlocked.Increment(ref line.Turn);
            lock (line)
                try
                {
                    // Al mover la barra llegan muchas seguidas: solo importa la última.
                    if (turn != Volatile.Read(ref line.Turn)) return null;
                    Displays.PathInfo p; if (!Displays.PathOf(id, out p)) return Gone;
                    inside = Inside(p);
                    if (inside ? SetPanel(id, line, percent) : Talk(id, p, false, h => SetMonitor(h, line, percent))) return null;
                }
                catch (Exception) { }
            return inside ? Lang.T("Windows didn't allow changing the laptop's brightness. Use the brightness keys on the keyboard.", "Windows no dejó cambiar el brillo del laptop. Usa las teclas de brillo del teclado.")
                : Lang.T("The monitor didn't allow changing its brightness. Use its buttons to turn on DDC/CI in its menu, then try again.", "El monitor no dejó cambiar su brillo. Con los botones del monitor, activa la opción DDC/CI de su menú y vuelve a intentar.");
        }

        static bool Inside(Displays.PathInfo p) { return p.outputTech == 0x80000000 || p.outputTech == 6 || p.outputTech == 11 || p.outputTech == 13; }

        // El panel del laptop se maneja por WMI.
        static int ReadPanel(string id, Line line)
        {
            dynamic m = Panel("WmiMonitorBrightness", id); if (m == null) return -1;
            Array levels = m.Level; int count = Convert.ToInt32(m.Levels);
            line.Levels = levels.Cast<object>().Take(count).Select(x => Convert.ToInt32(x)).ToArray();
            return Convert.ToInt32(m.CurrentBrightness);
        }

        static bool SetPanel(string id, Line line, int percent)
        {
            if (line.Levels.Length == 0 && ReadPanel(id, line) < 0) return false;
            dynamic m = Panel("WmiMonitorBrightnessMethods", id); if (m == null) return false;
            int level = Nearest(line.Levels, percent);
            if (!DryRun) m.WmiSetBrightness(1, level);
            return true;
        }

        static object Panel(string kind, string id)
        {
            dynamic wmi = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator"));
            var active = new List<object>();
            foreach (dynamic m in wmi.ConnectServer(".", @"root\wmi").ExecQuery("SELECT * FROM " + kind))
            {
                if (!(bool)m.Active) continue;
                if (SameMonitor((string)m.InstanceName, id)) return m;
                active.Add(m);
            }
            return active.Count == 1 ? active[0] : null; // un laptop tiene un solo panel
        }

        /// "DISPLAY\LGD05\4&1&UID8_0" y "\\?\DISPLAY#LGD05#4&1&UID8#{...}" son el mismo monitor.
        internal static bool SameMonitor(string instance, string id)
        {
            int end = id.IndexOf("#{", StringComparison.Ordinal);
            return end > 4 && instance.StartsWith(id.Substring(4, end - 4).Replace('#', '\\') + "_", StringComparison.OrdinalIgnoreCase);
        }

        /// Algunos paneles solo aceptan ciertos niveles.
        internal static int Nearest(int[] levels, int percent) { return levels.Length == 0 ? percent : levels.OrderBy(x => Math.Abs(x - percent)).First(); }

        // Los demás monitores se manejan por el mismo cable de la imagen (DDC/CI).
        static int ReadMonitor(IntPtr h, Line line)
        {
            uint min = 0, now = 0, max = 0;
            if (!Insist(() => GetMonitorBrightness(h, out min, out now, out max)) || max <= min) return -1;
            line.Min = min; line.Max = max; return ToPercent(min, now, max);
        }

        static bool SetMonitor(IntPtr h, Line line, int percent)
        {
            if (line.Max <= line.Min && ReadMonitor(h, line) < 0) return false;
            uint value = FromPercent(line.Min, line.Max, percent);
            return DryRun || Insist(() => SetMonitorBrightness(h, value));
        }

        internal static int ToPercent(uint min, uint now, uint max) { return (int)Math.Round((Math.Max(min, Math.Min(max, now)) - min) * 100.0 / (max - min)); }
        internal static uint FromPercent(uint min, uint max, int percent) { return min + (uint)Math.Round((max - min) * percent / 100.0); }

        // Muchos monitores fallan a la primera.
        static bool Insist(Func<bool> what)
        {
            for (int i = 0; ; i++) { if (what()) return true; if (i == 2) return false; Thread.Sleep(80); }
        }

        static T Talk<T>(string id, Displays.PathInfo p, T none, Func<IntPtr, T> what)
        {
            uint n; string device = DeviceOf(p); IntPtr screen = ScreenOf(device);
            if (screen == IntPtr.Zero || !GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out n) || n == 0) return none;
            var all = new Physical[n];
            if (!GetPhysicalMonitorsFromHMONITOR(screen, n, all)) return none;
            try
            {
                int i = n == 1 ? 0 : PlaceOf(device, id);
                return i >= 0 && i < n ? what(all[i].handle) : none;
            }
            finally { DestroyPhysicalMonitors(n, all); }
        }

        /// Con la imagen duplicada hay varios monitores en la misma pantalla: cuál de ellos es.
        static int PlaceOf(string device, string id)
        {
            int place = 0; var d = new Device(); d.size = Marshal.SizeOf(typeof(Device));
            for (uint i = 0; EnumDisplayDevicesW(device, i, ref d, 1); i++)
            {
                if ((d.flags & 1) == 0) continue; // apagado
                if (string.Equals(d.id, id, StringComparison.OrdinalIgnoreCase)) return place;
                place++;
            }
            return -1;
        }

        // ---------- Windows ----------

        /// Un mensaje para DisplayConfig. Todo son enteros: tipo, tamaño, tarjeta gráfica (2), número y los datos.
        static int[] Packet(int type, int data, Displays.Luid adapter, uint id)
        {
            var q = new int[5 + data];
            q[0] = type; q[1] = q.Length * 4; q[2] = (int)adapter.low; q[3] = adapter.high; q[4] = (int)id;
            return q;
        }

        /// El nombre corto de la pantalla: \\.\DISPLAY1
        static string DeviceOf(Displays.PathInfo p)
        {
            var q = Packet(1, 16, p.srcAdapter, p.srcId); if (DisplayConfigGetDeviceInfo(q) != 0) return "";
            var text = new char[32]; Buffer.BlockCopy(q, 20, text, 0, 64);
            return new string(text).Split('\0')[0];
        }

        static IntPtr ScreenOf(string device)
        {
            IntPtr found = IntPtr.Zero;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, r, x) =>
            {
                var m = new MonitorInfo(); m.size = Marshal.SizeOf(typeof(MonitorInfo));
                if (GetMonitorInfoW(h, ref m) && m.device == device) found = h;
                return found == IntPtr.Zero;
            }, IntPtr.Zero);
            return found;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorInfo
        {
            public int size, left, top, right, bottom, workLeft, workTop, workRight, workBottom, flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Device
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string text;
            public int flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string key;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct Physical { public IntPtr handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }

        delegate bool EachScreen(IntPtr screen, IntPtr dc, IntPtr rect, IntPtr data);

        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo([In, Out] int[] packet);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo([In] int[] packet);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EachScreen each, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr screen, ref MonitorInfo m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, uint i, ref Device d, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr screen, int type, out uint x, out uint y);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr screen, out uint n);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr screen, uint n, [Out] Physical[] all);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, [In] Physical[] all);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr monitor, out uint min, out uint now, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr monitor, uint value);
    }
}
