using System;

namespace Adamantium.UI.Core.Input;

/// <summary>Where a root that keeps its drags - a scene's overlay - is shown in a window of the same process: drags pass
/// through it both ways. One over it goes on in the root; one leaving the root goes on in the window from it.</summary>
public interface IDragBridge
{
    /// <summary>Drags of the window over the bridge go on in <paramref name="root"/>, with the same data.</summary>
    void Connect(IRootVisualComponent root);

    /// <summary>The window's pointer is on the root itself, not off it or over the window's own controls drawn above it.
    /// Read from any thread.</summary>
    bool IsPointerOverRoot { get; }

    /// <summary>The root is shown here no more: drags pass neither way.</summary>
    void Disconnect();

    /// <summary>Carries on in the window a drag that left the root, with its data, allowed effects and picture;
    /// <paramref name="completed"/> hears how it ended, on the window's thread.</summary>
    void CarryOn(IDataPackage data, DragDropEffects allowedEffects, DragGhostPicture picture,
        Action<DragDropEffects> completed);
}
