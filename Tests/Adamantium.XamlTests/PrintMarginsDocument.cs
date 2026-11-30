using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;

namespace Adamantium.XamlTests;

/// <summary>A page that draws nothing, of margins of its own or not.</summary>
internal sealed class PrintMarginsDocument(bool hasOwnMargins) : IPrintDocument
{
    public string Title => "Margins";

    public bool HasOwnMargins => hasOwnMargins;

    public int Paginate(PrintPage page) => 1;

    public void DrawPage(int index, IDrawingSession session)
    {
    }
}
