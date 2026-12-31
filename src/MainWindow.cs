using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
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
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ScreenManagement
{
    /// Lo que hace cada parte de la ventana. El diseño (textos, tamaños, estilos) está en ui.xaml.
    public class MainWindow : Window
    {
        internal enum Stage { Idle, Opening, Playing }
        internal static bool Testing; // fuera de la pantalla, sin atajo global y sin guardar el tamaño

        readonly Config config = Settings();
        readonly FrameworkElement root;
        readonly ScreenMap map = new ScreenMap();
        readonly ListBox games;
        readonly TextBox search;
        readonly Button play, stop, which;
        readonly CheckBox only;
        readonly TextBlock title, meta;
        readonly ScreensPage page;

        List<Game> found = new List<Game>();
        List<Tile> tiles = new List<Tile>();
        readonly Dictionary<string, Art> arts = new Dictionary<string, Art>();
        readonly List<string> artOrder = new List<string>();
        Palette palette = Palette.Default;
        Session session; Stage stage;
        string shownGame, shownArt;
        bool scanned, filling, covers, hotkey, extend;
        bool screens; // la vista: false es Jugar, true es Pantallas
        int connected, off;
        Dictionary<string, BitmapSource> wallpapers = new Dictionary<string, BitmapSource>();
        IntPtr hwnd;
        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };

        public MainWindow()
        {
            Lang.Fill(Resources); Paint(palette);
            Resources["TileW"] = 120.0; Resources["TileH"] = 180.0;
            using (var s = Resource("ui.xaml")) root = (FrameworkElement)XamlReader.Load(s);
            Content = root;
            games = Find<ListBox>("Games"); search = Find<TextBox>("Search"); only = Find<CheckBox>("Only");
            play = Find<Button>("Play"); stop = Find<Button>("Stop"); which = Find<Button>("Which");
            title = Find<TextBlock>("GameTitle"); meta = Find<TextBlock>("Meta");
            map.ScreenStyle = (Style)root.FindResource("Screen"); Find<Grid>("MapHost").Children.Add(map);
            page = new ScreensPage(this, map);

            Title = "Screen Management"; SetResourceReference(BackgroundProperty, "Bg");
            using (var s = Resource("icono.ico"))
            {
                var frames = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
                Icon = frames[0];
                Find<Image>("Logo").Source = frames.OrderBy(f => f.PixelWidth).FirstOrDefault(f => f.PixelWidth >= 48) ?? frames[0];
            }
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            var area = SystemParameters.WorkArea;
            MinWidth = Math.Min(880, area.Width); MinHeight = Math.Min(600, area.Height);
            Width = Math.Min(config.Width > 0 ? config.Width : 1200, area.Width * .96);
            Height = Math.Min(config.Height > 0 ? config.Height : 760, area.Height * .96);
            if (Testing) { Left = -8000; Top = 0; ShowActivated = false; ShowInTaskbar = false; }
            else { WindowStartupLocation = WindowStartupLocation.CenterScreen; if (config.Maximized) WindowState = WindowState.Maximized; }

            Wire();
            Loaded += delegate
            {
                string problem = null;
                try
                {
                    if (!Trial.RestorePending()) problem = Lang.T("The app closed while you were trying a change and I couldn't undo it. Check it in Settings > System > Display.", "La app se cerró mientras probabas un cambio y no pude deshacerlo. Revísalo en Configuración > Pantalla.");
                    if (!Session.RestorePending()) problem = Lang.T("The last game left your main display changed and I couldn't restore it. Change it in Settings > System > Display.", "La última partida dejó cambiada la pantalla principal y no pude devolverla. Cámbiala en Configuración > Pantalla.");
                }
                catch (Exception e) { problem = e.Message; }
                if (config.Dimmed.Count > 0) problem = problem ?? Taskbar.Sync(true); // por si el .exe cambió de carpeta o de versión
                if (problem != null) Toast(problem, true);
                RefreshDisplays(); UpdatePlay(); SmoothScroll(); LoadLibrary();
            };
        }

        static Config Settings() { var c = Config.Load(); Lang.Use(c.Language); return c; }

        /// Cambia el idioma sin cerrar nada: los textos fijos salen de los recursos y los demás se vuelven a escribir.
        internal async void Speak(string code)
        {
            if (stage != Stage.Idle || page.Busy || Lang.Spanish == (code == "es")) return;
            var wave = Motion.On && IsVisible && WindowState != WindowState.Minimized ? new Wave((Grid)root) : null;
            config.Language = code; Lang.Use(code); Lang.Fill(Resources); Save(); HideToast();
            HintSearch(); RefreshDisplays(); if (scanned) Filter(Current == null ? null : Current.Game.Id); else ShowGame();
            if (wave == null) return;
            if (screens) await Task.WhenAny(page.Reading, Task.Delay(600)); // los ajustes se escriben al terminar de leer la pantalla
            var from = Find<Border>("Langs"); wave.Go(from.TranslatePoint(new Point(from.ActualWidth / 2, from.ActualHeight / 2), root));
        }

        void HintSearch() { search.Tag = tiles.Count > 1 ? Lang.T("Search " + tiles.Count + " games", "Buscar en " + tiles.Count + " juegos") : Lang.T("Search games", "Buscar juego"); }

        static Stream Resource(string name) { return typeof(MainWindow).Assembly.GetManifestResourceStream(name); }

        internal T Find<T>(string name) where T : class { return (T)root.FindName(name); }
        internal FrameworkElement Root { get { return root; } }
        internal ScreenMap Map { get { return map; } }
        internal ScreensPage Page { get { return page; } }
        internal Tile Current { get { return games.SelectedItem as Tile; } }
        internal List<Tile> Tiles { get { return tiles; } }
        internal bool OnScreens { get { return screens; } }
        internal Palette Colors { get { return palette; } }
        internal bool Ready { get { return scanned && covers && (Current == null || shownArt == Current.Game.Id); } }

        void Ui(Action a) { Dispatcher.BeginInvoke(a); }
        internal static void Seen(UIElement e, bool on) { e.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        void Wire()
        {
            Find<Button>("Min").Click += delegate { WindowState = WindowState.Minimized; };
            Find<Button>("Max").Click += delegate { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            Find<Button>("Close").Click += delegate { Close(); };
            play.Click += delegate { Play(); };
            stop.Click += delegate { if (session != null) { stop.IsEnabled = false; session.Stop(); } };
            only.Click += delegate { SavePrefs(); };
            Find<Button>("Remove").Click += delegate { RemoveGame(); };
            Find<RadioButton>("ViewPlay").Checked += delegate { SetView(false); };
            Find<RadioButton>("ViewScreens").Checked += delegate { SetView(true); };
            var en = Find<RadioButton>("LangEn"); var es = Find<RadioButton>("LangEs"); (Lang.Spanish ? es : en).IsChecked = true;
            en.Checked += delegate { Speak("en"); }; es.Checked += delegate { Speak("es"); };
            new Glider(Find<StackPanel>("LangsRow"), Find<Border>("LangsMark"), 0); new Glider(Find<StackPanel>("Views"), Find<Border>("ViewsMark"), 13);
            new Glider(Find<StackPanel>("ModesRow"), Find<Border>("ModesMark"), 0); new Glider(Find<StackPanel>("OrderRow"), Find<Border>("OrderMark"), 0);
            map.Picked += Pick; map.Launch += Play;
            which.Click += delegate { if (extend && !screens) page.Extend(); else foreach (var d in map.Displays) new NumberOverlay(d, palette).Show(); };

            search.TextChanged += delegate
            {
                Find<Button>("Clear").Visibility = search.Text == "" ? Visibility.Collapsed : Visibility.Visible;
                Filter(search.Text == "" && Current != null ? Current.Game.Id : null);
            };
            Find<Button>("Clear").Click += delegate { search.Text = ""; search.Focus(); };
            var byName = Find<RadioButton>("ByName"); var recent = Find<RadioButton>("Recent");
            byName.IsChecked = config.ByName; recent.IsChecked = !config.ByName;
            byName.Checked += delegate { Sort(true); }; recent.Checked += delegate { Sort(false); };
            Find<Button>("Add").Click += delegate { Browse(); };
            Find<Button>("EmptyButton").Click += delegate { if (tiles.Count == 0) Browse(); else { search.Text = ""; search.Focus(); } };

            games.SelectionChanged += delegate { if (!filling) ShowGame(); };
            games.SizeChanged += delegate { SizeTiles(); };
            Find<Grid>("Side").SizeChanged += delegate { FitTitle(); };
            Find<Grid>("SettingsBody").SizeChanged += delegate { FitRows(); };
            root.SizeChanged += delegate { if (screens) FitRows(); };
            games.MouseDoubleClick += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && ItemsControl.ContainerFromElement(games, e.OriginalSource as DependencyObject) != null) Play();
            };

            toastTimer.Tick += delegate { HideToast(); };
            Find<Button>("ToastClose").Click += delegate { HideToast(); };

            var drop = Find<Grid>("Drop"); AllowDrop = true;
            PreviewDragEnter += (s, e) => { if (session == null && !page.Busy && e.Data.GetDataPresent(DataFormats.FileDrop)) drop.Visibility = Visibility.Visible; };
            drop.DragOver += (s, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
            drop.DragLeave += delegate { drop.Visibility = Visibility.Collapsed; };
            drop.Drop += (s, e) =>
            {
                drop.Visibility = Visibility.Collapsed; e.Handled = true;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) foreach (string f in files) AddFile(f);
            };
            SystemEvents.DisplaySettingsChanged += DisplaysChanged;
        }

        // ---------- Las dos vistas ----------

        /// Jugar y Pantallas comparten el dibujo de arriba; cambia lo que hay alrededor.
        internal void SetView(bool on)
        {
            var tab = Find<RadioButton>(on ? "ViewScreens" : "ViewPlay");
            if (tab.IsChecked != true) { tab.IsChecked = true; return; } // vuelve aquí por Checked
            if (screens == on) return;
            screens = on; HideToast(); map.Arranging = on;
            UIElement library = Find<Grid>("Library"), settings = Find<ScrollViewer>("Settings");
            Seen(library, !on); Seen(settings, on);
            if (Motion.On)
            {
                // Entra desde el lado de su pestaña.
                var come = on ? settings : library; var side = new TranslateTransform(on ? 32 : -32, 0); come.RenderTransform = side;
                come.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { FillBehavior = FillBehavior.Stop });
                Motion.To(side, TranslateTransform.XProperty, 0, 380);
            }
            FitRows(); UpdateTop(); FillHints(); UpdatePlay();
            if (on) { map.SetArt(null); page.Show(); PaintScreen(); } else { shownGame = null; ShowGame(); }
        }

        /// En Pantallas, los ajustes ocupan lo justo y el dibujo se queda con el resto.
        double fitWidth, fitNeed; // el alto mayor que han pedido los ajustes con este ancho: así el dibujo no salta de una pantalla a otra

        void FitRows()
        {
            var rows = ((Grid)root).RowDefinitions; var body = Find<Grid>("SettingsBody");
            double need = body.ActualHeight + body.Margin.Top + body.Margin.Bottom, room = Math.Max(120, root.ActualHeight - 80 - 210);
            if (!screens || fitWidth != root.ActualWidth) { fitWidth = root.ActualWidth; fitNeed = 0; }
            need = fitNeed = Math.Max(fitNeed, need);
            rows[1].MaxHeight = screens ? double.PositiveInfinity : 540;
            rows[2].Height = new GridLength(screens ? 0 : 62);
            rows[3].Height = screens ? new GridLength(Math.Min(need, room)) : new GridLength(11, GridUnitType.Star);
        }

        /// El texto grande de la izquierda: el juego, o la pantalla que se está ajustando.
        internal void Heading(string name, string about)
        {
            bool other = title.Text != name;
            title.Text = name; meta.Text = about; FitTitle();
            if (other) SlideHeading();
        }

        void SlideHeading()
        {
            if (!Motion.On) return;
            var h = Find<StackPanel>("Heading");
            h.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            Motion.Set(h.RenderTransform, TranslateTransform.XProperty, -10); Motion.To(h.RenderTransform, TranslateTransform.XProperty, 0, 380);
        }

        /// En Pantallas, los colores salen del fondo de escritorio de la elegida.
        void PaintScreen()
        {
            BitmapSource w; string id = map.SelectedId;
            Paint(id != null && wallpapers.TryGetValue(id, out w) ? Palette.From(w) : Palette.Default);
        }

        /// La línea encima del dibujo.
        void UpdateTop()
        {
            int n = map.Displays.Count; bool busy = stage != Stage.Idle, modes = screens && connected > 1;
            var ask = Find<TextBlock>("Ask");
            ask.Text = screens ? Lang.T("Only one display is connected", "Solo veo una pantalla conectada") : n > 1 ? Lang.T("Click the display you want to play on", "Haz clic en la pantalla donde quieres jugar")
                : extend ? Lang.T("Another display is connected but not in use", "Hay otra pantalla conectada sin usar") : Lang.T("Only one display found. Connect another to choose where to play", "Solo veo una pantalla. Conecta otra para elegir dónde jugar");
            Seen(ask, !modes && !busy); Seen(Find<Border>("Modes"), modes);
            Seen(Find<WrapPanel>("OffRow"), modes && off > 0);
            which.Content = extend && !screens ? Lang.T("Extend displays", "Extender pantallas") : Lang.T("Which is which?", "¿Cuál es cuál?");
            Seen(which, !busy && (n > 1 || (extend && !screens)));
        }

        // ---------- Biblioteca ----------

        async void LoadLibrary()
        {
            found = await Task.Run(() => Library.Scan());
            scanned = true; BuildTiles(null);
            if (IsActive) FocusGame();
        }

        void BuildTiles(string select)
        {
            var keep = new Dictionary<string, Tile>();
            foreach (var t in tiles) keep[t.Game.Id] = t;
            if (select == null && Current != null) select = Current.Game.Id;
            var all = new List<Tile>();
            foreach (var g in found.Concat(config.Manual))
            {
                Tile t; if (!keep.TryGetValue(g.Id, out t)) t = new Tile(g);
                GamePrefs p; config.Prefs.TryGetValue(g.Id, out p);
                t.LastPlayed = Math.Max(g.LastPlayed, p == null ? 0 : p.LastPlayed);
                all.Add(t);
            }
            var names = StringComparer.CurrentCultureIgnoreCase;
            tiles = (config.ByName ? all.OrderBy(t => t.Name, names) : all.OrderByDescending(t => t.LastPlayed).ThenBy(t => t.Name, names)).ToList();
            HintSearch();
            filling = true; games.ItemsSource = tiles; filling = false;
            Filter(select); LoadCovers();
        }

        void Filter(string select)
        {
            string q = Tile.Normalize(search.Text);
            foreach (var t in tiles) t.Shown = t.Key.Contains(q);
            var visible = tiles.Where(t => t.Shown).ToList();
            var pick = visible.FirstOrDefault(t => t.Game.Id == select)
                ?? (q == "" ? null : visible.FirstOrDefault(t => t.Key.StartsWith(q, StringComparison.Ordinal))) ?? visible.FirstOrDefault();
            filling = true; games.SelectedItem = pick; filling = false;
            if (pick != null) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => games.ScrollIntoView(pick)));

            bool none = scanned && visible.Count == 0;
            Find<StackPanel>("Empty").Visibility = none ? Visibility.Visible : Visibility.Collapsed;
            if (none)
            {
                bool nothing = tiles.Count == 0;
                Find<TextBlock>("EmptyTitle").Text = nothing ? Lang.T("No Steam or Epic games found", "No encontré juegos de Steam ni de Epic") : Lang.T("No game is called \u201C", "Ningún juego se llama \u201C") + search.Text.Trim() + "\u201D";
                Find<TextBlock>("EmptyText").Text = nothing ? Lang.T("Drag a game's .exe or its shortcut here, or browse for it on your PC.", "Arrastra aquí el .exe de un juego o su acceso directo, o búscalo en tu PC.") : Lang.T("Try another part of the name, or add it if it isn't from Steam or Epic.", "Prueba con otra parte del nombre, o agrégalo si no es de Steam ni de Epic.");
                Find<Button>("EmptyButton").Content = nothing ? Lang.T("Add game", "Agregar juego") : Lang.T("Clear search", "Borrar búsqueda");
            }
            ShowGame();
        }

        void LoadCovers()
        {
            var todo = tiles.Where(t => !t.Loaded).ToList();
            covers = todo.Count == 0; if (covers) return;
            int width = (int)Math.Ceiling(170 * VisualTreeHelper.GetDpi(this).DpiScaleX), next = -1;
            int left = Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2));
            for (int i = left; i > 0; i--)
                Task.Run(() =>
                {
                    int n; while ((n = Interlocked.Increment(ref next)) < todo.Count) todo[n].Load(width);
                    if (Interlocked.Decrement(ref left) == 0) Ui(delegate { covers = true; });
                });
        }

        void Sort(bool byName)
        {
            if (config.ByName == byName) return;
            config.ByName = byName; Save(); BuildTiles(null);
        }

        void SizeTiles()
        {
            double room = games.ActualWidth - 66; if (room < 200) return; // márgenes de la cuadrícula
            double least = Math.Max(112, room / 12.5);
            int columns = Math.Max(3, (int)(room / (least + 14)));
            double w = Math.Floor(room / columns - 14);
            Find<DockPanel>("Tools").Margin = new Thickness(40, 16, 40 + room - columns * (w + 14), 6); // termina donde la última portada
            Resources["TileW"] = w; Resources["TileH"] = Math.Round(w * 1.5);
        }

        void FocusGame()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                var c = Current == null ? null : games.ItemContainerGenerator.ContainerFromItem(Current) as ListBoxItem;
                if (c != null) c.Focus();
            }));
        }

        /// La rueda mueve la cuadrícula con suavidad en vez de a saltos.
        void SmoothScroll()
        {
            var view = games.Template.FindName("Scroll", games) as ScrollViewer; if (view == null) return;
            double target = 0; bool moving = false; TimeSpan last = TimeSpan.Zero; EventHandler step = null;
            step = (s, e) =>
            {
                var now = ((RenderingEventArgs)e).RenderingTime; double dt = Math.Min(.05, (now - last).TotalSeconds); last = now;
                double gap = target - view.VerticalOffset;
                if (Math.Abs(gap) < 1) { view.ScrollToVerticalOffset(target); CompositionTarget.Rendering -= step; moving = false; }
                else view.ScrollToVerticalOffset(view.VerticalOffset + gap * (1 - Math.Exp(-16 * dt)));
            };
            view.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                target = Math.Max(0, Math.Min(view.ScrollableHeight, (moving ? target : view.VerticalOffset) - e.Delta * 1.1));
                if (!Motion.On) { view.ScrollToVerticalOffset(target); return; }
                if (!moving) { moving = true; last = TimeSpan.Zero; CompositionTarget.Rendering += step; }
            };
        }

        void Browse()
        {
            var d = new OpenFileDialog { Title = Lang.T("Choose the game", "Elige el juego"), Filter = Lang.T("Games and shortcuts|*.exe;*.lnk", "Juegos y accesos directos|*.exe;*.lnk"), DereferenceLinks = false,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
            if (d.ShowDialog(this) == true) AddFile(d.FileName);
        }

        internal void AddFile(string file)
        {
            Game g = null;
            try { g = Library.FromFile(file); } catch (Exception) { }
            if (g == null) { Toast(Lang.T("That isn't a game I can open. Use the .exe or its shortcut.", "Eso no es un juego que pueda abrir. Usa el .exe o su acceso directo."), false); return; }
            SetView(false);
            var old = config.Manual.FirstOrDefault(x => x.Id == g.Id); bool isNew = old == null;
            if (isNew) config.Manual.Add(g);
            else if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { old.Args = g.Args; old.StartIn = g.StartIn; } // pudo cambiar
            Save();
            search.Text = ""; BuildTiles(g.Id);
            Toast(isNew ? g.Name + Lang.T(" is now in your list.", " quedó en tu lista.") : g.Name + Lang.T(" was already in your list.", " ya estaba en tu lista."), false);
        }

        void RemoveGame()
        {
            var t = Current; if (t == null || t.Game.Source != "Manual") return;
            config.Manual.RemoveAll(x => x.Id == t.Game.Id); config.Prefs.Remove(t.Game.Id); Save();
            BuildTiles(null); Toast(Lang.T("Removed ", "Quité ") + t.Name + Lang.T(" from your list. The game is still installed.", " de la lista. El juego sigue instalado."), false);
        }

        // ---------- Juego elegido ----------

        internal void Choose(string gameId) { games.SelectedItem = tiles.FirstOrDefault(t => t.Game.Id == gameId); }

        async void ShowGame()
        {
            if (screens) return;
            var t = Current; string id = t == null ? null : t.Game.Id;
            title.Text = t != null ? t.Name : !scanned ? Lang.T("Looking for your games", "Buscando tus juegos") : tiles.Count == 0 ? Lang.T("Add a game", "Agrega un juego") : Lang.T("Choose a game", "Elige un juego"); FitTitle();
            if (id != shownGame || id == null) { shownGame = id; SlideHeading(); }
            GamePrefs p = null; if (t != null) config.Prefs.TryGetValue(id, out p);
            only.IsChecked = p != null && p.MoveOnly;
            map.Select(DisplayFor(p)); UpdatePlay();

            if (t == null) { shownArt = null; map.SetArt(null); return; }
            Art a;
            if (!arts.TryGetValue(id, out a))
            {
                a = await Task.Run(() => Art.Load(t.Game));
                if (!arts.ContainsKey(id)) { arts[id] = a; artOrder.Add(id); }
                if (artOrder.Count > 16) { arts.Remove(artOrder[0]); artOrder.RemoveAt(0); }
            }
            if (Current != t || screens) return;
            map.SetArt(a); Paint(a.Palette); shownArt = id;
        }

        /// Los botones ocupan un alto fijo y el nombre usa la letra más grande que quepa en lo que sobra.
        void FitTitle()
        {
            double high = Find<Grid>("Side").ActualHeight; if (high == 0) high = 294;
            bool tight = high < 270;
            var note = Find<TextBlock>("Note"); var actions = Find<StackPanel>("Actions");
            play.Height = stop.Height = tight ? 46 : 54; actions.Height = tight ? 107 : 146 + Math.Max(0, high - 294) * .35;
            play.Margin = stop.Margin = new Thickness(0, tight ? 12 : 18, 0, 0);
            only.Margin = note.Margin = new Thickness(1, tight ? 12 : 16, 0, 0);
            Find<Button>("MakePrimary").Height = Find<StackPanel>("IsPrimary").Height = play.Height; Find<StackPanel>("PrimaryBox").Margin = play.Margin;
            const double width = 310; double room = Math.Max(32, high - actions.Height - 34);
            foreach (double size in new[] { 46.0, 40, 34, 28, 24 })
            {
                var f = new FormattedText(title.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(title.FontFamily, title.FontStyle, title.FontWeight, title.FontStretch), size, Brushes.White, 1) { MaxTextWidth = width, LineHeight = size * 1.15 };
                title.FontSize = size; title.LineHeight = size * 1.15; title.MaxHeight = room;
                if (f.MinWidth <= width && f.Height <= room) break;
            }
        }

        static string About(Tile t)
        {
            if (t == null) return "";
            string from = t.Game.Source == "Manual" ? Lang.T("Added by you", "Agregado por ti") : t.Game.Source == "Epic" ? "Epic Games" : t.Game.Source;
            if (t.LastPlayed <= 0) return from;
            var when = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t.LastPlayed).ToLocalTime();
            int days = (DateTime.Today - when.Date).Days;
            string ago = days <= 0 ? Lang.T("today", "hoy") : days == 1 ? Lang.T("yesterday", "ayer") : days < 7 ? Ago(days, "day", "día", "días")
                : days < 31 ? Ago(days / 7, "week", "semana", "semanas") : days < 365 ? Ago(days / 30, "month", "mes", "meses") : Ago(days / 365, "year", "año", "años");
            return from + Lang.T(", played ", ", jugado ") + ago;
        }

        static string Ago(int n, string english, string one, string many)
        {
            return n > 1 ? Lang.T(n + " " + english + "s ago", "hace " + n + " " + many) : Lang.T("a " + english + " ago", "hace un" + (one == "semana" ? "a " : " ") + one);
        }

        void Paint(Palette p)
        {
            palette = p;
            for (int i = 0; i < Palette.Keys.Length; i++)
            {
                // WPF congela los colores que comparten las plantillas, salvo que ya estén
                // animados: por eso también el primer color entra con una animación.
                var b = Resources[Palette.Keys[i]] as SolidColorBrush; bool first = b == null;
                var c = glass ? Frosted(p, i) : p.Colors[i];
                if (first) b = new SolidColorBrush(c);
                b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, TimeSpan.FromMilliseconds(first || !Motion.On ? 0 : 500)));
                if (first) Resources[Palette.Keys[i]] = b;
            }
            TintBorder();
        }

        /// Sobre el vidrio, el fondo solo lo tiñe y las superficies son luz encima. Lo que flota sigue opaco.
        static Color Frosted(Palette p, int i)
        {
            var c = p.Colors[i == 1 || i == 3 ? 5 : i]; c.A = (byte)(i == 0 ? 140 : i == 1 ? 24 : i == 3 ? 52 : 255); return c;
        }

        bool glass;
        /// El vidrio esmerilado de Windows 11, que deja ver lo de atrás difuminado. Donde no exista, el fondo sigue liso.
        internal void Frost()
        {
            glass = true; Background = Brushes.Transparent; Paint(palette);
            // Desde abajo y no por los cuatro lados: así Windows no dibuja sus botones detrás de los nuestros.
            WindowChrome.GetWindowChrome(this).GlassFrameThickness = new Thickness(0, 0, 0, 9999);
        }

        void TintBorder() // el borde de la ventana, en Windows 11
        {
            var c = palette.Colors[3]; int rgb = c.R | c.G << 8 | c.B << 16;
            if (hwnd != IntPtr.Zero) DwmSetWindowAttribute(hwnd, 34, ref rgb, 4);
        }

        // ---------- Pantallas ----------

        string DisplayFor(GamePrefs p)
        {
            var ds = map.Displays;
            var d = (p != null ? ds.FirstOrDefault(x => x.Id == p.Display) : null)
                ?? ds.FirstOrDefault(x => x.Id == config.LastDisplay)
                ?? ds.FirstOrDefault(x => !x.Internal && !x.Primary) ?? ds.FirstOrDefault(x => !x.Primary) ?? ds.FirstOrDefault();
            return d == null ? null : d.Id;
        }

        internal void Pick(string displayId)
        {
            if (stage != Stage.Idle || page.Busy) return;
            map.Select(displayId);
            if (screens) { page.Show(); PaintScreen(); } else { SavePrefs(); UpdatePlay(); }
        }

        internal void RefreshDisplays()
        {
            var list = Displays.GetAll(); map.SetDisplays(list);
            connected = ScreenEngine.Now.Connected;
            var dark = ScreenEngine.Now.Off; off = dark.Count; page.ShowOff(dark);
            extend = list.Count == 1 && Displays.CanExtend();
            if (screens && list.Count > 0)
            {
                if (map.Selected == null) map.Select((list.FirstOrDefault(d => d.Primary) ?? list[0]).Id);
                page.Show();
            }
            UpdateTop(); FillHints();
            Task.Run(() =>
            {
                var w = Wallpaper.Load(list);
                Ui(delegate { if (map.Displays != list) return; wallpapers = w; map.SetWallpapers(w); if (screens) PaintScreen(); });
            });
        }

        void DisplaysChanged(object s, EventArgs e)
        {
            Ui(delegate { RefreshDisplays(); if (stage == Stage.Idle && !screens) ShowGame(); else UpdatePlay(); });
        }

        void SavePrefs()
        {
            if (map.SelectedId == null) return;
            config.LastDisplay = map.SelectedId;
            if (Current != null) { var p = PrefsOf(Current); p.Display = map.SelectedId; p.MoveOnly = only.IsChecked == true; }
            Save();
        }

        GamePrefs PrefsOf(Tile t)
        {
            GamePrefs p; if (!config.Prefs.TryGetValue(t.Game.Id, out p)) config.Prefs[t.Game.Id] = p = new GamePrefs();
            return p;
        }

        internal bool Dims(string id) { return config.Dimmed.Contains(Taskbar.Model(id)); }
        /// Atenúa o no la barra de tareas de una pantalla (Taskbar.cs).
        internal void Dim(string id, bool on)
        {
            string model = Taskbar.Model(id); config.Dimmed.Remove(model); if (on) config.Dimmed.Add(model);
            Save(); string problem = Taskbar.Sync(config.Dimmed.Count > 0); if (problem != null) Toast(problem, true);
        }

        void Save()
        {
            try { config.Save(); } catch (Exception e) { Toast(Lang.T("Couldn't save your settings: ", "No pude guardar tus ajustes: ") + e.Message, true); }
        }

        // ---------- Jugar ----------

        internal void Show(Stage s) { stage = s; UpdatePlay(); UpdateTop(); FillHints(); }

        void UpdatePlay()
        {
            var t = Current; var d = map.Selected; bool busy = stage != Stage.Idle, idle = !busy && !screens;
            string where = d == null ? "" : d.Internal ? Lang.T("the laptop", "el laptop") : d.Name == Lang.Display(d.Number) ? Lang.T("display ", "la pantalla ") + d.Number : d.Name;
            Find<TextBlock>("PlayText").Text = d == null ? Lang.T("Play", "Jugar") : Lang.T("Play on ", "Jugar en ") + where;
            play.IsEnabled = t != null && d != null;
            Seen(play, idle); Seen(only, idle); Seen(stop, busy); Seen(Find<TextBlock>("Note"), busy && only.IsChecked != true);
            stop.Content = stage == Stage.Playing ? Lang.T("Finish", "Terminar") : Lang.T("Cancel", "Cancelar"); stop.IsEnabled = true;
            Seen(Find<Button>("Remove"), idle && t != null && t.Game.Source == "Manual");
            Seen(Find<StackPanel>("PrimaryBox"), screens);
            Find<StackPanel>("Views").IsEnabled = Find<Border>("Langs").IsEnabled = !busy;
            if (!screens) meta.Text = stage == Stage.Opening ? Lang.T("Opening on ", "Abriendo en ") + where + "\u2026" : stage == Stage.Playing ? Lang.T("Playing on ", "En juego en ") + where : About(t);
            var tools = Find<DockPanel>("Tools");
            tools.IsEnabled = games.IsEnabled = map.IsEnabled = !busy;
            Motion.To(tools, OpacityProperty, busy ? .3 : 1, 250); Motion.To(games, OpacityProperty, busy ? .3 : 1, 250);
            map.SetBusy(stage == Stage.Opening);
        }

        void Play()
        {
            var t = Current; if (session != null || screens || t == null || map.Selected == null) return;
            SavePrefs(); HideToast();
            var s = session = new Session(t.Game, map.SelectedId, only.IsChecked == true);
            s.Notice += x => Ui(delegate { Toast(x, true); });
            s.Shown += game => Ui(delegate
            {
                PrefsOf(t).LastPlayed = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; Save();
                if (session != s) return;
                Show(Stage.Playing);
                if (IsActive) Win.Focus(game); // si seguimos al frente, el juego pasa adelante
                WindowState = WindowState.Minimized;
            });
            s.Finished += (text, problem) => Ui(delegate
            {
                session = null; stage = Stage.Idle; RefreshDisplays(); BuildTiles(null);
                if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
                Toast(text, problem); FocusGame();
            });
            Show(Stage.Opening); s.Start();
        }

        // ---------- Avisos y atajos ----------

        internal void Toast(string text, bool sticky)
        {
            var box = Find<Grid>("ToastBox"); Find<TextBlock>("ToastText").Text = text; toastTurn++; box.IsHitTestVisible = true;
            toastTimer.Stop(); if (!sticky) toastTimer.Start();
            if (box.Visibility != Visibility.Visible)
            {
                box.Visibility = Visibility.Visible; Motion.Set(box, OpacityProperty, 0); Motion.Set(box.RenderTransform, TranslateTransform.YProperty, 16);
            }
            Motion.To(box, OpacityProperty, 1, 220); Motion.To(box.RenderTransform, TranslateTransform.YProperty, 0, 320);
        }

        int toastTurn;
        internal void HideToast()
        {
            toastTimer.Stop(); var box = Find<Grid>("ToastBox"); int turn = ++toastTurn; if (box.Visibility != Visibility.Visible) return;
            box.IsHitTestVisible = false; Motion.To(box, OpacityProperty, 0, 140); Motion.To(box.RenderTransform, TranslateTransform.YProperty, 10, 140);
            Motion.After(150, delegate { if (turn == toastTurn) box.Visibility = Visibility.Collapsed; }); // salvo que haya llegado otro
        }

        void FillHints()
        {
            var bar = Find<WrapPanel>("Hints"); bar.Children.Clear(); int n = map.Displays.Count;
            if (hotkey) Hint(bar, Lang.T("sends the active window to another display", "pasa la ventana activa a otra pantalla"), "Ctrl", "Alt", "M");
            else if (hwnd != IntPtr.Zero) Hint(bar, Lang.T("Another program already uses Ctrl + Alt + M", "Otro programa ya usa Ctrl + Alt + M"));
            if (stage != Stage.Idle) return;
            if (screens && n > 1) { Hint(bar, Lang.T("Drag a display to arrange it", "Arrastra una pantalla para acomodarla")); Hint(bar, Lang.T("move it", "la mueve de lado"), Lang.T("Shift", "Mayús"), Lang.T("Arrows", "Flechas")); }
            if (!screens) Hint(bar, Lang.T("play", "jugar"), "Enter");
            if (n > 1) Hint(bar, Lang.T("choose display", "elegir pantalla"), "Ctrl", n == 2 ? Lang.T("1 or 2", "1 o 2") : Lang.T("1 to ", "1 a ") + Math.Min(n, 9));
            if (!screens) Hint(bar, Lang.T("Type to search for a game", "Escribe para buscar un juego"));
        }

        static void Hint(Panel bar, string text, params string[] keys)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 40, Margin = new Thickness(0, 0, 30, 0) };
            foreach (string k in keys)
            {
                var cap = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1, 1, 1, 2), Padding = new Thickness(7, 2, 7, 1),
                    Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = k, FontSize = 12 } };
                cap.SetResourceReference(Border.BackgroundProperty, "Hover"); cap.SetResourceReference(Border.BorderBrushProperty, "Line");
                row.Children.Add(cap);
            }
            var label = new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(keys.Length > 0 ? 5 : 0, 0, 0, 0) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Soft"); row.Children.Add(label); bar.Children.Add(row);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (stage != Stage.Idle || page.Busy) return;
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                int n = e.Key >= Key.D1 && e.Key <= Key.D9 ? e.Key - Key.D0 : e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9 ? e.Key - Key.NumPad0 : 0;
                var d = map.Displays.FirstOrDefault(x => x.Number == n);
                if (d != null) { Pick(d.Id); e.Handled = true; }
                if (e.Key == Key.F && !screens) { search.Focus(); search.SelectAll(); e.Handled = true; }
            }
            else if (Keyboard.Modifiers != ModifierKeys.None || screens) return;
            else if (e.Key == Key.Enter && !(Keyboard.FocusedElement is Button)) { Play(); e.Handled = true; }
            else if (e.Key == Key.Escape && search.Text != "") { search.Text = ""; FocusGame(); e.Handled = true; }
            else if (e.Key == Key.Down && search.IsKeyboardFocused) { FocusGame(); e.Handled = true; }
        }

        // Escribir en cualquier parte busca, sin tener que hacer clic en el buscador.
        protected override void OnPreviewTextInput(TextCompositionEventArgs e)
        {
            base.OnPreviewTextInput(e);
            if (stage != Stage.Idle || screens || search.IsKeyboardFocused || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
            search.Focus(); search.Text += e.Text; search.CaretIndex = search.Text.Length; e.Handled = true;
        }

        // ---------- Ventana ----------

        protected override void OnSourceInitialized(EventArgs e)
        {
            // Antes de la base: ella ya dispara Loaded, que necesita saber si hay atajo.
            hwnd = new WindowInteropHelper(this).Handle;
            int on = 1; DwmSetWindowAttribute(hwnd, 20, ref on, 4); TintBorder();
            int acrylic = 3; if (!Testing && !SystemParameters.HighContrast && DwmSetWindowAttribute(hwnd, 38, ref acrylic, 4) == 0) Frost();
            hotkey = Testing || RegisterHotKey(hwnd, 1, 0x4000 | 1 | 2, 0x4D);
            base.OnSourceInitialized(e);
            HwndSource.FromHwnd(hwnd).AddHook(Hook); // después de WindowChrome, que si no contesta primero y apaga el vidrio
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            bool max = WindowState == WindowState.Maximized;
            root.Margin = new Thickness(max ? 8 : 0); // maximizada, Windows la saca 8 px por cada lado
            Find<Button>("Max").Content = max ? "\uE923" : "\uE922";
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Al cerrar en plena partida, la pantalla principal vuelve a su sitio.
            if (session != null) { session.Stop(); session.Join(8000); }
            SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
            if (!Testing)
            {
                UnregisterHotKey(hwnd, 1);
                var r = RestoreBounds; if (!r.IsEmpty) { config.Width = r.Width; config.Height = r.Height; }
                config.Maximized = WindowState == WindowState.Maximized;
                try { config.Save(); } catch (Exception) { } // solo es el tamaño de la ventana
            }
            base.OnClosing(e);
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            // Windows cambia el vidrio por un gris liso al perder el foco: se le contesta que la ventana sigue activa.
            if (msg == 0x86 && glass) { handled = true; return DefWindowProc(h, msg, new IntPtr(1), new IntPtr(-1)); }
            if (msg == 0x312) { string s = Win.MoveActiveToNext(); if (s != null) Toast(s, false); handled = true; }
            else if (msg == Program.ShowMessage && msg != 0)
            {
                if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
                Activate();
            }
            return IntPtr.Zero;
        }

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mod, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
