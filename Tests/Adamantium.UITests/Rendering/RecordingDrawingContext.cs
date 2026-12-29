using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;

namespace Adamantium.UITests.Rendering;

/// <summary>Hands every element one session that records what is drawn into it.</summary>
internal sealed class RecordingDrawingContext : IDrawingContext
{
    public RecordingDrawingSession Session { get; } = new();

    public IDrawingSession ForControl(IUIComponent component) => Session;
}
