using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DWSIM.Drawing.SkiaSharp.PlantDesigner
{
    /// <summary>
    /// What the route window of a pipe segment does, apart from its widgets: it draws the profile, lets the user edit the
    /// drawing with the designer's tools and the fittings of the profile, and writes the drawing back to the profile.
    /// The WinForms and the Avalonia windows only wire their controls to it.
    /// </summary>
    public sealed class PipeRouteSession
    {
        public readonly PlantView View;
        public readonly PlantViewController Controller;
        public readonly DrawingEditor Editor;

        /// <summary>Sets the host's status line.</summary>
        public Action<string> Status = s => { };
        /// <summary>Tells the host that the profile changed (it updates the profile table and solves).</summary>
        public Action ProfileChanged = () => { };

        /// <summary>A new corner without a bend gets an elbow when the drawing is applied.</summary>
        public bool AddElbows = true;

        private readonly Func<PlantDrawing> _read;
        private readonly Func<PlantDrawing, RouteReport, bool, bool> _apply;

        /// <summary>
        /// A session on a pipe segment's profile. <paramref name="read"/> draws the profile as it is now;
        /// <paramref name="apply"/> writes a drawing to the profile (the drawing, the report to fill, whether new corners
        /// get elbows) and returns false, leaving the profile as it was, when the drawing isn't a single line.
        /// <paramref name="fittings"/> are the fitting names of the profile's table.
        /// </summary>
        public PipeRouteSession(Func<PlantDrawing> read, Func<PlantDrawing, RouteReport, bool, bool> apply, IEnumerable<string> fittings)
        {
            _read = read;
            _apply = apply;
            View = new PlantView();
            var start = read() ?? new PlantDrawing();
            Editor = new DrawingEditor(start);
            Controller = new PlantViewController(View);
            foreach (var f in fittings ?? Enumerable.Empty<string>())
                if (!PipeRoute.IsStraight(f)) View.Kinds.Add(new PlantKind { Id = f, Name = PipeRoute.ShortName(f), Inline = false });
            View.GlyphOf = PipeRoute.GlyphOf;
            View.Tooltip = Tooltip;
            View.Options.DashOffAxis = false;
            View.Options.ShowElevations = true;
            // the card starts closed (F1 or its button opens it), so that the route has the whole view
            View.Options.ShowCard = false;
            View.EmptyMessage = "Click a grid point to start the pipe at its inlet, then click each corner.";
            Editor.Changed += (s, e) => Status(Summary());
            // a pipe segment doesn't have a block editor, so the card leaves out its double-click
            Controller.StateChanged += DropBlockEditorShortcut;
            Controller.AttachEditor(Editor, start.Legs.Count == 0 ? PlantTool.Pipe : PlantTool.Select);
            DropBlockEditorShortcut();
            Controller.SelectionChanged += () => Status(SelectionText());
            Controller.HoverChanged += h => Status(h.IsElement ? (Tooltip(h) ?? "").Replace(Environment.NewLine, ", ") : SelectionText());
        }

        private void DropBlockEditorShortcut()
        {
            foreach (var g in View.Shortcuts) g.Lines.RemoveAll(l => l.Action == "open the block editor");
        }

        /// <summary>The route in one line: legs, length, rise and fittings.</summary>
        public string Summary()
        {
            var d = Editor.Drawing;
            if (d.Legs.Count == 0 && d.Items.Count == 0) return View.EmptyMessage;
            double len = d.Legs.Sum(l => d.Length(l));
            var ci = CultureInfo.CurrentCulture;
            string s = Count(d.Legs.Count, "leg") + ", " + len.ToString("0.##", ci) + " m of pipe, " + Count(d.Items.Count, "fitting") + ".";
            V3 min, max;
            if (d.Bounds(out min, out max)) s += " Height " + (max.Z - min.Z).ToString("0.##", ci) + " m.";
            return s;
        }

        private static string Count(int n, string noun) { return n + " " + noun + (n == 1 ? "" : "s"); }

        private string SelectionText()
        {
            int n = View.SelectedLegs.Count + View.SelectedVertices.Count + View.SelectedItems.Count;
            if (n == 0) return Summary();
            var d = Editor.Drawing;
            if (View.SelectedLegs.Count > 0)
            {
                double len = View.SelectedLegs.Select(id => d.Leg(id)).Where(l => l != null).Sum(l => d.Length(l));
                return Count(View.SelectedLegs.Count, "leg") + " selected, " + len.ToString("0.##", CultureInfo.CurrentCulture) + " m.";
            }
            return n + " selected.";
        }

        /// <summary>The hover text of a leg (length, rise and direction), a fitting or a point.</summary>
        public string Tooltip(Hit h)
        {
            var d = Editor.Drawing;
            var ci = CultureInfo.CurrentCulture;
            switch (h.Kind)
            {
                case HitKind.Leg:
                    {
                        var l = d.Leg(h.Id);
                        if (l == null) return null;
                        var v = d.P(l.B) - d.P(l.A);
                        double hz = Math.Sqrt(v.X * v.X + v.Y * v.Y);
                        string dir = hz > 1e-9 ? ", azimuth " + ((Math.Atan2(v.Y, v.X) * 180.0 / Math.PI + 360.0) % 360.0).ToString("0.#", ci) + " deg" : ", vertical";
                        return "Pipe " + l.Pen.Size + " " + l.Pen.Material + Environment.NewLine + "Length " + v.Length.ToString("0.###", ci) + " m, rise " + v.Z.ToString("0.###", ci) + " m" + dir;
                    }
                case HitKind.Item:
                    {
                        var i = d.Item(h.Id);
                        return i == null ? null : i.Kind;
                    }
                case HitKind.Vertex:
                    {
                        var x = d.Vertex(h.Id);
                        if (x == null) return null;
                        string name = string.IsNullOrEmpty(x.Tag) ? "Point" : x.Tag;
                        return name + " (" + x.P.X.ToString("0.###", ci) + "; " + x.P.Y.ToString("0.###", ci) + "; " + x.P.Z.ToString("0.###", ci) + ") m";
                    }
                default: return null;
            }
        }

        // ------------------------------------------------------------------ commands (the toolbars call these)

        public void SetTool(PlantTool t) { Controller.SetTool(t); }

        /// <summary>Picks a fitting and switches to the place tool (null or empty goes back to the select tool).</summary>
        public void SetPlaceKind(string id) { Controller.SetPlaceKind(id); }
        public void SetLock(AxisLock l) { Controller.SetLock(l); }
        public void ShiftLevel(int by) { Controller.ShiftLevel(by); }

        /// <summary>Sets the cube edges, m (zero or less leaves one as it is).</summary>
        public void SetSteps(double horizontal, double vertical)
        {
            var g = Editor.Drawing.Grid;
            if (horizontal > 0) g.StepH = horizontal;
            if (vertical > 0) g.StepV = vertical;
            Controller.SetLock(Controller.Lock);
        }

        public void SetSnap(bool on) { Editor.Drawing.Grid.Snap = on; Controller.SetLock(Controller.Lock); }

        /// <summary>The pipe new legs are drawn with; it also goes to the selected legs, as one undo step.</summary>
        public void SetPen(PipePen pen)
        {
            Editor.Drawing.Pen = pen.Clone();
            if (View.SelectedLegs.Count > 0) Editor.SetPen(View.SelectedLegs.ToList(), pen);
            Status(Summary());
        }

        public void Undo() { if (Editor.Undo()) { Controller.EndRun(); Status(Summary()); } }
        public void Redo() { if (Editor.Redo()) { Controller.EndRun(); Status(Summary()); } }
        public void DeleteSelection() { Controller.DeleteSelection(); Status(Summary()); }

        /// <summary>Draws the profile again as it is now (after edits in the table), as one undo step.</summary>
        public void ReadProfile()
        {
            var fresh = _read() ?? new PlantDrawing();
            fresh.Grid = Editor.Drawing.Grid;
            fresh.Pen = Editor.Drawing.Pen.Clone();
            Controller.EndRun();
            Editor.ReplaceWith(fresh);
            Status("The drawing was read again from the profile. " + Summary());
        }

        /// <summary>
        /// Writes the drawing to the profile. When the drawing isn't a single line from the inlet to the outlet, the
        /// profile stays as it was and the report says why. Otherwise the drawing is read again from the new profile,
        /// so that the elbows it got show and the sections match their legs.
        /// </summary>
        public RouteReport Apply()
        {
            Controller.EndRun();
            var rep = new RouteReport();
            bool ok = _apply(Editor.Drawing, rep, AddElbows);
            if (!ok)
            {
                if (rep.Errors.Count == 0) rep.Errors.Add("The profile could not be written.");
                Status("The profile didn't change. " + rep);
                return rep;
            }
            var fresh = _read() ?? new PlantDrawing();
            fresh.Grid = Editor.Drawing.Grid;
            fresh.Pen = Editor.Drawing.Pen.Clone();
            Editor.ReplaceWith(fresh);
            Controller.SetTool(PlantTool.Select);
            ProfileChanged();
            Status("The profile was written from the drawing. " + Summary() + (rep.Warnings.Count > 0 ? " " + string.Join(" ", rep.Warnings) : ""));
            return rep;
        }

        public void ExportPng(string path, int width, int height)
        {
            double w = View.Camera.Width, h = View.Camera.Height, s = View.Camera.Scale;
            var t = View.Camera.Target;
            var hover = View.Hover; double mx = View.MouseX;
            View.Camera.Scale = s * Math.Min(width / w, height / h);
            bool card = View.Options.ShowCard, button = View.Options.ShowCardButton;
            View.Options.ShowCard = false; View.Options.ShowCardButton = false;
            View.Hover = Hit.None; View.MouseX = -1;
            try { File.WriteAllBytes(path, PlantRenderer.RenderPng(View, width, height)); }
            finally { View.Camera.Width = w; View.Camera.Height = h; View.Camera.Scale = s; View.Camera.Target = t; View.Hover = hover; View.MouseX = mx; View.Options.ShowCard = card; View.Options.ShowCardButton = button; }
            Status("Saved " + path + ".");
        }
    }
}
