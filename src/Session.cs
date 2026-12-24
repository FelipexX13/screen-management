using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace ScreenManagement
{
    /// Una partida: prepara la pantalla, abre el juego, lo vigila y al cerrarse
    /// deja la pantalla principal como estaba.
    public class Session
    {
        static readonly string[] NotGames = { "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "brave.exe",
            "explorer.exe", "steam.exe", "steamwebhelper.exe", "epicgameslauncher.exe", "conhost.exe", "werfault.exe" };

        readonly Game game;
        readonly string displayId;
        readonly bool moveOnly;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        Thread thread;
        bool problem, changed; // changed: esta partida cambió la pantalla principal

        public event Action<string> Notice;          // algo que el usuario debe saber
        public event Action<IntPtr> Shown;           // apareció la ventana del juego
        public event Action<string, bool> Finished;  // mensaje y si hubo un problema

        // Tiempos en segundos; las pruebas los acortan.
        public double GraceNoWindow = 60, GraceClosed = 6, GraceHidden = 90, StartTimeout = 300, EnforceFor = 15;

        public Session(Game g, string display, bool onlyMove) { game = g; displayId = display; moveOnly = onlyMove; }

        public void Start() { thread = new Thread(Run) { IsBackground = true }; thread.Start(); }
        public void Stop() { stop.Set(); }
        /// Al cerrar la app: si la partida no termina a tiempo, al menos devuelve la pantalla.
        public void Join(int ms) { if (thread != null && !thread.Join(ms)) Insist(changed); }

        // Cambia la principal sin guardarlo en Windows; devuelve null o el error. Las pruebas ponen otra.
        internal static Func<string, string> MakePrimary = id =>
        {
            string error;
            if (Displays.Override != null) return Simulated; // nunca las de verdad
            return Displays.SetPrimary(id, out error) ? null : error;
        };
        static string BackToSaved()
        {
            return Displays.Override != null && ScreenEngine.Now is WindowsScreens ? Simulated : ScreenEngine.Now.Restore(null);
        }
        static string Simulated { get { return Lang.T("The displays are simulated.", "Las pantallas son simuladas."); } }

        // La que era principal y, en la segunda línea, la que puso la partida.
        static string PendingFile { get { return Path.Combine(Config.Dir, "pantalla-original.txt"); } }
        static readonly object Restoring = new object();

        /// Si la app se cerró de golpe durante una partida, vuelve a lo que la persona tiene
        /// guardado en Windows. False si no pudo.
        public static bool RestorePending() { return Insist(false); }

        static bool Insist(bool mine)
        {
            string name;
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) Thread.Sleep(500);
                if (Restore(mine, out name)) return true;
            }
            return false;
        }

        /// Un intento de devolver la pantalla principal; `name` es la que vuelve a serlo, o null si no
        /// cambió. Con `mine` la cambió esta partida: si lo guardado no la devuelve, se pone a mano.
        static bool Restore(bool mine, out string name)
        {
            name = null;
            lock (Restoring)
            {
                if (!File.Exists(PendingFile)) return true;
                var ids = File.ReadAllLines(PendingFile);
                if (ids.Length > 0)
                {
                    var now = Primary(ids); if (now == null) return false;
                    string put = now.Id;
                    // Si ya no es la que puso la partida, la cambiaron la persona o Windows: no se toca.
                    if (ids.Length > 1 ? put == ids[1] : put != ids[0])
                    {
                        string error = BackToSaved();
                        now = Primary(ids); if (now == null) return false;
                        if ((error != null || mine) && now.Id != ids[0] && Displays.GetAll().Any(d => d.Id == ids[0]))
                        {
                            if (MakePrimary(ids[0]) != null) return false;
                            // Si cambió algo en Configuración durante la partida, Windows guardó también
                            // la principal del juego: se corrige para que no vuelva al reiniciar.
                            if (error == null && now.Id == put) ScreenEngine.Now.Save();
                            now = Primary(ids);
                        }
                        if (now != null && now.Id != put) name = now.Name;
                    }
                }
                File.Delete(PendingFile); return true;
            }
        }

        // La principal de ahora; null si Windows no dice qué monitores son, como con el PC bloqueado.
        static DisplayInfo Primary(string[] ids)
        {
            var all = Displays.GetAll();
            bool blind = all.All(d => d.Id == d.Device) && !all.Any(d => ids.Contains(d.Id));
            return blind ? null : all.FirstOrDefault(d => d.Primary);
        }

        void Say(string s) { var h = Notice; if (h != null) h(s); }

        string Fail(string s) { problem = true; return s; }

        void Run()
        {
            string end, name = null;
            try { RestorePending(); end = Play(); } // antes, por si quedó pendiente la de otra partida
            catch (Exception e) { end = Fail(Lang.T("Something went wrong: ", "Algo falló: ") + e.Message); }
            try
            {
                bool ok; int waits = 0, last = 0;
                while (!(ok = Restore(changed, out name)))
                {
                    // Con el PC bloqueado o un aviso de administrador no se puede: se insiste hasta que
                    // Windows deje, o hasta que la persona dé en Terminar.
                    if (!stop.WaitOne(2000)) { if (++waits == 3) Say(Lang.T("Windows still won't let me restore your main display. I'll keep trying.", "Windows aún no me deja devolver tu pantalla principal. Sigo intentando.")); }
                    else if (++last == 4) break;
                    else Thread.Sleep(500);
                }
                if (!ok) end += Fail(Lang.T(" Couldn't restore the main display; change it in Settings > System > Display.", " No pude devolver la pantalla principal; cámbiala en Configuración > Pantalla."));
                else if (name != null) end += Lang.T(" Your main display is again ", " Tu pantalla principal vuelve a ser ") + name + ".";
            }
            catch (Exception e) { end += Fail(Lang.T(" Couldn't restore the main display: ", " No pude devolver la pantalla principal: ") + e.Message); }
            var h = Finished; if (h != null) h(end, problem);
        }

        string Play()
        {
            var target = Displays.GetAll().FirstOrDefault(d => d.Id == displayId);
            if (target == null) return Fail(Lang.T("That display is no longer connected.", "Esa pantalla ya no está conectada."));

            string folder = Win.RealPath(game.Folder); bool useFolder = Library.FolderIsSpecific(folder);
            string prefix = useFolder ? folder.TrimEnd('\\') + "\\" : null;
            if (!moveOnly && !target.Primary)
            {
                var original = Displays.GetAll().FirstOrDefault(d => d.Primary);
                if (original != null)
                {
                    // Si no se pudo devolver la de una partida anterior, la original sigue siendo aquella.
                    var left = File.Exists(PendingFile) ? File.ReadAllLines(PendingFile) : new string[0];
                    string first = left.Length > 0 ? left[0] : original.Id;
                    Directory.CreateDirectory(Config.Dir);
                    if (first != displayId) { File.WriteAllLines(PendingFile, new[] { first, displayId }); changed = true; }
                    string error = MakePrimary(displayId);
                    if (error != null)
                    {
                        if (left.Length > 0) { File.WriteAllLines(PendingFile, left); changed = false; }
                        Say(error + Lang.T(" I'll try moving the window.", " Intentaré mover la ventana."));
                    }
                    if (stop.WaitOne(1500)) return Lang.T("Canceled.", "Cancelado.");
                }
            }

            // Ayudantes del juego que ya corrían sin ventana: no cuentan como la partida.
            var paths = new Dictionary<int, string>(); var ignored = new HashSet<int>();
            var before = new HashSet<int>(Win.Processes().Select(p => p.Pid));
            if (useFolder) ignored.UnionWith(before.Where(p => InFolder(p, prefix, paths) && Win.VisibleWindows(new[] { p }).Count == 0));

            Win.LetOthersComeForward(); Win.MovedByUser = IntPtr.Zero;
            int root = 0; Process started;
            try
            {
                var si = new ProcessStartInfo(game.Launch) { UseShellExecute = true };
                if (game.Source == "Manual") { si.Arguments = game.Args ?? ""; si.WorkingDirectory = Directory.Exists(game.StartIn) ? game.StartIn : game.Folder; }
                started = Process.Start(si);
                if (started != null && game.Source == "Manual") root = started.Id;
            }
            catch (Win32Exception e) { return Fail(Lang.T("Couldn't open ", "No se pudo abrir ") + game.Name + ": " + e.Message); }

            var tracked = new HashSet<int>();
            if (root != 0) tracked.Add(root);
            var firstSeen = new Dictionary<IntPtr, DateTime>();
            bool sawProcess = root != 0, opened = false, playing = false, denied = false, free = false;
            DateTime begin = DateTime.UtcNow, lastProcess = begin, lastWindow = begin;

            // Mientras abre se mira más seguido: la ventana se pasa apenas aparece.
            while (!stop.WaitOne(opened ? 500 : 150))
            {
                DateTime now = DateTime.UtcNow;
                var procs = Win.Processes(); if (procs.Count == 0) continue; // falló la lectura, no es que cerrara todo
                var alive = new HashSet<int>(procs.Select(p => p.Pid));
                foreach (int gone in paths.Keys.Where(k => !alive.Contains(k)).ToList()) paths.Remove(gone);

                // Abrir un juego que ya estaba en segundo plano solo le pasa el relevo a esa copia:
                // cuando muestra su ventana, la partida es ella.
                if (!opened) foreach (IntPtr w in Win.VisibleWindows(ignored)) ignored.Remove(Win.PidOf(w));

                // "tracked" aún incluye a los recién cerrados, para no perder a sus hijos.
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    foreach (var p in procs)
                    {
                        if (tracked.Contains(p.Pid) || ignored.Contains(p.Pid) || p.Pid <= 4) continue;
                        if (NotGames.Contains(p.Exe.ToLowerInvariant())) continue;
                        bool child = root != 0 && !before.Contains(p.Pid) && (tracked.Contains(p.Parent) || ignored.Contains(p.Parent));
                        if (child || (useFolder && InFolder(p.Pid, prefix, paths))) { tracked.Add(p.Pid); grew = true; }
                    }
                }
                tracked.IntersectWith(alive); ignored.IntersectWith(alive); before.IntersectWith(alive);

                if (tracked.Count > 0) { sawProcess = true; lastProcess = now; }
                var windows = Win.VisibleWindows(tracked);
                if (windows.Count > 0) { opened = true; lastWindow = now; }

                // Solo al principio: después el usuario puede moverla a donde quiera, y con el atajo desde ya.
                if (windows.Contains(Win.MovedByUser)) free = true;
                var t = Displays.GetAll().FirstOrDefault(d => d.Id == displayId);
                foreach (IntPtr w in windows)
                {
                    if (t == null || Win.Away(w)) continue;
                    if (!firstSeen.ContainsKey(w)) firstSeen[w] = now;
                    if (!free && (now - firstSeen[w]).TotalSeconds < EnforceFor && !Win.IsOn(Win.RectOf(w), t.Bounds) && !Win.MoveTo(w, t.Bounds))
                    {
                        if (!denied) Say(Win.AdminHint);
                        denied = true;
                    }
                    if (!playing && !denied) { playing = true; var shown = Shown; if (shown != null) shown(w); }
                }

                if (!sawProcess)
                {
                    if ((now - begin).TotalSeconds > StartTimeout) return Fail(game.Name + Lang.T(" never opened.", " no llegó a abrir."));
                }
                else if (opened)
                {
                    if ((now - lastProcess).TotalSeconds > GraceClosed || (now - lastWindow).TotalSeconds > GraceHidden) return Lang.T("You closed ", "Cerraste ") + game.Name + ".";
                }
                else
                {
                    // Puede ser un lanzador que cerró para que otro abra el juego: se le da más tiempo.
                    double grace = root != 0 && Crashed(started) ? GraceClosed : GraceNoWindow;
                    if ((now - lastProcess).TotalSeconds > grace) return Fail(game.Name + Lang.T(" closed before it opened.", " se cerró antes de abrirse."));
                }
            }
            return Lang.T("Done.", "Listo.");
        }

        // Los códigos por debajo de -1 son errores de Windows: falta una DLL, un fallo de memoria...
        static bool Crashed(Process p)
        {
            try { return p.HasExited && p.ExitCode < -1; }
            catch (Exception) { return false; } // corre como administrador y no deja preguntar
        }

        static bool InFolder(int pid, string prefix, Dictionary<int, string> paths)
        {
            string p;
            if (!paths.TryGetValue(pid, out p)) paths[pid] = p = Win.PathOf(pid);
            return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
    }
}
