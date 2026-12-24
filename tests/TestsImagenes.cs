using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenManagement
{
    /// Las imágenes del README. Los juegos, sus portadas y los fondos de escritorio son inventados
    /// y se dibujan aquí: así no sale la biblioteca de nadie ni arte con derechos de autor.
    static partial class Tests
    {
        class Scene { public string Name; public double Hue; public int Kind; } // 0 montañas, 1 ciudad, 2 mar, 3 dunas

        static readonly Scene[] Invented = {
            new Scene { Name = "Last Orbit", Hue = 262, Kind = 0 }, new Scene { Name = "Red Tide", Hue = 336, Kind = 2 },
            new Scene { Name = "Neon City", Hue = 308, Kind = 1 }, new Scene { Name = "Misty Valley", Hue = 158, Kind = 0 },
            new Scene { Name = "Dust and Sun", Hue = 28, Kind = 3 }, new Scene { Name = "North Beacon", Hue = 204, Kind = 2 },
            new Scene { Name = "Summit", Hue = 226, Kind = 0 }, new Scene { Name = "Mile Zero", Hue = 344, Kind = 1 },
            new Scene { Name = "Oasis", Hue = 46, Kind = 3 }, new Scene { Name = "Evergreen", Hue = 118, Kind = 0 },
            new Scene { Name = "Night Shift", Hue = 238, Kind = 1 }, new Scene { Name = "Lost Island", Hue = 178, Kind = 2 },
            new Scene { Name = "Copper Moon", Hue = 14, Kind = 3 }, new Scene { Name = "Echo", Hue = 284, Kind = 0 },
            new Scene { Name = "Rooftops", Hue = 192, Kind = 1 }, new Scene { Name = "Undertow", Hue = 216, Kind = 2 },
            new Scene { Name = "Ashfall", Hue = 356, Kind = 0 }, new Scene { Name = "Caravan", Hue = 36, Kind = 3 } };

        static readonly string[] ImageParts = { "jugar", "pantallas" };

        static void Images(string part)
        {
            Lang.Default = "en"; Lang.Use(null); // el README está en inglés
            var paper = Draw(new Scene { Hue = 212, Kind = 0 }, 40, 960, 540, false); var upright = Draw(new Scene { Hue = 190, Kind = 2 }, 41, 540, 960, false);
            if (part == "jugar") PlayImage(paper, upright);
            else if (part == "pantallas") ScreensImage(paper, upright);
            else Check("conozco la imagen " + part, false);
        }

        static void PlayImage(BitmapSource paper, BitmapSource upright)
        {
            string art = Path.Combine(dir, "arte"); Directory.CreateDirectory(art);
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; var games = new List<Game>();
            for (int i = 0; i < Invented.Length; i++)
            {
                string cover = Path.Combine(art, i + "-portada.png"), hero = Path.Combine(art, i + "-fondo.png");
                Keep(Draw(Invented[i], i, 300, 450, true), cover); Keep(Draw(Invented[i], i, 960, 540, false), hero);
                games.Add(new Game { Id = "falso:" + i, Name = Invented[i].Name, Source = i % 5 == 3 ? "Epic" : "Steam", Launch = "falso://" + i,
                    Folder = @"C:\no\existe\" + i, Cover = cover, Hero = hero, LastPlayed = now - i * 90000 });
            }
            var screens = List(Portrait, Laptop, Lg);
            Wallpaper.Override = id => id == "c" ? upright : paper;
            Library.Override = () => games; Displays.OverrideCanExtend = false; Displays.Override = () => screens;

            var w = Open(1200, 760); Check("Jugar queda lista", Until(() => w.Ready, 15000));
            w.Frost(); w.Choose("falso:0"); w.Pick("b"); Until(() => w.Ready, 5000); Pump(900);
            Check("Jugar sale sin textos cortados", Problems(w).Count == 0, string.Join(" | ", Problems(w)));
            Keep(Rounded(w.Root, paper), Path.Combine(dir, "jugar.png")); w.Close(); Pump(200);

            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("icono.ico"))
                Keep(BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(x => x.PixelWidth).First(), Path.Combine(dir, "icono.png"));
        }

        static void ScreensImage(BitmapSource paper, BitmapSource upright)
        {
            Wallpaper.Override = id => Displays.GetAll().Any(d => d.Id == id && d.Bounds.Height > d.Bounds.Width) ? upright : paper;
            OpenPanel("3"); m.Frost(); m.Pick(Displays.GetAll().OrderByDescending(d => d.Name.Length).First().Id); Settle(); Pump(900);
            Check("Pantallas sale sin textos cortados", Problems(m).Count == 0, string.Join(" | ", Problems(m)));
            Keep(Rounded(m.Root, paper), Path.Combine(dir, "pantallas.png")); m.Close(); Pump(100);
        }

        static void Keep(BitmapSource b, string file)
        {
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b));
            using (var s = File.Create(file)) png.Save(s);
        }

        static BitmapSource Paint(int w, int h, Action<DrawingContext> draw)
        {
            var v = new DrawingVisual(); using (var c = v.RenderOpen()) draw(c);
            var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b;
        }

        /// Esquinas redondeadas, para que quede bien en el GitHub claro y en el oscuro. Detrás, un paisaje difuminado
        /// y oscurecido hace del vidrio que pone Windows, que en una foto de la ventana no sale.
        static BitmapSource Rounded(FrameworkElement e, BitmapSource behind)
        {
            int w = (int)Math.Ceiling(e.ActualWidth), h = (int)Math.Ceiling(e.ActualHeight);
            var shot = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); shot.Render(e);
            var small = new TransformedBitmap(behind, new ScaleTransform(12.0 / behind.PixelWidth, 8.0 / behind.PixelHeight)); var box = new Rect(0, 0, w, h);
            var blur = new ImageBrush(small) { Stretch = Stretch.UniformToFill }; RenderOptions.SetBitmapScalingMode(blur, BitmapScalingMode.HighQuality);
            return Paint(w, h, c => { c.DrawRoundedRectangle(blur, null, box, 14, 14); c.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(90, 20, 20, 20)), null, box, 14, 14); c.DrawRoundedRectangle(new ImageBrush(shot), null, box, 14, 14); });
        }

        static Color Tone(double h, double s, double l)
        {
            h = (h % 360 + 360) % 360; double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), k = l - c / 2;
            double r = h < 60 || h >= 300 ? c : h < 120 || h >= 240 ? x : 0, g = h < 60 || h >= 180 && h < 240 ? x : h < 180 ? c : 0, b = h < 120 ? 0 : h < 180 || h >= 300 ? x : c;
            return Color.FromRgb((byte)((r + k) * 255), (byte)((g + k) * 255), (byte)((b + k) * 255));
        }

        static BitmapSource Draw(Scene s, int seed, int w, int h, bool title)
        {
            var dice = new Random(seed * 7919 + 17);
            return Paint(w, h, c =>
            {
                c.DrawRectangle(new LinearGradientBrush(Tone(s.Hue, .65, .14), Tone(s.Hue + 38, .8, .62), 90), null, new Rect(0, 0, w, h));
                for (int i = 0; i < 60; i++)
                    c.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)dice.Next(40, 170), 255, 255, 255)), null, new Point(dice.Next(w), dice.Next(h / 2)), 1.1, 1.1);
                double r = Math.Min(w, h) * .17; var sun = new Point(w * (.35 + dice.NextDouble() * .35), h * .46);
                c.DrawEllipse(new RadialGradientBrush(Color.FromArgb(150, 255, 240, 215), Color.FromArgb(0, 255, 240, 215)), null, sun, r * 2.6, r * 2.6);
                c.DrawEllipse(new SolidColorBrush(Tone(s.Hue + 50, .95, .86)), null, sun, r, r);
                for (int layer = 0; layer < 4; layer++)
                {
                    double top = h * (.55 + layer * .11), a = dice.NextDouble() * 9, b = dice.NextDouble() * 9; var g = new StreamGeometry();
                    using (var p = g.Open())
                    {
                        p.BeginFigure(new Point(0, h), true, true);
                        if (s.Kind == 1)
                            for (double x = 0; x < w;)
                            {
                                double wide = Math.Min(w, h) * (.05 + dice.NextDouble() * .09), y = top - h * .2 * dice.NextDouble();
                                p.LineTo(new Point(x, y), false, false); p.LineTo(new Point(x += wide, y), false, false);
                            }
                        else
                            for (int i = 0; i <= 120; i++)
                            {
                                double t = i / 120.0 * w / Math.Min(w, h), y;
                                if (s.Kind == 0) y = Saw(t * 1.7 + a) * .16 + Saw(t * 4.3 + b) * .05 + Saw(t * 11 + a) * .015;
                                else if (s.Kind == 2) y = Math.Abs(Math.Sin(t * 5 + a)) * .035;
                                else y = Math.Sin(t * 2.1 + a) * .055 + Math.Sin(t * .9 + b) * .05;
                                p.LineTo(new Point(i / 120.0 * w, top - y * h), false, false);
                            }
                        p.LineTo(new Point(w, h), false, false);
                    }
                    c.DrawGeometry(new SolidColorBrush(Tone(s.Hue + 24 - layer * 8, .55, .42 - layer * .105)), null, g);
                }
                if (!title) return;
                #pragma warning disable 618
                var text = new FormattedText(s.Name.ToUpper(), new CultureInfo("es"), FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 42, Brushes.White)
                    { MaxTextWidth = w - 36, TextAlignment = TextAlignment.Center, LineHeight = 44 };
                #pragma warning restore 618
                c.DrawText(text, new Point(18, 34));
            });
        }
        static double Saw(double t) { t -= Math.Floor(t); return t < .5 ? t * 2 : 2 - t * 2; }
    }
}
