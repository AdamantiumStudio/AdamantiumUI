using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Remote;

namespace Adamantium.UI.Remote;

/// <summary>What the host tells a <see cref="RemoteUniverse"/>: apart from it, since the connection serves every public
/// method of the object it is given.</summary>
internal sealed class RemoteUniverseViewer : IUniverseViewer
{
    private readonly RemoteUniverse _universe;

    public RemoteUniverseViewer(RemoteUniverse universe)
    {
        _universe = universe;
    }

    public void Greet(RemoteHello hello)
    {
    }

    public void ShowSurface(RemoteSurface surface) => _universe.ShowSurface(surface);

    public void ShowFrame(ulong frame) => _universe.ShowFrame(frame);

    public void EndUniverse() => _universe.EndUniverse();

    public void ShowCursor(OutputCursor cursor) => _universe.ShowCursor(cursor);

    public void ShowInputMethodCaret(Rectangle<float> caret) => _universe.ShowInputMethodCaret(caret);

    public void EnableInputMethod(bool enabled) => _universe.EnableInputMethod(enabled);

    public void HoldPointer(bool hold, Vector2<float> origin) => _universe.HoldPointer(hold, origin);
}
