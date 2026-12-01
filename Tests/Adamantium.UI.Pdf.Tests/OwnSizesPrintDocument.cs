using Adamantium.Mathematics;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;

namespace Adamantium.UI.Pdf.Tests;

/// <summary>Pages of their own sizes, as a PDF's or a text document's sections, drawing nothing.</summary>
internal sealed class OwnSizesPrintDocument(params Size<double>[] sizes) : IPrintDocument
{
    public string Title => "Own sizes";

    public bool HasOwnMargins => true;

    public int Paginate(PrintPage page) => sizes.Length;

    public void DrawPage(int index, IDrawingSession session)
    {
    }

    public Size<double>? PageSize(int index) => sizes[index];
}
