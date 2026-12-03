using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace DWSIM.Drawing.SkiaSharp.PlantDesigner
{
    public static partial class PlantRenderer
    {
        /// <summary>True for the fittings of a pipe segment, which are drawn on the pipe and turned with it.</summary>
        public static bool IsInline(ItemGlyph g) { return g >= ItemGlyph.Elbow; }

        private static bool IsBendGlyph(ItemGlyph g) { return g == ItemGlyph.Elbow || g == ItemGlyph.Return; }

        /// <summary>Where a fitting is drawn on the screen and which way the pipe runs there.</summary>
        private struct InlineSpot
        {
            /// <summary>The centre of the symbol.</summary>
            public SKPoint At;
            /// <summary>The unit screen direction of the flow at the symbol.</summary>
            public SKPoint Dir;
            /// <summary>The unit plant direction of the flow at the symbol (zero when the point has no pipe).</summary>
            public V3 W;
            /// <summary>True when the symbol is the bend that rounds the corner of its point.</summary>
            public bool Corner;
            /// <summary>For a corner, the unit screen directions of the pipe coming in and going out, and how far the
            /// bend reaches along each pipe (px).</summary>
            public SKPoint In, Out;
            public float Reach;
        }

        private static SKPoint Unit(SKPoint p)
        {
            float l = (float)Math.Sqrt(p.X * p.X + p.Y * p.Y);
            return l > 1e-3f ? new SKPoint(p.X / l, p.Y / l) : new SKPoint(1, 0);
        }

        private static float Len(SKPoint p) { return (float)Math.Sqrt(p.X * p.X + p.Y * p.Y); }

        /// <summary>
        /// Places a fitting on its point. The legs of the point give the pipe coming in (the leg that ends there) and
        /// the pipe going out (the leg that starts there). When the point turns a corner, its first bend rounds the
        /// corner; the fittings listed before it sit along the pipe coming in and those after it along the pipe going
        /// out, in the order of the route. When the point has no bend, the fittings follow one another along the pipe
        /// going out, the first one on the point itself.
        /// </summary>
        private static InlineSpot SpotOf(PlantView v, PlantItem it, ScreenPoint s)
        {
            float u = v.Options.UiScale, gap = 34 * u;
            var d = v.Drawing; var cam = v.Camera;
            var p = Pt(s);
            var spot = new InlineSpot { At = p, Dir = new SKPoint(1, 0) };
            if (d.Vertex(it.Vertex) == null) return spot;

            var legs = d.Legs.Where(l => l.A == it.Vertex || l.B == it.Vertex).ToList();
            PlantLeg inLeg = legs.FirstOrDefault(l => l.B == it.Vertex);
            PlantLeg outLeg = legs.FirstOrDefault(l => l.A == it.Vertex && l != inLeg);
            if (inLeg == null && outLeg != null) inLeg = legs.FirstOrDefault(l => l != outLeg);
            if (outLeg == null && inLeg != null) outLeg = legs.FirstOrDefault(l => l != inLeg);
            Func<PlantLeg, int> other = l => l.A == it.Vertex ? l.B : l.A;

            SKPoint dirIn = new SKPoint(1, 0), dirOut = new SKPoint(1, 0);
            float lenIn = 0, lenOut = 0;
            V3 wIn = new V3(0, 0, 0), wOut = new V3(0, 0, 0);
            if (inLeg != null)
            {
                var q = Pt(cam.Project(d.P(other(inLeg))));
                dirIn = Unit(p - q); lenIn = Len(p - q);
                wIn = d.P(it.Vertex) - d.P(other(inLeg));
            }
            if (outLeg != null)
            {
                var q = Pt(cam.Project(d.P(other(outLeg))));
                dirOut = Unit(q - p); lenOut = Len(q - p);
                wOut = d.P(other(outLeg)) - d.P(it.Vertex);
            }
            if (inLeg == null) { dirIn = dirOut; wIn = wOut; }
            if (outLeg == null) { dirOut = dirIn; wOut = wIn; }
            V3 uIn = wIn.Length > 1e-9 ? wIn * (1.0 / wIn.Length) : V3.Zero, uOut = wOut.Length > 1e-9 ? wOut * (1.0 / wOut.Length) : V3.Zero;

            // the plant decides whether the point is a corner (a corner seen edge-on is still a corner)
            bool corner = inLeg != null && outLeg != null && wIn.Length > 1e-9 && wOut.Length > 1e-9
                && V3.Dot(wIn, wOut) / (wIn.Length * wOut.Length) < Math.Cos(2.0 * Math.PI / 180.0);

            var here = d.Items.Where(x => x.Vertex == it.Vertex).ToList();
            int idx = here.IndexOf(it);
            if (idx < 0) { spot.Dir = dirOut; spot.W = uOut; return spot; }
            int bend = corner ? here.FindIndex(x => IsBendGlyph(v.GlyphOf(x.Kind))) : -1;

            if (idx == bend)
            {
                spot.Corner = true;
                spot.In = dirIn; spot.Out = dirOut;
                spot.Reach = Math.Max(5 * u, Math.Min(16 * u, 0.4f * Math.Min(lenIn > 0 ? lenIn : lenOut, lenOut > 0 ? lenOut : lenIn)));
                spot.Dir = dirIn; spot.W = uIn;
                return spot;
            }
            if (bend >= 0)
            {
                float reach = 20 * u;
                if (idx < bend) { spot.At = p - Scale(dirIn, reach + (bend - idx - 0.5f) * gap); spot.Dir = dirIn; spot.W = uIn; }
                else { spot.At = p + Scale(dirOut, reach + (idx - bend - 0.5f) * gap); spot.Dir = dirOut; spot.W = uOut; }
                return spot;
            }
            if (outLeg != null) { spot.At = p + Scale(dirOut, idx * gap); spot.Dir = dirOut; spot.W = uOut; }
            else { spot.At = p - Scale(dirIn, idx * gap); spot.Dir = dirIn; spot.W = uIn; }
            return spot;
        }

        private static SKPoint Scale(SKPoint p, float k) { return new SKPoint(p.X * k, p.Y * k); }

        private static SKRect InlineBox(PlantView v, PlantItem it, ScreenPoint s, ItemGlyph g)
        {
            float u = v.Options.UiScale;
            var spot = SpotOf(v, it, s);
            float h = spot.Corner ? spot.Reach * 0.75f + 3 * u : 15 * u;
            var at = spot.Corner ? new SKPoint(spot.At.X + (spot.Out.X - spot.In.X) * spot.Reach * 0.15f, spot.At.Y + (spot.Out.Y - spot.In.Y) * spot.Reach * 0.15f) : spot.At;
            return new SKRect(at.X - h, at.Y - h, at.X + h, at.Y + h);
        }

        private static void DrawInline(SKCanvas c, PlantView v, Theme th, PlantItem it, ScreenPoint s, ItemGlyph g, SKRect box, bool sel, bool hot)
        {
            float u = v.Options.UiScale;
            var spot = SpotOf(v, it, s);
            if (sel || hot)
            {
                var hb = box; hb.Inflate(2 * u, 2 * u);
                using (var h = Fill(th.Accent.WithAlpha(sel ? (byte)110 : (byte)70))) c.DrawRoundRect(hb, 5 * u, 5 * u, h);
            }
            if (spot.Corner && g == ItemGlyph.Elbow) { DrawBend(c, th, u, spot); return; }

            float r = 13f * u;
            c.Save();
            PlaceOnPipe(c, v.Camera, spot);
            using (var bg = Fill(th.Background))
            using (var cover = Stroke(th.Background, 6f * u))
            using (var o = Stroke(th.Ink, 1.8f * u))
            using (var thick = Stroke(th.Ink, 3f * u))
            using (var ink = Fill(th.Ink))
            {
                switch (g)
                {
                    case ItemGlyph.GateValve:
                    case ItemGlyph.GlobeValve:
                    case ItemGlyph.BallValve:
                    case ItemGlyph.CheckValve:
                        {
                            // two triangles meeting at their tips, a stem with a handwheel on top
                            c.DrawLine(-r, 0, r, 0, cover);
                            using (var path = Bowtie(r))
                            {
                                c.DrawPath(path, bg);
                                if (g == ItemGlyph.CheckValve)
                                    using (var left = new SKPath()) { left.MoveTo(-r, -r * 0.62f); left.LineTo(0, 0); left.LineTo(-r, r * 0.62f); left.Close(); c.DrawPath(left, ink); }
                                c.DrawPath(path, o);
                            }
                            if (g == ItemGlyph.GlobeValve) c.DrawCircle(0, 0, r * 0.3f, ink);
                            if (g == ItemGlyph.BallValve) { c.DrawCircle(0, 0, r * 0.42f, bg); c.DrawCircle(0, 0, r * 0.42f, o); }
                            if (g == ItemGlyph.CheckValve) c.DrawLine(r, -r * 0.62f, r, r * 0.62f, thick);
                            else { c.DrawLine(0, 0, 0, -r * 1.25f, o); c.DrawLine(-r * 0.55f, -r * 1.25f, r * 0.55f, -r * 1.25f, o); }
                            break;
                        }
                    case ItemGlyph.ButterflyValve:
                        {
                            // the flanges and the disc across the pipe
                            c.DrawLine(-r * 0.55f, 0, r * 0.55f, 0, cover);
                            c.DrawLine(-r * 0.55f, -r * 0.8f, -r * 0.55f, r * 0.8f, o);
                            c.DrawLine(r * 0.55f, -r * 0.8f, r * 0.55f, r * 0.8f, o);
                            c.DrawLine(-r * 0.3f, r * 0.75f, r * 0.3f, -r * 0.75f, thick);
                            c.DrawCircle(0, 0, r * 0.18f, ink);
                            c.DrawLine(0, -r * 0.8f, 0, -r * 1.25f, o);
                            break;
                        }
                    case ItemGlyph.AngleValve:
                        {
                            // the flow comes in from the left and leaves at a right angle
                            c.DrawLine(-r, 0, 0, 0, cover);
                            using (var a = new SKPath()) { a.MoveTo(-r, -r * 0.62f); a.LineTo(0, 0); a.LineTo(-r, r * 0.62f); a.Close(); c.DrawPath(a, bg); c.DrawPath(a, o); }
                            using (var b = new SKPath()) { b.MoveTo(-r * 0.62f, r); b.LineTo(0, 0); b.LineTo(r * 0.62f, r); b.Close(); c.DrawPath(b, bg); c.DrawPath(b, o); }
                            c.DrawLine(0, 0, r * 0.9f, -r * 0.9f, o);
                            break;
                        }
                    case ItemGlyph.Reducer:
                    case ItemGlyph.Expander:
                        {
                            float a = g == ItemGlyph.Reducer ? 1f : -1f;
                            c.DrawLine(-r, 0, r, 0, cover);
                            using (var path = new SKPath())
                            {
                                path.MoveTo(-r * a, -r * 0.75f); path.LineTo(r * a, -r * 0.38f); path.LineTo(r * a, r * 0.38f); path.LineTo(-r * a, r * 0.75f); path.Close();
                                c.DrawPath(path, bg); c.DrawPath(path, o);
                            }
                            break;
                        }
                    case ItemGlyph.Entrance:
                    case ItemGlyph.Exit:
                        {
                            // a bell mouth that opens away from the pipe: upstream for an entrance, downstream for an exit
                            float a = g == ItemGlyph.Entrance ? -1f : 1f;
                            using (var path = new SKPath())
                            {
                                path.MoveTo(-r * a * 0.2f, -r * 0.35f); path.QuadTo(r * a * 0.6f, -r * 0.35f, r * a, -r);
                                path.MoveTo(-r * a * 0.2f, r * 0.35f); path.QuadTo(r * a * 0.6f, r * 0.35f, r * a, r);
                                c.DrawPath(path, thick);
                            }
                            c.DrawLine(-r * a * 0.2f, -r * 0.35f, -r * a * 0.2f, r * 0.35f, o);
                            break;
                        }
                    case ItemGlyph.Tee:
                        {
                            // the run with a short branch, closed at its end
                            c.DrawLine(-r * 0.8f, 0, r * 0.8f, 0, thick);
                            c.DrawLine(0, 0, 0, -r * 1.1f, thick);
                            c.DrawLine(-r * 0.45f, -r * 1.1f, r * 0.45f, -r * 1.1f, o);
                            c.DrawCircle(0, 0, r * 0.22f, ink);
                            break;
                        }
                    case ItemGlyph.Restriction:
                        {
                            // an orifice plate between two flanges
                            c.DrawLine(-r * 0.5f, 0, r * 0.5f, 0, cover);
                            c.DrawLine(-r * 0.5f, -r * 0.7f, -r * 0.5f, r * 0.7f, o);
                            c.DrawLine(r * 0.5f, -r * 0.7f, r * 0.5f, r * 0.7f, o);
                            c.DrawLine(0, -r * 1.05f, 0, -r * 0.28f, thick);
                            c.DrawLine(0, r * 0.28f, 0, r * 1.05f, thick);
                            break;
                        }
                    case ItemGlyph.Return:
                        {
                            // a U turn ahead of the point
                            using (var path = new SKPath())
                            {
                                path.MoveTo(-r * 0.6f, -r * 0.55f); path.LineTo(0, -r * 0.55f);
                                path.ArcTo(new SKRect(-r * 0.55f, -r * 0.55f, r * 0.55f, r * 0.55f), 270, 180, false);
                                path.LineTo(-r * 0.6f, r * 0.55f);
                                c.DrawPath(path, cover); c.DrawPath(path, thick);
                            }
                            break;
                        }
                    case ItemGlyph.Elbow:
                        {
                            // a bend on a straight run (an old profile without directions): a small quarter turn
                            using (var path = new SKPath())
                            {
                                path.MoveTo(-r * 0.8f, r * 0.4f); path.QuadTo(r * 0.4f, r * 0.4f, r * 0.4f, -r * 0.8f);
                                c.DrawPath(path, cover); c.DrawPath(path, thick);
                            }
                            c.DrawLine(-r * 0.8f, r * 0.05f, -r * 0.8f, r * 0.75f, o);
                            c.DrawLine(r * 0.05f, -r * 0.8f, r * 0.75f, -r * 0.8f, o);
                            break;
                        }
                    default:
                        c.DrawCircle(0, 0, r * 0.55f, bg); c.DrawCircle(0, 0, r * 0.55f, o);
                        break;
                }
            }
            c.Restore();
        }

        /// <summary>
        /// Moves the canvas to the symbol and lays it in the plane of the pipe, as a piping isometric draws it: x along
        /// the flow and -y up (the stem of a valve points up; on a vertical pipe it points to the side). When the pipe
        /// runs almost straight at the viewer, the symbol is only turned along its screen direction.
        /// </summary>
        private static void PlaceOnPipe(SKCanvas c, OrbitCamera cam, InlineSpot spot)
        {
            c.Translate(spot.At.X, spot.At.Y);
            var w = spot.W;
            if (w.Length > 1e-9 && cam.Scale > 1e-12)
            {
                var n = Math.Abs(w.Z) > 0.9 ? cam.Right : new V3(0, 0, 1);
                n = n - w * V3.Dot(n, w);
                if (n.Length > 1e-9)
                {
                    n = n * (1.0 / n.Length);
                    double wx, wy, nx, ny;
                    cam.ScreenVector(w, out wx, out wy);
                    cam.ScreenVector(n, out nx, out ny);
                    float k = (float)(1.0 / cam.Scale);
                    var ex = new SKPoint((float)wx * k, (float)wy * k);
                    var ey = new SKPoint(-(float)nx * k, -(float)ny * k);
                    if (Len(ex) > 0.35f && Len(ey) > 0.35f)
                    {
                        var m = new SKMatrix(ex.X, ey.X, 0, ex.Y, ey.Y, 0, 0, 0, 1);
                        c.Concat(ref m);
                        return;
                    }
                }
            }
            c.RotateDegrees((float)(Math.Atan2(spot.Dir.Y, spot.Dir.X) * 180 / Math.PI));
        }

        private static SKPath Bowtie(float r)
        {
            var p = new SKPath();
            p.MoveTo(-r, -r * 0.62f); p.LineTo(r, r * 0.62f); p.LineTo(r, -r * 0.62f); p.LineTo(-r, r * 0.62f); p.Close();
            return p;
        }

        /// <summary>A bend that rounds the corner of its point, with a weld mark where it meets each pipe.</summary>
        private static void DrawBend(SKCanvas c, Theme th, float u, InlineSpot spot)
        {
            var p1 = spot.At - Scale(spot.In, spot.Reach);
            var p2 = spot.At + Scale(spot.Out, spot.Reach);
            using (var cover = Stroke(th.Background, 6f * u))
            using (var line = Stroke(th.Ink, 3.2f * u))
            using (var weld = Stroke(th.Ink, 1.4f * u))
            using (var path = new SKPath())
            {
                using (var corner = new SKPath()) { corner.MoveTo(p1); corner.LineTo(spot.At); corner.LineTo(p2); c.DrawPath(corner, cover); }
                path.MoveTo(p1); path.QuadTo(spot.At, p2);
                c.DrawPath(path, line);
                float t = 4.5f * u;
                c.DrawLine(p1.X - spot.In.Y * t, p1.Y + spot.In.X * t, p1.X + spot.In.Y * t, p1.Y - spot.In.X * t, weld);
                c.DrawLine(p2.X - spot.Out.Y * t, p2.Y + spot.Out.X * t, p2.X + spot.Out.Y * t, p2.Y - spot.Out.X * t, weld);
            }
        }
    }
}
