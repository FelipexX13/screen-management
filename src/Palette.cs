using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenManagement
{
    /// Los colores de la app salen del arte del juego elegido. Se calculan en OKLCH,
    /// donde la claridad es pareja: el texto se lee igual de bien con cualquier color.
    public class Palette
    {
        public static readonly string[] Keys =
            { "Bg", "Raised", "Hover", "Line", "Soft", "Text", "Accent", "AccentHover", "OnAccent" };
        public static readonly Palette Default = new Palette(72, 1);

        public readonly Color[] Colors;
        readonly double hue, strength;

        public Palette(double hue, double strength)
        {
            this.hue = hue; this.strength = strength;
            // Cada tono es más vivo a cierta claridad: se busca la mejor dentro de un
            // rango donde el texto oscuro del botón siempre contrasta.
            double best = .86, chroma = 0;
            for (double l = .86; l >= .70; l -= .02)
            {
                double c = MaxChroma(l, hue, .155);
                if (c > chroma + .004) { chroma = c; best = l; }
            }
            double accent = .93 + (best - .93) * strength;
            Colors = new[] {
                Shade(.165, .020), Shade(.235, .026), Shade(.290, .032), Shade(.370, .036),
                Shade(.770, .026), Shade(.970, .008),
                Shade(accent, chroma), Shade(Math.Min(.95, accent + .05), chroma * .85), Shade(.19, .04) };
        }

        public Color Shade(double l, double c) { return ToColor(l, MaxChroma(l, hue, c * strength), hue); }

        public static Palette From(BitmapSource art)
        {
            double k = 48.0 / Math.Max(art.PixelWidth, art.PixelHeight);
            var small = new FormatConvertedBitmap(new TransformedBitmap(art, new ScaleTransform(k, k)), PixelFormats.Bgra32, null, 0);
            int w = small.PixelWidth, h = small.PixelHeight;
            var px = new byte[w * h * 4]; small.CopyPixels(px, w * 4, 0);

            var weight = new double[36]; var A = new double[w * h]; var B = new double[w * h]; int seen = 0;
            for (int i = 0; i < w * h; i++)
            {
                if (px[i * 4 + 3] < 128) continue;
                seen++;
                double l; ToLab(px[i * 4 + 2], px[i * 4 + 1], px[i * 4], out l, out A[i], out B[i]);
                double c2 = A[i] * A[i] + B[i] * B[i];
                if (l > .15) weight[Bin(A[i], B[i])] += c2;
            }
            if (seen == 0) return new Palette(72, 0);
            int top = 0; double max = -1;
            for (int i = 0; i < 36; i++)
            {
                double s = weight[(i + 35) % 36] + weight[i] * 1.5 + weight[(i + 1) % 36];
                if (s > max) { max = s; top = i; }
            }
            double sa = 0, sb = 0, sw = 0, sc = 0; int colored = 0;
            for (int i = 0; i < w * h; i++)
            {
                double c = Math.Sqrt(A[i] * A[i] + B[i] * B[i]);
                int gap = Math.Abs(Bin(A[i], B[i]) - top); gap = Math.Min(gap, 36 - gap);
                if (c < .015 || gap > 2) continue;
                sa += A[i] * c; sb += B[i] * c; sw += c; sc += c * c;
                if (c > .035) colored++;
            }
            if (sw == 0) return new Palette(72, 0);
            double share = Math.Min(1, colored / (seen * .05));
            double vivid = Math.Max(0, Math.Min(1, (sc / sw - .018) / .05));
            return new Palette((Math.Atan2(sb, sa) * 180 / Math.PI + 360) % 360, share * vivid);
        }

        static int Bin(double a, double b) { return (int)(((Math.Atan2(b, a) * 180 / Math.PI + 360) % 360) / 10) % 36; }

        static double Linear(byte v) { double c = v / 255.0; return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        static double Gamma(double c) { return c <= .0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - .055; }

        static void ToLab(byte r8, byte g8, byte b8, out double L, out double a, out double b)
        {
            double r = Linear(r8), g = Linear(g8), bl = Linear(b8);
            double l = Math.Pow(.4122214708 * r + .5363325363 * g + .0514459929 * bl, 1 / 3.0);
            double m = Math.Pow(.2119034982 * r + .6806995451 * g + .1073969566 * bl, 1 / 3.0);
            double s = Math.Pow(.0883024619 * r + .2817188376 * g + .6299787005 * bl, 1 / 3.0);
            L = .2104542553 * l + .7936177850 * m - .0040720468 * s;
            a = 1.9779984951 * l - 2.4285922050 * m + .4505937099 * s;
            b = .0259040371 * l + .7827717662 * m - .8086757660 * s;
        }

        static bool ToRgb(double L, double c, double h, out double r, out double g, out double b)
        {
            double a = c * Math.Cos(h * Math.PI / 180), bb = c * Math.Sin(h * Math.PI / 180);
            double l = Math.Pow(L + .3963377774 * a + .2158037573 * bb, 3);
            double m = Math.Pow(L - .1055613458 * a - .0638541728 * bb, 3);
            double s = Math.Pow(L - .0894841775 * a - 1.2914855480 * bb, 3);
            r = 4.0767416621 * l - 3.3077115913 * m + .2309699292 * s;
            g = -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s;
            b = -.0041960863 * l - .7034186147 * m + 1.7076147010 * s;
            const double e = .0005;
            return r > -e && g > -e && b > -e && r < 1 + e && g < 1 + e && b < 1 + e;
        }

        static double MaxChroma(double l, double h, double want)
        {
            double r, g, b;
            if (ToRgb(l, want, h, out r, out g, out b)) return want;
            double lo = 0, hi = want;
            for (int i = 0; i < 18; i++) { double mid = (lo + hi) / 2; if (ToRgb(l, mid, h, out r, out g, out b)) lo = mid; else hi = mid; }
            return lo;
        }

        static Color ToColor(double l, double c, double h)
        {
            double r, g, b; ToRgb(l, c, h, out r, out g, out b);
            return Color.FromRgb(Byte(r), Byte(g), Byte(b));
        }
        static byte Byte(double v) { return (byte)Math.Round(255 * Math.Max(0, Math.Min(1, Gamma(Math.Max(0, v))))); }

        /// Contraste WCAG entre dos colores.
        public static double Contrast(Color x, Color y)
        {
            double a = Luma(x), b = Luma(y);
            return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
        }
        static double Luma(Color c) { return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B); }
    }
}
