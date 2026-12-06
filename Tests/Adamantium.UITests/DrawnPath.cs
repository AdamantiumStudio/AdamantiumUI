using System;
using System.Linq;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UITests.Rendering;

namespace Adamantium.UITests;

/// <summary>A path whose drawing a test records: the geometry it draws, as it draws it.</summary>
internal sealed class DrawnPath : Path
{
    public Geometry Drawn => DrawnBy(Draw);

    public void Draw(IDrawingSession session) => DrawStretched(session, Fill, Data, GetPen());

    /// <summary>The one geometry <paramref name="draw"/> drew.</summary>
    internal static Geometry DrawnBy(Action<IDrawingSession> draw)
    {
        var session = new RecordingDrawingSession();
        draw(session);
        return session.Geometries.Single().Geometry;
    }
}
