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

    /// <summary>Makes <paramref name="window"/> accept drops from other applications.</summary>
    void AcceptNativeDrops(IWindow window);

    /// <summary>Stops <paramref name="window"/> accepting drops from other applications, as it closes.</summary>
    void RefuseNativeDrops(IWindow window);
}
