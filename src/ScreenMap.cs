using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Area = System.Drawing.Rectangle;

namespace ScreenManagement
{
    public static class Motion
    {
        static readonly EasingFunctionBase Ease = MakeEase();
        static EasingFunctionBase MakeEase() { var e = new QuinticEase { EasingMode = EasingMode.EaseOut }; e.Freeze(); return e; }

        /// Respeta "Efectos de animación" de Windows.
        public static bool On { get { return SystemParameters.ClientAreaAnimation; } }

        public static void To(IAnimatable e, DependencyProperty p, double to, int ms)
        {
            if (!On || ms == 0) { Set(e, p, to); return; }
            e.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease });
        }
        public static void To(RectangleGeometry g, Rect to, int ms)
        {
            if (On && ms > 0) { g.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease }); return; }
            g.BeginAnimation(RectangleGeometry.RectProperty, null); g.Rect = to;
        }
        public static void Set(IAnimatable e, DependencyProperty p, double v)
        {
            e.BeginAnimation(p, null); ((DependencyObject)e).SetValue(p, v);
        }
        /// Cuando acabe un movimiento de esa duración.
        public static void After(int ms, Action a)
        {
            if (!On || ms == 0) { a(); return; }
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); a(); };
            t.Start();
        }
    }

    /// Las pantallas como están acomodadas en Windows. Para jugar, la elegida muestra el juego y,
    /// al elegir otra, el juego se pasa a ella como una ventana que cruza entre monitores.
    /// Al acomodar, cada una muestra su fondo de escritorio y se arrastra hasta su sitio.
    public class ScreenMap : Grid
    {
        const double Gap = 5, Bezel = 5, Foot = 26, WidestScreen = 640, HaloStrength = .62;
        const int Settle = 420;

        /// Una pantalla del dibujo: el aparato va detrás del juego; el botón, con su nombre, delante.
        class Piece
        {
            public DisplayInfo D; public Rect Box = Rect.Empty; public System.Drawing.Size Real; public BitmapSource Paper; public string Said;
            public readonly Grid Body = new Grid { IsHitTestVisible = false };
            public readonly Border[] Stand = { Round(0), Round(0) };
            public readonly Border Dawn = Round(5), Wall = Round(5), Dim = Round(5);
            public readonly RectangleGeometry Hole = new RectangleGeometry { RadiusX = 5, RadiusY = 5 };
            public RadioButton Button;
        }

        /// La que se está arrastrando, el contorno de donde va a caer y cómo quedarían todas.
        class Pull { public Piece P; public Grid Mark; public Rect To; public Dictionary<string, Area> Result; }

        readonly Canvas light = Layer(), devices = Layer(), film = Layer(), loading = Layer(), front = new Canvas();
        readonly GeometryGroup clip = new GeometryGroup { FillRule = FillRule.Nonzero };
        readonly Dictionary<string, Piece> pieces = new Dictionary<string, Piece>();
        readonly Dictionary<BitmapSource, BitmapSource[]> glows = new Dictionary<BitmapSource, BitmapSource[]>();
        List<DisplayInfo> displays = new List<DisplayInfo>();
        Dictionary<string, Area> places = new Dictionary<string, Area>(); // lo dibujado: al soltar una, se adelanta a Windows
        Dictionary<string, BitmapSource> wallpapers = new Dictionary<string, BitmapSource>();
        Art art; bool busy, arranging, tall; double scale; Point origin; DateTime until;
        Pull pull; string pressed; Point pressedAt;

        public event Action<string> Picked;
        public event Action Launch;
        /// Al soltar una pantalla en otro sitio: cómo quedan todas, con la principal en (0, 0).
        /// Quien lo reciba debe llamar luego a SetDisplays, también si Windows no lo aceptó.
        public event Action<Dictionary<string, Area>> Arranged;
        public Style ScreenStyle;

        public ScreenMap()
        {
            foreach (var c in new[] { light, devices, film, loading, front }) Children.Add(c);
            film.Clip = clip; loading.Clip = clip;
            KeyboardNavigation.SetTabNavigation(front, KeyboardNavigationMode.Once);
            front.PreviewKeyDown += OnArrow;
            // Si la ventana cambia de forma a mitad de un movimiento, el movimiento sigue hacia el sitio nuevo.
            // A mitad de un arrastre espera: al agarrar otra pantalla cambian los ajustes de abajo y, con ellos, este alto.
            SizeChanged += delegate { if (pull != null) return; int left = Left; Place(left > 60 ? left : 0); };
        }

        static Canvas Layer() { return new Canvas { IsHitTestVisible = false }; }
        static Border Round(double r) { return new Border { CornerRadius = new CornerRadius(r) }; }

        public string SelectedId { get; private set; }
        public DisplayInfo Selected { get { return displays.FirstOrDefault(d => d.Id == SelectedId); } }
        public List<DisplayInfo> Displays { get { return displays; } }
        Piece Chosen { get { Piece p; return SelectedId != null && pieces.TryGetValue(SelectedId, out p) ? p : null; } }

        /// Modo acomodar: sin juego, cada pantalla con su fondo, y se arrastran.
        public bool Arranging
        {
            get { return arranging; }
            set
            {
                if (arranging == value) return;
                Cancel(); arranging = value;
                foreach (var p in pieces.Values) { Dim(p, 320); Motion.To(p.Dawn, OpacityProperty, Dawning, 320); }
                Place(Settle); Show(320);
            }
        }

        public void SetDisplays(List<DisplayInfo> list)
        {
            var next = new Dictionary<string, Area>(); foreach (var d in list) next[d.Id] = d.Bounds;
            bool same = Same(next, places), first = pieces.Count == 0, focused = front.IsKeyboardFocusWithin;
            if (!same) Cancel(); // Windows cambió algo a mitad del arrastre
            displays = list; places = next; if (Selected == null) SelectedId = null;
            foreach (var p in pieces.Values.Where(p => !next.ContainsKey(p.D.Id)).ToList()) Remove(p);
            for (int i = 0; i < list.Count; i++)
            {
                Piece p; if (!pieces.TryGetValue(list[i].Id, out p)) pieces[list[i].Id] = p = Make(list[i]);
                p.D = list[i];
                if (front.Children.IndexOf(p.Button) != i) { front.Children.Remove(p.Button); front.Children.Insert(Math.Min(i, front.Children.Count), p.Button); }
            }
            if (!same) Place(first ? 0 : Settle);
            else if (pull == null) foreach (var p in pieces.Values) if (!p.Box.IsEmpty) Caption(p);
            if (focused && !front.IsKeyboardFocusWithin) FocusSelected();
        }

        public void SetWallpapers(Dictionary<string, BitmapSource> w)
        {
            wallpapers = w; glows.Clear(); bool changed = false;
            foreach (var p in pieces.Values) changed |= Paper(p, 250);
            if (changed && arranging) Show(300);
        }

        public void SetArt(Art a) { if (art == a) return; art = a; if (!arranging) Show(280); }

        public void SetBusy(bool on) { if (busy == on) return; busy = on; ShowLoading(); }

        public void Select(string id)
        {
            if (id == SelectedId) return;
            SelectedId = id; var p = Chosen;
            foreach (var x in pieces.Values) { x.Button.IsChecked = x == p; Dim(x, 260); }
            if (arranging || p == null || p.Box.IsEmpty || film.Children.Count == 0) { Show(280); return; }

            const int Travel = 520; var to = Inner(p.Box);
            if (Tall(to) != tall)
            {
                // Entre una pantalla horizontal y una vertical cambia de fondo por el camino.
                tall = Tall(to);
                var f = Film(art, p); Put(f, Where((FrameworkElement)film.Children[film.Children.Count - 1])); Swap(film, f, 1, Travel / 2);
                var h = Halo(art, tall); Put(h, Where((FrameworkElement)light.Children[light.Children.Count - 1])); Swap(light, h, HaloStrength, Travel);
            }
            foreach (FrameworkElement e in film.Children) Slide(e, to, Travel);
            foreach (FrameworkElement e in light.Children) Slide(e, Spill(to), Travel);
        }

        public void FocusSelected() { if (Chosen != null) Chosen.Button.Focus(); }

        // ---------- Las piezas ----------

        Piece Make(DisplayInfo d)
        {
            var p = new Piece { D = d }; string id = d.Id;
            var frame = Round(9); frame.BorderThickness = new Thickness(1); frame.Background = new SolidColorBrush(Color.FromRgb(6, 7, 9));
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            // Sin fondo de escritorio, una luz del color de la app en vez de un gris plano.
            var plain = Round(5); plain.SetResourceReference(Border.BackgroundProperty, "Line");
            p.Dawn.SetResourceReference(Border.BackgroundProperty, "Accent"); p.Dawn.OpacityMask = DawnMask; p.Dawn.Opacity = Dawning;
            RenderOptions.SetBitmapScalingMode(p.Wall, BitmapScalingMode.HighQuality); p.Wall.Opacity = 0;
            p.Dim.Background = Brushes.Black; var shade = Round(5); shade.Background = Scrim;
            var pane = new Grid { Margin = new Thickness(Bezel) };
            foreach (var e in new[] { plain, p.Dawn, p.Wall, p.Dim, shade }) pane.Children.Add(e);
            p.Body.Children.Add(frame); p.Body.Children.Add(pane);
            foreach (var s in p.Stand) { s.IsHitTestVisible = false; s.SetResourceReference(Border.BackgroundProperty, "Line"); devices.Children.Add(s); }
            if (d.Internal) { p.Stand[0].CornerRadius = new CornerRadius(2, 2, 9, 9); p.Stand[1].CornerRadius = new CornerRadius(0, 0, 4, 4); p.Stand[1].SetResourceReference(Border.BackgroundProperty, "Raised"); }
            else p.Stand[1].CornerRadius = new CornerRadius(2.5, 2.5, 1, 1);
            devices.Children.Add(p.Body); clip.Children.Add(p.Hole);

            var b = p.Button = new RadioButton { Style = ScreenStyle, GroupName = "pantallas", IsChecked = id == SelectedId };
            b.Click += delegate { Pick(id); };
            b.MouseDoubleClick += (o, e) => { if (arranging || e.ChangedButton != MouseButton.Left) return; Pick(id); if (Launch != null) Launch(); };
            b.MouseEnter += delegate { Dim(p, 200); };
            b.MouseLeave += delegate { Dim(p, 300); };
            b.PreviewMouseLeftButtonDown += (o, e) => Press(id, e.GetPosition(this));
            b.PreviewMouseMove += (o, e) => { if (e.LeftButton == MouseButtonState.Pressed && Pointer(e.GetPosition(this))) e.Handled = true; };
            b.PreviewMouseLeftButtonUp += (o, e) => { if (Release()) { e.Handled = true; b.ReleaseMouseCapture(); } };
            b.LostMouseCapture += delegate { Cancel(); };
            Paper(p, 0); Dim(p, 0);
            return p;
        }

        void Remove(Piece p)
        {
            pieces.Remove(p.D.Id); front.Children.Remove(p.Button); clip.Children.Remove(p.Hole);
            foreach (FrameworkElement e in p.Stand.Concat(new FrameworkElement[] { p.Body }))
            {
                var gone = e; Motion.To(gone, OpacityProperty, 0, 180);
                Motion.After(180, delegate { devices.Children.Remove(gone); front.Children.Remove(gone); });
            }
        }

        bool Paper(Piece p, int ms)
        {
            BitmapSource b; wallpapers.TryGetValue(p.D.Id, out b); if (b == p.Paper) return false;
            p.Paper = b; if (b != null) p.Wall.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill };
            Motion.To(p.Wall, OpacityProperty, b != null ? 1 : 0, ms); Dim(p, ms); return true;
        }

        /// Al acomodar, la elegida se ve a plena luz; las demás, atenuadas.
        void Dim(Piece p, int ms)
        {
            double o = p.Paper != null ? .45 : .3; if (p.Button.IsMouseOver) o -= .3;
            Motion.To(p.Dim, OpacityProperty, arranging && p == Chosen ? 0 : Math.Max(0, o), ms);
        }
        double Dawning { get { return arranging ? 1 : .3; } }

        /// Pone cada pantalla en su sitio; con ms = 0, de una vez.
        void Place(int ms)
        {
            if (places.Count == 0 || ActualWidth < 60 || ActualHeight < 60) { film.Children.Clear(); light.Children.Clear(); return; }
            if (!Motion.On) ms = 0;
            until = DateTime.UtcNow.AddMilliseconds(ms); Fit();
            foreach (var p in pieces.Values)
            {
                var place = places[p.D.Id]; var was = p.Box; p.Box = BoxOf(place); int move = was.IsEmpty ? 0 : ms;
                bool turned = place.Width != place.Height && place.Width == p.Real.Height && place.Height == p.Real.Width; p.Real = place.Size;
                Caption(p);
                if (turned && arranging && move > 0) Turn(p, was, 620);
                else { Slide(p.Body, p.Box, move); Slide(p.Button, p.Box, move); }
                var legs = Legs(p.D, p.Box); for (int i = 0; i < 2; i++) Slide(p.Stand[i], legs[i], move);
                Motion.To(p.Hole, Inner(p.Box), move);
                if (was.IsEmpty && ms > 0) // recién conectada
                    foreach (var e in new FrameworkElement[] { p.Body, p.Button, p.Stand[0], p.Stand[1] }) { Motion.Set(e, OpacityProperty, 0); Motion.To(e, OpacityProperty, 1, 300); }
            }
            var c = Chosen;
            if (ms == 0 || c == null) Show(0);
            else if (Tall(c.Box) != tall) Show(ms);
            else
            {
                foreach (FrameworkElement e in film.Children) Slide(e, Inner(c.Box), ms);
                foreach (FrameworkElement e in light.Children) Slide(e, Spill(Inner(c.Box)), ms);
            }
            ShowLoading();
        }

        /// Lo que le falta al movimiento en curso.
        int Left { get { return (int)Math.Max(0, (until - DateTime.UtcNow).TotalMilliseconds); } }

        /// La escala del dibujo. Al acomodar deja sitio alrededor, para ver dónde va a caer la que se arrastra.
        void Fit()
        {
            var all = places.Values.Aggregate(Area.Union); double wide = places.Values.Max(r => r.Width), mx = 0, my = 0;
            if (arranging && places.Count > 1) { mx = wide * .3; my = places.Values.Max(r => r.Height) * .06; }
            scale = Math.Min(ActualWidth / (all.Width + 2 * mx), (ActualHeight - Foot) / (all.Height + 2 * my));
            scale = Math.Min(scale, WidestScreen / wide);
            origin = new Point((ActualWidth - all.Width * scale) / 2 - all.Left * scale, (ActualHeight - Foot - all.Height * scale) / 2 - all.Top * scale);
        }

        Rect BoxOf(Area r)
        {
            double x1 = Math.Round(origin.X + r.Left * scale + Gap), y1 = Math.Round(origin.Y + r.Top * scale + Gap);
            double x2 = Math.Round(origin.X + r.Right * scale - Gap), y2 = Math.Round(origin.Y + r.Bottom * scale - Gap);
            return new Rect(x1, y1, Math.Max(24, x2 - x1), Math.Max(24, y2 - y1));
        }
        static Rect Inner(Rect box) { return new Rect(box.X + Bezel, box.Y + Bezel, box.Width - 2 * Bezel, box.Height - 2 * Bezel); }

        /// La base: el teclado si es el laptop, el pie si es un monitor. Con otra pantalla debajo, se recoge.
        Rect[] Legs(DisplayInfo d, Rect box)
        {
            double mid = box.X + box.Width / 2; var me = places[d.Id];
            if (places.Any(o => o.Key != d.Id && o.Value.Top >= me.Bottom - me.Height / 4 && o.Value.Left < me.Right && o.Value.Right > me.Left))
                return new[] { new Rect(mid, box.Bottom - 2, 0, 0), new Rect(mid, box.Bottom - 2, 0, 0) };
            if (d.Internal) return new[] { new Rect(box.X - 7, box.Bottom - 1, box.Width + 14, 10), new Rect(mid - box.Width * .08, box.Bottom - 1, box.Width * .16, 4) };
            double neck = Math.Max(16, box.Width * .08), foot = Math.Max(48, box.Width * .30);
            return new[] { new Rect(mid - neck / 2, box.Bottom - 2, neck, 16), new Rect(mid - foot / 2, box.Bottom + 13, foot, 5) };
        }

        /// Gira como el monitor de verdad: se oscurece, da un cuarto de vuelta y vuelve a encender.
        void Turn(Piece p, Rect was, int ms)
        {
            double k = Math.Max(was.Width, was.Height) / Math.Max(p.Box.Width, p.Box.Height); var from = Middle(was) - Middle(p.Box);
            Raise(p); Motion.After(ms, delegate { Lower(p); });
            foreach (var e in new FrameworkElement[] { p.Body, p.Button })
            {
                var size = new ScaleTransform(k, k); var spin = new RotateTransform(Tall(p.Box) ? -90 : 90); var go = new TranslateTransform(from.X, from.Y);
                var all = new TransformGroup(); all.Children.Add(size); all.Children.Add(spin); all.Children.Add(go);
                Put(e, p.Box); e.RenderTransformOrigin = new Point(.5, .5); e.RenderTransform = all;
                Motion.To(size, ScaleTransform.ScaleXProperty, 1, ms); Motion.To(size, ScaleTransform.ScaleYProperty, 1, ms); Motion.To(spin, RotateTransform.AngleProperty, 0, ms);
                Motion.To(go, TranslateTransform.XProperty, 0, ms); Motion.To(go, TranslateTransform.YProperty, 0, ms);
            }
            Motion.Set(p.Dim, OpacityProperty, 1); Dim(p, ms * 2);
            var text = p.Button.Content as UIElement; if (text == null) return;
            text.Opacity = 0; text.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms / 2)) { BeginTime = TimeSpan.FromMilliseconds(ms / 3) });
        }

        void Caption(Piece p)
        {
            var d = p.D; string about = d.Bounds.Width + " × " + d.Bounds.Height + (d.Primary ? Lang.T(", main", ", principal") : ""), key = d.Number + d.Name + about + p.Box.Size;
            if (key != p.Said) { p.Said = key; p.Button.Content = Label(d, p.Box); }
            AutomationProperties.SetName(p.Button, Lang.Display(d.Number) + ": " + d.Name + ", " + about);
            p.Button.ToolTip = arranging ? null : Lang.T("Double-click to play here", "Doble clic para jugar aquí");
            if (arranging) p.Button.Cursor = pieces.Count > 1 ? Cursors.SizeAll : Cursors.Arrow; else p.Button.ClearValue(CursorProperty);
        }

        /// El número, el nombre y el tamaño, en la forma más completa que quepa sin cortarse.
        FrameworkElement Label(DisplayInfo d, Rect box)
        {
            string n = d.Number.ToString(), size = d.Bounds.Width + " × " + d.Bounds.Height, full = size + (d.Primary ? Lang.T(", main", ", principal") : "");
            double w = box.Width, h = box.Height; Thickness big = new Thickness(19, 0, 16, 16), small = new Thickness(14, 0, 12, 12), slim = new Thickness(10, 0, 8, 9);
            return (w >= 180 && h >= 120 ? Beside(n, d.Name, full, 36, 15, 12.5, big, w) : null)
                ?? (h >= 56 ? Beside(n, d.Name, full, 27, 13, 11.5, small, w) ?? Beside(n, d.Name, size, 27, 13, 11.5, small, w) : null)
                ?? (h >= 100 ? Stacked(n, d.Name, size, slim, w) ?? Stacked(n, d.Name, null, slim, w) ?? Stacked(n, null, size, slim, w) : null)
                ?? (h >= 48 ? Beside(n, d.Name, null, 24, 12.5, 0, slim, w) : null)
                ?? Stacked(n, null, null, slim, 999);
        }

        TextBlock Text(string t, double size, bool bold)
        {
            return new TextBlock { Text = t, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, FontFamily = TextElement.GetFontFamily(this), TextTrimming = TextTrimming.CharacterEllipsis };
        }
        static double Wide(TextBlock t) { t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return t.DesiredSize.Width; }

        // Null si no cabe. Un nombre larguísimo se acorta, pero nunca a menos de 110.
        FrameworkElement Beside(string n, string name, string line, double big, double mid, double small, Thickness m, double width)
        {
            var number = Text(n, big, true); number.FontStretch = FontStretches.SemiCondensed; number.VerticalAlignment = VerticalAlignment.Center; number.Margin = new Thickness(0, 0, big / 3, 0);
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (m.Left + Wide(number) + Lines(lines, name, line, mid, small) + m.Right > width) return null;
            var row = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = m }; TextBlock.SetForeground(row, Brushes.White);
            row.Children.Add(number); row.Children.Add(lines); return row;
        }
        FrameworkElement Stacked(string n, string name, string line, Thickness m, double width)
        {
            var number = Text(n, 25, true); number.FontStretch = FontStretches.SemiCondensed;
            var all = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = m }; TextBlock.SetForeground(all, Brushes.White);
            all.Children.Add(number);
            return m.Left + Lines(all, name, line, 13, 11.5) + m.Right > width ? null : all;
        }
        double Lines(Panel to, string name, string line, double mid, double small)
        {
            double need = 0;
            if (name != null) { var t = Text(name, mid, true); to.Children.Add(t); need = Math.Min(110, Wide(t)); }
            if (line != null) { var t = Text(line, small, false); t.Opacity = .82; to.Children.Add(t); need = Math.Max(need, Wide(t)); }
            return need;
        }

        // Sombra detrás del nombre de la pantalla, para que se lea sobre cualquier fondo.
        static readonly Brush Scrim = MakeScrim(0, .4, .72, 1), FilmScrim = MakeScrim(.12, .4, .86, 1), PosterScrim = MakeScrim(0, .5, .95, .8), SlimScrim = MakeScrim(0, .28, .95, .56);
        static Brush MakeScrim(double top, double from, double bottom, double to)
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(top * 255), 0, 0, 0), from));
            b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(bottom * 255), 0, 0, 0), to));
            b.Freeze(); return b;
        }
        static readonly Brush DawnMask = MakeDawn();
        static Brush MakeDawn()
        {
            var b = new RadialGradientBrush { Center = new Point(.28, -.05), GradientOrigin = new Point(.28, -.05), RadiusX = 1.05, RadiusY = 1.25 };
            foreach (var s in new[] { new[] { .72, 0 }, new[] { .40, .35 }, new[] { .13, .7 }, new[] { 0, 1.0 } }) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(s[0] * 255), 255, 255, 255), s[1]));
            b.Freeze(); return b;
        }

        // ---------- El juego, o la luz del fondo de escritorio, en la elegida ----------

        static bool Tall(Rect r) { return r.Height > r.Width; }

        void Show(int ms)
        {
            var p = Chosen; if (p == null || p.Box.IsEmpty) { film.Children.Clear(); light.Children.Clear(); return; }
            // Entra donde se ve la pantalla ahora mismo y sigue con ella si va de camino.
            tall = Tall(p.Box); var to = Inner(p.Box); int left = ms > 0 ? Left : 0; var from = left > 0 ? Inner(Where(p.Body)) : to;
            bool game = !arranging && art != null;
            Enter(film, game ? Film(art, p) : null, from, to, left, 1, ms);
            Enter(light, arranging ? Glow(p) : game ? Halo(art, tall) : null, Spill(from), Spill(to), left, HaloStrength, ms * 9 / 5);
        }

        static void Enter(Canvas layer, FrameworkElement e, Rect from, Rect to, int travel, double opacity, int ms)
        {
            if (e != null) { Put(e, from); if (travel > 0) Slide(e, to, travel); }
            Swap(layer, e, opacity, ms);
        }

        FrameworkElement Film(Art a, Piece p)
        {
            bool tall = Tall(p.Box), slim = p.Button.Content is StackPanel; // el número va encima del nombre y pide más sombra
            var g = new Grid { ClipToBounds = true, Background = Brushes.Black };
            RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.HighQuality);
            bool poster = tall && a.Tall != null; var img = a.Wide ?? a.Tall;
            if (poster)
            {
                // La portada completa a lo ancho y pegada arriba: debajo queda sitio para el nombre.
                var top = new StackPanel(); top.Children.Add(new Image { Source = a.Tall, Stretch = Stretch.Uniform }); g.Children.Add(top);
            }
            else g.Children.Add(new Border { Background = img != null ? new ImageBrush(img) { Stretch = Stretch.UniformToFill } : Art.Backdrop(a.Palette) });
            g.Children.Add(new Border { Background = !poster ? FilmScrim : slim ? SlimScrim : PosterScrim });
            // La portada vertical ya trae el nombre; el fondo horizontal no. Y sin ningún arte, se escribe.
            var mark = a.Icon ?? (tall ? null : a.Logo); FrameworkElement sign = null; double side = 16;
            if (mark != null) sign = new Image { Source = mark, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            else if (img == null && !string.IsNullOrEmpty(a.Name))
            {
                var t = Text(a.Name, 48, true); t.FontStretch = FontStretches.SemiCondensed; t.Foreground = Brushes.White; t.TextAlignment = TextAlignment.Center;
                double word = a.Name.Split(' ').Max(x => { var one = Text(x, 48, true); one.FontStretch = FontStretches.SemiCondensed; return Wide(one); });
                t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.Padding = new Thickness(2, 0, 2, 0); t.MaxWidth = Math.Max(word + 6, tall ? 210 : 400); t.MinWidth = Math.Min(t.MaxWidth, tall ? 150 : 260);
                sign = new Viewbox { Child = t }; if (tall) side = 9;
            }
            if (sign != null)
            {
                var cell = new Grid();
                foreach (double c in new[] { side, 100 - 2 * side, side }) cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c, GridUnitType.Star) });
                foreach (double r in new[] { 12.0, 45, 43 }) cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(r, GridUnitType.Star) });
                sign.Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 0, Opacity = .75, Color = Colors.Black };
                Grid.SetColumn(sign, 1); Grid.SetRow(sign, 1); cell.Children.Add(sign); g.Children.Add(cell);
            }
            return g;
        }

        static FrameworkElement Halo(Art a, bool tall) { return new Image { Source = tall ? a.HaloTall : a.HaloWide, Stretch = Stretch.Fill }; }

        /// La luz de su fondo de escritorio o, si no tiene, la del color de la app.
        FrameworkElement Glow(Piece p)
        {
            int i = Tall(p.Box) ? 1 : 0;
            if (p.Paper == null)
            {
                if (blank[i] == null) blank[i] = Pictures.Halo(null, Colors.White, i == 1);
                var b = new Border { OpacityMask = new ImageBrush(blank[i]) }; b.SetResourceReference(Border.BackgroundProperty, "Accent"); return b;
            }
            BitmapSource[] two; if (!glows.TryGetValue(p.Paper, out two)) glows[p.Paper] = two = new BitmapSource[2];
            if (two[i] == null) two[i] = Pictures.Halo(p.Paper, Colors.Gray, i == 1);
            return new Image { Source = two[i], Stretch = Stretch.Fill };
        }
        static readonly BitmapSource[] blank = new BitmapSource[2];

        static Rect Spill(Rect s)
        {
            double x = s.Width * Pictures.HaloMargin / (Tall(s) ? Pictures.HaloShort : Pictures.HaloLong);
            double y = s.Height * Pictures.HaloMargin / (Tall(s) ? Pictures.HaloLong : Pictures.HaloShort);
            return new Rect(s.X - x, s.Y - y, s.Width + 2 * x, s.Height + 2 * y);
        }

        /// Cambia lo que hay en una capa; con `e` en null, solo lo quita.
        static void Swap(Canvas layer, FrameworkElement e, double opacity, int ms)
        {
            var old = layer.Children.Cast<UIElement>().ToList(); if (e != null) layer.Children.Add(e);
            Action clean = delegate { foreach (var o in old) layer.Children.Remove(o); };
            if (ms == 0 || !Motion.On) { if (e != null) e.Opacity = opacity; clean(); return; }
            if (e == null || opacity < 1) foreach (var o in old) Motion.To(o, OpacityProperty, 0, ms);
            if (e == null) { Motion.After(ms, clean); return; }
            var a = new DoubleAnimation(0, opacity, TimeSpan.FromMilliseconds(ms)); a.Completed += delegate { clean(); };
            e.BeginAnimation(OpacityProperty, a);
        }

        static Rect Where(FrameworkElement e) { return new Rect(Canvas.GetLeft(e), Canvas.GetTop(e), e.Width, e.Height); }
        static void Put(FrameworkElement e, Rect r) { Slide(e, r, 0); }
        static void Slide(FrameworkElement e, Rect r, int ms)
        {
            Motion.To(e, Canvas.LeftProperty, r.X, ms); Motion.To(e, Canvas.TopProperty, r.Y, ms);
            Motion.To(e, WidthProperty, r.Width, ms); Motion.To(e, HeightProperty, r.Height, ms);
        }

        void ShowLoading()
        {
            loading.Children.Clear();
            var p = Chosen; if (!busy || p == null || p.Box.IsEmpty) return;
            var s = Inner(p.Box); var bar = new Border { Height = 4, Width = Motion.On ? s.Width * .4 : s.Width };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            Canvas.SetTop(bar, s.Bottom - 4); Canvas.SetLeft(bar, s.X); loading.Children.Add(bar);
            if (Motion.On) bar.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(s.X - bar.Width, s.Right, TimeSpan.FromSeconds(1.3)) { RepeatBehavior = RepeatBehavior.Forever });
        }

        // ---------- Elegir ----------

        void Pick(string id) { if (Picked != null) Picked(id); }

        void OnArrow(object sender, KeyEventArgs e)
        {
            int dx = e.Key == Key.Right ? 1 : e.Key == Key.Left ? -1 : 0, dy = e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : 0;
            var p = Chosen; if ((dx == 0 && dy == 0) || p == null) return;
            e.Handled = true;
            if (arranging && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) { if (!e.IsRepeat) Nudge(dx, dy); return; }
            var next = pieces.Values.Where(x => x != p).Select(x => new { P = x, V = Middle(x.Box) - Middle(p.Box) })
                .Where(x => x.V.X * dx + x.V.Y * dy > Math.Abs(x.V.X * dy) + Math.Abs(x.V.Y * dx) * .5)
                .OrderBy(x => x.V.Length).Select(x => x.P).FirstOrDefault();
            if (next != null) { Pick(next.D.Id); FocusSelected(); }
        }
        static Point Middle(Rect r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        // ---------- Acomodar ----------

        static bool Same(Dictionary<string, Area> a, Dictionary<string, Area> b)
        {
            Area r; return a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out r) && r == x.Value);
        }

        internal bool Dragging { get { return pull != null; } }
        internal event Action Pulled; // empezó o terminó un arrastre

        internal void Press(string id, Point at) { pressed = arranging && pieces.Count > 1 ? id : null; pressedAt = at; }

        /// El ratón se movió con el botón hundido. Hasta unos píxeles sigue siendo un clic.
        internal bool Pointer(Point at)
        {
            if (pressed == null) return false;
            var v = at - pressedAt; if (pull == null && v.Length < 5) return false;
            if (pull == null) Grab(pieces[pressed]);
            if (pull != null) Drag(v);
            return pull != null;
        }

        void Grab(Piece p)
        {
            string id = p.D.Id; if (id != SelectedId) Pick(id);
            if (pressed != id) return; // al elegirla cambió todo
            var mark = new Grid { IsHitTestVisible = false }; Panel.SetZIndex(mark, 1);
            var fill = new Rectangle { RadiusX = 9, RadiusY = 9, Opacity = .16 }; fill.SetResourceReference(Shape.FillProperty, "Accent");
            var line = new Rectangle { RadiusX = 9, RadiusY = 9, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 } }; line.SetResourceReference(Shape.StrokeProperty, "Accent");
            mark.Children.Add(fill); mark.Children.Add(line); Put(mark, p.Box); devices.Children.Add(mark);
            Raise(p);
            p.Body.Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 9, Direction = 270, Opacity = .7, Color = Colors.Black };
            pull = new Pull { P = p, Mark = mark, To = p.Box, Result = places };
            InputManager.Current.PreProcessInput += OnInput;
            if (Pulled != null) Pulled();
        }

        void Drag(Vector v)
        {
            var p = pull.P; var home = p.Box; var was = places[p.D.Id];
            // Su centro no se sale del dibujo.
            double x = Math.Max(-home.Width / 2, Math.Min(ActualWidth - home.Width / 2, home.X + v.X)), y = Math.Max(-home.Height / 2, Math.Min(ActualHeight - home.Height / 2, home.Y + v.Y));
            var box = new Rect(x, y, home.Width, home.Height); Put(p.Body, box); Put(p.Button, box);
            var legs = Legs(p.D, box); for (int i = 0; i < 2; i++) Put(p.Stand[i], legs[i]);
            if (p == Chosen) foreach (FrameworkElement e in light.Children) Put(e, Spill(Inner(box)));
            Area seen; pull.Result = Layout.Drop(places, p.D.Id, new System.Drawing.Point(was.X + (int)Math.Round((x - home.X) / scale), was.Y + (int)Math.Round((y - home.Y) / scale)), out seen);
            var to = BoxOf(seen); if (to != pull.To) { pull.To = to; Slide(pull.Mark, to, 140); }
        }

        /// Suelta la que se arrastra. False si no se estaba arrastrando ninguna.
        internal bool Release()
        {
            pressed = null; if (pull == null) return false;
            var r = pull.Result; LetGo(); Settled(r); return true;
        }

        internal void Cancel()
        {
            pressed = null; if (pull == null) return;
            var b = pull.P.Button; LetGo(); Place(Settle); if (b.IsMouseCaptured) b.ReleaseMouseCapture();
        }

        void LetGo()
        {
            InputManager.Current.PreProcessInput -= OnInput;
            var p = pull.P; var mark = pull.Mark; pull = null; p.Body.Effect = null;
            Motion.To(mark, OpacityProperty, 0, 180); Motion.After(180, delegate { devices.Children.Remove(mark); });
            Motion.After(Settle, delegate { Lower(p); });
            if (Pulled != null) Pulled();
        }

        /// Por encima de las demás, también de sus nombres.
        void Raise(Piece p)
        {
            foreach (FrameworkElement e in p.Stand.Concat(new FrameworkElement[] { p.Body }))
                if (!front.Children.Contains(e)) { devices.Children.Remove(e); front.Children.Add(e); Panel.SetZIndex(e, 1); }
            Panel.SetZIndex(p.Button, 2);
        }
        void Lower(Piece p)
        {
            if (pull != null && pull.P == p) return; // la volvieron a agarrar
            Panel.SetZIndex(p.Button, 0);
            foreach (FrameworkElement e in p.Stand.Concat(new FrameworkElement[] { p.Body }))
                if (front.Children.Contains(e)) { front.Children.Remove(e); Panel.SetZIndex(e, 0); devices.Children.Add(e); }
        }

        /// Mayús + flecha: la elegida pasa a ese lado.
        internal void Nudge(int dx, int dy)
        {
            if (arranging && pull == null && Chosen != null) { var r = Layout.Step(places, SelectedId, dx, dy); if (!Same(r, places)) Settled(r); }
        }

        void Settled(Dictionary<string, Area> r)
        {
            bool changed = !Same(r, places); places = r; Place(Settle);
            if (changed && Arranged != null) Arranged(new Dictionary<string, Area>(r));
        }

        // Esc cancela el arrastre y no llega a nadie más.
        void OnInput(object sender, PreProcessInputEventArgs e)
        {
            var k = e.StagingItem.Input as KeyEventArgs;
            if (k == null || k.Key != Key.Escape || k.RoutedEvent != Keyboard.PreviewKeyDownEvent) return;
            e.Cancel(); Cancel();
        }
    }

    /// Número grande que aparece un momento en cada pantalla real.
    public class NumberOverlay : Window
    {
        readonly DisplayInfo display;

        public NumberOverlay(DisplayInfo d, Palette p)
        {
            display = d;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; Title = Lang.Display(d.Number);
            Width = Height = 200; Opacity = 0;
            var text = new StackPanel { Margin = new Thickness(64, 18, 64, 34) };
            text.Children.Add(new TextBlock { Text = d.Number.ToString(), FontSize = 190, FontWeight = FontWeights.SemiBold, FontStretch = FontStretches.SemiCondensed,
                Foreground = new SolidColorBrush(p.Colors[6]), HorizontalAlignment = HorizontalAlignment.Center });
            text.Children.Add(new TextBlock { Text = d.Name, FontSize = 34, Foreground = new SolidColorBrush(p.Colors[5]), HorizontalAlignment = HorizontalAlignment.Center });
            Content = new Viewbox { Stretch = Stretch.Uniform, Child = new Border { CornerRadius = new CornerRadius(34), Background = new SolidColorBrush(p.Colors[0]),
                BorderBrush = new SolidColorBrush(p.Colors[3]), BorderThickness = new Thickness(2), Child = text } };
            FontFamily = new FontFamily("Bahnschrift, Segoe UI");
            Loaded += delegate
            {
                Place(); Motion.To(this, OpacityProperty, 1, 180);
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
                t.Tick += delegate { t.Stop(); Close(); };
                t.Start();
            };
            DpiChanged += delegate { Dispatcher.BeginInvoke(new Action(Place)); };
        }

        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Place(); }

        // En píxeles reales: cada pantalla puede tener su propia escala.
        void Place()
        {
            var b = display.Bounds; int h = Math.Min(b.Width, b.Height) * 2 / 5, w = Math.Min(b.Width, h * 2);
            SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), b.X + (b.Width - w) / 2, b.Y + (b.Height - h) / 2, w, h, 0x10);
        }
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    }
}
