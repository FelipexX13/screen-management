using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenManagement
{
    /// El velo que oscurece la barra de tareas: en una pantalla OLED, lo que nunca se mueve acaba dejando marca.
    /// Vive en otro proceso de este mismo programa, sin ventana, para seguir ahí con la app cerrada.
    public static class Taskbar
    {
        internal const string Arg = "/velo";
        const string Startup = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "ScreenManagement";

        /// "AUSAA1D" en "\\?\DISPLAY#AUSAA1D#5&1&UID8#{...}". Se guarda el modelo porque lo demás cambia al enchufar el monitor en otro puerto.
        internal static string Model(string id) { var parts = id.Split('#'); return parts.Length > 1 ? parts[1] : id; }

        /// Deja el velo como dicen los ajustes ya guardados. Con `on` queda puesto y se abre con Windows.
        public static string Sync(bool on)
        {
            if (MainWindow.Testing) return null;
            try
            {
                string exe = typeof(Taskbar).Assembly.Location;
                using (var k = Registry.CurrentUser.CreateSubKey(Startup))
                    if (on) k.SetValue(Name, "\"" + exe + "\" " + Arg); else k.DeleteValue(Name, false);
                Process.Start(new ProcessStartInfo(exe, Arg) { UseShellExecute = false }).Dispose();
                return null;
            }
            catch (Exception e) { return Lang.T("Couldn't change the taskbar: ", "No pude cambiar la barra de tareas: ") + e.Message; }
        }

        /// El proceso del velo. El último que se abre sustituye al anterior, y sin pantallas elegidas se cierra.
        internal static void Run()
        {
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "ScreenManagement.Velo.Fin"))
            using (var only = new Mutex(false, "ScreenManagement.Velo"))
            {
                quit.Set();
                try { if (!only.WaitOne(3000)) return; } catch (AbandonedMutexException) { } // el anterior ya se cerró
                quit.Reset(); // antes de leer los ajustes: si cambian después, el siguiente vuelve a avisar
                var models = Config.Load().Dimmed;
                if (models.Count == 0) return;

                var screens = new List<DisplayInfo>(); var veils = new List<Veil>(); int turn = 0;
                var clock = new System.Windows.Forms.Timer { Interval = 100 };
                clock.Tick += delegate
                {
                    if (quit.WaitOne(0)) { Application.Exit(); return; }
                    if (turn++ % 30 == 0) screens = Displays.GetAll().Where(d => models.Contains(Model(d.Id))).ToList(); // cada 3 s, por si las cambian
                    while (veils.Count < screens.Count) veils.Add(new Veil());
                    var bars = Bars().ToList();
                    for (int i = 0; i < veils.Count; i++)
                        veils[i].Cover(i >= screens.Count ? Rectangle.Empty : bars.Where(b => Dark(screens[i].Bounds, b.Value, Cursor.Position, OnTop(b))).Select(b => b.Value).FirstOrDefault());
                };
                clock.Start(); Application.Run();
            }
        }

        /// Se oscurece la barra de esa pantalla mientras esté a la vista y el ratón no la toque.
        internal static bool Dark(Rectangle screen, Rectangle bar, Point mouse, bool onTop)
        {
            return onTop && screen.Contains(Middle(bar)) && !bar.Contains(mouse);
        }

        static Point Middle(Rectangle r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        /// Un juego o un video a pantalla completa la tapan: ahí el velo sobra.
        static bool OnTop(KeyValuePair<IntPtr, Rectangle> bar) { return GetAncestor(WindowFromPoint(Middle(bar.Value)), 2) == bar.Key; }

        static IEnumerable<KeyValuePair<IntPtr, Rectangle>> Bars()
        {
            foreach (string kind in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
                for (IntPtr h = IntPtr.Zero; (h = FindWindowExW(IntPtr.Zero, h, kind, null)) != IntPtr.Zero; )
                {
                    Edges r; if (GetWindowRect(h, out r)) yield return new KeyValuePair<IntPtr, Rectangle>(h, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
                }
        }

        class Veil : Form
        {
            public Veil()
            {
                Text = "ScreenManagement.Velo"; BackColor = Color.Black; Opacity = .4;
                FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; ShowInTaskbar = false;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            // Encima de todo, fuera de Alt + Tab, sin quitar el foco y dejando pasar los clics.
            protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x080800A8; return p; } }

            /// Vacío lo esconde.
            public void Cover(Rectangle r)
            {
                if (Visible == r.IsEmpty) Visible = !r.IsEmpty;
                if (!r.IsEmpty) SetWindowPos(Handle, new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x10); // la barra se pone delante al pulsarla
            }
        }

        struct Edges { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string kind, string title);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Edges r);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint which);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    }
}
