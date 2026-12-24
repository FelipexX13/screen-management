using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ScreenManagement
{
    public static class Pictures
    {
        /// Lee una imagen ya reducida al tamaño que se va a ver, sin agrandarla nunca.
        public static BitmapSource Load(string file, int maxWidth, int maxHeight)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            try
            {
                var data = File.ReadAllBytes(file);
                var size = BitmapFrame.Create(new MemoryStream(data),
                    BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (maxWidth > 0 && size.PixelWidth > maxWidth) b.DecodePixelWidth = maxWidth;
                else if (maxHeight > 0 && size.PixelHeight > maxHeight) b.DecodePixelHeight = maxHeight;
                b.StreamSource = new MemoryStream(data);
                b.EndInit(); b.Freeze();
                return b;
            }
            catch (Exception) { return null; } // imagen dañada: se usa el diseño sin arte
        }

        public static BitmapSource IconOf(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            var h = new IntPtr[1]; var id = new int[1];
            try
            {
                if (PrivateExtractIconsW(file, 0, 256, 256, h, id, 1, 0) < 1 || h[0] == IntPtr.Zero) return null;
                var b = Imaging.CreateBitmapSourceFromHIcon(h[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                b.Freeze(); return b;
            }
            catch (Exception) { return null; }
            finally { if (h[0] != IntPtr.Zero) DestroyIcon(h[0]); }
        }

        public const int HaloMargin = 40, HaloLong = 64, HaloShort = 36;

        /// La luz que la pantalla echa alrededor: el arte en miniatura, desenfocado una
        /// sola vez aquí. Al agrandarlo queda suave y no le cuesta nada a la tarjeta gráfica.
        public static BitmapSource Halo(BitmapSource src, Color flat, bool tall)
        {
            int iw = tall ? HaloShort : HaloLong, ih = tall ? HaloLong : HaloShort, m = HaloMargin;
            int w = iw + 2 * m, h = ih + 2 * m;
            var v = new float[w * h * 4];
            byte[] px = null; int sw = 0, sh = 0;
            if (src != null)
            {
                double want = (double)iw / ih, have = (double)src.PixelWidth / src.PixelHeight;
                int cw = have > want ? (int)(src.PixelHeight * want) : src.PixelWidth;
                int ch = have > want ? src.PixelHeight : (int)(src.PixelWidth / want);
                var crop = new CroppedBitmap(src, new Int32Rect((src.PixelWidth - cw) / 2, (src.PixelHeight - ch) / 2, cw, ch));
                var s = new FormatConvertedBitmap(new TransformedBitmap(crop, new ScaleTransform((double)iw / cw, (double)ih / ch)), PixelFormats.Bgra32, null, 0);
                sw = s.PixelWidth; sh = s.PixelHeight; px = new byte[sw * sh * 4]; s.CopyPixels(px, sw * 4, 0);
            }
            for (int y = 0; y < ih; y++)
                for (int x = 0; x < iw; x++)
                {
                    int o = ((y + m) * w + x + m) * 4;
                    if (px == null) { v[o] = flat.B; v[o + 1] = flat.G; v[o + 2] = flat.R; }
                    else
                    {
                        int i = (Math.Min(y, sh - 1) * sw + Math.Min(x, sw - 1)) * 4;
                        v[o] = px[i]; v[o + 1] = px[i + 1]; v[o + 2] = px[i + 2];
                    }
                    v[o + 3] = 255;
                }
            for (int pass = 0; pass < 3; pass++) { v = Blur(v, w, h, 11, 4, w); v = Blur(v, h, w, 11, w * 4, h); }

            var outp = new byte[w * h * 4];
            for (int i = 0; i < outp.Length; i++) outp[i] = (byte)Math.Min(v[i / 4 * 4 + 3], v[i] + .5f);
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, outp, w * 4);
            b.Freeze(); return b;
        }

        // Promedio móvil a lo largo de "n" muestras separadas por "step", en "lines" filas.
        static float[] Blur(float[] s, int n, int lines, int r, int step, int width)
        {
            var d = new float[s.Length]; int next = step == 4 ? width * 4 : 4; float k = 1f / (2 * r + 1);
            for (int line = 0; line < lines; line++)
                for (int c = 0; c < 4; c++)
                {
                    int o = line * next + c; float sum = 0;
                    for (int i = 0; i <= r && i < n; i++) sum += s[o + i * step];
                    for (int i = 0; i < n; i++)
                    {
                        d[o + i * step] = sum * k;
                        if (i + r + 1 < n) sum += s[o + (i + r + 1) * step];
                        if (i - r >= 0) sum -= s[o + (i - r) * step];
                    }
                }
            return d;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int PrivateExtractIconsW(string f, int i, int cx, int cy, IntPtr[] h, int[] id, int n, int flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }

    /// Todo lo visual de un juego. Se carga en segundo plano.
    public class Art
    {
        public BitmapSource Wide, Tall, Logo, Icon, HaloWide, HaloTall;
        public Palette Palette;
        public string Name;

        public static Art Load(Game g)
        {
            var a = new Art { Name = g.Name };
            a.Wide = Pictures.Load(g.Hero, 0, 540);
            a.Tall = Pictures.Load(g.Cover, 540, 0);
            if (a.Wide != null) a.Logo = Pictures.Load(g.Logo, 560, 0);
            if (a.Wide == null && a.Tall == null) a.Icon = Pictures.Load(g.Header, 460, 0) ?? Pictures.IconOf(g.Image);
            var main = a.Wide ?? a.Tall ?? a.Icon;
            a.Palette = main == null ? Palette.Default : Palette.From(main);
            var flat = a.Palette.Shade(.55, .13);
            a.HaloWide = Pictures.Halo(a.Wide ?? a.Tall, flat, false);
            a.HaloTall = Pictures.Halo(a.Tall ?? a.Wide, flat, true);
            return a;
        }

        public static Brush Backdrop(Palette p)
        {
            var b = new LinearGradientBrush(p.Shade(.48, .11), p.Shade(.24, .06), 90); b.Freeze(); return b;
        }
    }

    /// Un juego en la cuadrícula.
    public class Tile : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        bool loaded, shown = true;

        public Tile(Game g) { Game = g; Key = Normalize(g.Name); }
        public Game Game { get; private set; }
        public string Name { get { return Game.Name; } }
        public string Key { get; private set; }
        public long LastPlayed { get; set; }
        public BitmapSource Cover { get; private set; }
        public BitmapSource Icon { get; private set; }
        public Brush Tint { get; private set; }
        public bool HasCover { get { return Cover != null; } }
        public Visibility Visible { get { return shown ? Visibility.Visible : Visibility.Collapsed; } }
        public bool Shown { get { return shown; } set { if (shown != value) { shown = value; Changed("Visible"); } } }

        public bool Loaded { get { return loaded; } }
        public void Load(int width)
        {
            loaded = true;
            Cover = Pictures.Load(Game.Cover, width, 0);
            if (Cover != null) { Changed("Cover"); Changed("HasCover"); return; }
            Icon = Pictures.Load(Game.Header, 300, 0) ?? Pictures.IconOf(Game.Image);
            Tint = Art.Backdrop(Icon == null ? Palette.Default : Palette.From(Icon));
            Changed("Icon"); Changed("Tint");
        }

        void Changed(string p) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(p)); }

        /// "Overcooked! 2" y "overcooked 2" quedan iguales; tampoco importan las tildes.
        public static string Normalize(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s.Normalize(NormalizationForm.FormD))
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }

    /// El fondo de escritorio de cada pantalla, para reconocerlas de un vistazo.
    public static class Wallpaper
    {
        // Solo para pruebas.
        internal static Func<string, BitmapSource> Override;

        public static Dictionary<string, BitmapSource> Load(IEnumerable<DisplayInfo> displays)
        {
            var result = new Dictionary<string, BitmapSource>();
            if (Override != null) { foreach (var d in displays) { var o = Override(d.Id); if (o != null) result[d.Id] = o; } return result; }
            var files = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
            IDesktopWallpaper dw = null;
            try { dw = (IDesktopWallpaper)new DesktopWallpaper(); } catch (Exception) { }
            string common = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", "") as string;
            foreach (var d in displays)
            {
                string file = null;
                if (dw != null) try { file = dw.GetWallpaper(d.Id); } catch (Exception) { }
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) file = common;
                if (string.IsNullOrEmpty(file)) continue;
                BitmapSource b;
                if (!files.TryGetValue(file, out b)) files[file] = b = Pictures.Load(file, 720, 0);
                if (b != null) result[d.Id] = b;
            }
            return result;
        }

        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
            [return: MarshalAs(UnmanagedType.LPWStr)]
            string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        }
        [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaper { }
    }
}
