using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace ScreenManagement
{
    /// Cuentas para acomodar las pantallas: pegadas, sin montarse y con la principal en (0, 0).
    public static class Layout
    {
        /// Cómo quedan si sueltan `id` con su esquina en `wanted`.
        public static Dictionary<string, Rectangle> Drop(Dictionary<string, Rectangle> now, string id, Point wanted)
        {
            Rectangle seen; return Drop(now, id, wanted, out seen);
        }

        /// `seen` es dónde cae vista en el dibujo de ahora, antes de que las demás cierren el hueco que deja.
        internal static Dictionary<string, Rectangle> Drop(Dictionary<string, Rectangle> now, string id, Point wanted, out Rectangle seen)
        {
            seen = Rectangle.Empty; if (!now.ContainsKey(id)) return now; // la acaban de desconectar
            var me = now[id]; seen = me;
            if (now.Count < 2 || wanted == me.Location) return Primary(now, Principal(now));
            var rest = Rest(now, id); var groups = Groups(rest, 1); // tocarse solo en la esquina no basta
            int snap = Math.Min(me.Width, me.Height) / 9; // a esta distancia se alinea sola
            Spot best = null; var others = rest; var drift = Point.Empty;

            // Con las demás quietas: vale donde siga uniendo a todas.
            if (Groups(now, 0).Count == 1 && Free(me, rest)) best = new Spot { At = me.Location, Cost = Far(me.Location, wanted) - snap / 2 }; // moverla apenas no cuenta
            foreach (var s in Spots(rest, me.Size, wanted, snap))
            {
                var r = new Rectangle(s.At, me.Size);
                if ((best == null || s.Cost < best.Cost) && Free(r, rest) && groups.All(g => g.Any(k => Holds(r, rest[k])))) best = s;
            }
            // O las demás se juntan sin ella: es lo que pasa al sacar la del medio.
            if (groups.Count > 1)
            {
                var closed = Join(rest); var d = Drift(rest, closed, new Rectangle(wanted, me.Size));
                foreach (var s in Spots(closed, me.Size, Move(wanted, d), snap))
                    if ((best == null || s.Cost < best.Cost) && Free(new Rectangle(s.At, me.Size), closed)) { best = s; others = closed; drift = d; }
            }
            seen = new Rectangle(best.At.X - drift.X, best.At.Y - drift.Y, me.Width, me.Height);
            return Finish(now, others, id, new Rectangle(best.At, me.Size), Principal(now));
        }

        /// Cómo quedan si `id` pasa a medir `size` (otra resolución, o girada).
        public static Dictionary<string, Rectangle> Resize(Dictionary<string, Rectangle> now, string id, Size size)
        {
            if (!now.ContainsKey(id)) return now; // la acaban de desconectar
            string main = Principal(now);
            if (now[id].Size == size) return Primary(now, main);
            var done = new Dictionary<string, Rectangle>(); done[id] = new Rectangle(now[id].Location, size);
            var turn = new Queue<string>(); turn.Enqueue(id);
            while (done.Count < now.Count)
            {
                // Cada una sigue a la vecina por la que está pegada, empezando por las que tocan a `id`.
                string p = turn.Count > 0 ? turn.Dequeue() : null;
                var next = now.Where(x => !done.ContainsKey(x.Key) && (p == null || Contact(x.Value, now[p]) >= 0));
                if (p == null) { next = next.Take(1); p = id; }
                else next = next.OrderByDescending(x => Contact(x.Value, now[p]));
                foreach (var c in next.ToList())
                {
                    done[c.Key] = Fit(done, new Rectangle(Follow(now[p], done[p], c.Value), c.Value.Size), done[p], Side(now[p], c.Value));
                    turn.Enqueue(c.Key);
                }
            }
            return Finish(now, done, id, done[id], main);
        }

        /// Cómo quedan las demás si se apaga `id`. Si era la principal, pasa a serlo la más cercana.
        public static Dictionary<string, Rectangle> Without(Dictionary<string, Rectangle> now, string id)
        {
            if (!now.ContainsKey(id)) return now; // la acaban de desconectar
            var rest = Rest(now, id); if (rest.Count == 0) return rest;
            string main = Principal(now); var me = now[id];
            if (main == id) main = rest.OrderBy(x => Gap(x.Value, me)).ThenByDescending(x => Contact(x.Value, me)).First().Key;
            return Primary(Join(rest), main);
        }

        /// Cómo quedan si `id` es la principal: nadie se mueve respecto a las demás.
        public static Dictionary<string, Rectangle> Primary(Dictionary<string, Rectangle> now, string id)
        {
            if (!now.ContainsKey(id)) return now; // la acaban de desconectar
            var o = now[id].Location; return now.ToDictionary(x => x.Key, x => new Rectangle(x.Value.X - o.X, x.Value.Y - o.Y, x.Value.Width, x.Value.Height));
        }

        /// Con el teclado: cambia de puesto con la vecina de ese lado o, si no tiene, pasa a ese lado de la que toca.
        internal static Dictionary<string, Rectangle> Step(Dictionary<string, Rectangle> now, string id, int dx, int dy)
        {
            if (!now.ContainsKey(id)) return now; // la acaban de desconectar
            string main = Principal(now); var me = now[id]; if (now.Count < 2) return Primary(now, main);
            int side = dx > 0 ? 0 : dx < 0 ? 1 : dy > 0 ? 2 : 3;
            var near = now.Where(x => x.Key != id).OrderBy(x => Gap(x.Value, me)).ThenByDescending(x => Contact(x.Value, me)).ToList();
            foreach (var n in near.Where(x => Contact(x.Value, me) > 0 && Side(me, x.Value) == side))
            {
                var o = n.Value; var r = new Dictionary<string, Rectangle>(now);
                r[n.Key] = new Rectangle(dx > 0 ? me.Left : dx < 0 ? me.Right - o.Width : o.X, dy > 0 ? me.Top : dy < 0 ? me.Bottom - o.Height : o.Y, o.Width, o.Height);
                r[id] = new Rectangle(dx > 0 ? o.Right - me.Width : dx < 0 ? o.Left : me.X, dy > 0 ? o.Bottom - me.Height : dy < 0 ? o.Top : me.Y, me.Width, me.Height);
                if (r.All(a => r.All(b => a.Key == b.Key || !a.Value.IntersectsWith(b.Value))) && Groups(r, 1).Count == 1) return Primary(r, main);
                return Drop(now, id, Beside(o, me.Size, side));
            }
            var t = near[0].Value; if (Side(t, me) == side) return Primary(now, main); // ya está de ese lado
            return Drop(now, id, Beside(t, me.Size, side));
        }

        // ---------- Piezas ----------

        class Spot { public Point At; public int Cost; }

        /// La que está en (0, 0).
        static string Principal(Dictionary<string, Rectangle> r)
        {
            return r.OrderBy(x => x.Value.Location == Point.Empty ? 0 : x.Value.Contains(Point.Empty) ? 1 : 2).First().Key;
        }

        static Dictionary<string, Rectangle> Rest(Dictionary<string, Rectangle> r, string id) { return r.Where(x => x.Key != id).ToDictionary(x => x.Key, x => x.Value); }

        static Dictionary<string, Rectangle> Finish(Dictionary<string, Rectangle> now, Dictionary<string, Rectangle> others, string id, Rectangle me, string main)
        {
            return Primary(now.ToDictionary(x => x.Key, x => x.Key == id ? me : others[x.Key]), main);
        }

        static Point Move(Point p, Point d) { return new Point(p.X + d.X, p.Y + d.Y); }
        static Rectangle Move(Rectangle r, Point d) { return new Rectangle(Move(r.Location, d), r.Size); }
        static int Far(Point a, Point b) { return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y); }
        static bool Free(Rectangle r, Dictionary<string, Rectangle> others) { return !others.Values.Any(o => o.IntersectsWith(r)); }

        /// Borde que comparten: 0 si solo se tocan en la esquina, -1 si no se tocan.
        static int Contact(Rectangle a, Rectangle b)
        {
            int x = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), y = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
            return x < 0 || y < 0 ? -1 : x == 0 ? y : y == 0 ? x : Math.Min(x, y);
        }
        static bool Holds(Rectangle a, Rectangle b) { return Contact(a, b) * 8 >= Math.Min(Math.Min(a.Width, a.Height), Math.Min(b.Width, b.Height)); }

        /// Lo que separa sus bordes.
        static int Gap(Rectangle a, Rectangle b)
        {
            return Math.Max(0, Math.Max(a.Left, b.Left) - Math.Min(a.Right, b.Right)) + Math.Max(0, Math.Max(a.Top, b.Top) - Math.Min(a.Bottom, b.Bottom));
        }

        /// De qué lado de `n` está `c`: 0 derecha, 1 izquierda, 2 abajo, 3 arriba.
        static int Side(Rectangle n, Rectangle c) { return c.Left >= n.Right ? 0 : c.Right <= n.Left ? 1 : c.Top >= n.Bottom ? 2 : 3; }

        /// A ese lado de `n` y centrada con ella.
        static Point Beside(Rectangle n, Size s, int side)
        {
            return new Point(side == 0 ? n.Right : side == 1 ? n.Left - s.Width : n.X + (n.Width - s.Width) / 2, side == 2 ? n.Bottom : side == 3 ? n.Top - s.Height : n.Y + (n.Height - s.Height) / 2);
        }

        /// Grupos de pantallas que se tocan con al menos `least` de borde.
        static List<List<string>> Groups(Dictionary<string, Rectangle> r, int least)
        {
            var list = new List<List<string>>(); var left = r.Keys.ToList();
            while (left.Count > 0)
            {
                var g = new List<string> { left[0] }; left.RemoveAt(0);
                for (int i = 0; i < g.Count; i++)
                    foreach (string k in left.Where(k => Contact(r[g[i]], r[k]) >= least).ToList()) { g.Add(k); left.Remove(k); }
                list.Add(g);
            }
            return list;
        }

        /// Sitios pegados a alguna de `placed`, con lo lejos que quedan de `wanted`. Los que no
        /// quedan alineados con nada pagan `snap` de más: así gana el alineado si está cerca.
        static IEnumerable<Spot> Spots(Dictionary<string, Rectangle> placed, Size s, Point wanted, int snap)
        {
            var xs = placed.Values.SelectMany(p => new[] { p.Left, p.Right }).Distinct().ToList();
            var ys = placed.Values.SelectMany(p => new[] { p.Top, p.Bottom }).Distinct().ToList();
            foreach (var n in placed.Values)
            {
                foreach (int x in new[] { n.Right, n.Left - s.Width })
                    foreach (var y in Stops(n.Top, n.Bottom, s.Height, wanted.Y, ys, snap))
                        yield return new Spot { At = new Point(x, y.Key), Cost = Math.Abs(x - wanted.X) + y.Value };
                foreach (int y in new[] { n.Bottom, n.Top - s.Height })
                    foreach (var x in Stops(n.Left, n.Right, s.Width, wanted.X, xs, snap))
                        yield return new Spot { At = new Point(x.Key, y), Cost = Math.Abs(y - wanted.Y) + x.Value };
            }
        }

        /// A lo largo de un borde: donde la soltaron, centrada, o a ras de alguna otra. Siempre queda borde para que pase el ratón.
        static IEnumerable<KeyValuePair<int, int>> Stops(int from, int to, int size, int wanted, List<int> edges, int snap)
        {
            int grip = Math.Min(to - from, size) / 4, lo = from - size + grip, hi = to - grip;
            int free = Math.Max(lo, Math.Min(hi, wanted));
            yield return new KeyValuePair<int, int>(free, Math.Abs(free - wanted) + snap);
            foreach (int v in edges.Concat(edges.Select(e => e - size)).Concat(new[] { from + (to - from - size) / 2 }))
                if (v >= lo && v <= hi) yield return new KeyValuePair<int, int>(v, Math.Abs(v - wanted));
        }

        /// Junta los grupos sueltos moviéndolos lo menos posible.
        static Dictionary<string, Rectangle> Join(Dictionary<string, Rectangle> r)
        {
            var groups = Groups(r, 1); var done = groups[0].ToDictionary(k => k, k => r[k]); groups.RemoveAt(0);
            while (groups.Count > 0)
            {
                List<string> next = null; var by = Point.Empty; int least = int.MaxValue;
                foreach (var g in groups)
                    foreach (string k in g)
                        foreach (var s in Spots(done, r[k].Size, r[k].Location, 0))
                        {
                            var d = new Point(s.At.X - r[k].X, s.At.Y - r[k].Y);
                            // Pasarse al otro lado de alguna solo si no hay más remedio.
                            int cost = s.Cost + (s.Cost >= least ? 0 : g.Sum(a => done.Count(b => Side(b.Value, r[a]) != Side(b.Value, Move(r[a], d)))) * 100000);
                            if (cost < least && g.All(a => Free(Move(r[a], d), done))) { least = cost; next = g; by = d; }
                        }
                foreach (string k in next) done[k] = Move(r[k], by);
                groups.Remove(next);
            }
            return done;
        }

        /// Cuánto se corrieron las de alrededor de `at` al juntarse; las más cercanas pesan más.
        static Point Drift(Dictionary<string, Rectangle> before, Dictionary<string, Rectangle> after, Rectangle at)
        {
            double x = 0, y = 0, sum = 0;
            foreach (var b in before)
            {
                double g = Gap(b.Value, at) + 40, w = 1 / (g * g); sum += w;
                x += w * (after[b.Key].X - b.Value.X); y += w * (after[b.Key].Y - b.Value.Y);
            }
            return new Point((int)Math.Round(x / sum), (int)Math.Round(y / sum));
        }

        /// Dónde queda `c`, pegada a `was`, cuando esa pasa a ser `now`.
        static Point Follow(Rectangle was, Rectangle now, Rectangle c)
        {
            int side = Side(was, c);
            return new Point(side == 0 ? now.Right + c.Left - was.Right : side == 1 ? now.Left - (was.Left - c.Left) : Along(was.Left, was.Width, now.Left, now.Width, c.Left, c.Width),
                side == 2 ? now.Bottom + c.Top - was.Bottom : side == 3 ? now.Top - (was.Top - c.Top) : Along(was.Top, was.Height, now.Top, now.Height, c.Top, c.Height));
        }

        static int Along(int was, int wasLength, int now, int nowLength, int at, int length)
        {
            if (nowLength == wasLength) return now + at - was;
            if (at == was) return now;                                                  // a ras por un lado
            if (at + length == was + wasLength) return now + nowLength - length;        // o por el otro
            return now - length + (int)Math.Round((double)(at + length - was) * (nowLength + length) / (wasLength + length)); // centrada sigue centrada
        }

        /// En `want` si cabe; si no, en el sitio más cercano, ojalá del mismo lado de su vecina.
        static Rectangle Fit(Dictionary<string, Rectangle> done, Rectangle want, Rectangle by, int side)
        {
            if (Free(want, done) && done.Values.Any(o => Contact(o, want) > 0)) return want;
            var at = Spots(done, want.Size, want.Location, 0).Where(s => Free(new Rectangle(s.At, want.Size), done))
                .OrderBy(s => s.Cost + (Side(by, new Rectangle(s.At, want.Size)) == side ? 0 : 100000)).First().At;
            return new Rectangle(at, want.Size);
        }
    }
}
