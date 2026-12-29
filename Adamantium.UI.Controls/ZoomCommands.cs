using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Controls;

/// <summary>The commands of a view that zooms, with their usual keys: the <see cref="ZoomBox"/> with the focus in it
/// does them. A <see cref="KeyBinding"/> to one gives it another key.</summary>
public static class ZoomCommands
{
    public static RoutedCommand ZoomIn { get; } = new(nameof(ZoomIn), typeof(ZoomCommands),
        new KeyGesture(Key.OemPlus, ModifierKeys.Control), new KeyGesture(Key.NumPadAdd, ModifierKeys.Control),
        new KeyGesture(Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift));

    public static RoutedCommand ZoomOut { get; } = new(nameof(ZoomOut), typeof(ZoomCommands),
        new KeyGesture(Key.OemMinus, ModifierKeys.Control), new KeyGesture(Key.NumPadSubtract, ModifierKeys.Control));

    /// <summary>To the content's own size.</summary>
    public static RoutedCommand ResetZoom { get; } = new(nameof(ResetZoom), typeof(ZoomCommands),
        new KeyGesture(Key.D0, ModifierKeys.Control), new KeyGesture(Key.NumPad0, ModifierKeys.Control));

    /// <summary>The whole content in the view.</summary>
    public static RoutedCommand FitContent { get; } = new(nameof(FitContent), typeof(ZoomCommands),
        new KeyGesture(Key.D9, ModifierKeys.Control), new KeyGesture(Key.NumPad9, ModifierKeys.Control));
}
