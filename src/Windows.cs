using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace ScreenManagement
{
    public class ProcEntry { public int Pid, Parent; public string Exe; }

    /// Ventanas y procesos. Solo usa funciones normales de Windows: no toca la
    /// memoria del juego ni inyecta nada.
    public static class Win
    {
        public static List<ProcEntry> Processes()
        {
            var list = new List<ProcEntry>();
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == new IntPtr(-1)) return list;
            try
            {
                var e = new PROCESSENTRY32(); e.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e))
                    list.Add(new ProcEntry { Pid = (int)e.pid, Parent = (int)e.parent, Exe = e.exe });
            }
            finally { CloseHandle(snap); }
            return list;
        }

        public static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(2048); int n = sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref n) ? sb.ToString() : "";
            }
            finally { CloseHandle(h); }
        }

        /// La carpeta de verdad cuando es una unión (mklink /J) a otro disco: Windows da así la ruta de los procesos.
        public static string RealPath(string dir)
        {
            IntPtr h = CreateFileW(dir, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            if (h == new IntPtr(-1)) return dir;
            try
            {
                var sb = new StringBuilder(2048); uint n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
                if (n == 0 || n >= sb.Capacity) return dir;
                string s = sb.ToString();
                return s.StartsWith(@"\\?\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\\?\") ? s.Substring(4) : s;
            }
            finally { CloseHandle(h); }
        }

        /// Ventanas de esos procesos que pueden ser el juego: a la vista, de un tamaño normal
        /// y que no sean un diálogo de otra.
        public static List<IntPtr> VisibleWindows(ICollection<int> pids)
        {
            var list = new List<IntPtr>(); if (pids.Count == 0) return list;
            EnumWindows((h, l) =>
            {
                int pid; GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid) || !(IsIconic(h) ? IsWindowVisible(h) : Seen(h, 200, 100))) return true;
                // Delphi, WinForms y algunos motores viejos cuelgan la ventana del juego de otra
                // oculta o sin tamaño. Solo es un diálogo si su dueña es una ventana de verdad.
                IntPtr owner = GetWindow(h, 4);
                if (owner != IntPtr.Zero && Seen(owner, 2, 2)) return true;
                int cloak = Cloak(h); if (cloak == 0 || cloak == 2) list.Add(h); // 2: está en otro escritorio virtual
                return true;
            }, IntPtr.Zero);
            return list;
        }

        static bool Seen(IntPtr h, int width, int height)
        {
            var r = RectOf(h); return IsWindowVisible(h) && r.Width >= width && r.Height >= height;
        }

        public static int PidOf(IntPtr h) { int pid; GetWindowThreadProcessId(h, out pid); return pid; }

        static int Cloak(IntPtr h) { int v = 0; DwmGetWindowAttribute(h, 14, out v, 4); return v; }

        /// Sigue abierta, pero minimizada o en otro escritorio virtual: no hay que moverla.
        public static bool Away(IntPtr h) { return IsIconic(h) || Cloak(h) != 0; }

        public static Rectangle RectOf(IntPtr h)
        {
            RECT r; return GetWindowRect(h, out r) ? r.ToRectangle() : Rectangle.Empty;
        }

        public static bool IsOn(Rectangle window, Rectangle screen)
        {
            var i = Rectangle.Intersect(window, screen);
            return (long)i.Width * i.Height * 2 > (long)window.Width * window.Height;
        }

        /// Dónde debe quedar una ventana al pasarla a otra pantalla.
        public static Rectangle Place(Rectangle window, Rectangle from, Rectangle to)
        {
            if (window.Contains(from)) return to; // pantalla completa o sin bordes
            int w = Math.Min(window.Width, to.Width), h = Math.Min(window.Height, to.Height);
            return new Rectangle(to.X + (to.Width - w) / 2, to.Y + (to.Height - h) / 2, w, h);
        }

        /// False solo si Windows no deja moverla porque corre como administrador.
        public static bool MoveTo(IntPtr h, Rectangle to)
        {
            bool max = IsZoomed(h);
            var mi = new MONITORINFO(); mi.size = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfoW(MonitorFromWindow(h, 2), ref mi);
            Rectangle from = mi.monitor.ToRectangle(), window = RectOf(h), dest;
            // Un juego sin bordes puede estar "maximizado" cubriendo toda la pantalla.
            bool borderless = (GetWindowLongW(h, -16) & 0x00C00000) != 0x00C00000;
            bool full = window.Contains(from) && (!max || borderless);
            if (max && !full)
            {
                ShowWindowAsync(h, 9);
                dest = new Rectangle(to.X + to.Width / 8, to.Y + to.Height / 8, to.Width * 3 / 4, to.Height * 3 / 4);
            }
            else dest = full ? to : Place(window, from, to);

            const uint NOZORDER = 4, NOACTIVATE = 0x10, ASYNC = 0x4000;
            bool ok = SetWindowPos(h, IntPtr.Zero, dest.X, dest.Y, dest.Width, dest.Height, NOZORDER | NOACTIVATE | ASYNC);
            bool forbidden = !ok && Marshal.GetLastWin32Error() == 5; // con otro error, se acaba de cerrar
            // Segunda vez: si las pantallas tienen distinta escala, la ventana se
            // redimensiona sola al llegar y hay que fijarle el tamaño.
            if (ok) SetWindowPos(h, IntPtr.Zero, dest.X, dest.Y, dest.Width, dest.Height, NOZORDER | NOACTIVATE | ASYNC);
            if (max && !full) ShowWindowAsync(h, 3);
            return !forbidden;
        }

        /// La última que la persona pasó con el atajo: la partida ya no la devuelve.
        public static IntPtr MovedByUser;

        /// Pasa la ventana activa a la siguiente pantalla (atajo de teclado).
        public static string MoveActiveToNext()
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return null;
            var cls = new StringBuilder(64); GetClassNameW(h, cls, 64);
            string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return null;
            var all = Displays.GetAll().OrderBy(d => d.Bounds.X).ThenBy(d => d.Bounds.Y).ToList();
            if (all.Count < 2) return Lang.T("Only one display is connected.", "Solo hay una pantalla conectada.");
            int i = all.FindIndex(d => IsOn(RectOf(h), d.Bounds));
            var next = all[(i + 1) % all.Count]; MovedByUser = h;
            return MoveTo(h, next.Bounds) ? Lang.T("Window moved to ", "Ventana pasada a ") + next.Name + "." : AdminHint;
        }

        /// Nuestra ventana está al frente al dar Jugar: se le cede ese derecho al juego.
        public static void LetOthersComeForward() { AllowSetForegroundWindow(-1); }
        public static void Focus(IntPtr h) { SetForegroundWindow(h); }

        public static string AdminHint { get { return Lang.T("Windows won't let me move that game because it runs as administrator. Close this app and open it with right-click > Run as administrator.", "Windows no me deja mover ese juego porque corre como administrador. Cierra esta app y ábrela con clic derecho > Ejecutar como administrador."); } }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int l, t, r, b;
            public Rectangle ToRectangle() { return Rectangle.FromLTRB(l, t, r, b); }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int size; public RECT monitor, work; public uint flags; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public uint dwSize, usage, pid; public IntPtr heap; public uint module, threads, parent; public int pri; public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe;
        }
        delegate bool EnumProc(IntPtr h, IntPtr l);

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr m, ref MONITORINFO i);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint f, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr s, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr s, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string f, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr t);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetFinalPathNameByHandleW(IntPtr h, StringBuilder s, uint n, uint f);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint f, StringBuilder s, ref int n);
    }
}
