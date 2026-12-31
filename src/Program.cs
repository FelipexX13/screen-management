using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("Screen Management")]
[assembly: AssemblyProduct("Screen Management")]
[assembly: AssemblyVersion("2.2.0.0")]
// Sin esto, WPF usa el modo antiguo y se ve borroso en pantallas con distinta escala.
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace ScreenManagement
{
    public static class Program
    {
        public static int ShowMessage;

        [STAThread]
        static void Main(string[] a)
        {
            if (a.Length > 0 && a[0] == Taskbar.Arg) { Taskbar.Run(); return; }
            ShowMessage = RegisterWindowMessageW("ScreenManagement.Mostrar");
            bool first;
            using (new Mutex(true, "ScreenManagement.Unica", out first))
            {
                if (!first) { PostMessageW(new IntPtr(0xFFFF), ShowMessage, IntPtr.Zero, IntPtr.Zero); return; }
                Config.Inherit(Path.Combine(Path.GetDirectoryName(Config.Dir), "PantallaGamer"));
                var app = new Application();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    Rescue();
                    MessageBox.Show(Lang.T("Something went wrong and the app will close. Your displays stay as they were.\n\n", "Algo falló y la app se va a cerrar. Tus pantallas quedan como estaban.\n\n") + e.Exception.Message, "Screen Management");
                    app.Shutdown(1);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate { Rescue(); };
                app.Run(new MainWindow());
            }
        }

        /// Pase lo que pase con la app, las pantallas quedan como estaban.
        internal static void Rescue()
        {
            try { Trial.Abandon(); } catch (Exception) { }
            try { Session.RestorePending(); } catch (Exception) { }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessageW(string s);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, int m, IntPtr w, IntPtr l);
    }
}
