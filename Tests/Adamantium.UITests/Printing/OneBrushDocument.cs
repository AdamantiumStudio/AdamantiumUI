using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Printing;

namespace Adamantium.UITests.Printing;

/// <summary>One page with one rectangle painted with the brush given, at <see cref="PrintFormSamples.Area"/>.</summary>
internal sealed class OneBrushDocument(Brush brush) : IPrintDocument
{
    public string Title => brush.GetType().Name;

    public int Paginate(PrintPage page) => 1;

    public void DrawPage(int index, IDrawingSession session) => session.DrawRectangle(brush, PrintFormSamples.Area);
}
