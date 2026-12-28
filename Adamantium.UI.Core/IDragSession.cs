using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Core;

/// <summary>The drag of a context's trees, one at a time: every window of an application shares it, so a drag goes from
/// window to window; a universe's scene has its own.</summary>
public interface IDragSession
{
    /// <summary>Whether a drag of the context's own is in flight: its keys are the drag's while it lasts.</summary>
    bool IsDragging { get; }

    /// <summary>A press on a drag source: arms its drag, which starts as the pointer moves past the threshold.</summary>
    void Press(IInputComponent source, PointerPressedEventArgs e);

    /// <summary>Whether a press on <paramref name="element"/> would drag something: the one rule both a press and the
    /// cursor over it go by.</summary>
    bool PressDrags(IUIComponent element);

    /// <summary>A press in a table whose rows can be dragged: arms the drag of the row it landed on.</summary>
    void PressRow(IInputComponent table, PointerPressedEventArgs e);

    /// <summary>A key pressed in one of the context's windows: Esc cancels the drag in flight.</summary>
    void KeyDown(KeyEventArgs e);

    /// <summary>Starts a drag of <paramref name="data"/> from <paramref name="source"/> from code, as a press past the
    /// threshold would; false when one is already in flight or nothing can be carried.</summary>
    bool Start(IInputComponent source, object data, DragDropEffects allowedEffects);

    /// <summary>Carries on from <paramref name="source"/> a drag that began in another instance of this process, with its
    /// data and picture; false when one is already in flight.</summary>
    bool CarryOn(IInputComponent source, IDataPackage data, DragDropEffects allowedEffects, DragGhostPicture picture);

    /// <summary>A drag of another instance of this process is over <paramref name="root"/> at <paramref name="point"/>,
    /// in the root's device pixels, offering <paramref name="offered"/>. Any thread; returns the effect last settled on.
    /// </summary>
    DragDropEffects DragOver(IRootVisualComponent root, IDataPackage data, PixelPoint point, DragDropEffects offered);

    /// <summary>That drag left <paramref name="root"/>, or ended away from it. Any thread.</summary>
    void DragLeave(IRootVisualComponent root);

    /// <summary>That drag was dropped on <paramref name="root"/> at <paramref name="point"/>. Any thread; returns the
    /// effect last settled on, which the drag's source is told.</summary>
    DragDropEffects Drop(IRootVisualComponent root, IDataPackage data, PixelPoint point, DragDropEffects offered);

    /// <summary>Makes <paramref name="window"/> accept drops from other applications.</summary>
    void AcceptNativeDrops(IWindow window);

    /// <summary>Stops <paramref name="window"/> accepting drops from other applications, as it closes.</summary>
    void RefuseNativeDrops(IWindow window);

    /// <summary>The OS is about to begin a drag out of <paramref name="window"/> by itself, and asks what the press
    /// there would carry into other applications; false for nothing. The source is told that its drag has started.
    /// </summary>
    bool TryOfferToSystem(IWindow window, out NativeDragOffer offer);

    /// <summary>The OS has begun the drag of <paramref name="offer"/>, and carries it from here on
    /// (<see cref="INativeDragDrop.BeginDrag"/>); false when it is offered no longer.</summary>
    bool HandToSystem(NativeDragOffer offer);

    /// <summary>The OS does not carry <paramref name="offer"/> after all: its source is told that the drag ended with
    /// nothing done. A next press or offer takes it back too.</summary>
    void TakeBack(NativeDragOffer offer);
}
