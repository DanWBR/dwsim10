// Copyright 2026 Daniel Wagner O. de Medeiros
//
// This file is part of DWSIM.
//
// DWSIM is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version.
//
// DWSIM is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even
// the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General
// Public License for more details.
//
// You should have received a copy of the GNU General Public License along with DWSIM. If not, see
// <http://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AeroWizard;
using DWSIM.ExtensionMethods;
using DWSIM.Interfaces;
using DWSIM.Localization;

namespace DWSIM.Extensions.SolidCraft
{
    /// <summary>The isometric import wizard in the Windows interface (see <see cref="IsometricImportSession"/>).</summary>
    public partial class IsometricImportWizard : Form
    {
        readonly IsometricImportSession session;
        CancellationTokenSource reading;
        WorkIndicator work;
        bool loading;

        /// <summary>The pipe segment the last profile went into, null before one.</summary>
        internal ISimulationObject Applied => session.Applied;

        public IsometricImportWizard(IFlowsheet fs, string pipeTag = null)
        {
            session = new IsometricImportSession(fs) { Target = pipeTag ?? "" };
            InitializeComponent();
            if (session.Target != "") Text += " - " + session.Target;
        }

        private void IsometricImportWizard_Load(object sender, EventArgs e)
        {
            this.ChangeDefaultFont();
            wpDrawing.AllowNext = false;
            work = new WorkIndicator(lblReadStatus, prgRead) { ModelLabel = lblModel };
            work.ShowModel();
        }

        #region pages

        private void wpRoute_Initialize(object sender, WizardPageInitEventArgs e) => FillRoute();

        /// <summary>The edits on the route page are taken when it is left, forwards or back.</summary>
        private void wpRoute_Commit(object sender, WizardPageConfirmEventArgs e) => TakeRoute();

        private void wpPipe_Initialize(object sender, WizardPageInitEventArgs e) => FillPipe();

        private void IsometricImportWizard_FormClosing(object sender, FormClosingEventArgs e)
        {
            reading?.Cancel();
            work?.Dispose();
        }

        #endregion

        #region isometric

        private void txtFile_TextChanged(object sender, EventArgs e) => btnRead.Enabled = IsometricImport.FilesExist(txtFile.Text) && reading == null;

        private void btnBrowse_Click(object sender, EventArgs e)
        {
            // a line drawn over several sheets: one PDF with a page per sheet, or a file per sheet
            using (var d = new OpenFileDialog { Multiselect = true, Filter = "Isometrics (*.png, *.jpg, *.pdf, *.dxf, *.dwg)|" + string.Join(";", DrawingImportClient.Extensions.Select(x => "*" + x)) + "|All files|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                txtFile.Text = string.Join("; ", d.FileNames);
                ShowPreview(d.FileNames[0]);
            }
        }

        void ShowPreview(string file)
        {
            try
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".pdf" || ext == ".dxf" || ext == ".dwg") { picDrawing.Image = null; return; }
                using (var fs = File.OpenRead(file)) picDrawing.Image = Image.FromStream(fs);
            }
            catch (Exception) { picDrawing.Image = null; }
        }

        private async void btnRead_Click(object sender, EventArgs e)
        {
            session.File = txtFile.Text.Trim();
            reading = new CancellationTokenSource();
            var token = reading.Token;
            SetBusy(true);
            work.Start("Checking the AI Assistant's model");
            try
            {
                var model = await work.Model(token, "an isometric");
                if (model == null) { btnRead.Text = L10n.T("Read with the local model"); return; }
                btnRead.Text = L10n.T("Read the isometric");
                await Task.Run(() => session.Read(token, s => BeginInvoke((Action)(() => { if (!token.IsCancellationRequested) work.Step(s); }))));
                session.Propose();
                work.Stop();
                lblReadStatus.Text = string.Format(CultureInfo.CurrentCulture, "{0} legs read by {2} in {1}. Check them on the next page.",
                    session.Reading.Legs.Count, DrawingImportClient.Elapsed(work.Elapsed), model);
                Loaded();
            }
            catch (Exception ex) when (token.IsCancellationRequested || ex is OperationCanceledException)
            {
                work.Stop();
                lblReadStatus.Text = L10n.T("Reading cancelled.");
            }
            catch (Exception ex)
            {
                work.Stop();
                lblReadStatus.Text = L10n.T("The isometric could not be read: {0} (the details are in the flowsheet's log)", ex.GetBaseException().Message);
                session.Flowsheet.ShowMessage(L10n.T("Import Pipe Segment from Piping Isometric: {0}", ex), IFlowsheet.MessageType.GeneralError);
            }
            finally
            {
                reading = null;
                SetBusy(false);
            }
        }

        void Loaded()
        {
            if (session.Reading.Overview != null)
                try { picDrawing.Image = Image.FromStream(new MemoryStream(session.Reading.Overview)); } catch (Exception) { }
            SetBusy(false);
        }

        void SetBusy(bool busy)
        {
            btnRead.Enabled = !busy && IsometricImport.FilesExist(txtFile.Text);
            btnCancelRead.Enabled = busy;
            btnOpenReading.Enabled = !busy;
            btnSaveReading.Enabled = !busy && session.Reading != null;
            btnBrowse.Enabled = !busy;
            wpDrawing.AllowNext = !busy && session.Reading != null;
        }

        private void btnCancelRead_Click(object sender, EventArgs e)
        {
            if (reading == null) return;
            reading.Cancel();
            btnCancelRead.Enabled = false;
            work?.Step("Cancelling");
        }

        private void lnkAssistantSettings_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            var why = DrawingImportClient.OpenAssistantSettings(session.Flowsheet, true);
            if (why != null) MessageBox.Show(this, why, Text);
            work.ShowModel();
        }

        private void btnOpenReading_Click(object sender, EventArgs e)
        {
            using (var d = new OpenFileDialog { Filter = "Isometric readings (*.json)|*.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    session.Open(File.ReadAllText(d.FileName));
                    txtFile.Text = session.File;
                    lblReadStatus.Text = L10n.T("{0} legs in the saved reading.", session.Reading.Legs.Count);
                    Loaded();
                }
                catch (Exception ex) { lblReadStatus.Text = L10n.T("The reading could not be opened: {0}", ex.Message); }
            }
        }

        private void btnSaveReading_Click(object sender, EventArgs e)
        {
            if (session.Reading == null) return;
            if (wizard.SelectedPage == wpRoute) TakeRoute();
            using (var d = new SaveFileDialog { Filter = "Isometric readings (*.json)|*.json", FileName = Path.GetFileNameWithoutExtension(IsometricImport.Files(session.File).FirstOrDefault() ?? "isometric") + " - reading.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                session.SaveReading(d.FileName);
            }
        }

        #endregion

        #region route

        static string N(double? v) => v.HasValue ? v.Value.ToString("0.###", CultureInfo.CurrentCulture) : "";

        static double? Parse(object v)
        {
            var s = Convert.ToString(v, CultureInfo.CurrentCulture)?.Trim() ?? "";
            if (s.Length == 0) return null;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out var x)) return x;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? x : (double?)null;
        }

        void FillRoute()
        {
            var r = session.Reading;
            loading = true;
            txtLine.Text = r.LineNumber;
            txtSize.Text = r.Size;
            txtSchedule.Text = r.Schedule;
            txtOd.Text = N(r.OuterDiameter);
            txtWall.Text = N(r.Wall);
            txtMaterial.Text = r.Material;
            lblEndsValue.Text = (r.From.Length > 0 ? r.From : "?") + "  >  " + (r.To.Length > 0 ? r.To : "?");
            dgvLegs.Rows.Clear();
            for (var i = 0; i < r.Legs.Count; i++)
            {
                var l = r.Legs[i];
                var dir = colLegDirection.Items.Cast<string>().FirstOrDefault(d => string.Equals(d, l.Direction, StringComparison.OrdinalIgnoreCase));
                if (dir == null && l.Direction.Length > 0) { colLegDirection.Items.Add(l.Direction); dir = l.Direction; }
                dgvLegs.Rows.Add(l.Include, i + 1, dir, N(l.Length), N(l.Rise), string.Join(", ", l.Fittings));
            }
            loading = false;
            picRoute.Invalidate();
        }

        /// <summary>The route and the line data as the user left them.</summary>
        void TakeRoute()
        {
            var r = session.Reading;
            if (r == null) return;
            r.LineNumber = txtLine.Text.Trim();
            r.Size = txtSize.Text.Trim();
            r.Schedule = txtSchedule.Text.Trim();
            r.OuterDiameter = Parse(txtOd.Text);
            r.Wall = Parse(txtWall.Text);
            r.Material = txtMaterial.Text.Trim();
            var legs = new List<IsoLeg>();
            foreach (DataGridViewRow row in dgvLegs.Rows)
            {
                if (row.IsNewRow) continue;
                legs.Add(new IsoLeg
                {
                    Include = row.Cells[0].Value is bool b ? b : true,
                    Direction = Convert.ToString(row.Cells[2].Value) ?? "",
                    Length = Parse(row.Cells[3].Value),
                    Rise = Parse(row.Cells[4].Value),
                    Fittings = (Convert.ToString(row.Cells[5].Value) ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList(),
                });
            }
            r.Legs = legs;
        }

        private void LineField_Leave(object sender, EventArgs e) { if (!loading) TakeRoute(); }

        private void dgvLegs_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (loading) return;
            TakeRoute();
            for (var i = 0; i < dgvLegs.Rows.Count; i++) if (!dgvLegs.Rows[i].IsNewRow) dgvLegs.Rows[i].Cells[1].Value = i + 1;
            picRoute.Invalidate();
        }

        private void dgvLegs_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            // the check box and the direction take effect at once
            if (dgvLegs.IsCurrentCellDirty && (dgvLegs.CurrentCell.ColumnIndex == 0 || dgvLegs.CurrentCell.ColumnIndex == 2))
                dgvLegs.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void dgvLegs_UserDeletedRow(object sender, DataGridViewRowEventArgs e)
        {
            TakeRoute();
            picRoute.Invalidate();
        }

        private void picRoute_Resize(object sender, EventArgs e) => picRoute.Invalidate();

        /// <summary>The route in isometric projection, scaled to the box: the legs, the start and the end, the fittings as dots.</summary>
        private void picRoute_Paint(object sender, PaintEventArgs e)
        {
            var r = session.Reading;
            if (r == null) return;
            var points = IsometricImport.Route(r).Select(IsometricImport.Project).ToList();
            if (points.Count < 2) return;
            double x0 = points.Min(p => p[0]), x1 = points.Max(p => p[0]), y0 = points.Min(p => p[1]), y1 = points.Max(p => p[1]);
            var margin = 30f;
            var scale = Math.Min((picRoute.Width - 2 * margin) / Math.Max(1, x1 - x0), (picRoute.Height - 2 * margin) / Math.Max(1, y1 - y0));
            PointF At(double[] p) => new PointF((float)(margin + (p[0] - x0) * scale + (picRoute.Width - 2 * margin - (x1 - x0) * scale) / 2),
                (float)(picRoute.Height - margin - (p[1] - y0) * scale - (picRoute.Height - 2 * margin - (y1 - y0) * scale) / 2));
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(40, 40, 40), 2.5f))
            using (var faint = new Pen(Color.FromArgb(200, 200, 200), 1f) { DashStyle = DashStyle.Dot })
            using (var font = new Font(Font.FontFamily, 8f))
            {
                // the isometric axes through the start
                var o = At(points[0]);
                foreach (var axis in new[] { new[] { 1000.0, 0, 0 }, new[] { 0, 1000.0, 0 }, new[] { 0, 0, 1000.0 } })
                {
                    var a = IsometricImport.Project(axis);
                    g.DrawLine(faint, o, new PointF(o.X + (float)(a[0] * scale), o.Y - (float)(a[1] * scale)));
                }
                var legs = r.Legs.Where(l => l.Include).ToList();
                for (var i = 1; i < points.Count; i++)
                {
                    var a = At(points[i - 1]);
                    var b = At(points[i]);
                    g.DrawLine(pen, a, b);
                    var leg = legs[i - 1];
                    var label = (i).ToString(CultureInfo.CurrentCulture) + (leg.Length.HasValue ? ": " + leg.Length.Value.ToString("0", CultureInfo.CurrentCulture) : "");
                    g.DrawString(label, font, Brushes.SteelBlue, (a.X + b.X) / 2 + 4, (a.Y + b.Y) / 2 - 14);
                    if (leg.Fittings.Any(f => IsometricImport.PipeFitting(f) != null)) g.FillEllipse(Brushes.DarkOrange, b.X - 4, b.Y - 4, 8, 8);
                }
                var s = At(points[0]);
                var t = At(points[points.Count - 1]);
                g.FillEllipse(Brushes.SeaGreen, s.X - 5, s.Y - 5, 10, 10);
                g.FillEllipse(Brushes.IndianRed, t.X - 5, t.Y - 5, 10, 10);
                g.DrawString(r.From.Length > 0 ? r.From : "start", font, Brushes.SeaGreen, s.X + 6, s.Y + 2);
                g.DrawString(r.To.Length > 0 ? r.To : "end", font, Brushes.IndianRed, t.X + 6, t.Y + 2);
                g.DrawString("N", font, Brushes.Gray, 8, 8);
                g.DrawLine(Pens.Gray, 10, 40, 30, 28);
            }
        }

        #endregion

        #region pipe segment

        void FillPipe()
        {
            session.Propose();
            dgvChecks.Rows.Clear();
            foreach (var i in session.Issues)
            {
                var k = dgvChecks.Rows.Add(i.Level == ImportIssue.Levels.Error ? "Error" : i.Level == ImportIssue.Levels.Warning ? "Warning" : "Note", i.Subject, i.Text);
                dgvChecks.Rows[k].DefaultCellStyle.ForeColor = i.Level == ImportIssue.Levels.Error ? Color.DarkRed : i.Level == ImportIssue.Levels.Warning ? Color.DarkGoldenrod : SystemColors.ControlText;
            }
            var targets = session.Targets();
            var keep = session.Applied?.GraphicObject.Tag ?? cbTarget.SelectedItem as string ?? (session.Target != "" ? session.Target : null);
            cbTarget.Items.Clear();
            cbTarget.Items.AddRange(targets.Cast<object>().ToArray());
            cbTarget.SelectedItem = keep != null && targets.Contains(keep) ? keep : targets[0];
            dgvSections.Rows.Clear();
            foreach (var s in session.Sections)
                dgvSections.Rows.Add(s.TipoSegmento == "Tubulaosimples" ? "Straight pipe" : s.TipoSegmento, s.Quantidade,
                    s.TipoSegmento == "Tubulaosimples" ? s.Comprimento.ToString("0.000", CultureInfo.CurrentCulture) : "",
                    s.TipoSegmento == "Tubulaosimples" ? s.Elevacao.ToString("0.000", CultureInfo.CurrentCulture) : "",
                    s.DE.ToString("0.###", CultureInfo.CurrentCulture) + " / " + s.DI.ToString("0.###", CultureInfo.CurrentCulture), s.Material);
            btnApply.Enabled = session.Sections.Count > 0 && !session.Issues.Any(i => i.Level == ImportIssue.Levels.Error);
            lblSummary.Text = session.Sections.Count == 0 ? L10n.T("No sections: correct the route first.") : IsometricImport.Summary(session.Sections) +
                (session.Issues.Any(i => i.Level == ImportIssue.Levels.Error) ? ". Correct the errors above first." : ".");
        }

        private void btnApply_Click(object sender, EventArgs e)
        {
            try
            {
                var obj = session.Apply(cbTarget.SelectedItem as string ?? IsometricImportSession.NewPipe);
                FillPipe();
                lblSummary.Text = L10n.T("The hydraulic profile of {0} now has {1} sections: {2}.", obj.GraphicObject.Tag, session.Sections.Count, IsometricImport.Summary(session.Sections));
            }
            catch (Exception ex) { lblSummary.Text = L10n.T("The profile could not be made: {0}", ex.GetBaseException().Message); }
        }

        #endregion
    }

    /// <summary>Opens the isometric import in the Windows interface.</summary>
    internal static class IsometricImportPrompt
    {
        internal static void Show(IFlowsheet fs) => Show(fs, null, null);

        /// <summary>Opens the import for the pipe segment with this name (from its editor; null for any), and runs done
        /// once it closes, with true when it wrote a hydraulic profile.</summary>
        internal static void Show(IFlowsheet fs, string pipeName, Action<bool> done)
        {
            bool applied;
            using (var wizard = new IsometricImportWizard(fs, IsometricImportSession.TagOf(fs, pipeName)))
            {
                wizard.ShowDialog(Form.ActiveForm);
                applied = wizard.Applied != null;
            }
            done?.Invoke(applied);
        }
    }
}
