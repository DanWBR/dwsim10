using DWSIM.Interfaces;
using DWSIM.Localization;
using SkiaSharp;
using Surface = DWSIM.Drawing.SkiaSharp.GraphicsSurface;

namespace DWSIM.Reports.Sections
{
    /// <summary>The picture of the whole flowsheet, as vectors in the PDF.</summary>
    public sealed class FlowsheetDiagramSection : IReportSection
    {
        public const string SectionId = "flowsheet.diagram";

        public string Id => SectionId;
        public string DisplayName => "Process Flow Diagram";
        public string Description => "The picture of the whole flowsheet, fitted to the page and turned 90 degrees to the left when it becomes larger that way.";

        public bool IsAvailable(IFlowsheet flowsheet) => flowsheet.GetSurface() is Surface;

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = true };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            schema.Options.Add(new ReportOptionInfo("Rotation", L10n.T("Turn 90 degrees to the left"), ReportOptionKind.Choice, "auto", "auto", "left", "none"));
            schema.Options.Add(new ReportOptionInfo("Caption", L10n.T("Caption"), ReportOptionKind.Text, ""));
            return schema;
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var fs = context.Flowsheet;
            var surface = fs.GetSurface() as Surface;
            if (surface == null)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have a drawing surface."), true);
                return;
            }
            // a headless surface does not know its flowsheet, and it draws only when it does
            if (surface.Flowsheet == null) surface.Flowsheet = fs;
            var bounds = surface.GetContentBounds();
            if (bounds.IsEmpty)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have objects."), true);
                return;
            }
            var aspect = bounds.Height / bounds.Width;
            // the connectors compute their paths while they are drawn, so the first frame is thrown away
            using (var recorder = new SKPictureRecorder())
            {
                surface.DrawFitted(recorder.BeginRecording(new SKRect(0, 0, 800, 800 * aspect)), 800, 800 * aspect);
                recorder.EndRecording().Dispose();
            }
            if (Rotates(context, entry, bounds))
            {
                // turned 90 degrees to the left: the left side of the flowsheet is at the bottom of the page
                document.Drawing((canvas, width, height) =>
                {
                    canvas.Save();
                    canvas.Translate(0, height);
                    canvas.RotateDegrees(-90);
                    try { surface.DrawFitted(canvas, height, width); }
                    finally { canvas.Restore(); }
                }, 1.0 / aspect, 1.0, entry.Option("Caption", null));
                return;
            }
            document.Drawing((canvas, width, height) => surface.DrawFitted(canvas, width, height), aspect, 1.0, entry.Option("Caption", null));
        }

        /// <summary>
        /// Whether the flowsheet is drawn turned 90 degrees to the left. The option Rotation is
        /// "left", "none" or "auto", which is the default and turns the flowsheet when it becomes
        /// larger on the page that way: a wide flowsheet on a portrait page, a tall one on a
        /// landscape page.
        /// </summary>
        static bool Rotates(ReportContext context, ReportSectionEntry entry, SKRect bounds)
        {
            var mode = (entry.Option("Rotation", "auto") ?? "auto").Trim().ToLowerInvariant();
            if (mode == "left") return true;
            if (mode == "none") return false;
            var definition = context.Definition;
            PageGeometry.Size(definition != null ? definition.PageSize : PageSize.A4, entry.Landscape ?? (definition != null && definition.Landscape), out var w, out var h);
            // the room of the picture on the page, without the margins, the header, the footer and the heading
            w -= 100; h -= 170;
            var upright = System.Math.Min(w / bounds.Width, h / bounds.Height);
            var turned = System.Math.Min(w / bounds.Height, h / bounds.Width);
            return turned > upright * 1.15;
        }
    }
}
