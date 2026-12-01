using Adamantium.Mathematics;
using Adamantium.Pdf;
using Adamantium.Pdf.Document;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Pdf;
using Adamantium.UI.WebView.Cef;

namespace Adamantium.UI.WebView;

/// <summary>A web page to print: laid out by its browser, in the page's print style, on each sheet it is given - the
/// paper, which way up, the margins - as a PDF document whose pages are then drawn. The page's own margins, the
/// browser's or its style's, are kept unless others are chosen. Read by one print at a time: a job takes a
/// <see cref="Copy"/>.</summary>
internal sealed class WebPrintDocument : IPrintDocument
{
    private readonly WebViewBrowser _browser;

    // The page as the browser printed it last, and the sheet it was laid out on.
    private byte[] _pdf;
    private Size<double> _laidOutSize;
    private Thickness? _laidOutMargins;
    private PdfPrintDocument _pages;

    public WebPrintDocument(WebViewBrowser browser, string title)
    {
        ArgumentNullException.ThrowIfNull(browser);
        _browser = browser;
        Title = title ?? string.Empty;
    }

    private WebPrintDocument(WebPrintDocument from)
    {
        _browser = from._browser;
        Title = from.Title;
        _pdf = from._pdf;
        _laidOutSize = from._laidOutSize;
        _laidOutMargins = from._laidOutMargins;
    }

    public string Title { get; }

    /// <summary>The browser's own margins, or those of the page's print style.</summary>
    public bool HasOwnMargins => true;

    /// <summary>The same page, printed as last laid out, for a print job of its own: laid out on another sheet, the
    /// browser prints it again.</summary>
    public WebPrintDocument Copy() => new(this);

    /// <summary>Has the browser print the page on <paramref name="page"/>'s sheet, unless it is laid out on it already;
    /// an <see cref="IOException"/> when the browser would not print it, or what it printed cannot be read.</summary>
    public async Task LayOutAsync(PrintPage page, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(page);
        var laidOut = _pdf != null && _laidOutSize == page.Size && _laidOutMargins == page.Margins;
        if (laidOut && _pages != null)
        {
            return;
        }

        var pdf = laidOut ? _pdf : await _browser.PrintToPdfAsync(page).WaitAsync(cancellation);
        var pages = await Task.Run(() => Read(pdf), cancellation);

        // Called off while it was read: a newer layout is the document's.
        cancellation.ThrowIfCancellationRequested();
        _pdf = pdf;
        _laidOutSize = page.Size;
        _laidOutMargins = page.Margins;
        _pages = pages;
    }

    /// <summary>The pages the browser made on the sheet last laid out; none before.</summary>
    public int Paginate(PrintPage page) => _pages?.Paginate(page) ?? 0;

    /// <summary>Draws a page as the browser printed it: the whole sheet, its margins in it.</summary>
    public void DrawPage(int index, IDrawingSession session) => _pages?.DrawPage(index, session);

    private PdfPrintDocument Read(byte[] pdf)
    {
        try
        {
            return new PdfPrintDocument(PdfDocument.Open(pdf), Title);
        }
        catch (PdfException unreadable)
        {
            throw new IOException("The page the browser printed cannot be read.", unreadable);
        }
    }
}
