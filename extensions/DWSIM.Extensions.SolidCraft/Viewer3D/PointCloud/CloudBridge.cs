//    Copyright 2026 Daniel Wagner O. de Medeiros
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Drawing.SkiaSharp.PlantDesigner;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.UnitOperations.UnitOperations;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// A line of the field: one line of an extraction, or several whose ends meet, as one centre
    /// line in the frame of the plant (metres, Z up).
    /// </summary>
    public class FieldLine
    {
        public string Name;
        /// <summary>The lines of the extraction it is made of, from its start to its end.</summary>
        public List<string> Lines = new List<string>();
        public List<double[]> Path = new List<double[]>();
        /// <summary>For each leg of the path, the line of <see cref="Lines"/> it comes from.</summary>
        public List<int> Source = new List<int>();
        /// <summary>The outside radius the scan saw on each line of <see cref="Lines"/>, m.</summary>
        public List<double> Radii = new List<double>();
        /// <summary>The equipment of the extraction each end reaches.</summary>
        public string From, To;
        /// <summary>The flowsheet objects that equipment stands for, when the review says so.</summary>
        public List<string> FromObjects = new List<string>(), ToObjects = new List<string>();
        /// <summary>The tees the line starts at (it is their branch) and the ones other lines leave it by.</summary>
        public int BranchTees, RunTees;
        /// <summary>The clusters of points along the line that are not pipe: valves, flanges, supports.</summary>
        public int Fittings;
        /// <summary>The length the scan did not see between the lines that were joined, m.</summary>
        public double Gaps;

        public double Length
        {
            get
            {
                var sum = 0.0;
                for (var i = 0; i + 1 < Path.Count; i++) sum += CloudFit.Distance(Path[i], Path[i + 1]);
                return sum;
            }
        }

        public double Rise => Path.Count < 2 ? 0 : Path[Path.Count - 1][2] - Path[0][2];
    }

    /// <summary>The pipe of a stretch of a line: what the scan measured and the size of the table it stands for.</summary>
    public class LineSize
    {
        /// <summary>The diameter the scan saw, mm.</summary>
        public double Measured;
        /// <summary>The nominal size as the pipe table writes it ("4", "1 1/2").</summary>
        public string Nominal;
        public string Schedule;
        /// <summary>The outside and inside diameters of the bare pipe, m.</summary>
        public double OD, ID;
        /// <summary>The thickness of the insulation, mm.</summary>
        public double Insulation;
        /// <summary>True when the size is in the pipe table; else the wall is a guess.</summary>
        public bool InTable;

        public string Text()
        {
            return Nominal + "\" " + Schedule + (Insulation > 0 ? " with " + Insulation.ToString("0", CultureInfo.InvariantCulture) + " mm of insulation" : "");
        }
    }

    /// <summary>What the user chooses for the profile of a line. The scan only gives the outside diameter.</summary>
    public class ProfileOptions
    {
        /// <summary>The schedule of the pipe ("40", "80", "STD", "10S").</summary>
        public string Schedule = "40";
        /// <summary>The nominal size, when the one read from the scan is not the right one.</summary>
        public string Nominal;
        /// <summary>The thickness of the insulation, mm, when the one read from the scan is not the right one.</summary>
        public double? Insulation;
        /// <summary>True for a flow from the end of the line to its start.</summary>
        public bool Reversed;
        /// <summary>False leaves the tees out of the profile.</summary>
        public bool Tees = true;
    }

    /// <summary>The hydraulic profile of a line: the sections of a Pipe Segment, and what they add up to.</summary>
    public class LineProfile
    {
        public List<RouteSection> Route = new List<RouteSection>();
        /// <summary>Where the profile starts in the plant, m.</summary>
        public double[] Start = new double[3];
        /// <summary>The pipe of each stretch, in the order of the flow.</summary>
        public List<LineSize> Sizes = new List<LineSize>();
        public double Length, Rise;
        public int Elbows90, Elbows45, Tees, Reducers;
        public List<string> Notes = new List<string>();
    }

    /// <summary>A line of the field that joins two pieces of equipment the flowsheet also joins.</summary>
    public class LineProposal
    {
        public FieldLine Line;
        /// <summary>The Pipe Segment the profile would fill, or the stream a new Pipe Segment would take the place of.</summary>
        public string Target, TargetTag;
        /// <summary>pipe or stream.</summary>
        public string TargetKind;
        /// <summary>True when the flow goes from the end of the line to its start.</summary>
        public bool Reversed;
        public string FromTag, ToTag;
        /// <summary>What the Pipe Segment has now: its length and its rise (m) and its inside diameter (mm).</summary>
        public double? Length, Rise, Diameter;
    }

    /// <summary>
    /// The bridge from what an extraction found (see <see cref="CloudExtract"/>) to the simulation:
    /// the hydraulic profile of a line for a Pipe Segment, and the sizes of the equipment beside the
    /// ones the simulation has. Everything here only proposes; an object changes when the caller
    /// applies what the user accepted.
    /// </summary>
    public static partial class CloudBridge
    {
        /// <summary>A change of direction below this is not a bend, degrees.</summary>
        const double BendDeg = 22.5;

        /// <summary>The longest stretch the scan may have missed between two lines that are joined, m.</summary>
        const double MaxGap = 15;
        /// <summary>How far ahead of a free end a piece of equipment is still taken as where the line goes, m.</summary>
        const double Reach = 1.5;
        /// <summary>How near to a piece of equipment a free end has to stop to be taken as reaching it, m.</summary>
        const double Near = 1.0;

        // ---- the lines of the field ----

        class End
        {
            public int Line;
            public bool Last;
            public double[] At, Out;
            public double Radius;
        }

        /// <summary>
        /// The lines of an extraction in the frame of the plant, with the ones whose free ends meet
        /// joined into one. A gap the scan did not see is closed when the two ends have the same pipe
        /// and face each other on one axis, or point at one corner (a bend the scan missed). Without
        /// join, each line of the extraction stays alone.
        /// </summary>
        public static List<FieldLine> Lines(CloudExtraction x, Placement3D place, bool join = true)
        {
            var scale = place.Scale > 0 ? place.Scale : 1;
            var paths = new List<List<double[]>>();
            var lines = x.Lines.Where(l => l.Path != null && l.Path.Count >= 2).ToList();
            foreach (var l in lines)
                paths.Add(l.Path.Select(p => CloudScene.ToPlant(place, p[0] + x.Origin[0], p[1] + x.Origin[1], p[2] + x.Origin[2])).ToList());

            // the equipment each end reaches: the one the extraction named, else the one whose box holds the end
            var from = new string[lines.Count];
            var to = new string[lines.Count];
            for (var i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var n = l.Path.Count;
                from[i] = l.From ?? Holder(x, l.Path[0], Direction(l.Path[1], l.Path[0]), l.Radius);
                to[i] = l.To ?? Holder(x, l.Path[n - 1], Direction(l.Path[n - 2], l.Path[n - 1]), l.Radius);
                if (l.From == null && l.To == null && from[i] != null && from[i] == to[i]) from[i] = to[i] = null;
            }

            // the free ends, and the pairs of them that meet
            var ends = new List<End>();
            for (var i = 0; i < lines.Count; i++)
            {
                var p = paths[i];
                if (from[i] == null) ends.Add(new End { Line = i, Last = false, At = p[0], Out = Direction(p[1], p[0]), Radius = lines[i].Radius * scale });
                if (to[i] == null) ends.Add(new End { Line = i, Last = true, At = p[p.Count - 1], Out = Direction(p[p.Count - 2], p[p.Count - 1]), Radius = lines[i].Radius * scale });
            }
            var pairs = new List<Tuple<double, End, End>>();
            var corners = new Dictionary<Tuple<End, End>, double[]>();
            for (var i = 0; join && i < ends.Count; i++)
                for (var j = i + 1; j < ends.Count; j++)
                {
                    End a = ends[i], b = ends[j];
                    if (a.Line == b.Line) continue;
                    var d = CloudFit.Distance(a.At, b.At);
                    var r = Math.Max(a.Radius, b.Radius);
                    var touch = Math.Max(0.3, 5 * r);
                    var meets = d <= touch;
                    if (!meets && d <= MaxGap && Math.Abs(a.Radius - b.Radius) <= 0.15 * r)
                    {
                        // a gap: the two ends face each other along the line between them, the closer the looser
                        var across = Direction(a.At, b.At);
                        var facing = d <= 2.5 ? 0.966 : 0.9986;
                        meets = Dot(a.Out, across) > facing && Dot(b.Out, across) < -facing;
                        if (!meets)
                        {
                            // or a bend in the gap: the two ends point at the same corner
                            var corner = Corner(a, b, touch);
                            if (corner != null)
                            {
                                meets = true;
                                corners[Tuple.Create(a, b)] = corner;
                                corners[Tuple.Create(b, a)] = corner;
                            }
                        }
                    }
                    if (meets) pairs.Add(Tuple.Create(d, a, b));
                }
            var next = new Dictionary<End, End>();
            foreach (var pair in pairs.OrderBy(q => q.Item1))
            {
                if (next.ContainsKey(pair.Item2) || next.ContainsKey(pair.Item3)) continue;
                next[pair.Item2] = pair.Item3;
                next[pair.Item3] = pair.Item2;
            }

            var used = new bool[lines.Count];
            var result = new List<FieldLine>();
            Func<int, bool, End> endOf = (line, last) => ends.FirstOrDefault(e => e.Line == line && e.Last == last);
            for (var i = 0; i < lines.Count; i++)
            {
                if (used[i]) continue;
                // walk back to the line the chain starts with
                int first = i;
                var forward = true;
                var seen = new HashSet<int> { i };
                while (true)
                {
                    var e = endOf(first, !forward);
                    End other;
                    if (e == null || !next.TryGetValue(e, out other) || !seen.Add(other.Line)) break;
                    first = other.Line;
                    forward = other.Last;
                }
                var f = new FieldLine();
                int at = first;
                var along = forward;
                double[] turn = null;
                while (true)
                {
                    used[at] = true;
                    var l = lines[at];
                    var p = along ? paths[at] : Enumerable.Reverse(paths[at]).ToList();
                    var index = f.Lines.Count;
                    f.Lines.Add(l.Name);
                    f.Radii.Add(l.Radius * scale);
                    f.Fittings += l.Fittings;
                    f.RunTees += x.Lines.Count(o => o != l && o.Tees != null && o.Tees.Contains(l.Name));
                    if (index == 0)
                    {
                        f.From = along ? from[at] : to[at];
                        f.BranchTees = l.Tees?.Count ?? 0;
                        f.Path.Add(p[0]);
                    }
                    else
                    {
                        var gap = CloudFit.Distance(f.Path[f.Path.Count - 1], p[0]);
                        if (gap > 0.05)
                        {
                            // the stretch between two lines belongs to the one before
                            var before = f.Path[f.Path.Count - 1];
                            if (turn != null && CloudFit.Distance(before, turn) > 0.05 && CloudFit.Distance(turn, p[0]) > 0.05)
                            {
                                gap = CloudFit.Distance(before, turn) + CloudFit.Distance(turn, p[0]);
                                f.Path.Add(turn);
                                f.Source.Add(index - 1);
                            }
                            if (gap > Math.Max(0.3, 5 * f.Radii[index - 1])) f.Gaps += gap;
                            f.Path.Add(p[0]);
                            f.Source.Add(index - 1);
                        }
                    }
                    for (var k = 1; k < p.Count; k++)
                    {
                        f.Path.Add(p[k]);
                        f.Source.Add(index);
                    }
                    f.To = along ? to[at] : from[at];
                    var e = endOf(at, along);
                    End other;
                    if (e == null || !next.TryGetValue(e, out other) || used[other.Line]) break;
                    corners.TryGetValue(Tuple.Create(e, other), out turn);
                    at = other.Line;
                    along = !other.Last;
                }
                f.Name = string.Join(" + ", f.Lines);
                result.Add(f);
            }
            return result;
        }

        /// <summary>
        /// The equipment of the extraction a free end of a line reaches: the one whose box, grown by
        /// a few pipe radii, holds the end (the smallest one); else the first one the line would
        /// hit within <see cref="Reach"/> if it went on straight, or the one nearest to the end
        /// within <see cref="Near"/> (the scan missed the nozzle, or the last bend before it).
        /// </summary>
        static string Holder(CloudExtraction x, double[] end, double[] outward, double radius)
        {
            var grow = Math.Max(0.3, 4 * radius);
            string best = null;
            var volume = double.MaxValue;
            string ahead = null, beside = null;
            double nearest = Reach, closest = Near;
            foreach (var e in x.Equipment)
            {
                if (e.Min == null || e.Max == null || e.Minor) continue;
                var inside = true;
                var v = 1.0;
                double enter = 0, leave = double.MaxValue, away = 0;
                for (var k = 0; k < 3; k++)
                {
                    var off = Math.Max(0, Math.Max(e.Min[k] - end[k], end[k] - e.Max[k]));
                    away += off * off;
                    if (end[k] < e.Min[k] - grow || end[k] > e.Max[k] + grow) inside = false;
                    v *= Math.Max(0.01, e.Max[k] - e.Min[k]);
                    // where the line through the end is between the two faces of the box across k
                    double low = e.Min[k] - radius, high = e.Max[k] + radius;
                    if (Math.Abs(outward[k]) < 1e-9)
                    {
                        if (end[k] < low || end[k] > high) leave = -1;
                        continue;
                    }
                    double t1 = (low - end[k]) / outward[k], t2 = (high - end[k]) / outward[k];
                    enter = Math.Max(enter, Math.Min(t1, t2));
                    leave = Math.Min(leave, Math.Max(t1, t2));
                }
                if (inside && v < volume) { best = e.Name; volume = v; }
                if (leave >= enter && enter < nearest) { ahead = e.Name; nearest = enter; }
                if (Math.Sqrt(away) < closest) { beside = e.Name; closest = Math.Sqrt(away); }
            }
            return best ?? ahead ?? beside;
        }

        /// <summary>
        /// The corner two free ends point at: where the lines that go on from them come closest,
        /// when that is ahead of both (or at one of them) and the two lines pass within a pipe of
        /// each other. Null when they do not have one.
        /// </summary>
        static double[] Corner(End a, End b, double touch)
        {
            var dot = Dot(a.Out, b.Out);
            var denom = 1 - dot * dot;
            if (denom < 0.25) return null;
            var w = new[] { a.At[0] - b.At[0], a.At[1] - b.At[1], a.At[2] - b.At[2] };
            double d = Dot(a.Out, w), e = Dot(b.Out, w);
            double ta = (dot * e - d) / denom, tb = (e - dot * d) / denom;
            if (ta < -touch || tb < -touch || Math.Max(ta, 0) + Math.Max(tb, 0) > MaxGap) return null;
            var pa = new[] { a.At[0] + ta * a.Out[0], a.At[1] + ta * a.Out[1], a.At[2] + ta * a.Out[2] };
            var pb = new[] { b.At[0] + tb * b.Out[0], b.At[1] + tb * b.Out[1], b.At[2] + tb * b.Out[2] };
            if (CloudFit.Distance(pa, pb) > Math.Max(0.1, 2 * Math.Max(a.Radius, b.Radius))) return null;
            return new[] { (pa[0] + pb[0]) / 2, (pa[1] + pb[1]) / 2, (pa[2] + pb[2]) / 2 };
        }

        /// <summary>
        /// Says which flowsheet objects the equipment at the two ends of each line stands for: the
        /// ones of the group of the plant model review that holds that equipment.
        /// </summary>
        public static void Associate(List<FieldLine> lines, CloudExtraction x, Placement3D place, IEnumerable<ModelGroup> groups)
        {
            var held = (groups ?? new List<ModelGroup>()).Where(g => g.Min != null && g.Max != null && g.Objects().Any()).ToList();
            Func<string, List<string>> objects = name =>
            {
                var e = name == null ? null : x.Equipment.FirstOrDefault(q => q.Name == name);
                if (e == null) return new List<string>();
                var c = CloudScene.ToPlant(place, (e.Min[0] + e.Max[0]) / 2 + x.Origin[0], (e.Min[1] + e.Max[1]) / 2 + x.Origin[1], (e.Min[2] + e.Max[2]) / 2 + x.Origin[2]);
                ModelGroup best = null;
                var volume = double.MaxValue;
                foreach (var g in held)
                {
                    var inside = true;
                    var v = 1.0;
                    for (var k = 0; k < 3; k++)
                    {
                        if (c[k] < g.Min[k] - 0.3 || c[k] > g.Max[k] + 0.3) inside = false;
                        v *= Math.Max(0.01, g.Max[k] - g.Min[k]);
                    }
                    if (inside && v < volume) { best = g; volume = v; }
                }
                return best == null ? new List<string>() : best.Objects().ToList();
            };
            foreach (var l in lines)
            {
                l.FromObjects = objects(l.From);
                l.ToObjects = objects(l.To);
            }
        }

        // ---- the profile of a line ----

        static double[] Direction(double[] a, double[] b)
        {
            double x = b[0] - a[0], y = b[1] - a[1], z = b[2] - a[2];
            var l = Math.Sqrt(x * x + y * y + z * z);
            return l < 1e-9 ? new[] { 0.0, 0, 0 } : new[] { x / l, y / l, z / l };
        }

        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

        /// <summary>The pipe a measured diameter (mm) stands for, with the schedule and what the user chose.</summary>
        public static LineSize Size(double measured, ProfileOptions o)
        {
            o = o ?? new ProfileOptions();
            var size = new LineSize { Measured = measured };
            double bare;
            if (!string.IsNullOrWhiteSpace(o.Nominal))
            {
                size.Nominal = IsometricImport.NominalSize(o.Nominal);
                size.Insulation = o.Insulation ?? 0;
                bare = measured - 2 * size.Insulation;
            }
            else if (o.Insulation.HasValue)
            {
                size.Insulation = Math.Max(0, o.Insulation.Value);
                bare = Math.Max(10, measured - 2 * size.Insulation);
                var m = CloudFit.Nominal(bare);
                // the nearest size, with or without the insulation the scan would guess
                size.Nominal = IsometricImport.NominalSize(m.Insulation > 0 ? CloudFit.Nearest(bare) : m.Name);
            }
            else
            {
                var m = CloudFit.Nominal(measured);
                size.Nominal = IsometricImport.NominalSize(m.Name);
                size.Insulation = m.Insulation;
                bare = m.OD;
            }
            double od, id;
            string name;
            if (size.Nominal != null && IsometricImport.PipeSize(size.Nominal, o.Schedule, out od, out id, out name))
            {
                size.OD = od * 0.0254;
                size.ID = id * 0.0254;
                size.Schedule = name;
                size.InTable = true;
            }
            else
            {
                // a size the pipe table does not have: the bare diameter with a wall of 3 % of it
                size.Nominal = size.Nominal ?? (bare / 25.4).ToString("0.#", CultureInfo.InvariantCulture);
                size.OD = bare / 1000;
                size.ID = 0.94 * size.OD;
                size.Schedule = "(wall assumed)";
            }
            return size;
        }

        static string Reducer(double from, double to)
        {
            var ratio = Math.Min(from, to) / Math.Max(from, to);
            if (to < from) return ratio >= 0.62 ? "Normal Reduction 4:3 [24]" : "Normal Reduction 2:1 [23]";
            return ratio >= 0.62 ? "Quick Expansion d/D = 3/4 [21]" : ratio >= 0.37 ? "Quick Expansion d/D = 1/2 [19]" : "Quick Expansion d/D = 1/4 [20]";
        }

        /// <summary>
        /// The hydraulic profile of a line: a straight section for each leg (its length, its rise and
        /// its direction in plan), an elbow at each bend, a reducer where the pipe changes and the
        /// tees. The valves and the other fittings on the line are not told apart by the extraction,
        /// so they are left to the user.
        /// </summary>
        public static LineProfile Profile(FieldLine line, ProfileOptions o = null)
        {
            o = o ?? new ProfileOptions();
            var inv = CultureInfo.InvariantCulture;
            var profile = new LineProfile();
            var path = o.Reversed ? Enumerable.Reverse(line.Path).ToList() : line.Path;
            var source = o.Reversed ? Enumerable.Reverse(line.Source).ToList() : line.Source;
            if (path.Count < 2) return profile;
            profile.Start = (double[])path[0].Clone();

            var sizes = line.Radii.Select(r => Size(2000 * r, o)).ToList();
            double[] before = null;
            LineSize last = null;
            var azimuth = 0.0;
            var straights = 0;
            for (var i = 0; i + 1 < path.Count; i++)
            {
                var length = CloudFit.Distance(path[i], path[i + 1]);
                if (length < 0.01) continue;
                var dir = Direction(path[i], path[i + 1]);
                var size = sizes[source[i]];
                if (last == null || last != size) profile.Sizes.Add(size);
                if (before != null)
                {
                    if (last != size && Math.Abs(last.ID - size.ID) > 1e-6)
                    {
                        var small = last.ID < size.ID ? last : size;
                        profile.Route.Add(new RouteSection { Type = Reducer(last.ID, size.ID), OuterDiameter = small.OD, InnerDiameter = small.ID });
                        profile.Reducers++;
                    }
                    var angle = Math.Acos(Math.Max(-1, Math.Min(1, Dot(before, dir)))) * 180 / Math.PI;
                    if (angle > BendDeg)
                    {
                        var elbow = PipeRoute.ElbowFor(angle);
                        if (elbow == PipeRoute.Elbow45) profile.Elbows45++; else profile.Elbows90++;
                        profile.Route.Add(new RouteSection { Type = elbow, OuterDiameter = last.OD, InnerDiameter = last.ID });
                    }
                }
                double dx = path[i + 1][0] - path[i][0], dy = path[i + 1][1] - path[i][1], dz = path[i + 1][2] - path[i][2];
                // an upright leg keeps the direction in plan of the leg before it
                if (Math.Sqrt(dx * dx + dy * dy) > Math.Max(0.02, 0.02 * length)) azimuth = Math.Round(Math.Atan2(dy, dx) * 180 / Math.PI, 1);
                profile.Route.Add(new RouteSection { Length = Math.Round(length, 3), Rise = Math.Round(dz, 3), Azimuth = azimuth, OuterDiameter = size.OD, InnerDiameter = size.ID });
                profile.Length += length;
                profile.Rise += dz;
                if (straights++ == 0 && o.Tees)
                {
                    // where a tee sits along the line is not kept, so the tees follow the first leg
                    if (line.BranchTees > 0) profile.Route.Add(new RouteSection { Type = "Tee (Elbow) [13]", Quantity = line.BranchTees, OuterDiameter = size.OD, InnerDiameter = size.ID });
                    if (line.RunTees > 0) profile.Route.Add(new RouteSection { Type = "Tee (Branch Blanked) [12]", Quantity = line.RunTees, OuterDiameter = size.OD, InnerDiameter = size.ID });
                    profile.Tees = line.BranchTees + line.RunTees;
                }
                before = dir;
                last = size;
            }

            foreach (var s in profile.Sizes.Where(s => !s.InTable).Select(s => s.Nominal).Distinct())
                profile.Notes.Add("The pipe table does not have the size " + s + "\", so the wall is taken as 3 % of the diameter.");
            foreach (var s in profile.Sizes.Where(s => s.Insulation > 0 && !o.Insulation.HasValue).Take(1))
                profile.Notes.Add("The scan measured " + s.Measured.ToString("0", inv) + " mm, which is read as " + s.Text() + "; give the insulation thickness if it is another.");
            if (line.Fittings > 0)
                profile.Notes.Add(line.Fittings + (line.Fittings == 1 ? " fitting on the line is" : " fittings on the line are") + " not in the profile, because the scan does not tell a valve from a flange or a support.");
            if (line.Gaps > 0)
                profile.Notes.Add(line.Gaps.ToString("0.0", inv) + " m of the line were not seen by the scan and are taken as straight pipe.");
            return profile;
        }

        // ---- the lines the flowsheet also has ----

        static IGraphicObject After(IGraphicObject g, int port = -1)
        {
            if (g?.OutputConnectors == null) return null;
            for (var i = 0; i < g.OutputConnectors.Count; i++)
            {
                if (port >= 0 && i != port) continue;
                var c = g.OutputConnectors[i];
                if (c.IsAttached && c.AttachedConnector?.AttachedTo != null) return c.AttachedConnector.AttachedTo;
            }
            return null;
        }

        static bool Find(IFlowsheet fs, string from, string to, out ISimulationObject target)
        {
            target = null;
            ISimulationObject a;
            if (!fs.SimulationObjects.TryGetValue(from, out a) || a.GraphicObject?.OutputConnectors == null) return false;
            for (var i = 0; i < a.GraphicObject.OutputConnectors.Count; i++)
            {
                var stream = After(a.GraphicObject, i);
                if (stream == null || stream.ObjectType != ObjectType.MaterialStream) continue;
                var then = After(stream);
                if (then == null) continue;
                if (then.Name == to) return fs.SimulationObjects.TryGetValue(stream.Name, out target);
                if (then.ObjectType != ObjectType.Pipe) continue;
                var outlet = After(then);
                if (outlet != null && After(outlet)?.Name == to) return fs.SimulationObjects.TryGetValue(then.Name, out target);
            }
            return false;
        }

        /// <summary>
        /// The lines that join two pieces of equipment which the flowsheet joins as well, by a stream
        /// or by a Pipe Segment between two streams, each with the object its profile would go to and
        /// the way of the flow.
        /// </summary>
        public static List<LineProposal> Proposals(IFlowsheet fs, List<FieldLine> lines)
        {
            var list = new List<LineProposal>();
            foreach (var l in lines)
            {
                LineProposal p = null;
                foreach (var a in l.FromObjects)
                {
                    foreach (var b in l.ToObjects)
                    {
                        if (a == b) continue;
                        ISimulationObject target;
                        var reversed = false;
                        if (!Find(fs, a, b, out target))
                        {
                            if (!Find(fs, b, a, out target)) continue;
                            reversed = true;
                        }
                        p = new LineProposal
                        {
                            Line = l, Target = target.Name, TargetTag = target.GraphicObject?.Tag ?? target.Name, Reversed = reversed,
                            TargetKind = target is Pipe ? "pipe" : "stream",
                            FromTag = fs.SimulationObjects[reversed ? b : a].GraphicObject?.Tag, ToTag = fs.SimulationObjects[reversed ? a : b].GraphicObject?.Tag
                        };
                        var pipe = target as Pipe;
                        if (pipe?.Profile?.Sections != null && pipe.Profile.Sections.Count > 0)
                        {
                            var straight = pipe.Profile.Sections.Values.Where(s => PipeRoute.IsStraight(s.TipoSegmento)).ToList();
                            p.Length = straight.Sum(s => s.Comprimento * Math.Max(1, s.Quantidade));
                            p.Rise = straight.Sum(s => s.Elevacao * Math.Max(1, s.Quantidade));
                            if (straight.Count > 0) p.Diameter = straight[0].DI * 25.4;
                        }
                        break;
                    }
                    if (p != null) break;
                }
                if (p != null) list.Add(p);
            }
            return list;
        }

        /// <summary>
        /// Writes a profile to the flowsheet: into the Pipe Segment given, or into a new one put in
        /// the place of the stream given (the stream then feeds the Pipe Segment, and a new stream
        /// takes what leaves it to where the stream went). The sections replace the ones the Pipe
        /// Segment had, and keep the material and the roughness of its first straight section.
        /// </summary>
        public static Pipe Apply(IFlowsheet fs, LineProfile profile, string target, string tag = null)
        {
            if (profile == null || !profile.Route.Any(r => r.IsStraight)) throw new ArgumentException("The line does not have a leg to make a profile from.");
            ISimulationObject obj;
            if (target == null || !fs.SimulationObjects.TryGetValue(target, out obj)) throw new ArgumentException("There is no object '" + target + "' in the flowsheet.");
            var pipe = obj as Pipe;
            if (pipe == null)
            {
                var stream = obj.GraphicObject;
                if (stream == null || stream.ObjectType != ObjectType.MaterialStream) throw new ArgumentException("A profile goes to a Pipe Segment or to a material stream.");
                var to = After(stream);
                var port = -1;
                if (to != null)
                    for (var i = 0; i < to.InputConnectors.Count; i++)
                        if (to.InputConnectors[i].IsAttached && to.InputConnectors[i].AttachedConnector?.AttachedFrom == stream) port = i;
                double x = stream.X + 60, y = stream.Y;
                if (to != null) { x = (stream.X + to.X) / 2.0; y = (stream.Y + to.Y) / 2.0; }
                var name = string.IsNullOrWhiteSpace(tag) ? "PIPE-" + (fs.SimulationObjects.Values.Count(q => q is Pipe) + 1) : tag.Trim();
                while (fs.GetFlowsheetSimulationObject(name) != null) name += "'";
                if (to != null) fs.DisconnectObjects(stream, to);
                pipe = fs.AddObject(ObjectType.Pipe, (int)Math.Round(x), (int)Math.Round(y), name) as Pipe;
                if (pipe == null) throw new InvalidOperationException("DWSIM did not add the Pipe Segment.");
                fs.ConnectObjects(stream, pipe.GraphicObject, 0, 0);
                if (to != null)
                {
                    var outlet = fs.AddObject(ObjectType.MaterialStream, (int)Math.Round((x + to.X) / 2.0), (int)Math.Round((y + to.Y) / 2.0), "");
                    fs.ConnectObjects(pipe.GraphicObject, outlet.GraphicObject, 0, 0);
                    fs.ConnectObjects(outlet.GraphicObject, to, 0, port);
                }
            }
            var route = profile.Route.Select(r => r.Clone()).ToList();
            var old = pipe.Profile.Sections.Where(s => PipeRoute.IsStraight(s.Value.TipoSegmento)).Select(s => (int?)s.Key).FirstOrDefault();
            if (old.HasValue)
                foreach (var r in route)
                {
                    r.Material = pipe.Profile.Sections[old.Value].Material;
                    if (r.IsStraight) r.CopyOf = old.Value;
                }
            pipe.Profile.ApplyRoute(route, profile.Start[0], profile.Start[1], profile.Start[2]);
            pipe.Profile.Status = DWSIM.UnitOperations.UnitOperations.Auxiliary.Pipe.PipeEditorStatus.OK;
            return pipe;
        }
    }
}
