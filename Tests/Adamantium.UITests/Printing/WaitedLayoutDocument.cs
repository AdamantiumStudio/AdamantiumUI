using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;

namespace Adamantium.UITests.Printing;

/// <summary>A document laid out on each sheet only once a test lets it - as a web page its browser prints: three pages
/// on a sheet standing up, two on one on its side. Tells each layout asked for, its sheet and whether it was called off.
/// </summary>
internal sealed class WaitedLayoutDocument : IPrintDocument
{
    private bool _landscape;

    public List<(PrintPage Sheet, TaskCompletionSource Done, CancellationToken Cancellation)> Asked { get; } = [];

    public string Title => "Waited";

    public Task LayOutAsync(PrintPage page, CancellationToken cancellation)
    {
        // Let or called off, it goes on at once, on the test's thread.
        var done = new TaskCompletionSource();
        cancellation.Register(() => done.TrySetCanceled(cancellation));
        Asked.Add((page, done, cancellation));
        return Laid(page, done.Task);
    }

    // Laid out once let: from then on its pages are those of that sheet.
    private async Task Laid(PrintPage page, Task let)
    {
        await let;
        _landscape = page.Orientation == PageOrientation.Landscape;
    }

    public int Paginate(PrintPage page) => _landscape ? 2 : 3;

    public void DrawPage(int index, IDrawingSession session)
    {
    }
}
