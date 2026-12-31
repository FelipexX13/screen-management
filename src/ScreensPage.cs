using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ScreenManagement
{
    /// Una opción de las listas desplegables.
    public class Choice
    {
        public string Text { get; set; }
        public string Note { get; set; }
        public object Value;
    }

    /// La vista "Pantallas": enseña y cambia los ajustes de la pantalla elegida en el dibujo.
    /// El diseño está en ui.xaml, y lo que se le pide a Windows, en Monitors.cs.
    public class ScreensPage
    {
        readonly MainWindow window; readonly ScreenMap map;
        readonly ComboBox size, zoom; readonly Panel rates; readonly List<RadioButton> turns;
        readonly CheckBox hdr, dim; readonly Slider light;
        readonly Dictionary<string, int> levels = new Dictionary<string, int>(); // brillo ya leído de cada una
        ScreenInfo info; bool filling; int reading;
        internal static int LightRetry = 1000; int lightTurn;
        string lightId, sending; int lightLevel; // brillo pedido y aún sin enviar, y a cuál se le está enviando

        internal bool Busy { get; private set; }

        public ScreensPage(MainWindow w, ScreenMap m)
        {
            window = w; map = m;
            size = w.Find<ComboBox>("Size"); zoom = w.Find<ComboBox>("Zoom"); rates = w.Find<WrapPanel>("Rates");
            hdr = w.Find<CheckBox>("Hdr"); dim = w.Find<CheckBox>("Dim"); light = w.Find<Slider>("Light");
            turns = w.Find<UniformGrid>("Turns").Children.OfType<RadioButton>().ToList();

            foreach (var t in turns) { int degrees = int.Parse((string)t.Tag); t.Click += delegate { Turn(degrees); }; }
            OnChoice(size, v => SetSize((ScreenMode)v)); OnChoice(zoom, v => SetZoom((int)v));
            hdr.Click += delegate { var i = info; bool on = hdr.IsChecked == true; if (i != null) Change(i.Id, false, () => ScreenEngine.Now.SetHdr(i.Id, on)); };
            dim.Click += delegate { if (info != null) w.Dim(info.Id, dim.IsChecked == true); };
            light.ValueChanged += delegate { if (!filling) SetLight((int)Math.Round(light.Value)); };
            w.Find<Button>("MakePrimary").Click += delegate { Move(Layout.Primary(Where(), map.SelectedId)); };
            w.Find<Button>("TurnOff").Click += delegate { TurnOff(); };
            w.Find<Button>("AllOn").Click += delegate { Extend(); };
            // Lo que Windows no deja cambiar desde otra app: luz nocturna, perfiles de color...
            w.Find<Button>("More").Click += delegate
            {
                if (MainWindow.Testing) return;
                try { System.Diagnostics.Process.Start("ms-settings:display"); } catch (Exception) { w.Toast(Lang.T("Couldn't open Windows Settings.", "No pude abrir Configuración de Windows."), false); }
            };
            w.Find<RadioButton>("ModeExtend").Click += delegate { Extend(); };
            w.Find<RadioButton>("ModeClone").Click += delegate { SetMode(Topology.Clone); };
            w.Find<RadioButton>("ModeOnly").Click += delegate { SetMode(Topology.Only); };
            m.Arranged += Move;
            m.Pulled += delegate
            {
                // La que se arrastra pasa por encima de los ajustes, que se apagan mientras tanto.
                var top = w.Find<Grid>("Top"); bool on = m.Dragging;
                Motion.To(w.Find<ScrollViewer>("Settings"), UIElement.OpacityProperty, on ? .15 : 1, 160);
                if (on) Panel.SetZIndex(top, 1); else Motion.After(450, delegate { if (!m.Dragging) Panel.SetZIndex(top, 0); });
            };
        }

        /// Las listas aplican al cerrarse; ni la rueda ni las flechas cambian nada por accidente.
        void OnChoice(ComboBox box, Action<object> apply)
        {
            box.DropDownClosed += delegate { var c = box.SelectedItem as Choice; if (!filling && c != null) apply(c.Value); };
            box.PreviewKeyDown += (s, e) =>
            {
                if (box.IsDropDownOpen || e.Key == Key.Tab || Keyboard.Modifiers != ModifierKeys.None) return;
                if (e.Key == Key.Down || e.Key == Key.Up || e.Key == Key.Enter || e.Key == Key.Space) box.IsDropDownOpen = true;
                e.Handled = true;
            };
            box.PreviewMouseWheel += (s, e) =>
            {
                if (box.IsDropDownOpen) return;
                e.Handled = true;
                ((UIElement)box.Parent).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
            };
        }

        // ---------- Mostrar ----------

        /// Lee la pantalla elegida y llena los controles.
        internal void Show() { Reading = Load(); }
        internal Task Reading { get; private set; }

        async Task Load()
        {
            var d = map.Selected; if (d == null) return;
            int turn = ++reading;
            if (info != null && info.Id != d.Id) info = null; // hasta leer esta, un clic no puede cambiar la anterior
            var i = await Task.Run(() => ScreenEngine.Now.Read(d.Id));
            if (turn != reading || !window.OnScreens) return;
            filling = true; Fill(d, i); filling = false;
            if (i != null) ReadLight(d.Id);
        }

        /// Recién cambiados los Hz o la resolución, el monitor pasa un par de segundos sin contestar:
        /// si antes dejaba cambiar el brillo, se insiste antes de decir que no.
        async void ReadLight(string id)
        {
            int last, turn = ++lightTurn; bool seen = levels.TryGetValue(id, out last);
            for (int left = !seen ? 2 : last >= 0 ? 6 : 0; ; left--)
            {
                int level = await Task.Run(() => ScreenEngine.Now.ReadBrightness(id));
                if (turn != lightTurn || info == null || info.Id != id || lightId == id || sending == id) return; // ya eligieron otra, o lo están cambiando
                if (level >= 0 || left <= 0) { levels[id] = level; ShowLight(level); return; }
                if (!seen) ShowLight(level);
                await Task.Delay(LightRetry);
            }
        }

        void Fill(DisplayInfo d, ScreenInfo i)
        {
            info = i;
            window.Heading(d.Name, About(d, i));
            Seen("MakePrimary", !d.Primary); Seen("IsPrimary", d.Primary); Seen("TurnOff", map.Displays.Count > 1);
            var t = ScreenEngine.Now.Topology;
            window.Find<RadioButton>("ModeExtend").IsChecked = t == Topology.Extend;
            window.Find<RadioButton>("ModeClone").IsChecked = t == Topology.Clone;
            window.Find<RadioButton>("ModeOnly").IsChecked = t == Topology.Only;
            window.Find<ScrollViewer>("Settings").IsEnabled = i != null && !Busy;
            dim.IsChecked = window.Dims(d.Id);
            if (i == null)
            {
                // Que no queden a la vista los datos de la anterior.
                foreach (var b in turns) b.IsChecked = false;
                size.ItemsSource = zoom.ItemsSource = null; rates.Children.Clear(); window.Find<TextBlock>("SizeTip").Text = "";
                hdr.IsChecked = false; hdr.Content = Lang.T("Off", "Apagado"); ShowLight(null); return;
            }

            foreach (var b in turns) b.IsChecked = (string)b.Tag == i.Turn.ToString();

            size.ItemsSource = i.Modes.GroupBy(m => m.Width * 100000L + m.Height).Select(g => g.First())
                .Select(m => new Choice { Text = Name(m, i.Turn), Note = m.SameSize(i.Best) ? Lang.T("native", "nativa") : "", Value = m }).ToList();
            size.SelectedItem = size.Items.Cast<Choice>().FirstOrDefault(c => i.Current.SameSize((ScreenMode)c.Value));
            window.Find<TextBlock>("SizeTip").Text = i.Best == null || i.Current.SameSize(i.Best)
                ? Lang.T("This display's native resolution: the sharpest.", "Es la propia de esta pantalla: la más nítida.") : Lang.T("The sharpest on this display is ", "La más nítida en esta pantalla es ") + Name(i.Best, i.Turn) + ".";

            rates.Children.Clear();
            foreach (var m in i.Modes.Where(m => m.SameSize(i.Current)).OrderByDescending(m => m.Hz))
            {
                var mode = m;
                var b = new RadioButton { Style = (Style)window.Root.FindResource("Chip"), GroupName = "hz", Content = m.Hz.ToString(), IsChecked = m.Hz == i.Current.Hz };
                System.Windows.Automation.AutomationProperties.SetName(b, m.Hz + " Hz");
                b.Click += delegate { SetHz(mode); };
                rates.Children.Add(b);
            }

            bool scales = i.Scales.Count > 1;
            zoom.ItemsSource = i.Scales.Select(s => new Choice { Text = s + " %", Note = s == i.BestScale ? Lang.T("recommended", "recomendado") : "", Value = s }).ToList();
            zoom.SelectedItem = zoom.Items.Cast<Choice>().FirstOrDefault(c => (int)c.Value == i.Scale);
            Seen("Zoom", scales); Seen("NoZoom", !scales);

            hdr.IsChecked = i.Hdr; hdr.Content = i.Hdr ? Lang.T("On", "Encendido") : Lang.T("Off", "Apagado");
            Seen("Hdr", i.CanHdr); Seen("NoHdr", !i.CanHdr);

            int level; ShowLight(levels.TryGetValue(d.Id, out level) ? level : (int?)null);
        }

        /// Sin valor: todavía se está leyendo.
        void ShowLight(int? level)
        {
            bool can = level == null || level >= 0, was = filling; filling = true;
            Seen("LightBox", can); Seen("NoLight", !can);
            window.Find<DockPanel>("LightBox").IsEnabled = level != null; window.Find<DockPanel>("LightBox").Opacity = level == null ? .4 : 1;
            window.Find<TextBlock>("LightText").Text = level == null ? "" : level.ToString();
            if (level >= 0) light.Value = level.Value;
            filling = was;
        }

        static string About(DisplayInfo d, ScreenInfo i)
        {
            if (i == null) return Lang.T("Windows doesn't allow changing it from here", "Windows no deja cambiarla desde aquí");
            var parts = new List<string>();
            if (i.Inches > 0) parts.Add(i.Inches.ToString("0.#", Lang.Numbers) + Lang.T("-inch", " pulgadas"));
            if (i.Connection != "") parts.Add(i.Connection);
            return parts.Count > 0 ? string.Join(", ", parts) : d.Name == Lang.Display(d.Number) ? Lang.T("Unnamed monitor", "Monitor sin nombre") : Lang.Display(d.Number);
        }

        static string Name(ScreenMode m, int turn) { var s = SizeOf(m, turn); return s.Width + " × " + s.Height; }
        static System.Drawing.Size SizeOf(ScreenMode m, int turn)
        {
            return turn % 180 == 0 ? new System.Drawing.Size(m.Width, m.Height) : new System.Drawing.Size(m.Height, m.Width);
        }
        void Seen(string name, bool on) { MainWindow.Seen(window.Find<UIElement>(name), on); }

        // ---------- Cambiar ----------

        Dictionary<string, Rectangle> Where() { return map.Displays.ToDictionary(d => d.Id, d => d.Bounds); }

        void Turn(int degrees)
        {
            var i = info; if (i == null || i.Turn == degrees) return;
            var where = Layout.Resize(Where(), i.Id, SizeOf(i.Current, degrees));
            Change(i.Id, true, () => Put(where, i.Id, null, degrees));
        }

        /// Al cambiar la resolución conserva los Hz si se puede; si no, los más altos.
        void SetSize(ScreenMode s)
        {
            var i = info; if (i == null || i.Current.SameSize(s)) return;
            var all = i.Modes.Where(m => m.SameSize(s)).OrderByDescending(m => m.Hz).ToList();
            var mode = all.FirstOrDefault(m => m.Hz == i.Current.Hz) ?? all[0];
            var where = Layout.Resize(Where(), i.Id, SizeOf(mode, i.Turn));
            Change(i.Id, true, () => Put(where, i.Id, mode, i.Turn));
        }

        void SetHz(ScreenMode mode)
        {
            var i = info; if (i == null || i.Current.Hz == mode.Hz) return;
            var where = Where(); Change(i.Id, true, () => Put(where, i.Id, mode, i.Turn));
        }

        void SetZoom(int percent)
        {
            var i = info; if (i != null && i.Scale != percent) Change(i.Id, false, () => ScreenEngine.Now.SetScale(i.Id, percent));
        }

        /// Cambia de sitio las pantallas; la que quede en (0, 0) es la principal.
        void Move(Dictionary<string, Rectangle> where) { Change(map.SelectedId, false, () => Put(where, null, null, 0) ?? ScreenEngine.Now.Save()); }

        void TurnOff()
        {
            if (map.Displays.Count < 2) return;
            var where = Layout.Without(Where(), map.SelectedId);
            string main = where.FirstOrDefault(w => w.Value.Location.IsEmpty).Key; // ahí se pregunta si se ve bien
            Change(main, true, () => Put(where, null, null, 0));
        }

        internal void Extend()
        {
            Change(map.SelectedId, false, () => ScreenEngine.Now.SetTopology(Topology.Extend, null) ?? ScreenEngine.Now.Save());
        }

        /// Un botón por cada pantalla apagada, debajo del dibujo.
        internal void ShowOff(List<DisplayInfo> off)
        {
            var row = window.Find<WrapPanel>("OffRow").Children; var all = window.Find<Button>("AllOn");
            row.RemoveRange(1, row.Count - 2); // quedan la palabra "Encender" y el botón de todas
            foreach (var d in off)
            {
                string id = d.Id, name = d.Name == "" ? Lang.T("Unnamed monitor", "Monitor sin nombre") : d.Name;
                var b = new Button { Style = (Style)window.Root.FindResource("Power"), Content = name, ToolTip = Lang.T("Turn on ", "Encender ") + name };
                System.Windows.Automation.AutomationProperties.SetName(b, (string)b.ToolTip);
                b.Click += delegate { Change(map.SelectedId, false, () => ScreenEngine.Now.TurnOn(id) ?? ScreenEngine.Now.Save()); };
                row.Insert(row.Count - 1, b);
            }
            MainWindow.Seen(all, off.Count > 1);
        }

        void SetMode(Topology t)
        {
            string id = map.SelectedId;
            if (ScreenEngine.Now.Topology != t) Change(id, true, () => ScreenEngine.Now.SetTopology(t, id));
        }

        /// Pide a Windows todas las pantallas de una vez; las demás conservan su giro y su resolución.
        static string Put(Dictionary<string, Rectangle> where, string id, ScreenMode mode, int turn)
        {
            var all = new List<ScreenPlan>();
            foreach (var w in where)
            {
                bool it = w.Key == id; int degrees = turn;
                if (!it)
                {
                    var other = ScreenEngine.Now.Read(w.Key);
                    if (other == null) return Lang.T("One of your displays was disconnected. Try again.", "Una de tus pantallas se desconectó. Vuelve a intentarlo.");
                    degrees = other.Turn;
                }
                all.Add(new ScreenPlan { Id = w.Key, At = w.Value.Location, Turn = degrees, Mode = it ? mode : null });
            }
            return ScreenEngine.Now.Apply(all);
        }

        /// Hace un cambio en otro hilo. Con `ask` podría dejar una pantalla en negro: se prueba
        /// con cuenta regresiva (Trial.cs) y solo se guarda si la persona dice que se ve bien.
        async void Change(string id, bool ask, Func<string> change)
        {
            if (Busy) return;
            SetBusy(true); string problem; bool undone = false;
            try
            {
                if (ask)
                {
                    var d = map.Displays.FirstOrDefault(x => x.Id == id);
                    if (d != null && map.Displays.Count > 1) window.Toast(Lang.T("Answer on ", "Responde en ") + d.Name + (map.Displays.Count(x => x.Name == d.Name) > 1 ? Lang.T(" (display ", " (pantalla ") + d.Number + ")" : "") + Lang.T(". If you can't see anything, wait: it comes back by itself.", ". Si no ves nada, espera: vuelve sola."), true);
                    var r = await Trial.Run(window, window.Colors, id, change); problem = r.Problem; undone = !r.Kept;
                    window.HideToast();
                }
                else problem = await Task.Run(change);
            }
            catch (Exception e) { problem = Lang.T("Something went wrong: ", "Algo falló: ") + e.Message; }
            SetBusy(false); window.RefreshDisplays();
            if (problem != null) window.Toast(problem, true);
            else if (undone) window.Toast(Lang.T("Everything is back to how it was.", "Todo volvió a como estaba."), false);
        }

        void SetBusy(bool on)
        {
            Busy = on;
            var settings = window.Find<ScrollViewer>("Settings");
            settings.IsEnabled = window.Find<Grid>("Top").IsEnabled = window.Find<StackPanel>("Views").IsEnabled = window.Find<Border>("Langs").IsEnabled = !on;
            Motion.To(settings, UIElement.OpacityProperty, on ? .4 : 1, 200);
        }

        /// Mover la barra pide muchos cambios seguidos: solo se envía el último.
        async void SetLight(int level)
        {
            if (info == null) return;
            window.Find<TextBlock>("LightText").Text = level.ToString();
            lightId = info.Id; lightLevel = level; if (sending != null) return;
            string failed = null;
            while (lightId != null)
            {
                string id = sending = lightId; int now = lightLevel; lightId = null;
                string problem = await Task.Run(() => ScreenEngine.Now.SetBrightness(id, now));
                if (problem == null) levels[id] = now; else window.Toast(problem, true);
                failed = problem == null ? null : id;
            }
            sending = null;
            if (info == null || failed != info.Id && levels.ContainsKey(info.Id)) return;
            int was; ShowLight(levels.TryGetValue(info.Id, out was) ? was : (int?)null); ReadLight(info.Id); // no se pudo: la barra vuelve al valor de verdad
        }
    }
}
