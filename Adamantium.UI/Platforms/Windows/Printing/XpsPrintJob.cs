using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Adamantium.UI.Core.Printing;
using Adamantium.Win32;
using Adamantium.Win32.Printing;
using Adamantium.Win32.Printing.Xps;
using static Adamantium.UI.Platforms.Windows.Printing.XpsGeometryPath;

namespace Adamantium.UI.Platforms.Windows.Printing;

/// <summary>A print job on Windows: the sheets written as XPS, page by page, into a Print Document Package job with
/// the job's PrintTicket - or into a stream, for a package of its own.</summary>
internal static class XpsPrintJob
{
    private static readonly Guid XpsTargetInterface = typeof(IXpsDocumentPackageTarget).GUID;

    /// <summary>Prints <paramref name="sheets"/> on <paramref name="printer"/>; <paramref name="output"/>, when given,
    /// takes what the driver makes instead of the device. A sheet turned from the job's way up - a page lying across -
    /// carries <paramref name="turnedTicket"/>, the job's ticket on the paper turned. Called off by
    /// <paramref name="cancellation"/>, the job is canceled and nothing is printed. Each sheet is made ready and drawn on
    /// the calling thread, which the job comes back to between them.</summary>
    public static async Task PrintAsync(string printer, IPrintDocument sheets, PrintPage sheet, XDocument ticket,
        XDocument turnedTicket, Stream output, IProgress<PrintProgress> progress, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        var factoryClass = PrintDocumentPackage.TargetFactoryClass;
        var factoryInterface = typeof(IPrintDocumentPackageTargetFactory).GUID;
        Marshal.ThrowExceptionForHR(Win32Interop.CoCreateInstance(ref factoryClass, IntPtr.Zero,
            Win32Interop.ClsCtxInprocServer, ref factoryInterface, out var created));
        var factory = (IPrintDocumentPackageTargetFactory)created;
        IPrintDocumentPackageTarget target = null;
        try
        {
            using var ticketStream = ticket != null ? PrintTicketProvider.Save(ticket) : null;
            Check(factory.CreateDocumentPackageTargetForPrintJob(printer, sheets.Title ?? "Document",
                output != null ? new ComStream(output) : null,
                ticketStream != null ? new ComStream(ticketStream) : null, out target));
            Check(target.GetPackageTarget(PrintDocumentPackage.MsXpsTarget, XpsTargetInterface, out var xps));
            var package = (IXpsDocumentPackageTarget)xps;
            try
            {
                Check(package.GetXpsOMFactory(out var objects));
                try
                {
                    Check(objects.CreatePartUri("/FixedDocumentSequence.fdseq", out var sequence));
                    Check(package.GetXpsOMPackageWriter(sequence, null, out var writer));
                    try
                    {
                        await WriteAsync(objects, writer, sheets, sheet, turnedTicket, progress, cancellation);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(writer);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(objects);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(package);
            }
        }
        catch
        {
            target?.Cancel();
            throw;
        }
        finally
        {
            if (target != null)
            {
                Marshal.ReleaseComObject(target);
            }

            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>Writes the sheets as one fixed document through <paramref name="writer"/>, each at its own size - a
    /// sheet turned from <paramref name="sheet"/>'s way up with <paramref name="turnedTicket"/> where there is one -
    /// then closes the package.</summary>
    internal static async Task WriteAsync(IXpsOMObjectFactory objects, IXpsOMPackageWriter writer,
        IPrintDocument sheets, PrintPage sheet, XDocument turnedTicket, IProgress<PrintProgress> progress,
        CancellationToken cancellation)
    {
        Check(objects.CreatePartUri("/Documents/1/FixedDocument.fdoc", out var document));
        Check(writer.StartNewDocument(document, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
        var count = Math.Max(1, sheets.Paginate(sheet));
        var language = CultureInfo.CurrentUICulture.Name is { Length: > 0 } name ? name : "en-US";
        using var pictures = new XpsPictures(objects);
        using var fonts = new XpsFonts(objects);
        using var turnedStream = turnedTicket != null ? PrintTicketProvider.Save(turnedTicket) : null;
        IXpsOMPrintTicketResource turned = null;
        try
        {
            for (var index = 0; index < count; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                await sheets.PreparePagesAsync([index], sheet, cancellation);
                var printedOn = sheets.SheetOf(index, sheet);
                if (printedOn.Orientation != sheet.Orientation && turnedStream != null && turned == null)
                {
                    Check(objects.CreatePartUri("/Documents/1/Metadata/TurnedPage_PT.xml", out var ticketName));
                    Check(objects.CreatePrintTicketResource(new ComStream(turnedStream), ticketName, out turned));
                }

                WritePage(objects, writer, sheets, index, printedOn,
                    printedOn.Orientation != sheet.Orientation ? turned : null, language, pictures, fonts);
                progress?.Report(new PrintProgress(index + 1, count));
            }
        }
        finally
        {
            if (turned != null)
            {
                Marshal.ReleaseComObject(turned);
            }
        }

        Check(writer.Close());
    }

    // One sheet, at its size, with the page's ticket where it has one of its own.
    private static void WritePage(IXpsOMObjectFactory objects, IXpsOMPackageWriter writer, IPrintDocument sheets,
        int index, PrintPage printedOn, IXpsOMPrintTicketResource ticket, string language, XpsPictures pictures,
        XpsFonts fonts)
    {
        var size = new XpsSize((float)printedOn.Size.Width, (float)printedOn.Size.Height);
        var part = "/Documents/1/Pages/" + (index + 1).ToString(CultureInfo.InvariantCulture) + ".fpage";
        Check(objects.CreatePartUri(part, out var pageName));
        Check(objects.CreatePage(size, language, pageName, out var page));
        try
        {
            Check(page.GetVisuals(out var visuals));
            try
            {
                var session = new XpsDrawingSession(objects, pictures, fonts, visuals);
                sheets.DrawPage(index, session);
                session.CloseGroups();
            }
            finally
            {
                Marshal.ReleaseComObject(visuals);
            }

            // The page's fonts are written with the glyphs it used, then the page with them.
            fonts.WritePage();
            Check(writer.AddPage(page, size, IntPtr.Zero, IntPtr.Zero, ticket, IntPtr.Zero));
        }
        finally
        {
            fonts.EndPage();
            Marshal.ReleaseComObject(page);
        }
    }
}
