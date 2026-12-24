using Adamantium.Mathematics;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>Shows one hover tooltip at a time for elements with <see cref="ToolTipProperty"/> set, after
/// <see cref="InitialShowDelayProperty"/>; leaving the element hides it.</summary>
public static class ToolTipService
{
    /// <summary>The tooltip shown for an element: its own <see cref="InputUIComponent.ToolTip"/> is written into it.</summary>
    public static readonly AdamantiumProperty ToolTipProperty = InputUIComponent.ShownToolTipProperty;

    /// <summary>Hover delay before the tooltip appears, in milliseconds (default 500).</summary>
    public static readonly AdamantiumProperty InitialShowDelayProperty = AdamantiumProperty.RegisterAttached(
        "InitialShowDelay", typeof(double), typeof(AdamantiumComponent), new PropertyMetadata(500.0));

    /// <summary>Where the card sits relative to the element (default <see cref="PlacementMode.Bottom"/>).</summary>
    public static readonly AdamantiumProperty PlacementProperty = AdamantiumProperty.RegisterAttached(
        "Placement", typeof(PlacementMode), typeof(AdamantiumComponent), new PropertyMetadata(PlacementMode.Bottom));

    /// <summary>The width a card grows to before its text goes on in a new line; NaN, the default, leaves it to the
    /// theme (<c>ToolTipMaxWidth</c>). Inherited: set on a window or a panel, it holds for the texts of all tooltips inside.
    /// A tooltip that is an element is as wide as it asks to be, until this is set on its own element.</summary>
    public static readonly AdamantiumProperty MaxWidthProperty = AdamantiumProperty.RegisterAttached(
        "MaxWidth", typeof(double), typeof(AdamantiumComponent),
        new PropertyMetadata(double.NaN, PropertyMetadataOptions.Inherits));

    /// <summary>Whether the element takes hover and shows its tooltip though it or an ancestor is disabled - the "why"
    /// beside something that cannot be used (default false).</summary>
    public static readonly AdamantiumProperty ShowOnDisabledProperty = DisabledHover.ShowOnDisabledProperty;

    /// <summary>Tooltips of the element's parts (<see cref="IToolTipRegions"/>): the card shows under the part the pointer
    /// rests on, after <see cref="InitialShowDelayProperty"/>, and goes as the pointer leaves the part. Set, it takes the
    /// place of <see cref="ToolTipProperty"/> on the element.</summary>
    public static readonly AdamantiumProperty ToolTipRegionsProperty = AdamantiumProperty.RegisterAttached(
        "ToolTipRegions", typeof(IToolTipRegions), typeof(AdamantiumComponent),
        new PropertyMetadata(null, OnToolTipRegionsChanged));

    public static IToolTipRegions GetToolTipRegions(AdamantiumComponent element) =>
        element.GetValue<IToolTipRegions>(ToolTipRegionsProperty);

    public static void SetToolTipRegions(AdamantiumComponent element, IToolTipRegions value) =>
        element.SetValue(ToolTipRegionsProperty, value);

    /// <summary>Asks the parts of <paramref name="element"/> again where the pointer rests on it: for what is under a
    /// still pointer that moved - a page scrolled by the wheel.</summary>
    public static void RefreshToolTipRegions(IInputComponent element)
    {
        if (element != null)
        {
            TipsOf(element)?.RefreshRegions(element);
        }
    }

    public static bool GetShowOnDisabled(AdamantiumComponent element) => element.GetValue<bool>(ShowOnDisabledProperty);
    public static void SetShowOnDisabled(AdamantiumComponent element, bool value) => element.SetValue(ShowOnDisabledProperty, value);

    public static object GetToolTip(AdamantiumComponent element) => element.GetValue(ToolTipProperty);
    public static void SetToolTip(AdamantiumComponent element, object value) => element.SetValue(ToolTipProperty, value);

    public static double GetInitialShowDelay(AdamantiumComponent element) => element.GetValue<double>(InitialShowDelayProperty);
    public static void SetInitialShowDelay(AdamantiumComponent element, double value) => element.SetValue(InitialShowDelayProperty, value);

    public static PlacementMode GetPlacement(AdamantiumComponent element) => element.GetValue<PlacementMode>(PlacementProperty);
    public static void SetPlacement(AdamantiumComponent element, PlacementMode value) => element.SetValue(PlacementProperty, value);

    public static double GetMaxWidth(AdamantiumComponent element) => element.GetValue<double>(MaxWidthProperty);
    public static void SetMaxWidth(AdamantiumComponent element, double value) =>
        element.SetValue(MaxWidthProperty, value);

    // The tips of the host the element is shown in - a window, a plate; none for one in no host's tree.
    private static ToolTips TipsOf(IInputComponent element) => Popup.FindPopupHost(element)?.PopupLayer.ToolTips;

    private static void OnToolTipRegionsChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not IInputComponent input)
        {
            return;
        }

        input.RemoveHandler(PointerEvents.PointerMovedEvent, RegionsMoved);
        input.PointerExited -= RegionsExited;
        if (e.NewValue != null)
        {
            input.AddHandler(PointerEvents.PointerMovedEvent, RegionsMoved, handledEventsToo: true);
            input.PointerExited += RegionsExited;
            return;
        }

        TipsOf(input)?.LeaveRegions(input);
    }

    private static readonly PointerEventHandler RegionsMoved = OnRegionsPointerMoved;
    private static readonly PointerEventHandler RegionsExited = OnRegionsPointerExited;

    private static void OnRegionsPointerMoved(object sender, PointerEventArgs e)
    {
        if (sender is IInputComponent input && TipsOf(input) is { } tips)
        {
            tips.MoveOnRegions(input, e, (e.Modifiers & PressedButtons) != 0,
                HasTipOfItsOwn(e.OriginalSource as IUIComponent, input));
        }
    }

    private const InputModifiers PressedButtons = InputModifiers.LeftMouseButton | InputModifiers.RightMouseButton |
                                                InputModifiers.MiddleMouseButton | InputModifiers.X1MouseButton |
                                                InputModifiers.X2MouseButton;

    private static bool HasTipOfItsOwn(IUIComponent from, IInputComponent owner)
    {
        for (var node = from; node != null && !ReferenceEquals(node, owner); node = node.VisualParent)
        {
            if (node.GetValue(ToolTipProperty) != null || node.GetValue(ToolTipRegionsProperty) != null)
            {
                return true;
            }
        }

        return false;
    }

    private static void OnRegionsPointerExited(object sender, PointerEventArgs e)
    {
        if (sender is IInputComponent { IsPointerOver: false } input)
        {
            TipsOf(input)?.LeaveRegions(input);
        }
    }

    /// <summary>Starts following pointers into every element, for one with a tooltip, and presses. Called once, as the
    /// library loads.</summary>
    internal static void WatchPointers()
    {
        PointerEvents.PreviewPointerPressedEvent.RegisterClassHandler<IInputComponent>(
            new PointerPressedEventHandler(OnPointerPressed), handledEventsToo: true);
        PointerEvents.PointerEnteredEvent.RegisterClassHandler<IInputComponent>(new PointerEventHandler(OnPointerEntered));
    }

    private static void OnPointerEntered(object sender, PointerEventArgs e)
    {
        if (sender is IInputComponent input && input.GetValue(ToolTipProperty) != null &&
            input.GetValue(ToolTipRegionsProperty) == null)
        {
            TipsOf(input)?.Enter(input, e);
        }
    }

    // A press acts on the element: its tip, up or still to come, goes, and comes again only on the next hover - a
    // button that drops a menu had its tip drawn over the menu.
    private static void OnPointerPressed(object sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(sender, e.OriginalSource) && sender is IInputComponent input &&
            e.OriginalSource is IUIComponent pressed)
        {
            TipsOf(input)?.Press(pressed);
        }
    }
}
