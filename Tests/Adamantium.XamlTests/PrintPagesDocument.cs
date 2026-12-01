using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;

namespace Adamantium.XamlTests;

/// <summary>A document of so many blank pages.</summary>
internal sealed class PrintPagesDocument(int count) : IPrintDocument
{
    public string Title => "Pages";

    public int Paginate(PrintPage page) => count;

    public void DrawPage(int index, IDrawingSession session)
    {
    }
}
