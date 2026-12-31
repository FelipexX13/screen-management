using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace ScreenManagement
{
    /// El selector EN/ES: que cambie todo en el momento, que se recuerde y que el inglés también quepa.
    static partial class Tests
    {
        static List<string> Said(MainWindow w)
        {
            return Descendants<TextBlock>(w.Root).Where(t => t.IsVisible && t.Text != "" && !Inside<ListBox>(t)).Select(t => t.Text)
                .Concat(Descendants<FrameworkElement>(w.Root).Select(e => e.ToolTip as string).Where(s => !string.IsNullOrEmpty(s)))
                .Concat(Descendants<FrameworkElement>(w.Root).Where(e => !Inside<ListBox>(e)).Select(e => System.Windows.Automation.AutomationProperties.GetName(e)).Where(s => s != "")).ToList();
        }

        static void Speak(MainWindow w, string code) { w.Find<RadioButton>(code == "es" ? "LangEs" : "LangEn").IsChecked = true; Until(() => w.Ready, 5000); Pump(800); }

        /// La onda del cambio de idioma y las marcas que se deslizan: cuadros para mirarlas y que no dejen rastro.
        static void Transitions(MainWindow w)
        {
            if (!Motion.On) { Info("Windows tiene apagadas las animaciones: no hay nada que mirar"); return; }
            Func<int> waves = () => ((Grid)w.Root).Children.OfType<Image>().Count(i => "onda".Equals(i.Tag));
            Func<string, string, double> gap = (button, mark) => { var b = w.Find<RadioButton>(button); var k = w.Find<Border>(mark); return Math.Abs(b.TranslatePoint(new Point(b.ActualWidth / 2, 0), w.Root).X - k.TranslatePoint(new Point(k.ActualWidth / 2, 0), w.Root).X); };
            var clock = System.Diagnostics.Stopwatch.StartNew(); w.Find<RadioButton>("LangEn").IsChecked = true; long froze = clock.ElapsedMilliseconds;
            Check("la onda tapa el cambio desde el primer cuadro", waves() == 1);
            for (int i = 0; i < 6; i++) { Save(w.Root, 96, Path.Combine(dir, "onda-" + i + ".png")); Pump(70); }
            Pump(900); Check("la onda no deja nada encima", waves() == 0); Check("cambiar de idioma no congela la ventana", froze < 400, froze + " ms");
            Check("todos los textos terminan visibles y en su sitio", Descendants<TextBlock>(w.Root).Where(t => t.IsVisible && !Inside<ListBox>(t)).All(t => t.Opacity > .4 && Math.Abs(t.RenderTransform.Value.OffsetY) < .01));
            foreach (string code in new[] { "LangEs", "LangEn", "LangEs", "LangEn", "LangEs" }) { w.Find<RadioButton>(code).IsChecked = true; Pump(60); }
            Check("cambiar rápido no amontona ondas", waves() <= 1, waves() + ""); Pump(900);
            Check("y queda el último, limpio", waves() == 0 && Lang.Spanish && PlayText(w).StartsWith("Jugar en"), PlayText(w));
            Check("la marca del idioma queda sobre el elegido", gap("LangEs", "LangsMark") < 1); Check("la de la vista también", gap("ViewPlay", "ViewsMark") < 1);
            w.Find<RadioButton>("ByName").IsChecked = true; Pump(90); double half = gap("ByName", "OrderMark"); Pump(400);
            Check("la del orden se desliza y llega", half > 1 && gap("ByName", "OrderMark") < 1, "a mitad, a " + (int)half + " px"); w.Find<RadioButton>("Recent").IsChecked = true; Pump(400);
        }

        static void Languages(MainWindow w)
        {
            string xaml; using (var r = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("ui.xaml"))) xaml = r.ReadToEnd();
            var table = Enumerable.Range(0, Lang.Texts.GetLength(0)).Select(i => new { Key = Lang.Texts[i, 0], En = Lang.Texts[i, 1], Es = Lang.Texts[i, 2] }).ToList();
            var used = Regex.Matches(xaml, @"DynamicResource L\.(\w+)").Cast<System.Text.RegularExpressions.Match>().Select(x => x.Groups[1].Value).Distinct().ToList();
            var missing = used.Except(table.Select(t => t.Key)).ToList(); Check("todo texto del diseño está en la tabla", used.Count > 30 && missing.Count == 0, string.Join(", ", missing));
            Check("ninguno está repetido ni vacío", table.Select(t => t.Key).Distinct().Count() == table.Count && table.All(t => t.En.Trim() != "" && t.Es.Trim() != ""));

            Replug(List(Portrait, Laptop, Lg)); w.Choose(IdOf("Portal 2")); w.Pick("b"); Until(() => w.Ready, 5000); Pump(300);
            Check("empieza en el idioma del PC", w.Find<RadioButton>("LangEs").IsChecked == true && PlayText(w) == "Jugar en LG ULTRAGEAR", PlayText(w));
            // Palabras que solo salen en español: si alguna queda al cambiar, falta traducirla.
            var spanish = new Regex(@"[áéíóúñ¿¡]|\b(de|la|el|las|los|una|pantallas?|juegos?|jugar|para|con|en|que|más|Apagado|Encendido|principal|nativa|recomendado|hace|hoy|ayer)\b", RegexOptions.IgnoreCase);
            var bad = new List<string>(); var left = new List<string>(); var own = new HashSet<string>(fake.Select(g => g.Name)) { "Español", "EN" };
            Action<string> look = where => { foreach (string p in Problems(w)) bad.Add(where + ": " + p); if (!Lang.Spanish) foreach (string s in Said(w)) if (!own.Contains(s) && spanish.IsMatch(s)) left.Add(where + ": " + s); };

            var before = Said(w); string chosen = w.Current.Game.Id; Speak(w, "en");
            Check("cambia en el momento, sin perder el juego ni la pantalla", PlayText(w) == "Play on LG ULTRAGEAR" && w.Current.Game.Id == chosen && w.Map.SelectedId == "b", PlayText(w));
            Check("se guarda", Config.Load().Language == "en");
            foreach (var z in new[] { new Size(880, 600), new Size(1200, 760), new Size(1920, 1040) })
            {
                string at = z.Width + "x" + z.Height; w.Width = z.Width; w.Height = z.Height; Pump(250); look("jugar " + at);
                Save(w.Root, 96, Path.Combine(dir, "ingles-jugar-" + (int)z.Width + ".png"));
                w.Show(MainWindow.Stage.Opening); Pump(80); look("abriendo " + at); w.Show(MainWindow.Stage.Playing); Pump(80); look("jugando " + at);
                Check("no se cambia de idioma en plena partida, " + at, !w.Find<Border>("Langs").IsEnabled); w.Show(MainWindow.Stage.Idle); Pump(80);
                w.Find<TextBox>("Search").Text = "zzzz"; Pump(200); look("sin resultados " + at); w.Find<TextBox>("Search").Text = ""; Pump(100);
            }
            w.Width = 1200; w.Height = 760; w.Choose(chosen); w.Pick("b"); Speak(w, "es");
            var after = Said(w); Check("al volver al español todo queda como antes", before.OrderBy(x => x).SequenceEqual(after.OrderBy(x => x)), string.Join(" | ", before.Except(after).Concat(after.Except(before)).Take(8)));

            Transitions(w);
            // Con el vidrio de Windows 11: la onda le quita el fondo a la foto y tiene que devolverlo.
            w.Frost(); Pump(700); w.Find<RadioButton>("LangEn").IsChecked = true; Pump(120); Save(w.Root, 96, Path.Combine(dir, "onda-vidrio.png")); Pump(900);
            w.Find<RadioButton>("LangEs").IsChecked = true; Pump(900);
            var veil = ((Grid)w.Root).Background as System.Windows.Media.SolidColorBrush; Check("con vidrio, el fondo sigue translúcido tras cambiar de idioma", veil != null && veil.Color.A > 90 && veil.Color.A < 200, veil == null ? "sin fondo" : veil.Color.ToString());
            // La vista Pantallas, con el gestor simulado.
            Displays.Override = null; Wallpaper.Override = id => null; f = FakeScreens.Use(3); m = w; Announce(); w.SetView(true); m.Pick("b"); Settle(); Speak(w, "en"); Settle();
            foreach (var z in new[] { new Size(880, 600), new Size(1200, 760), new Size(1920, 1040) })
            {
                w.Width = z.Width; w.Height = z.Height; Pump(250);
                foreach (var d in Displays.GetAll()) { m.Pick(d.Id); Settle(); Pump(60); look("pantallas " + z.Width + ", " + d.Name); }
                Save(w.Root, 96, Path.Combine(dir, "ingles-pantallas-" + (int)z.Width + ".png"));
            }
            m.Pick("b"); Settle(); reply = null; Trial.Seconds = 8; Tap(TurnButtons()[1]); Until(() => Trial.Asking != null, 3000); Pump(300);
            var asks = Descendants<TextBlock>((DependencyObject)Trial.Asking.Content).Select(t => t.Text).ToList();
            Check("la pregunta también sale en inglés", asks.Contains("Does it look right?") && asks.Contains("Keep") && asks.Contains("Undo") && !asks.Any(s => spanish.IsMatch(s)), string.Join(" | ", asks));
            look("con la pregunta"); Tap(Option("Undo")); reply = "Keep"; Settle(); look("tras deshacer");
            Do(() => Tap(F<RadioButton>("ModeOnly"))); w.Width = 880; w.Height = 600; Pump(400); look("con dos apagadas"); Is("encender, en inglés", Dark(), "Laptop, Samsung, All"); m = null;
            Check("en inglés no queda nada en español", left.Count == 0, string.Join(" | ", left.Distinct().Take(20)));
            Check("en inglés nada se corta ni se monta", bad.Count == 0, string.Join(" | ", bad.Distinct().Take(20)));
        }
    }
}
