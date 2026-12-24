using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Rectangle = System.Drawing.Rectangle;

namespace ScreenManagement
{
    /// Un cambio que podría dejar una pantalla en negro: se aplica, se pregunta si se ve
    /// bien y, si nadie responde a tiempo, se deshace solo. Windows no lo guarda hasta que
    /// alguien dice que sí: aunque la app muera a mitad, al reiniciar el PC todo vuelve.
    public static class Trial
    {
        // Las pruebas cambian estos cuatro.
        public static int Seconds = 15;
        internal static int Pause = 2000, LeaveAfter = 20000;
        internal static Func<bool> Locked = DesktopLocked;

        public class Result
        {
            public bool Kept; public string Problem;  // Problem: null si no hubo ninguno
            public bool TimedOut;                     // se deshizo porque nadie respondió
        }

        static int running;
        /// Hay un cambio esperando respuesta: mientras tanto no se puede guardar ni cambiar nada más.
        public static bool Running { get { return Volatile.Read(ref running) != 0; } }

        internal static Question Asking; // la pregunta que está en pantalla
        static Attempt current;

        /// Se llama desde la ventana. `change` corre en otro hilo y devuelve null o el error.
        public static Task<Result> Run(Window owner, Palette palette, string displayId, Func<string> change)
        {
            if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
                return Task.FromResult(new Result { Problem = Lang.T("First answer whether the previous change looks right.", "Primero responde si se ve bien el cambio anterior.") });
            try { current = new Attempt(owner, palette ?? Palette.Default, displayId, change); return current.Start(); }
            catch (Exception e)
            {
                Interlocked.Exchange(ref running, 0);
                return Task.FromResult(new Result { Problem = Lang.T("Something went wrong: ", "Algo falló: ") + e.Message });
            }
        }

        /// Al abrir la app: si se cerró a mitad de una prueba, vuelve a lo guardado. False si no pudo.
        public static bool RestorePending()
        {
            if (Running || !File.Exists(Mark)) return true;
            if (Try(() => ScreenEngine.Now.Restore(null)) != null) return false;
            Erase(); return true;
        }

        /// La app se va a cerrar por un error: deshace lo que se esté probando y espera a que termine.
        public static void Abandon()
        {
            var a = current;
            if (Running && a != null) a.Leave();
            for (var t = Stopwatch.StartNew(); Running && t.ElapsedMilliseconds < LeaveAfter + 1000; ) Thread.Sleep(20);
            RestorePending();
        }

        static string Mark { get { return Path.Combine(Config.Dir, "prueba-pantallas.txt"); } }

        static void Note()
        {
            // Sin la marca la prueba sigue siendo segura: al reiniciar el PC también vuelve.
            try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(Mark, Lang.T("Screen Management was trying a display change. This file deletes itself.", "Screen Management estaba probando un cambio de pantalla. Este archivo se borra solo.")); }
            catch (Exception) { }
        }
        static void Erase() { try { File.Delete(Mark); } catch (Exception) { } }

        static string Try(Func<string> f)
        {
            try { return f(); } catch (Exception e) { return Lang.T("Something went wrong: ", "Algo falló: ") + e.Message; }
        }

        /// El PC está bloqueado o tapado por un aviso de administrador.
        static bool DesktopLocked()
        {
            IntPtr d = OpenInputDesktop(0, false, 1); if (d == IntPtr.Zero) return true;
            CloseDesktop(d); return false;
        }
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(int flags, bool inherit, int access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr d);

        internal enum Answer { None, Keep, Undo, Nobody }

        /// Una prueba. El tiempo lo cuenta un hilo aparte, y es él quien deshace: si la ventana
        /// se traba, o ni siquiera alcanza a salir, el cambio se deshace igual.
        internal class Attempt
        {
            readonly Window owner; readonly Palette palette; readonly string displayId; readonly Func<string> change;
            readonly ScreenEngine engine = ScreenEngine.Now;
            readonly Dispatcher ui;
            readonly long total = Seconds * 1000L;
            readonly Stopwatch clock = new Stopwatch(), leaving = new Stopwatch(); // no dependen de la hora del PC
            readonly ManualResetEvent answered = new ManualResetEvent(false);
            readonly TaskCompletionSource<Result> done = new TaskCompletionSource<Result>();
            int answer; bool mute; Question question;

            public Attempt(Window owner, Palette palette, string displayId, Func<string> change)
            {
                this.owner = owner; this.palette = palette; this.displayId = displayId; this.change = change;
                ui = owner != null ? owner.Dispatcher : Dispatcher.CurrentDispatcher;
            }

            public Task<Result> Start()
            {
                if (owner != null) owner.Closing += OwnerClosing;
                // No es un hilo de fondo: si cierran la app a mitad, el programa espera a que termine de deshacer.
                new Thread(Work) { Name = "Prueba de pantallas" }.Start();
                return done.Task;
            }

            void OwnerClosing(object sender, CancelEventArgs e) { Leave(); }
            public void Leave() { leaving.Start(); Reply(Answer.Undo); }

            public long Elapsed { get { return clock.ElapsedMilliseconds; } }
            public int SecondsLeft { get { return (int)Math.Ceiling(Math.Max(0, total - Elapsed) / 1000.0); } }

            /// Solo vale la primera respuesta, venga de un botón, de la ventana o del reloj.
            public void Reply(Answer a)
            {
                if (Interlocked.CompareExchange(ref answer, (int)a, 0) == 0) answered.Set();
            }
            Answer Given { get { return (Answer)Volatile.Read(ref answer); } }

            void Work()
            {
                Result r;
                try { r = Go(); }
                catch (Exception e) { Try(() => engine.Restore(null)); r = new Result { Problem = Lang.T("Something went wrong: ", "Algo falló: ") + e.Message }; }
                Ui(delegate { if (owner != null) owner.Closing -= OwnerClosing; });
                Interlocked.Exchange(ref running, 0);
                done.TrySetResult(r);
            }

            Result Go()
            {
                object before;
                try { before = engine.Capture(); }
                catch (Exception) { return new Result { Problem = Lang.T("Couldn't record how your displays are set up, so nothing was changed.", "No pude anotar cómo están tus pantallas, así que no cambié nada.") }; }
                Note();

                string error = Try(change);
                var a = Answer.Undo;
                if (error == null) try { a = Ask(); } catch (Exception) { } // ante la duda, deshacer

                if (a == Answer.Keep)
                {
                    string unsaved = Insist(2, engine.Save);
                    Erase();
                    return new Result { Kept = true, Problem = unsaved };
                }

                var r = new Result { Problem = error, TimedOut = a == Answer.Nobody };
                if (Insist(10, () => engine.Restore(before), () => engine.Restore(null)) == null)
                {
                    Erase();
                    if (mute) r.Problem = Lang.T("Couldn't ask you whether it looks right, so I left it as it was.", "No pude preguntarte si se ve bien, así que lo dejé como estaba.");
                }
                // La marca se queda: al volver a abrir la app lo intenta otra vez.
                else r.Problem = (error == null ? "" : error + " ") + Lang.T("Couldn't undo the change. Restart the PC and Windows will go back on its own.", "No pude deshacer el cambio. Reinicia el PC y Windows vuelve solo a como estaba.");
                return r;
            }

            /// Prueba cada manera hasta que una salga: devuelve null, o el último error. Con el PC
            /// bloqueado o un aviso de administrador en pantalla Windows lo rechaza todo, así que ese
            /// tiempo no cuenta: al desbloquear, sale. Si la app se está cerrando, espera solo un rato.
            string Insist(int times, params Func<string>[] ways)
            {
                for (int round = 0, failed = 0; ; round++)
                {
                    string error = null;
                    foreach (var way in ways) if ((error = Try(way)) == null) return null;
                    if (!Locked()) failed++;
                    if (failed >= times || leaving.ElapsedMilliseconds >= LeaveAfter) return error;
                    Thread.Sleep(round == 0 ? Pause / 4 : Pause);
                }
            }

            Answer Ask()
            {
                clock.Start(); Ui(Open);
                long left;
                while (Given == Answer.None && (left = total - Elapsed) > 0) answered.WaitOne((int)left);
                Reply(Answer.Nobody);
                Ui(Shut);
                return Given;
            }

            void Ui(Action a) { ui.BeginInvoke(DispatcherPriority.Normal, new Action(delegate { try { a(); } catch (Exception) { } })); }

            void Open()
            {
                if (Given != Answer.None) return;
                try { question = Asking = new Question(this, palette, displayId); question.Show(); }
                catch (Exception) { mute = true; Reply(Answer.Undo); }
            }

            void Shut()
            {
                if (question == null) return;
                bool front = question.IsActive; question.Close();
                if (front && owner != null && owner.IsVisible) owner.Activate();
            }
        }

        /// "¿Se ve bien?", encima de todo en la pantalla que cambió.
        internal class Question : Window
        {
            const double W = 640, H = 264;
            readonly Attempt attempt; readonly string id;
            readonly FrameworkElement view; readonly TextBlock count; readonly Button keep, undo;
            readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(100) };
            readonly long opened; readonly int edge;
            IntPtr hwnd; long placed, missing = -1; bool seen;

            public Question(Attempt attempt, Palette palette, string id)
            {
                this.attempt = attempt; this.id = id; opened = attempt.Elapsed;
                for (int i = 0; i < Palette.Keys.Length; i++) Resources[Palette.Keys[i]] = new SolidColorBrush(palette.Colors[i]);
                var line = palette.Colors[3]; edge = line.R | line.G << 8 | line.B << 16;
                Lang.Fill(Resources); view = (FrameworkElement)XamlReader.Parse(Design); Content = view;
                count = (TextBlock)view.FindName("Count"); keep = (Button)view.FindName("Keep"); undo = (Button)view.FindName("Undo");

                Title = Lang.T("Does it look right?", "¿Se ve bien?"); SetResourceReference(BackgroundProperty, "Bg");
                WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
                Width = W; Height = H; ShowActivated = !MainWindow.Testing;

                keep.Click += delegate { attempt.Reply(Answer.Keep); };
                undo.Click += delegate { attempt.Reply(Answer.Undo); };
                // Un clic que iba para otra ventana, o una tecla que ya venía pulsada, no es una respuesta.
                view.IsHitTestVisible = false;
                FocusManager.SetFocusedElement(this, undo);

                timer.Tick += delegate { Tick(); };
                Loaded += delegate
                {
                    Place(); if (!MainWindow.Testing) Activate();
                    undo.Focus(); timer.Start();
                    Motion.Set(view, OpacityProperty, 0); Motion.To(view, OpacityProperty, 1, 180);
                };
                DpiChanged += delegate { Dispatcher.BeginInvoke(new Action(Place)); };
                Closed += delegate { timer.Stop(); if (Asking == this) Asking = null; };
                Tick();
            }

            bool TooSoon { get { return attempt.Elapsed - opened < 600; } }

            void Tick()
            {
                count.Text = attempt.SecondsLeft.ToString();
                if (!TooSoon) view.IsHitTestVisible = true;
                if (hwnd != IntPtr.Zero && attempt.Elapsed - placed >= 1000) Place();
            }

            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                base.OnPreviewKeyDown(e);
                if (TooSoon || e.IsRepeat && e.Key != Key.Tab) { e.Handled = true; return; }
                // Quien no ve nada suele pulsar Enter o Esc: las dos deshacen, salvo que haya ido a Conservar.
                if (e.Key == Key.Escape || e.Key == Key.Enter && !keep.IsFocused) { attempt.Reply(Answer.Undo); e.Handled = true; }
            }

            protected override void OnClosing(CancelEventArgs e) { attempt.Reply(Answer.Undo); base.OnClosing(e); }

            protected override void OnSourceInitialized(EventArgs e)
            {
                hwnd = new WindowInteropHelper(this).Handle;
                int round = 2, color = edge; // esquinas y borde de Windows 11; en Windows 10, un borde propio
                if (DwmSetWindowAttribute(hwnd, 33, ref round, 4) != 0 || DwmSetWindowAttribute(hwnd, 34, ref color, 4) != 0)
                    ((Border)view.FindName("Edge")).BorderThickness = new Thickness(1);
                base.OnSourceInitialized(e); Place();
            }

            /// Se repite cada segundo: después de un cambio Windows mueve las ventanas, y otra
            /// podría ponerse encima. En píxeles reales, porque cada pantalla tiene su escala.
            void Place()
            {
                placed = attempt.Elapsed;
                List<DisplayInfo> all;
                try { all = Displays.GetAll(); } catch (Exception) { return; }
                if (all.Count == 0) return;
                var d = all.FirstOrDefault(x => x.Id == id);
                if (d != null) { seen = true; missing = -1; }
                else if (seen)
                {
                    // La desconectaron: a deshacer. Con espera, porque hay monitores que se
                    // desconectan un instante al cambiar de resolución.
                    if (missing < 0) missing = placed; else if (placed - missing >= 3000) { attempt.Reply(Answer.Undo); return; }
                }
                if (d == null) d = all.FirstOrDefault(x => x.Primary) ?? all[0];
                var r = Fit(d.Bounds, DpiOf(d.Bounds));
                SetWindowPos(hwnd, new IntPtr(-1), r.X - (MainWindow.Testing ? 8000 : 0), r.Y, r.Width, r.Height, 0x10);
            }

            /// Centrada y completa en cualquier pantalla, y grande para que la cuenta se vea de lejos.
            internal static Rectangle Fit(Rectangle screen, double dpi)
            {
                double k = Math.Max(Math.Min(screen.Width, screen.Height) / 900.0, dpi / 96);
                k = Math.Min(k, Math.Min(screen.Width * .92 / W, screen.Height * .8 / H));
                int w = (int)(W * k), h = (int)(H * k);
                return new Rectangle(screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2, w, h);
            }

            static double DpiOf(Rectangle b)
            {
                try
                {
                    var r = new Box { left = b.Left, top = b.Top, right = b.Right, bottom = b.Bottom }; uint x, y;
                    return GetDpiForMonitor(MonitorFromRect(ref r, 2), 0, out x, out y) == 0 ? x : 96;
                }
                catch (Exception) { return 96; }
            }

            [StructLayout(LayoutKind.Sequential)] struct Box { public int left, top, right, bottom; }
            [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref Box r, int flags);
            [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
            [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

            // Aquí y no en ui.xaml: esta ventana tiene que salir aunque ese archivo tenga un error.
            const string Design = @"
<Viewbox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Viewbox.Resources>
    <Style x:Key='Ring'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
      <Border Margin='-4' CornerRadius='14' BorderThickness='2' BorderBrush='{DynamicResource Text}'/>
    </ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='Button'>
      <Setter Property='Height' Value='54'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FontSize' Value='19'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FontStretch' Value='SemiCondensed'/>
      <Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Grid x:Name='All' RenderTransformOrigin='.5,.5'>
          <Border CornerRadius='10' Background='{TemplateBinding Background}'/>
          <Border x:Name='Hot' CornerRadius='10' Background='{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}' Opacity='0'/>
          <ContentPresenter Margin='28,0' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Hot' Property='Opacity' Value='1'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='All' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='.98' ScaleY='.96'/></Setter.Value></Setter></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
  </Viewbox.Resources>
  <Border x:Name='Edge' Width='640' Height='264' BorderBrush='{DynamicResource Line}'
          TextElement.Foreground='{DynamicResource Text}' TextElement.FontFamily='Bahnschrift, Segoe UI'>
    <Grid>
      <Grid.ColumnDefinitions><ColumnDefinition Width='214'/><ColumnDefinition/></Grid.ColumnDefinitions>
      <TextBlock x:Name='Count' FontSize='156' FontWeight='SemiBold' FontStretch='SemiCondensed' Foreground='{DynamicResource Accent}'
                 HorizontalAlignment='Center' VerticalAlignment='Center' AutomationProperties.Name='{DynamicResource L.Seconds}'/>
      <StackPanel Grid.Column='1' VerticalAlignment='Center' Margin='0,0,36,0'>
        <TextBlock Text='{DynamicResource L.Ask}' FontSize='40' FontWeight='SemiBold' FontStretch='SemiCondensed'/>
        <TextBlock Text='{DynamicResource L.AskTip}' Foreground='{DynamicResource Soft}' FontSize='17' TextWrapping='Wrap' Margin='1,4,0,0'/>
        <StackPanel Orientation='Horizontal' Margin='0,22,0,0'>
          <Button x:Name='Keep' Content='{DynamicResource L.Keep}' Foreground='{DynamicResource OnAccent}' Background='{DynamicResource Accent}' Tag='{DynamicResource AccentHover}'/>
          <Button x:Name='Undo' Content='{DynamicResource L.Undo}' Margin='12,0,0,0' Foreground='{DynamicResource Text}' Background='{DynamicResource Raised}' Tag='{DynamicResource Hover}'
                  AutomationProperties.HelpText='{DynamicResource L.AskHelp}'/>
        </StackPanel>
      </StackPanel>
    </Grid>
  </Border>
</Viewbox>";
        }
    }
}
