using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DWSIM.Drawing.SkiaSharp.PlantDesigner
{
    /// <summary>One repetition of a straight section, walked from the inlet: where it starts and ends, m.</summary>
    public sealed class RouteRun
    {
        /// <summary>The place of the section in the route, from 0, and its key in the profile (0 for a new one).</summary>
        public int Index, Key;
        public V3 From, To;
        public double Length, Rise, Azimuth;

        /// <summary>The run in plan, m.</summary>
        public double Horizontal { get { return Math.Sqrt(Math.Max(0.0, Length * Length - Rise * Rise)); } }

        /// <summary>The direction in words: "east", "north-east", "up", "down", or "rising to the north" for a slope.</summary>
        public string Heading
        {
            get
            {
                if (Horizontal < 1e-6) return Rise >= 0 ? "up" : "down";
                var c = PipeRouteText.Compass(Azimuth);
                if (Math.Abs(Rise) < 1e-6) return c;
                return (Rise > 0 ? "rising to the " : "falling to the ") + c;
            }
        }
    }

    /// <summary>Runs of pipe that follow each other at one elevation, as the 2.5D view marks them.</summary>
    public sealed class LevelRun
    {
        /// <summary>The elevation from the inlet (level 0), and the absolute one, m.</summary>
        public double Elevation, Z;
        /// <summary>The length of pipe at that elevation, m.</summary>
        public double Length;
        /// <summary>The first and the last section of the run, from 0.</summary>
        public int First, Last;
    }

    /// <summary>
    /// The route of a pipe segment in words and numbers, for a route that is written or read as text (the AI Assistant's
    /// pipe route tools): directions by compass point, the walk of the legs from the inlet, the level runs, the elbows
    /// at new corners and the checks before a route goes into the profile.
    /// </summary>
    public static class PipeRouteText
    {
        static readonly string[] Points = { "east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east" };

        /// <summary>
        /// The azimuth of a direction written as a compass point ("E", "east", "NE", "north-east", "north east"), an axis
        /// ("+X", "-Y") or a number of degrees; <paramref name="vertical"/> is +1 for "up", -1 for "down" and 0 otherwise.
        /// False when the text isn't a direction.
        /// </summary>
        public static bool ParseDirection(string text, out double azimuth, out int vertical)
        {
            azimuth = 0; vertical = 0;
            var t = (text ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            if (t.Length == 0) return false;
            switch (t)
            {
                case "up": case "u": case "+z": case "z": case "cima": vertical = 1; return true;
                case "down": case "-z": case "baixo": vertical = -1; return true;
                case "+x": case "x": azimuth = 0; return true;
                case "+y": case "y": azimuth = 90; return true;
                case "-x": azimuth = 180; return true;
                case "-y": azimuth = 270; return true;
            }
            double deg;
            if (double.TryParse(t.Replace("deg", "").Replace("°", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out deg))
            {
                azimuth = Normal(deg);
                return true;
            }
            var d = t.Replace("-", "").Replace("_", "").Replace("north", "n").Replace("south", "s").Replace("east", "e").Replace("west", "w")
                 .Replace("norte", "n").Replace("sul", "s").Replace("leste", "e").Replace("oeste", "w");
            if (d.Length == 0 || d.Length > 2 || d.Any(ch => "nsew".IndexOf(ch) < 0)) return false;
            double x = 0, y = 0;
            foreach (var ch in d)
            {
                if (ch == 'n') y = 1; else if (ch == 's') y = -1; else if (ch == 'e') x = 1; else x = -1;
            }
            if (x == 0 && y == 0) return false;
            azimuth = Normal(Math.Atan2(y, x) * 180 / Math.PI);
            return true;
        }

        /// <summary>An angle in [0, 360), degrees.</summary>
        public static double Normal(double deg)
        {
            var a = deg % 360.0;
            if (a < 0) a += 360.0;
            return a >= 360.0 - 1e-9 ? 0.0 : a;
        }

        /// <summary>The compass point of an azimuth ("north-east"), or "azimuth 30 deg" when it isn't on one.</summary>
        public static string Compass(double azimuth)
        {
            var a = Normal(azimuth);
            var i = (int)Math.Round(a / 45.0) % 8;
            if (Math.Abs(a - i * 45.0) < 0.5 || Math.Abs(a - i * 45.0 - 360.0) < 0.5) return Points[i];
            return "azimuth " + a.ToString("0.#", CultureInfo.InvariantCulture) + " deg";
        }

        /// <summary>The straight runs of a route from its inlet at <paramref name="start"/>, one per repetition.</summary>
        public static List<RouteRun> Walk(IList<RouteSection> route, V3 start)
        {
            var runs = new List<RouteRun>();
            var p = start;
            for (int i = 0; i < route.Count; i++)
            {
                var s = route[i];
                if (!s.IsStraight || s.Length <= 1e-9) continue;
                double rise = Math.Max(-s.Length, Math.Min(s.Length, s.Rise));
                double h = Math.Sqrt(Math.Max(0.0, s.Length * s.Length - rise * rise));
                var step = PipeRoute.Heading(s.Azimuth) * h + new V3(0, 0, rise);
                for (int q = 0; q < Math.Max(1, s.Quantity); q++)
                {
                    var r = new RouteRun { Index = i, Key = s.Key, From = p, To = p + step, Length = s.Length, Rise = rise, Azimuth = s.Azimuth };
                    runs.Add(r);
                    p = r.To;
                }
            }
            return runs;
        }

        /// <summary>
        /// The level runs of a walk: the horizontal runs that follow each other at one elevation (the vertical and sloped
        /// runs between them end a level run). <paramref name="baseZ"/> is the elevation of level 0.
        /// </summary>
        public static List<LevelRun> LevelRuns(IList<RouteRun> runs, double baseZ)
        {
            var list = new List<LevelRun>();
            LevelRun cur = null;
            foreach (var r in runs)
            {
                bool level = Math.Abs(r.Rise) < 1e-6;
                if (!level) { cur = null; continue; }
                if (cur != null && Math.Abs(cur.Z - r.From.Z) < 1e-3)
                {
                    cur.Length += r.Length;
                    cur.Last = r.Index;
                    continue;
                }
                cur = new LevelRun { Z = r.From.Z, Elevation = r.From.Z - baseZ, Length = r.Length, First = r.Index, Last = r.Index };
                list.Add(cur);
            }
            return list;
        }

        /// <summary>
        /// The pairs of keys of the straight sections that follow each other in a profile, with only fittings between
        /// them: the corners the profile already had, which <see cref="AddElbows"/> leaves as they are.
        /// </summary>
        public static HashSet<long> Corners(IList<RouteSection> route)
        {
            var set = new HashSet<long>();
            RouteSection prev = null;
            foreach (var s in route)
            {
                if (!s.IsStraight) continue;
                if (prev != null && prev.Key > 0 && s.Key > 0) set.Add(Pair(prev.Key, s.Key));
                prev = s;
            }
            return set;
        }

        static long Pair(int a, int b) { return ((long)a << 32) | (uint)b; }

        /// <summary>
        /// Puts an elbow at each corner between two straight sections that doesn't have a bend among the fittings
        /// between them, as Apply to Profile does in the 2.5D view. A corner in <paramref name="existing"/> (see
        /// <see cref="Corners"/>) is left as it was. Returns the number of elbows added.
        /// </summary>
        public static int AddElbows(List<RouteSection> route, ICollection<long> existing)
        {
            int added = 0;
            int prev = -1;
            for (int i = 0; i < route.Count; i++)
            {
                var s = route[i];
                if (!s.IsStraight || s.Length <= 1e-9) continue;
                if (prev >= 0)
                {
                    var a = route[prev];
                    bool bend = false;
                    for (int j = prev + 1; j < i; j++) if (PipeRoute.IsBend(route[j].Type)) bend = true;
                    bool had = existing != null && a.Key > 0 && s.Key > 0 && existing.Contains(Pair(a.Key, s.Key));
                    double ang = PipeRoute.Angle(Direction(a), Direction(s));
                    if (ang > PipeRoute.CornerDeg && !bend && !had)
                    {
                        route.Insert(i, new RouteSection
                        {
                            Type = PipeRoute.ElbowFor(ang), Quantity = 1, Increments = 1, Material = a.Material,
                            OuterDiameter = a.OuterDiameter, InnerDiameter = a.InnerDiameter,
                        });
                        added++;
                        i++;
                    }
                }
                prev = i;
            }
            return added;
        }

        /// <summary>The direction of a straight section, a unit vector.</summary>
        static V3 Direction(RouteSection s)
        {
            double rise = Math.Max(-s.Length, Math.Min(s.Length, s.Rise));
            double h = Math.Sqrt(Math.Max(0.0, s.Length * s.Length - rise * rise));
            return PipeRoute.Heading(s.Azimuth) * h + new V3(0, 0, rise);
        }

        /// <summary>
        /// What keeps a route out of a profile: a straight section without a length, a rise larger than the length, a
        /// quantity below one, or an inner diameter that isn't smaller than the outer one. Empty when it is fine.
        /// The positions in the messages count from 1, as the profile's table does.
        /// </summary>
        public static List<string> Check(IList<RouteSection> route)
        {
            var errors = new List<string>();
            var ci = CultureInfo.InvariantCulture;
            if (route.Count == 0) errors.Add("The route doesn't have any section.");
            if (route.Count > 0 && !route.Any(s => s.IsStraight)) errors.Add("The route doesn't have any straight section.");
            for (int i = 0; i < route.Count; i++)
            {
                var s = route[i];
                var at = "Section " + (i + 1).ToString(ci) + " (" + (s.IsStraight ? "straight" : PipeRoute.ShortName(s.Type)) + ")";
                if (s.Quantity < 1) errors.Add(at + ": the quantity must be 1 or more.");
                if (s.IsStraight)
                {
                    if (!(s.Length > 0)) errors.Add(at + ": the length must be larger than zero.");
                    else if (Math.Abs(s.Rise) > s.Length + 1e-9)
                        errors.Add(string.Format(ci, "{0}: the rise ({1:0.###} m) can't be larger than the length ({2:0.###} m).", at, s.Rise, s.Length));
                }
                if (!PipeRoute.IsFixedDeltaP(s.Type) && !(s.OuterDiameter > s.InnerDiameter && s.InnerDiameter > 0))
                    errors.Add(string.Format(ci, "{0}: the inner diameter ({1:0.#} mm) must be larger than zero and smaller than the outer one ({2:0.#} mm).",
                        at, s.InnerDiameter * 1000, s.OuterDiameter * 1000));
            }
            return errors;
        }
    }
}
