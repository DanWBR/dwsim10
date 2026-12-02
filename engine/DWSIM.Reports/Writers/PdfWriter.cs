using System.IO;
using SkiaSharp;

namespace DWSIM.Reports
{
    /// <summary>
    /// Writes a <see cref="ReportDocument"/> as a PDF with SkiaSharp's own PDF backend, from the
    /// pages that <see cref="PageRenderer"/> lays out.
    /// </summary>
    public static class PdfWriter
    {
        public static void Write(ReportDocument doc, string path)
        {
            if (File.Exists(path)) File.Delete(path);
            var pages = PageRenderer.Render(doc);
            try
            {
                using (var stream = new SKFileWStream(path))
                using (var pdf = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { Title = doc.Title, Creator = "DWSIM", Producer = "DWSIM" }))
                {
                    foreach (var page in pages)
                    {
                        var canvas = pdf.BeginPage(page.Width, page.Height);
                        page.Draw(canvas);
                        pdf.EndPage();
                    }
                    pdf.Close();
                }
            }
            finally
            {
                foreach (var page in pages) page.Dispose();
            }
        }
    }
}
