using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Pdf.Document;
using Adamantium.Pdf.Writing;
using Adamantium.UI.Core.Printing;

namespace Adamantium.UI.Pdf;

/// <summary>A document printed to a PDF file instead of a printer: each page drawn as it is on screen, in vector -
/// shapes, gradients, pictures - its text to be selected and found, each on the sheet it is printed on: the one asked
/// for, or that one turned the way the page lies.</summary>
public static class PdfPrintFile
{
    /// <summary>The PDF's units to the inch; the document draws in DIPs, 96 to the inch.</summary>
    private const double PointsPerDip = 72.0 / 96.0;

    /// <summary>Lays <paramref name="document"/> out on <paramref name="page"/>, makes it ready, and writes every page of
    /// it, each made ready in turn, to <paramref name="output"/>, which is not closed; a document of no pages is one
    /// blank sheet, as a printer would give - a PDF of none is not opened by many readers. The pages are drawn on the
    /// calling thread, as on the screen, each told of to <paramref name="progress"/> once written. Called off, it stops
    /// between pages; what was written is not a whole file.</summary>
    public static async Task SaveAsync(IPrintDocument document, PrintPage page, Stream output,
        CancellationToken cancellation = default, IProgress<PrintProgress> progress = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(output);
        var count = document.Paginate(page);
        await document.PrepareAsync(page, cancellation);
        var blank = count <= 0;
        var writer = new PdfDocumentWriter(output)
        {
            Title = document.Title,
            Created = DateTimeOffset.Now,
        };
        var pictures = new PdfPictures();
        for (var index = 0; index < count; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            await document.PreparePagesAsync([index], page, cancellation);
            var size = document.SheetOf(index, page).Size;
            var height = size.Height * PointsPerDip;
            // From DIPs down from the sheet's top left to points up from its bottom left.
            var toPage = new PdfMatrix(PointsPerDip, 0, 0, -PointsPerDip, 0, height);
            var content = new PdfContentBuilder();
            var session = new PdfContentSession(content, toPage, pictures, writer);
            document.DrawPage(index, session);
            session.CloseGroups();
            writer.AddPage(new PdfRectangle(0, 0, size.Width * PointsPerDip, height), content);
            progress?.Report(new PrintProgress(index + 1, count));
        }

        if (blank)
        {
            writer.AddPage(new PdfRectangle(0, 0, page.Size.Width * PointsPerDip, page.Size.Height * PointsPerDip),
                new PdfContentBuilder());
        }

        writer.Finish();
    }
}
