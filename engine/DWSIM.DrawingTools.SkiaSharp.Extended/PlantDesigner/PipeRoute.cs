using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DWSIM.Drawing.SkiaSharp.PlantDesigner
{
    /// <summary>
    /// A section of a pipe segment's hydraulic profile, as the route conversion sees it: a straight run with its length,
    /// rise and direction in plan, or a fitting on the point where it sits. The host maps its own sections to these and
    /// back, and keeps everything else a section has by the key.
    /// </summary>
    public sealed class RouteSection
    {
        /// <summary>The key of the profile section this one comes from; 0 for a new section.</summary>
        public int Key;
        /// <summary>A new section that takes the other data (roughness, wall conductivity) of this profile section; 0 for none.</summary>
        public int CopyOf;
        /// <summary>The section type of the profile: <see cref="PipeRoute.Straight"/> or the name of a fitting.</summary>
        public string Type = PipeRoute.Straight;
        public int Quantity = 1;
        public int Increments = 10;
        public string Material = "Carbon Steel";
        /// <summary>The length along the pipe of one repetition, m.</summary>
        public double Length;
        /// <summary>The rise of one repetition, m (negative going down).</summary>
        public double Rise;
        /// <summary>The direction in plan, degrees from +X towards +Y.</summary>
        public double Azimuth;
        /// <summary>The outer and inner diameters, m.</summary>
        public double OuterDiameter = 0.060325, InnerDiameter = 0.0492506;

        public bool IsStraight { get { return PipeRoute.IsStraight(Type); } }

        public RouteSection Clone() { return (RouteSection)MemberwiseClone(); }

        public override string ToString()
        {
            var ci = CultureInfo.InvariantCulture;
            return IsStraight
                ? string.Format(ci, "{0} x straight {1:0.###} m, rise {2:0.###} m, azimuth {3:0.#} deg", Quantity, Length, Rise, Azimuth)
                : string.Format(ci, "{0} x {1}", Quantity, Type);
        }
    }

    /// <summary>What a conversion of a drawing to a profile found.</summary>
    public sealed class RouteReport
    {
        /// <summary>Why the drawing can't become a profile; empty when it can.</summary>
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        /// <summary>The elbows the conversion added at corners that didn't have a bend.</summary>
        public int ElbowsAdded;

        public bool Ok { get { return Errors.Count == 0; } }

        public override string ToString()
        {
            return string.Join(" ", Errors.Concat(Warnings));
        }
    }

    /// <summary>
    /// The route of a pipe segment as a plant drawing, and back. The drawing has one leg for each repetition of a straight
    /// section and an item for each fitting on the point where it sits; the inlet and the outlet are tagged on their
    /// points. Back from the drawing, the route has to be a single line: the fittings come from the items, every corner
    /// without a bend gets an elbow, and the collinear legs of one section join again.
    /// </summary>
    public static class PipeRoute
    {
        public const string Straight = "Tubulaosimples";
        public const string InletTag = "Inlet", OutletTag = "Outlet";
        public const string Elbow45 = "Elbow 45 dg [1]", Elbow90 = "Elbow 90 dg [0]", Elbow180 = "Elbow 180 dg [2]";

        /// <summary>Points and lengths closer than this are the same, m.</summary>
        private const double Tol = 1e-6;
        /// <summary>Directions that differ by less than this make a straight line, degrees.</summary>
        internal const double CornerDeg = 0.5;

        /// <summary>The names the profile has used for a straight section.</summary>
        public static bool IsStraight(string type)
        {
            return string.IsNullOrEmpty(type) || type == Straight || type == "Straight Tube Section" || type == "Straight Tube" || type == "Tubulação Simples";
        }

        /// <summary>A fitting that turns the line (an elbow or a bend), so that a corner holding it needs no other.</summary>
        public static bool IsBend(string type)
        {
            var t = (type ?? "").ToLowerInvariant();
            return t.Contains("elbow") || t.Contains("bend");
        }

        /// <summary>The symbol a fitting of the profile is drawn with, on the pipe itself.</summary>
        public static ItemGlyph GlyphOf(string type)
        {
            var t = (type ?? "").ToLowerInvariant();
            if (IsBend(t)) return t.Contains("180") ? ItemGlyph.Return : ItemGlyph.Elbow;
            if (IsFixedDeltaP(t) || t.Contains("delta-p") || t.Contains("orifice")) return ItemGlyph.Restriction;
            if (t.Contains("check")) return ItemGlyph.CheckValve;
            if (t.Contains("angle")) return ItemGlyph.AngleValve;
            if (t.Contains("butterfly")) return ItemGlyph.ButterflyValve;
            if (t.Contains("ball")) return ItemGlyph.BallValve;
            if (t.Contains("globe") || t.Contains("poppet")) return ItemGlyph.GlobeValve;
            if (t.Contains("valve")) return ItemGlyph.GateValve;
            if (t.Contains("tee")) return ItemGlyph.Tee;
            if (t.Contains("reduction") || t.Contains("contraction") || t.Contains("reducer")) return ItemGlyph.Reducer;
            if (t.Contains("expansion") || t.Contains("expander")) return ItemGlyph.Expander;
            if (t.Contains("inlet") || t.Contains("entrance")) return ItemGlyph.Entrance;
            if (t.Contains("exit") || t.Contains("outlet")) return ItemGlyph.Exit;
            return ItemGlyph.Fitting;
        }

        /// <summary>The fitting whose inner diameter holds a fixed pressure drop, Pa.</summary>
        public static bool IsFixedDeltaP(string type) { return (type ?? "").Contains("[27]"); }

        /// <summary>The elbow for a change of direction of the given angle, degrees.</summary>
        public static string ElbowFor(double angleDeg)
        {
            return angleDeg <= 60.0 ? Elbow45 : angleDeg <= 135.0 ? Elbow90 : Elbow180;
        }

        /// <summary>The fitting's name without the number the fittings table gives it ("Gate Valve (Open)").</summary>
        public static string ShortName(string type)
        {
            var t = type ?? "";
            int i = t.LastIndexOf('[');
            return (i > 0 ? t.Substring(0, i) : t).Trim();
        }

        public static string BlockOf(int key) { return key > 0 ? "S" + key.ToString(CultureInfo.InvariantCulture) : ""; }

        public static int KeyOf(string block)
        {
            int k;
            return !string.IsNullOrEmpty(block) && block[0] == 'S' && int.TryParse(block.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out k) ? k : 0;
        }

        /// <summary>The pen a straight section is drawn with.</summary>
        public static PipePen PenOf(RouteSection s)
        {
            return new PipePen
            {
                PipeType = "Section",
                Size = (s.OuterDiameter / 0.0254).ToString("0.###", CultureInfo.InvariantCulture) + "\" OD",
                OuterDiameterM = s.OuterDiameter,
                InnerDiameterM = s.InnerDiameter,
                Material = s.Material ?? "",
            };
        }

        /// <summary>The horizontal direction of an azimuth, degrees.</summary>
        internal static V3 Heading(double azimuthDeg)
        {
            double a = azimuthDeg * Math.PI / 180.0;
            double c = Math.Cos(a), s = Math.Sin(a);
            // the axes come out exact, so that a route along them stays on the grid
            if (Math.Abs(c) < 1e-12) c = 0.0;
            if (Math.Abs(s) < 1e-12) s = 0.0;
            return new V3(c, s, 0.0);
        }

        /// <summary>
        /// The drawing of a profile: the sections in order from the inlet at <paramref name="start"/>, on a cube grid of
        /// the given edge with its level 0 at the inlet's elevation.
        /// </summary>
        public static PlantDrawing ToDrawing(IList<RouteSection> sections, V3 start, double gridStep = 1.0)
        {
            var d = new PlantDrawing();
            d.Grid.StepH = gridStep; d.Grid.StepV = gridStep; d.Grid.BaseZ = start.Z; d.Grid.Level = 0;
            var first = sections.FirstOrDefault(s => s.IsStraight);
            if (first != null) d.Pen = PenOf(first);
            if (sections.Count == 0) return d;

            var v = d.AddVertex(start);
            v.Tag = InletTag;
            var p = start;
            foreach (var s in sections)
            {
                if (s.IsStraight)
                {
                    if (s.Length <= Tol) continue;
                    double rise = Math.Max(-s.Length, Math.Min(s.Length, s.Rise));
                    double h = Math.Sqrt(Math.Max(0.0, s.Length * s.Length - rise * rise));
                    var step = Heading(s.Azimuth) * h + new V3(0, 0, rise);
                    var pen = PenOf(s);
                    for (int q = 0; q < Math.Max(1, s.Quantity); q++)
                    {
                        p = p + step;
                        var w = d.AddVertex(p);
                        var leg = d.AddLeg(v.Id, w.Id, LegKind.Pipe, pen);
                        leg.BlockName = BlockOf(s.Key);
                        v = w;
                    }
                }
                else
                {
                    var item = d.AddItem(v.Id, s.Type);
                    item.BlockName = BlockOf(s.Key);
                    // a bend shows itself at its corner, so that only the other fittings are labelled
                    item.Tag = IsBend(s.Type) ? "" : ShortName(s.Type);
                }
            }
            if (d.Vertices.Count > 1) v.Tag = OutletTag;
            return d;
        }

        /// <summary>
        /// The profile of a drawing, from the inlet to the outlet. <paramref name="original"/> is the profile the drawing
        /// was made from (its sections by key), so that the sections that are still there keep their quantity and
        /// increments. Returns null, with the reasons in the report, when the drawing isn't a single line. With
        /// <paramref name="addElbows"/>, a new corner without a bend gets an elbow.
        /// </summary>
        public static List<RouteSection> FromDrawing(PlantDrawing d, IList<RouteSection> original, V3 previousStart, out V3 start, RouteReport report, bool addElbows = true)
        {
            start = previousStart;
            var byKey = new Dictionary<int, RouteSection>();
            // the place of each straight section among the straight ones, to tell the corners the profile already had
            var order = new Dictionary<int, int>();
            foreach (var s in original ?? new List<RouteSection>())
            {
                if (s.Key <= 0 || byKey.ContainsKey(s.Key)) continue;
                byKey[s.Key] = s;
                if (s.IsStraight) order[s.Key] = order.Count;
            }
            var used = new HashSet<int>();
            var result = new List<RouteSection>();

            if (d.Legs.Any(l => l.Kind != LegKind.Pipe))
                report.Errors.Add("The drawing has blocks inside the pipes. A pipe segment has its fittings on the points of the route.");
            var legs = d.Legs.Where(l => l.Kind == LegKind.Pipe).ToList();
            var onRoute = new HashSet<int>(legs.SelectMany(l => new[] { l.A, l.B }));

            if (legs.Count == 0)
            {
                // a profile of fittings only: they all stand on one point
                var points = d.Items.Select(i => i.Vertex).Distinct().ToList();
                if (points.Count == 0) { report.Errors.Add("The drawing is empty. Draw the route from the inlet to the outlet."); return null; }
                if (points.Count > 1) { report.Errors.Add("The fittings stand on points that a pipe doesn't join. Draw the route through them."); return null; }
                if (!report.Ok) return null;
                start = d.P(points[0]);
                foreach (var it in d.Items) result.Add(Fitting(it, byKey, used, d.Pen));
                return result;
            }

            var degree = new Dictionary<int, int>();
            foreach (var l in legs) { degree[l.A] = Deg(degree, l.A) + 1; degree[l.B] = Deg(degree, l.B) + 1; }
            var branches = degree.Where(kv => kv.Value > 2).Select(kv => kv.Key).ToList();
            if (branches.Count > 0)
                report.Errors.Add(string.Format(CultureInfo.InvariantCulture, "The route branches at {0} point(s). A pipe segment is a single line without tees.", branches.Count));
            if (d.Items.Any(i => !onRoute.Contains(i.Vertex)))
                report.Errors.Add("Some fittings stand on points off the route. Move them onto it or delete them.");
            var ends = degree.Where(kv => kv.Value == 1).Select(kv => kv.Key).ToList();
            if (branches.Count == 0 && ends.Count != 2)
                report.Errors.Add(ends.Count == 0 ? "The route closes on itself. A pipe segment goes from its inlet to its outlet." : "The route is in more than one piece. Join the pieces into one line.");
            if (!report.Ok) return null;

            // the inlet: the end tagged so, else the other end of the outlet, else where the first leg was drawn from
            int inlet;
            var tagged = ends.Where(e => d.Vertex(e).Tag == InletTag).ToList();
            var outlet = ends.Where(e => d.Vertex(e).Tag == OutletTag).ToList();
            var firstLeg = legs.OrderBy(l => l.Id).First();
            if (tagged.Count == 1) inlet = tagged[0];
            else if (outlet.Count == 1) inlet = ends.First(e => e != outlet[0]);
            else if (ends.Contains(firstLeg.A)) inlet = firstLeg.A;
            else if (ends.Contains(firstLeg.B)) inlet = firstLeg.B;
            else inlet = ends.OrderBy(e => V3.Distance(d.P(e), previousStart)).First();

            // the walk from the inlet
            var path = new List<int> { inlet };
            var walk = new List<PlantLeg>();
            var left = new HashSet<int>(legs.Select(l => l.Id));
            int at = inlet;
            while (true)
            {
                var next = legs.FirstOrDefault(l => left.Contains(l.Id) && (l.A == at || l.B == at));
                if (next == null) break;
                left.Remove(next.Id);
                walk.Add(next);
                at = next.A == at ? next.B : next.A;
                path.Add(at);
            }
            if (left.Count > 0) { report.Errors.Add("The route is in more than one piece. Join the pieces into one line."); return null; }
            start = d.P(inlet);

            Func<int, V3> dir = i => d.P(path[i + 1]) - d.P(path[i]);
            double lastAzimuth = 0.0;
            int k = 0;
            while (k < walk.Count)
            {
                int vtx = path[k];
                var items = d.ItemsAt(vtx).ToList();
                var pen = walk[k].Pen;
                foreach (var it in items) result.Add(Fitting(it, byKey, used, pen));
                if (k > 0 && addElbows)
                {
                    // a corner between two straight sections that followed each other in the profile (with only fittings
                    // between them) was already there: it keeps what the profile had, often a change of slope without a bend
                    int ka = KeyOf(walk[k - 1].BlockName), kb = KeyOf(walk[k].BlockName), ia, ib;
                    bool existed = ka > 0 && kb > 0 && ka != kb && order.TryGetValue(ka, out ia) && order.TryGetValue(kb, out ib) && ib == ia + 1;
                    double ang = Angle(dir(k - 1), dir(k));
                    if (ang > CornerDeg && !existed && !items.Any(i => IsBend(i.Kind)))
                    {
                        result.Add(new RouteSection { Type = ElbowFor(ang), Quantity = 1, Increments = 1, Material = walk[k - 1].Pen.Material, OuterDiameter = walk[k - 1].Pen.OuterDiameterM, InnerDiameter = walk[k - 1].Pen.InnerDiameterM });
                        report.ElbowsAdded++;
                    }
                }

                // the run of legs that make one section: the same section, pen and direction, nothing on the points between
                int j = k;
                while (j + 1 < walk.Count && walk[j + 1].BlockName == walk[k].BlockName && !string.IsNullOrEmpty(walk[k].BlockName)
                       && walk[j + 1].Pen.SameAs(walk[k].Pen) && !d.ItemsAt(path[j + 1]).Any() && Angle(dir(j), dir(j + 1)) <= CornerDeg)
                    j++;
                result.Add(StraightOf(walk, path, d, k, j, byKey, used, ref lastAzimuth));
                k = j + 1;
            }
            foreach (var it in d.ItemsAt(path[path.Count - 1])) result.Add(Fitting(it, byKey, used, walk[walk.Count - 1].Pen));
            if (report.ElbowsAdded > 0)
                report.Warnings.Add(report.ElbowsAdded == 1 ? "An elbow was added at a corner without a bend." : string.Format(CultureInfo.InvariantCulture, "{0} elbows were added at corners without a bend.", report.ElbowsAdded));
            return result;
        }

        private static int Deg(Dictionary<int, int> m, int v) { int n; return m.TryGetValue(v, out n) ? n : 0; }

        /// <summary>The angle between two directions, degrees.</summary>
        internal static double Angle(V3 a, V3 b)
        {
            double la = a.Length, lb = b.Length;
            if (la < Tol || lb < Tol) return 0.0;
            double c = Math.Max(-1.0, Math.Min(1.0, V3.Dot(a, b) / (la * lb)));
            return Math.Acos(c) * 180.0 / Math.PI;
        }

        /// <summary>The section of a profile key the first time it shows; later copies of it become new sections.</summary>
        private static RouteSection Take(int key, Dictionary<int, RouteSection> byKey, HashSet<int> used, out bool copy)
        {
            copy = false;
            RouteSection o;
            if (key <= 0 || !byKey.TryGetValue(key, out o)) return null;
            if (used.Add(key)) return o;
            copy = true;
            return o;
        }

        private static RouteSection Fitting(PlantItem it, Dictionary<int, RouteSection> byKey, HashSet<int> used, PipePen pen)
        {
            bool copy;
            var o = Take(KeyOf(it.BlockName), byKey, used, out copy);
            var s = new RouteSection { Type = it.Kind, Quantity = 1, Increments = 1, Material = pen.Material, OuterDiameter = pen.OuterDiameterM, InnerDiameter = pen.InnerDiameterM };
            // the fixed pressure drop is kept in the inner diameter (Pa): a new one starts without a drop
            if (IsFixedDeltaP(it.Kind)) { s.OuterDiameter = 0.0; s.InnerDiameter = 0.0; }
            if (o != null && o.Type == it.Kind)
            {
                // a fitting that was there keeps its quantity and length; the fixed pressure drop keeps its drop
                if (copy) s.CopyOf = o.Key; else s.Key = o.Key;
                s.Quantity = o.Quantity; s.Increments = o.Increments; s.Length = o.Length; s.Rise = o.Rise;
                if (IsFixedDeltaP(it.Kind)) { s.OuterDiameter = o.OuterDiameter; s.InnerDiameter = o.InnerDiameter; }
            }
            return s;
        }

        private static RouteSection StraightOf(List<PlantLeg> walk, List<int> path, PlantDrawing d, int k, int j, Dictionary<int, RouteSection> byKey, HashSet<int> used, ref double lastAzimuth)
        {
            var pen = walk[k].Pen;
            bool copy;
            var o = Take(KeyOf(walk[k].BlockName), byKey, used, out copy);
            var s = new RouteSection { Type = Straight, Material = pen.Material, OuterDiameter = pen.OuterDiameterM, InnerDiameter = pen.InnerDiameterM };
            if (o != null) { if (copy) s.CopyOf = o.Key; else s.Key = o.Key; }

            int n = j - k + 1;
            var total = d.P(path[j + 1]) - d.P(path[k]);
            var one = d.P(path[k + 1]) - d.P(path[k]);
            bool repeats = n > 1 && o != null && !copy && o.Quantity == n;
            for (int i = k; i <= j && repeats; i++)
                if (Math.Abs((d.P(path[i + 1]) - d.P(path[i])).Length - one.Length) > Tol) repeats = false;
            var run = repeats ? one : total;
            s.Quantity = repeats ? n : 1;
            s.Length = Math.Round(run.Length, 9);
            s.Rise = Math.Round(run.Z, 9);

            double horizontal = Math.Sqrt(run.X * run.X + run.Y * run.Y);
            if (horizontal > Tol)
            {
                double az = Math.Atan2(run.Y, run.X) * 180.0 / Math.PI;
                if (az < 0) az += 360.0;
                s.Azimuth = Math.Round(az, 9) % 360.0;
            }
            else s.Azimuth = o != null ? o.Azimuth : lastAzimuth;
            lastAzimuth = s.Azimuth;

            // a section that was there keeps its increments; a new one gets about one per metre, between 5 and 50
            s.Increments = o != null && !copy ? o.Increments : Math.Max(5, Math.Min(50, (int)Math.Ceiling(s.Length)));
            return s;
        }
    }
}
