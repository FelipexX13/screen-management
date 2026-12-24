using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace ScreenManagement
{
    /// La marca que se desliza hasta la opción elegida en EN/ES, Jugar/Pantallas, los modos y el orden.
    public class Glider
    {
        readonly Panel row; readonly FrameworkElement mark; readonly double inset;
        double x = double.NaN, wide;

        public Glider(Panel row, FrameworkElement mark, double inset)
        {
            this.row = row; this.mark = mark; this.inset = inset; mark.RenderTransform = new TranslateTransform();
            foreach (var b in row.Children.OfType<RadioButton>()) b.Checked += delegate { Follow(); };
            row.LayoutUpdated += delegate { Follow(); }; // cambia el ancho de los textos, o aparece la fila
            row.IsEnabledChanged += delegate { Motion.To(mark, UIElement.OpacityProperty, row.IsEnabled ? 1 : .45, 150); };
        }

        void Follow()
        {
            var on = row.Children.OfType<RadioButton>().FirstOrDefault(b => b.IsChecked == true);
            if (on == null || !row.IsVisible || on.ActualWidth <= 2 * inset) { x = double.NaN; mark.Visibility = Visibility.Hidden; return; }
            double to = on.TranslatePoint(new Point(inset, 0), row).X, w = on.ActualWidth - 2 * inset; if (to == x && w == wide) return;
            int ms = double.IsNaN(x) ? 0 : 260; x = to; wide = w; mark.Visibility = Visibility.Visible;
            Motion.To(mark.RenderTransform, TranslateTransform.XProperty, to, ms); Motion.To(mark, FrameworkElement.WidthProperty, w, ms);
        }
    }

    /// El cambio de idioma: una onda sale del selector y, a su paso, cada texto deja su sitio al traducido.
    /// Encima queda una foto de la ventana de antes, que la onda va borrando.
    public class Wave
    {
        const int Sweep = 480, Rise = 260; const double Soft = .22;
        readonly Grid root; readonly Image old; readonly Dictionary<TextBlock, string> before;

        public Wave(Grid root)
        {
            this.root = root; before = Texts(root).ToDictionary(t => t, t => t.Text);
            double w = root.ActualWidth, h = root.ActualHeight; var dpi = VisualTreeHelper.GetDpi(root);
            // Con vidrio, la foto va sin fondo: el tinte puesto dos veces oscurecería la ventana.
            var back = root.Background as SolidColorBrush; bool glass = back != null && back.Color.A < 255; if (glass) root.Background = null;
            var v = new DrawingVisual();
            using (var c = v.RenderOpen())
                c.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h), Stretch = Stretch.Fill }, null, new Rect(0, 0, w, h));
            var shot = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            shot.Render(v); shot.Freeze(); if (glass) root.SetResourceReference(Panel.BackgroundProperty, "Bg");
            // Si venía otra onda a medias, ya salió en la foto.
            foreach (var i in root.Children.OfType<Image>().Where(i => "onda".Equals(i.Tag)).ToList()) root.Children.Remove(i);
            old = new Image { Source = shot, Tag = "onda", Stretch = Stretch.Fill, IsHitTestVisible = false };
            Grid.SetRowSpan(old, Math.Max(1, root.RowDefinitions.Count)); Panel.SetZIndex(old, 99); root.Children.Add(old);
        }

        /// Cuando los textos nuevos ya están puestos.
        public void Go(Point from)
        {
            if (!root.Children.Contains(old)) return; // empezó otra
            root.UpdateLayout();
            double far = new[] { new Point(0, 0), new Point(root.ActualWidth, 0), new Point(0, root.ActualHeight), new Point(root.ActualWidth, root.ActualHeight) }.Max(p => (p - from).Length);
            var clear = new GradientStop(Colors.Transparent, -Soft); var solid = new GradientStop(Colors.Black, 0);
            old.OpacityMask = new RadialGradientBrush(new GradientStopCollection { clear, solid }) { MappingMode = BrushMappingMode.Absolute, Center = from, GradientOrigin = from, RadiusX = far, RadiusY = far };
            var time = TimeSpan.FromMilliseconds(Sweep); var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            var end = new DoubleAnimation(1, time) { EasingFunction = ease }; end.Completed += delegate { root.Children.Remove(old); };
            clear.BeginAnimation(GradientStop.OffsetProperty, end);
            solid.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(1 + Soft, time) { EasingFunction = ease });

            foreach (var t in Texts(root))
            {
                string was; if (before.TryGetValue(t, out was) && was == t.Text) continue;
                double away = (t.TranslatePoint(new Point(t.ActualWidth / 2, t.ActualHeight / 2), root) - from).Length / far;
                double wait = Sweep * (1 - Math.Sqrt(1 - Math.Min(1, away / (1 + Soft)))); // cuando le llega la onda
                t.BeginAnimation(UIElement.OpacityProperty, Enter(0, t.Opacity, wait));
                var move = t.RenderTransform as TranslateTransform;
                if (move == null || move.IsFrozen) { if (!t.RenderTransform.Value.IsIdentity) continue; t.RenderTransform = move = new TranslateTransform(); }
                move.BeginAnimation(TranslateTransform.YProperty, Enter(8, 0, wait));
            }
        }

        static DoubleAnimationUsingKeyFrames Enter(double a, double b, double wait)
        {
            var k = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            k.KeyFrames.Add(new DiscreteDoubleKeyFrame(a, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            k.KeyFrames.Add(new DiscreteDoubleKeyFrame(a, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait))));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(b, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait + Rise)), new QuinticEase { EasingMode = EasingMode.EaseOut }));
            return k;
        }

        static IEnumerable<TextBlock> Texts(DependencyObject o)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var c = VisualTreeHelper.GetChild(o, i) as UIElement; if (c == null || !c.IsVisible || c is ListBox) continue; // los juegos no se traducen
                var t = c as TextBlock; if (t != null) yield return t;
                foreach (var x in Texts(c)) yield return x;
            }
        }
    }
}
