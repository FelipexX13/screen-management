using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenManagement
{
    /// Pruebas del gestor de pantallas. Los cambios van contra FakeScreens; a Windows solo
    /// se le pregunta (leer, CDS_TEST y SDC_VALIDATE), nunca se le aplica nada.
    static partial class Tests
    {
        static readonly string[] ManagerParts = { "mono-2", "mono-3", "mono-cuatro", "finales", "carreras", "choques", "errores", "desconectar", "panel-3", "panel-2", "panel-1", "prueba", "prueba-rara", "cuentas-azar", "secuencias",
            "foto-1", "foto-2", "foto-3", "foto-cuatro", "foto-seis", "foto-gemelos", "foto-sin-nombre", "foto-4k", "foto-vieja", "foto-un-modo", "foto-nombres-largos", "foto-muchos-hz", "foto-vertical-sola", "cuentas", "windows" };

        static bool Falls(List<ScreenMode> all, Func<ScreenMode, long> size) { return all.Zip(all.Skip(1), (a, b) => size(a) > size(b) || size(a) == size(b) && (!a.SameSize(b) || a.Hz > b.Hz)).All(x => x); }
        static void Manager(string part)
        {
            switch (part)
            {
                case "cuentas": Arranging(); break;
                case "cuentas-azar": ArrangingAtRandom(); break;
                case "secuencias": Sequences(); break;
                case "windows": RealWindows(); break;
                default: Panel(part); break;
            }
        }

        // ---------- Cuentas para acomodar ----------

        static Dictionary<string, Rectangle> Where(params object[] a)
        {
            var d = new Dictionary<string, Rectangle>();
            for (int i = 0; i < a.Length; i += 5) d[(string)a[i]] = new Rectangle((int)a[i + 1], (int)a[i + 2], (int)a[i + 3], (int)a[i + 4]);
            return d;
        }
        static string Say(Dictionary<string, Rectangle> d) { return d == null ? "null" : string.Join("  ", d.Select(x => x.Key + " " + x.Value.X + "," + x.Value.Y + " " + x.Value.Width + "x" + x.Value.Height)); }
        static bool Same(Dictionary<string, Rectangle> a, Dictionary<string, Rectangle> b) { return a.Count == b.Count && a.All(x => b.ContainsKey(x.Key) && b[x.Key] == x.Value); }

        /// Lo que siempre debe cumplirse, muevan lo que muevan.
        static string Wrong(Dictionary<string, Rectangle> before, Dictionary<string, Rectangle> after, string resized = null, Size size = new Size(), string off = null)
        {
            if (after == null) return "devuelve null";
            var left = before.Keys.Where(k => k != off).ToList();
            if (after.Count != left.Count || left.Any(k => !after.ContainsKey(k))) return "cambian las pantallas";
            foreach (var k in left)
                if (after[k].Size != (k == resized ? size : before[k].Size)) return k + " cambia de tamaño a " + after[k].Size;
            var bad = FakeScreens.Faults(after); if (bad.Count > 0) return string.Join(", ", bad);
            string main = before.First(x => x.Value.Location == Point.Empty).Key;
            return main != off && after[main].Location != Point.Empty ? "la principal deja de ser " + main : null;
        }

        // Por si el mapa todavía no la trae.
        static readonly System.Reflection.MethodInfo WithoutOne = typeof(Layout).GetMethod("Without");
        static Dictionary<string, Rectangle> Without(Dictionary<string, Rectangle> now, string id)
        {
            try { return (Dictionary<string, Rectangle>)WithoutOne.Invoke(null, new object[] { now, id }); }
            catch (System.Reflection.TargetInvocationException e) { throw e.InnerException; }
        }

        static void Arranging()
        {
            var turned = new Dictionary<string, Rectangle> { { "a", new Rectangle(0, 0, 1920, 1080) }, { "b", new Rectangle(1920, -200, 2560, 1440) }, { "c", new Rectangle(-1080, -400, 1080, 1920) } };
            for (int i = 0; i < 20; i++) turned = Layout.Resize(Layout.Resize(turned, "c", new Size(1920, 1080)), "c", new Size(1080, 1920));
            Check("girar y volver veinte veces no la va corriendo", Math.Abs(turned["c"].Y + 400) <= 2, "c pasó de -400 a " + turned["c"].Y);
            foreach (string s in new[] { "1", "2", "3" }.Concat(FakeScreens.Scenes))
            {
                FakeScreens.Use(s); var f = FakeScreens.Faults(Displays.GetAll().ToDictionary(d => d.Id, d => d.Bounds));
                Check("la escena de mentira \"" + s + "\" es válida", f.Count == 0, string.Join(", ", f));
            }

            var two = Where("a", 0, 0, 1920, 1080, "b", 1920, -200, 2560, 1440);
            var three = Where("a", 0, 0, 1920, 1080, "b", 1920, -200, 2560, 1440, "c", -1080, -400, 1080, 1920);
            Action<string, Dictionary<string, Rectangle>, string, Point, Func<Dictionary<string, Rectangle>, bool>> drop = (name, w, id, to, good) =>
            {
                Dictionary<string, Rectangle> r = null; string error = null;
                try { r = Layout.Drop(w, id, to); error = Wrong(w, r); } catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                Check("soltar: " + name, error == null && good(r), (error == null ? "" : error + "; ") + Say(r));
            };
            Func<Rectangle, Rectangle, bool> right = (x, y) => x.Left == y.Right, below = (x, y) => x.Top == y.Bottom;

            drop("en el mismo sitio no cambia nada", two, "b", new Point(1920, -200), r => Same(r, two));
            drop("en el mismo sitio, con tres", three, "c", new Point(-1080, -400), r => Same(r, three));
            drop("a la izquierda, ya pegada", two, "b", new Point(-2560, 0), r => right(r["a"], r["b"]) && Math.Abs(r["b"].Y) < 150);
            drop("a la izquierda, con hueco", two, "b", new Point(-2900, 40), r => right(r["a"], r["b"]) && Math.Abs(r["b"].Y - 40) < 150);
            drop("arriba, centrada", two, "b", new Point(-320, -1500), r => below(r["a"], r["b"]) && Math.Abs(r["b"].X + 320) < 150);
            drop("abajo", two, "b", new Point(-300, 1100), r => below(r["b"], r["a"]));
            drop("medio encima, hacia la derecha", two, "b", new Point(1200, -200), r => right(r["b"], r["a"]));
            drop("medio encima, hacia abajo", two, "b", new Point(-300, 800), r => below(r["b"], r["a"]));
            drop("justo encima de la otra", two, "b", new Point(-320, -180), r => true);
            drop("lejísimos", two, "b", new Point(90000, 100), r => right(r["b"], r["a"]));
            drop("lejísimos en diagonal: se tocan por un lado", two, "b", new Point(90000, 90000), r => true);
            drop("la principal al otro lado", two, "a", new Point(4480, 0), r => right(r["a"], r["b"]));
            drop("la principal encima de la otra", two, "a", new Point(2200, 100), r => true);
            drop("la del medio a la punta: las otras se juntan", three, "a", new Point(4480, 0), r => right(r["a"], r["b"]) && right(r["b"], r["c"]));
            drop("la de la punta entre las otras dos", three, "b", new Point(-1300, 0), r => true);
            drop("sola", Where("a", 0, 0, 1920, 1080), "a", new Point(500, 300), r => r["a"].Location == Point.Empty);
            drop("dos iguales, una sobre la otra exactamente", Where("a", 0, 0, 1920, 1080, "b", 1920, 0, 1920, 1080), "b", Point.Empty, r => true);

            Action<string, Dictionary<string, Rectangle>, string, Size, Func<Dictionary<string, Rectangle>, bool>> resize = (name, w, id, to, good) =>
            {
                Dictionary<string, Rectangle> r = null; string error = null;
                try { r = Layout.Resize(w, id, to); error = Wrong(w, r, id, to); } catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                Check("cambiar tamaño: " + name, error == null && good(r), (error == null ? "" : error + "; ") + Say(r));
            };
            resize("al mismo tamaño no cambia nada", three, "b", new Size(2560, 1440), r => Same(r, three));
            resize("girar la de la derecha: sigue a la derecha", two, "b", new Size(1440, 2560), r => right(r["b"], r["a"]));
            resize("girar la principal: la otra se acerca", two, "a", new Size(1080, 1920), r => right(r["b"], r["a"]));
            resize("girar la de la izquierda: sigue a la izquierda", three, "c", new Size(1920, 1080), r => right(r["a"], r["c"]) && right(r["b"], r["a"]));
            resize("bajar la resolución de la del medio: sin huecos a los lados", three, "a", new Size(1280, 720), r => right(r["a"], r["c"]) && right(r["b"], r["a"]));
            resize("subir la resolución de la del medio: nada se monta", three, "a", new Size(3840, 2160), r => right(r["a"], r["c"]) && right(r["b"], r["a"]));
            var stack = Where("a", 0, 0, 1920, 1080, "b", -320, -1440, 2560, 1440);
            resize("girar la de abajo: la otra sigue encima", stack, "a", new Size(1080, 1920), r => below(r["a"], r["b"]));
            resize("girar la de arriba: sigue encima", stack, "b", new Size(1440, 2560), r => below(r["a"], r["b"]));
            resize("una pequeña que apenas tocaba", Where("a", 0, 0, 1920, 1080, "b", 1920, 1000, 1920, 1080), "a", new Size(1280, 720), r => right(r["b"], r["a"]) || below(r["b"], r["a"]));
            resize("sola", Where("a", 0, 0, 1920, 1080), "a", new Size(1080, 1920), r => true);

            // Girar y volver a girar debería dejar todo como estaba.
            foreach (var c in new[] { new { N = "dos en fila", W = Where("a", 0, 0, 1920, 1080, "b", 1920, 0, 2560, 1440) }, new { N = "dos con alturas distintas", W = two }, new { N = "tres", W = three }, new { N = "una encima", W = stack } })
                foreach (string id in c.W.Keys)
                {
                    var was = c.W[id].Size; string say = "";
                    try { var r = Layout.Resize(Layout.Resize(c.W, id, new Size(was.Height, was.Width)), id, was); say = Same(r, c.W) ? "" : Say(c.W) + "  ->  " + Say(r); } catch (Exception e) { say = e.Message; }
                    Check("girar " + id + " y volver la deja igual (" + c.N + ")", Almost(say), say);
                }

            foreach (string id in three.Keys)
            {
                var r = Layout.Primary(three, id); var d = three[id].Location;
                Check("hacer principal a " + id + ": nadie se mueve respecto a las demás", r[id].Location == Point.Empty && three.All(x => r[x.Key].X == x.Value.X - d.X && r[x.Key].Y == x.Value.Y - d.Y && r[x.Key].Size == x.Value.Size), Say(r));
            }

            if (WithoutOne == null) Console.WriteLine("AVISO el mapa todavía no trae Layout.Without");
            else
                foreach (var c in new[] { new { N = "la de la punta", W = three, Id = "b" }, new { N = "la del medio, que es la principal", W = three, Id = "a" }, new { N = "la principal, con dos", W = two, Id = "a" }, new { N = "la otra, con dos", W = two, Id = "b" }, new { N = "la principal, con una encima", W = stack, Id = "a" } })
                {
                    Dictionary<string, Rectangle> r = null; string error; try { r = Without(c.W, c.Id); error = Wrong(c.W, r, off: c.Id); } catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                    Check("apagar " + c.N, error == null, (error == null ? "" : error + "; ") + Say(r));
                }

            // Si la desconectan justo antes de soltarla.
            var gone = new Dictionary<string, Action> { { "soltar", () => Layout.Drop(two, "z", new Point(5, 5)) }, { "cambiar tamaño", () => Layout.Resize(two, "z", new Size(800, 600)) }, { "hacer principal", () => Layout.Primary(two, "z") } };
            if (WithoutOne != null) gone["apagar"] = () => Without(two, "z");
            foreach (var t in gone)
            {
                string error = ""; try { t.Value(); } catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                Check(t.Key + " una pantalla que ya no está no revienta", error == "", error);
            }
            var intact = Where("a", 0, 0, 1920, 1080, "b", 1920, -200, 2560, 1440); Layout.Drop(two, "b", new Point(-3000, 0)); Layout.Resize(two, "a", new Size(800, 600)); Layout.Primary(two, "b"); if (WithoutOne != null) Without(two, "a");
            Check("las cuentas no tocan las posiciones de partida", Same(intact, two), Say(two));
        }

        static readonly Size[] Sizes = { new Size(1920, 1080), new Size(2560, 1440), new Size(3840, 2160), new Size(1366, 768), new Size(1080, 1920), new Size(1440, 2560), new Size(3440, 1440), new Size(800, 600), new Size(5120, 1440) };

        /// Un reparto válido cualquiera: cada pantalla nueva se pega a un lado de una que ya está.
        static Dictionary<string, Rectangle> AnyLayout(Random r, int count)
        {
            while (true)
            {
                var d = new Dictionary<string, Rectangle>(); int tries = 0;
                d["p0"] = new Rectangle(Point.Empty, Sizes[r.Next(Sizes.Length)]);
                while (d.Count < count && tries++ < 200)
                {
                    var by = d.Values.ElementAt(r.Next(d.Count)); var s = Sizes[r.Next(Sizes.Length)]; int side = r.Next(4);
                    int along = r.Next(3) == 0 ? 0 : side < 2 ? r.Next(1 - s.Height, by.Height) : r.Next(1 - s.Width, by.Width);
                    var n = new Rectangle(side == 0 ? by.Right : side == 1 ? by.Left - s.Width : by.Left + along, side == 2 ? by.Bottom : side == 3 ? by.Top - s.Height : by.Top + along, s.Width, s.Height);
                    if (d.Values.All(x => { var i = Rectangle.Intersect(x, n); return i.Width <= 0 || i.Height <= 0; })) d["p" + d.Count] = n;
                }
                if (d.Count == count && FakeScreens.Faults(d).Count == 0) return d;
            }
        }

        /// La posición válida más cercana a donde la soltaron, buscando a lo bruto.
        static double Nearest(List<Rectangle> others, Size s, Point to)
        {
            double best = double.MaxValue;
            foreach (var o in others)
                for (int side = 0; side < 4; side++)
                {
                    bool flat = side < 2; int fix = side == 0 ? o.Right : side == 1 ? o.Left - s.Width : side == 2 ? o.Bottom : o.Top - s.Height;
                    int min = (flat ? o.Top - s.Height : o.Left - s.Width) + 1, max = (flat ? o.Bottom : o.Right) - 1;
                    var along = new List<int> { flat ? to.Y : to.X };
                    foreach (var x in others) { along.Add(flat ? x.Top - s.Height : x.Left - s.Width); along.Add(flat ? x.Bottom : x.Right); along.Add(flat ? x.Top : x.Left); }
                    foreach (int v in along.Select(v => Math.Max(min, Math.Min(max, v))).Distinct())
                    {
                        var n = flat ? new Rectangle(fix, v, s.Width, s.Height) : new Rectangle(v, fix, s.Width, s.Height);
                        if (others.Any(x => { var i = Rectangle.Intersect(x, n); return i.Width > 0 && i.Height > 0; })) continue;
                        best = Math.Min(best, Far(n.Location, to));
                    }
                }
            return best;
        }
        static double Far(Point a, Point b) { double x = a.X - b.X, y = a.Y - b.Y; return Math.Sqrt(x * x + y * y); }

        static void ArrangingAtRandom()
        {
            var r = new Random(20261223); var clock = Stopwatch.StartNew(); long slow = 0;
            var bad = new List<string>(); int badCount = 0, drops = 0, odd = 0, sides = 0, sidesBad = 0; double worst = 0; string worstAt = "", sideAt = "", closeAt = ""; int closeDrops = 0, closeOdd = 0;
            Action<string> fail = s => { badCount++; if (bad.Count < 6) bad.Add(s); };
            while (clock.ElapsedMilliseconds < 5000)
            {
                var w = AnyLayout(r, 1 + r.Next(6)); string id = w.Keys.ElementAt(r.Next(w.Count));
                var all = Rectangle.Empty; foreach (var x in w.Values) all = Rectangle.Union(all, x);
                var to = r.Next(4) == 0 ? new Point(w[id].X + r.Next(-300, 300), w[id].Y + r.Next(-300, 300)) : new Point(r.Next(all.Left - 6000, all.Right + 3000), r.Next(all.Top - 4000, all.Bottom + 3000));
                string at = "Drop de " + id + " a " + to.X + "," + to.Y + " en [" + Say(w) + "]"; drops++;
                long t = Stopwatch.GetTimestamp(); Dictionary<string, Rectangle> d;
                try { d = Layout.Drop(w, id, to); } catch (Exception e) { fail(at + ": " + e.GetType().Name + " " + e.Message); continue; }
                slow = Math.Max(slow, Stopwatch.GetTimestamp() - t);
                string wrong = Wrong(w, d); if (wrong != null) { fail(at + " -> [" + Say(d) + "]: " + wrong); continue; }
                var others = w.Where(x => x.Key != id).ToList();
                if (others.Count > 0)
                {
                    // Solo si las demás siguen unidas sin ella: entonces no tienen por qué moverse entre sí.
                    var first = others[0].Value.Location; var rest = others.ToDictionary(x => x.Key, x => new Rectangle(x.Value.X - first.X, x.Value.Y - first.Y, x.Value.Width, x.Value.Height));
                    if (FakeScreens.Faults(rest).Count == 0)
                    {
                        var shift = new Point(d[others[0].Key].X - first.X, d[others[0].Key].Y - first.Y);
                        if (others.Any(x => d[x.Key].X - x.Value.X != shift.X || d[x.Key].Y - x.Value.Y != shift.Y)) { fail(at + " -> [" + Say(d) + "]: movió pantallas que nadie arrastró"); continue; }
                        double mine = Far(new Point(d[id].X - shift.X, d[id].Y - shift.Y), to), best = Nearest(others.Select(x => x.Value).ToList(), w[id].Size, to);
                        if (mine - best > worst) { worst = mine - best; worstAt = at + " -> [" + Say(d) + "], a " + (int)mine + " px y se podía a " + (int)best; }
                        bool close = w.Count <= 3 && new Rectangle(all.X - 2500, all.Y - 2500, all.Width + 3000, all.Height + 3000).Contains(to); if (close) closeDrops++;
                        if (mine > best + 250) { odd++; if (close && ++closeOdd == 1) closeAt = "; por ejemplo " + at + " -> [" + Say(d) + "], a " + (int)mine + " px y se podía a " + (int)best; }
                    }
                }
                // Otra resolución o girada.
                id = w.Keys.ElementAt(r.Next(w.Count)); var s = r.Next(2) == 0 ? new Size(w[id].Height, w[id].Width) : Sizes[r.Next(Sizes.Length)]; at = "Resize de " + id + " a " + s.Width + "x" + s.Height + " en [" + Say(w) + "]";
                try { d = Layout.Resize(w, id, s); } catch (Exception e) { fail(at + ": " + e.GetType().Name + " " + e.Message); continue; }
                wrong = Wrong(w, d, id, s); if (wrong != null) { fail(at + " -> [" + Say(d) + "]: " + wrong); continue; }
                foreach (var x in w.Where(x => x.Key != id && FakeScreens.Touch(x.Value, w[id])))
                {
                    var a = x.Value; var b = w[id]; var a2 = d[x.Key]; var b2 = d[id]; sides++;
                    bool kept = a.Left == b.Right ? a2.Left >= b2.Right : a.Right == b.Left ? a2.Right <= b2.Left : a.Top == b.Bottom ? a2.Top >= b2.Bottom : a2.Bottom <= b2.Top;
                    if (!kept) { sidesBad++; if (w.Count <= 3 && sideAt == "") sideAt = at + " -> [" + Say(d) + "]"; }
                }
                try { d = Layout.Primary(w, id); if (FakeScreens.Faults(d).Count > 0 || d[id].Location != Point.Empty) fail("Primary de " + id + " en [" + Say(w) + "] -> [" + Say(d) + "]"); } catch (Exception e) { fail("Primary: " + e.Message); }
                if (WithoutOne == null || w.Count < 2) continue;
                at = "Without de " + id + " en [" + Say(w) + "]";
                try { d = Without(w, id); wrong = Wrong(w, d, off: id); if (wrong != null) fail(at + " -> [" + Say(d) + "]: " + wrong); } catch (Exception e) { fail(at + ": " + e.GetType().Name + " " + e.Message); }
            }
            Check("repartos al azar: nunca se montan, se sueltan ni pierden la principal", badCount == 0, badCount + " de " + drops + (bad.Count > 0 ? "\n         " + string.Join("\n         ", bad) : ""));
            Check("queda cerca de donde la sueltan", closeOdd <= closeDrops / 20, closeOdd + " de " + closeDrops + " a más de 250 px de lo mejor posible, con hasta tres pantallas" + closeAt);
            Info("con hasta seis y soltándola lejísimos: " + odd + " de " + drops + "; la peor: " + worstAt);
            Check("al cambiar de tamaño, las vecinas siguen del mismo lado", sidesBad <= sides / 50, sidesBad + " de " + sides + (sideAt == "" ? "" : "; por ejemplo " + sideAt));
            Info("la cuenta más lenta: " + (slow * 1000.0 / Stopwatch.Frequency).ToString("0.0") + " ms");
        }

        // ---------- Muchos cambios seguidos ----------

        /// Los planes como los arma la ventana: todas las encendidas, cada una donde diga `where`.
        static List<ScreenPlan> PlanOf(Dictionary<string, Rectangle> where, string id, int turn, ScreenMode mode)
        {
            return where.Select(x => new ScreenPlan { Id = x.Key, At = x.Value.Location, Turn = x.Key == id ? turn : ScreenEngine.Now.Read(x.Key).Turn, Mode = x.Key == id ? mode : null }).ToList();
        }

        static void Sequences()
        {
            var f0 = FakeScreens.Use(3); string kept = f0.Text;
            Check("un plan vacío da error y no toca nada", f0.Apply(new List<ScreenPlan>()) != null && f0.Text == kept);
            var clock = Stopwatch.StartNew(); int steps = 0, seed = 0; var bad = new List<string>();
            var scenes = new[] { "1", "2", "3" }.Concat(FakeScreens.Scenes).ToArray();
            while (clock.ElapsedMilliseconds < 5000 && bad.Count < 5)
            {
                var r = new Random(++seed); string scene = scenes[seed % scenes.Length]; var f = FakeScreens.Use(scene); var trail = new List<string>();
                for (int i = 0; i < 40 && bad.Count < 5; i++, steps++)
                {
                    var on = Displays.GetAll(); var where = on.ToDictionary(d => d.Id, d => d.Bounds); string id = on[r.Next(on.Count)].Id; var now = f.Read(id); string what = "", error = null;
                    int op = f.Topology == Topology.Clone ? 8 : r.Next(10); // duplicadas no se cambian una por una
                    try
                    {
                        switch (op)
                        {
                            case 0: case 1:
                                int turn = r.Next(4) * 90; var m = now.Current; what = "girar " + id + " a " + turn;
                                error = f.Apply(PlanOf(Layout.Resize(where, id, turn % 180 == 0 ? new Size(m.Width, m.Height) : new Size(m.Height, m.Width)), id, turn, null)); break;
                            case 2:
                                m = now.Modes[r.Next(now.Modes.Count)]; what = "modo " + id + " " + m.Width + "x" + m.Height + "@" + m.Hz;
                                error = f.Apply(PlanOf(Layout.Resize(where, id, now.Turn % 180 == 0 ? new Size(m.Width, m.Height) : new Size(m.Height, m.Width)), id, now.Turn, m)); break;
                            case 3: what = "principal " + id; error = f.Apply(PlanOf(Layout.Primary(where, id), id, now.Turn, null)); break;
                            case 4: case 5:
                                var p = new Point(r.Next(-6000, 9000), r.Next(-5000, 5000)); what = "mover " + id + " a " + p.X + "," + p.Y;
                                error = f.Apply(PlanOf(Layout.Drop(where, id, p), id, now.Turn, null)); break;
                            case 6: case 7:
                                if (on.Count < 2 || WithoutOne == null) continue;
                                if (r.Next(3) == 0) id = on.First(d => d.Primary).Id;
                                what = "apagar " + id + (where[id].Location == Point.Empty ? ", que es la principal" : ""); error = f.Apply(PlanOf(Without(where, id), null, 0, null));
                                if (error == null && Displays.GetAll().Any(d => d.Id == id)) error = "sigue encendida"; break;
                            case 8: var t = r.Next(4) == 0 ? Topology.Clone : Topology.Extend; what = "" + t; error = f.SetTopology(t, null); break;
                            default:
                                var off = f.Off; if (off.Count == 0 || r.Next(2) == 0) { what = "solo " + id; error = f.SetTopology(Topology.Only, id); break; }
                                string dark = off[r.Next(off.Count)].Id; what = "encender " + dark; error = f.TurnOn(dark);
                                if (error == null && (f.Off.Count != off.Count - 1 || f.Off.Any(d => d.Id == dark))) error = "no encendió solo esa"; break;
                        }
                    }
                    catch (Exception e) { what += " (excepción)"; error = e.ToString(); }
                    trail.Add(what);
                    var wrong = FakeScreens.Faults(Displays.GetAll().ToDictionary(d => d.Id, d => d.Bounds));
                    if (error != null) wrong.Add("error: " + error);
                    wrong.AddRange(f.Broken);
                    foreach (var d in Displays.GetAll()) { var x = f.Read(d.Id); if (!x.Modes.Any(y => y.SameSize(x.Current) && y.Hz == x.Current.Hz)) wrong.Add(d.Id + " usa un modo que no está en su lista"); }
                    if (wrong.Count > 0) { bad.Add("escena " + scene + ", semilla " + seed + ", tras [" + string.Join(" > ", trail.Skip(Math.Max(0, trail.Count - 4))) + "]: " + string.Join("; ", wrong.Take(3))); break; }
                }
            }
            Check("cambios al azar seguidos: siempre queda un reparto válido", bad.Count == 0, steps + " cambios en " + seed + " tandas" + (bad.Count > 0 ? "\n         " + string.Join("\n         ", bad) : ""));
        }

        // ---------- Windows de verdad, solo mirando ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dev; public ushort spec, drv, size, extra; public uint fields; public int x, y; public uint turn, fix;
            public short color, duplex, yres, tt, collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form; public ushort logpx; public uint bpp, w, h, flags, hz, a, b, c, d, e, f, g, i;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsExW(string dev, int n, ref DevMode m, uint f);
        static DevMode Setting(string device, int n, out bool ok) { var m = new DevMode(); m.size = (ushort)Marshal.SizeOf(typeof(DevMode)); ok = EnumDisplaySettingsExW(device, n, ref m, 0); return m; }

        /// Foto de cómo está el escritorio real: si cambia durante las pruebas, algo se aplicó de verdad.
        static string RealDesktop()
        {
            Displays.Override = null;
            return string.Join(" | ", Displays.GetAll().Select(d => { bool ok; var now = Setting(d.Device, -1, out ok); var saved = Setting(d.Device, -2, out ok);
                return d.Id + " " + d.Bounds + " " + now.w + "x" + now.h + "@" + now.hz + " giro " + now.turn + " guardado " + saved.w + "x" + saved.h + "@" + saved.hz + " giro " + saved.turn; }));
        }

        static readonly Regex English = new Regex(@"\b(the|error occurred|failed|invalid|not found|exception|cannot|parameter|object reference|access denied|HRESULT)\b|0x[0-9a-f]{8}", RegexOptions.IgnoreCase);
        /// Null si el mensaje le sirve a una persona.
        /// Igual, salvo un píxel de redondeo que no se acumula (lo mira la prueba de las veinte vueltas).
        static bool Almost(string say)
        {
            var two = say.Split(new[] { "->" }, StringSplitOptions.None).Select(x => System.Text.RegularExpressions.Regex.Matches(x, @"-?\d+").Cast<System.Text.RegularExpressions.Match>().Select(m => int.Parse(m.Value)).ToList()).ToList();
            return say == "" || two.Count == 2 && two[0].Count == two[1].Count && two[0].Zip(two[1], (a, b) => Math.Abs(a - b)).Max() <= 1;
        }

        /// El motor de verdad, ensayando: Windows dice si lo aceptaría, sin aplicar nada.
        static void Rehearse(WindowsScreens e, List<DisplayInfo> list)
        {
            if (Environment.GetEnvironmentVariable("SIN_ENSAYO") != null) { Console.WriteLine("AVISO sin ensayos del motor real"); return; }
            MainWindow.Testing = WindowsScreens.DryRun = Extras.DryRun = true;
            Func<Func<string>, string> ask = a => { try { return a() ?? ""; } catch (Exception x) { return "REVENTÓ " + x.GetType().Name + ": " + x.Message; } };
            Func<string, bool> clear = s => !s.StartsWith("REVENTÓ") && BadMessage(System.Text.RegularExpressions.Regex.Replace(s, @" \(error -?\d+\)$", "")) == null;
            foreach (var d in list)
            {
                var s = e.Read(d.Id); if (s == null) continue; int light = e.ReadBrightness(d.Id), n = 0; var no = new List<string>(); var where = list.ToDictionary(x => x.Id, x => x.Bounds); var clock = Stopwatch.StartNew();
                foreach (var mode in s.Modes)
                    foreach (int turn in mode.SameSize(s.Current) ? new[] { 0, 90, 180, 270 } : new[] { 0 })
                    {
                        var size = turn % 180 == 0 ? new Size(mode.Width, mode.Height) : new Size(mode.Height, mode.Width); n++;
                        string r = ask(() => e.Apply(PlanOf(Layout.Resize(where, d.Id, size), d.Id, turn, mode))); if (r != "") no.Add(mode.Width + "x" + mode.Height + "@" + mode.Hz + " a " + turn + "°: " + r);
                    }
                Check("Windows acepta todo lo que ofrece la lista de " + d.Name, no.Count == 0, no.Count == 0 ? n + " combinaciones en " + clock.ElapsedMilliseconds + " ms" : no.Count + " de " + n + ": " + string.Join(" | ", no.Take(6)));
                var say = s.Scales.Select(p => p + " %: " + ask(() => e.SetScale(d.Id, p))).Concat(new[] { "solo esta: " + ask(() => e.SetTopology(Topology.Only, d.Id)) }); if (light >= 0) say = say.Concat(new[] { 0, 50, 100 }.Select(v => "brillo " + v + ": " + ask(() => e.SetBrightness(d.Id, v)))); if (s.CanHdr) say = say.Concat(new[] { "HDR: " + ask(() => e.SetHdr(d.Id, !s.Hdr)) });
                var wrong = say.Where(x => !x.EndsWith(": ")).ToList(); Check("escala, brillo, HDR y solo esta en " + d.Name, wrong.Count == 0, string.Join(" | ", wrong));
                foreach (var t in new Dictionary<string, Func<string>> { { "un modo inventado", () => e.Apply(PlanOf(where, d.Id, 0, new ScreenMode { Width = 1234, Height = 567, Hz = 99 })) }, { "un giro de 45°", () => e.Apply(PlanOf(where, d.Id, 45, null)) }, { "un sitio lejísimos", () => e.Apply(PlanOf(where.ToDictionary(x => x.Key, x => new Rectangle(new Point(99999, 99999), x.Value.Size)), d.Id, 0, null)) },
                    { "una escala de 137 %", () => e.SetScale(d.Id, 137) }, { "un brillo de 500", () => e.SetBrightness(d.Id, 500) }, { "HDR sin tenerlo", () => s.CanHdr ? "" : e.SetHdr(d.Id, true) } })
                {
                    string r = ask(t.Value); Check(t.Key + ": no revienta y se entiende", r == "" || clear(r), r == "" ? "lo da por bueno" : r);
                }
                Check("el brillo de " + d.Name + " no se movió", e.ReadBrightness(d.Id) == light);
            }
            foreach (var t in new Dictionary<string, Func<string>> { { "ninguna pantalla", () => e.Apply(new List<ScreenPlan>()) }, { "lista nula", () => e.Apply(null) }, { "una que no existe", () => e.Apply(new List<ScreenPlan> { new ScreenPlan { Id = "no existe" } }) }, { "solo una que no existe", () => e.SetTopology(Topology.Only, "no existe") }, { "encender una que no existe", () => e.TurnOn("no existe") } })
            {
                string r = ask(t.Value); Check(t.Key + ": lo explica", r != "" && clear(r), r);
            }
            foreach (var t in new[] { Topology.Extend, Topology.Clone }) { string r = ask(() => e.SetTopology(t, null)); Check(t + " con " + e.Connected + " conectadas: no revienta y se entiende", r == "" && e.Connected > 1 || clear(r), r); }
            Check("ninguna encendida sale como apagada", e.Off.All(o => list.All(d => d.Id != o.Id)), string.Join(", ", e.Off.Select(o => o.Name)));
            // Como si solo estuvieran encendidas esas: Windows dice si aceptaría cada grupo.
            var every = list.Concat(e.Off).ToList();
            for (int mask = 1; mask < 1 << Math.Min(every.Count, 5); mask++)
            {
                var some = every.Where((d, i) => (mask >> i & 1) == 1).ToList(); Func<string, bool> want = id => some.Any(d => d.Id == id); var all = Setup.Everything();
                Check("Windows acepta encender solo " + string.Join(" y ", some.Select(d => d.Name)), all.Lit(false, true, want).Paths.Length == some.Count && (all.Lit(false, true, want).Send(0) == 0 || all.Lit(false, false, want).Send(0) == 0));
            }
            foreach (var d in every) { string r = ask(() => e.TurnOn(d.Id)); Check("encender " + d.Name + (list.Contains(d) ? ", que ya lo está" : ", que está apagada"), r == "", r); }
            object now = e.Capture(); Check("anota cómo están", now != null); string back = ask(() => e.Restore(now)), kept = ask(() => e.Restore(null)), save = ask(() => e.Save());
            Check("volver, volver a lo guardado y guardar", back == "" && save == "" && (kept == "" || clear(kept)), back + " | " + kept + " | " + save);
            var many = new string[8]; System.Threading.Tasks.Parallel.For(0, 8, i => many[i] = ask(() => i % 2 == 0 ? e.SetTopology(Topology.Only, list[0].Id) : e.Restore(now))); Check("ocho pedidos a la vez no se pisan", many.All(x => x == ""), string.Join(" | ", many.Distinct()));
            Check("nada se aplicó de verdad", !Displays.Touched);
        }

        static string BadMessage(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "vacío";
            if (English.IsMatch(s)) return "tiene inglés o códigos: " + s;
            if (s.Contains("Todavía no está hecho")) return "sin hacer: " + s;
            return s.Length < 12 || !".!?".Contains(s.TrimEnd().Last()) ? "no es una frase completa: " + s : null;
        }

        static void RealWindows()
        {
            // El monitor virtual de GitHub no deja validar cambios: esto solo se prueba en un PC de verdad.
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") { Console.WriteLine("AVISO sin un monitor de verdad: esta parte se salta"); return; }
            Displays.Override = null; string before = RealDesktop(); var e = new WindowsScreens(); var list = Displays.GetAll();
            Info(before);
            Check("cuenta al menos las pantallas encendidas", e.Connected >= list.Count, e.Connected + " conectadas, " + list.Count + " encendidas");
            Info("modo: " + e.Topology);
            foreach (string id in new[] { "no existe", "", null, @"\\?\DISPLAY#INVENTADO" })
            {
                object r = "?"; string error = ""; try { r = e.Read(id); } catch (Exception x) { error = x.GetType().Name + ": " + x.Message; }
                Check("leer una pantalla que no existe (" + (id == null ? "null" : "\"" + id + "\"") + ") da null", error == "" && r == null, error);
            }
            foreach (var d in list)
            {
                var clock = Stopwatch.StartNew(); ScreenInfo s = null; string error = "";
                try { s = e.Read(d.Id); } catch (Exception x) { error = x.ToString(); }
                Check("lee " + d.Name, s != null, error == "" ? clock.ElapsedMilliseconds + " ms" : error); if (s == null) continue;
                bool ok; var now = Setting(d.Device, -1, out ok); int w = (int)(now.turn % 2 == 0 ? now.w : now.h), h = (int)(now.turn % 2 == 0 ? now.h : now.w);
                Info(d.Name + ": " + s.Current.Width + "x" + s.Current.Height + "@" + s.Current.Hz + ", recomendada " + (s.Best == null ? "?" : s.Best.Width + "x" + s.Best.Height + "@" + s.Best.Hz) + ", giro " + s.Turn + ", por " + s.Connection + ", " + s.Inches.ToString("0.0") + "\", escala " + s.Scale + " de [" + string.Join(" ", s.Scales) + "] recomendada " + s.BestScale + ", HDR " + s.CanHdr + "/" + s.Hdr);
                Info("modos: " + string.Join("  ", s.Modes.GroupBy(m => m.Width + "x" + m.Height).Select(g => g.Key + ": " + string.Join(" ", g.Select(m => m.Hz)))));
                Check("la resolución actual es la que dice Windows", s.Current.Width == w && s.Current.Height == h && s.Current.Hz == now.hz && s.Turn == now.turn * 90, now.w + "x" + now.h + "@" + now.hz + " giro " + now.turn);
                Check("la lista incluye la actual y la recomendada", s.Modes.Any(m => m.SameSize(s.Current) && m.Hz == s.Current.Hz) && s.Best != null && s.Modes.Any(m => m.SameSize(s.Best) && m.Hz == s.Best.Hz));
                Check("la lista no repite", s.Modes.GroupBy(m => m.Width + "x" + m.Height + "@" + m.Hz).All(g => g.Count() == 1));
                Check("la lista va de mayor a menor", Falls(s.Modes, x => (long)x.Width * x.Height) || Falls(s.Modes, x => x.Width * 100000L + x.Height));
                Check("no hay modos absurdos", s.Modes.All(m => m.Width >= 640 && m.Height >= 400 && m.Hz >= 20 && m.Hz <= 1000), string.Join(", ", s.Modes.Where(m => m.Hz < 20 || m.Width < 640).Select(m => m.Width + "x" + m.Height + "@" + m.Hz)));
                Check("la escala actual está entre las ofrecidas", s.Scales.Count == 0 || s.Scales.Contains(s.Scale) && s.Scales.Contains(s.BestScale) && s.Scales.SequenceEqual(s.Scales.OrderBy(x => x)));
                uint dx, dy; var mon = MonitorFromPoint(new System.Drawing.Point(d.Bounds.X + 5, d.Bounds.Y + 5), 2); GetDpiForMonitor(mon, 0, out dx, out dy);
                Check("la escala coincide con la que usa Windows", s.Scale == 0 || Math.Abs(s.Scale - dx * 100 / 96.0) < 1, s.Scale + " % y Windows usa " + dx * 100 / 96.0 + " %");
                clock.Restart(); int light = -2; try { light = e.ReadBrightness(d.Id); } catch (Exception x) { error = x.ToString(); }
                Check("lee el brillo o dice que no se puede", light >= -1 && light <= 100, light + " en " + clock.ElapsedMilliseconds + " ms " + error);
            }
            foreach (var t in new Dictionary<string, Func<string>> { { "escala", () => e.SetScale("no existe", 100) }, { "HDR", () => e.SetHdr("no existe", true) }, { "brillo", () => e.SetBrightness("no existe", 50) } })
            {
                string m = null, error = ""; try { m = t.Value(); } catch (Exception x) { error = x.GetType().Name + ": " + x.Message; }
                Check(t.Key + " de una pantalla que no existe: lo explica", error == "" && BadMessage(m) == null, error + BadMessage(m) + (error == "" && BadMessage(m) == null ? m : ""));
            }
            Rehearse(e, list);
            Check("el escritorio real sigue igual", RealDesktop() == before, RealDesktop());
        }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(System.Drawing.Point p, uint f);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    }
}
