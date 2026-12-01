using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;

namespace Adamantium.XamlTests;

/// <summary>A document of one blank page that keeps the resolution it was last made ready at.</summary>
internal sealed class ResolutionRecordingDocument : IPrintDocument
{
    public string Title => "Pictures";

    /// <summary>The raster resolution the document was last made ready at; 0 before it was.</summary>
    public int PreparedDotsPerInch { get; private set; }

    public int Paginate(PrintPage page) => 1;

    public void DrawPage(int index, IDrawingSession session)
    {
    }

    public Task PrepareAsync(PrintPage page, CancellationToken cancellation)
    {
        PreparedDotsPerInch = page.RasterDotsPerInch;
        return Task.CompletedTask;
    }
}
