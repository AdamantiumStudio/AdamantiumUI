using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Printing;

namespace Adamantium.UITests.Printing;

/// <summary>A landscape page of its own size - on an upright sheet, or on one turned its way - its text an element printed cut to the page,
/// as an editor's page is.</summary>
internal sealed class TurnedPageDocument : IPrintDocument
{
    private readonly ElementPrintDocument _inner;
    private readonly Size<double> _size = new(PaperSize.A4.Height, PaperSize.A4.Width);

    public TurnedPageDocument()
    {
        var block = new TextBlock
        {
            Text = "The last section has a page of its own: the sheet is turned to landscape, while the pages before " +
                   "stay upright. Orientation, Margins and Size change the section the caret is in.",
            FontSize = 16,
            Width = 900,
            TextWrapping = TextWrapping.WrapByWords,
            Foreground = new Adamantium.UI.Core.Media.SolidColorBrush(Colors.Black),
        };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(block);
        _inner = new ElementPrintDocument(block) { Region = new Rect(0, 0, _size.Width, _size.Height) };
        _inner.Paginate(new PrintPage(new PaperSize("Page", _size.Width, _size.Height)) { Margins = new Thickness(0) });
    }

    public string Title => "Turned";

    public bool HasOwnMargins => true;

    public int Paginate(PrintPage page) => 1;

    public Size<double>? PageSize(int index) => _size;

    public void DrawPage(int index, IDrawingSession session) => _inner.DrawPage(0, session);
}
