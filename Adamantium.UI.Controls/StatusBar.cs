using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Controls;

/// <summary>The strip along the bottom of a window or a document that tells how things stand - where the caret is, how
/// the file is saved, what the build found - as an IDE's has. Its fields are <see cref="StatusBarItem"/>s written in its
/// markup, or made for the data items of its <see cref="ItemsControl.ItemsSource"/>; a <see cref="Separator"/> stands
/// between groups, and any other element written in it - a progress bar - stands as it is. The fields line up from the
/// left, and one docked right with <c>DockPanel.Dock="Right"</c> from the right. Its fields that act are
/// one stop for Tab, the arrows go from one to the next; a bar that only tells is none.</summary>
public class StatusBar : ItemsControl
{
    /// <summary>How long a field stays as the bar narrows: the fields that do not fit go, the lowest priority first, of the
    /// same priority the one written later. Default 0.</summary>
    public static readonly AdamantiumProperty PriorityProperty = AdamantiumProperty.RegisterAttached("Priority",
        typeof(int), typeof(UIComponent),
        new PropertyMetadata(0, PropertyMetadataOptions.AffectsParentMeasure | PropertyMetadataOptions.AffectsParentArrange));

    /// <summary>Whether a field narrows as the bar does - a message cut short - before any field goes; it goes only
    /// once it has no width left. Default false.</summary>
    public static readonly AdamantiumProperty ShrinksProperty = AdamantiumProperty.RegisterAttached("Shrinks",
        typeof(bool), typeof(UIComponent),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsParentMeasure | PropertyMetadataOptions.AffectsParentArrange));

    static StatusBar()
    {
        FocusableProperty.OverrideMetadata(typeof(StatusBar), new PropertyMetadata(false));
        KeyboardNavigation.TabNavigationProperty.OverrideMetadata(typeof(StatusBar),
            new PropertyMetadata(KeyboardNavigationMode.Once));
        KeyboardNavigation.DirectionalNavigationProperty.OverrideMetadata(typeof(StatusBar),
            new PropertyMetadata(KeyboardNavigationMode.Cycle));
    }

    public static int GetPriority(IUIComponent field) => field.GetValue<int>(PriorityProperty);

    public static void SetPriority(IUIComponent field, int priority) => field.SetValue(PriorityProperty, priority);

    public static bool GetShrinks(IUIComponent field) => field.GetValue<bool>(ShrinksProperty);

    public static void SetShrinks(IUIComponent field, bool shrinks) => field.SetValue(ShrinksProperty, shrinks);

    protected internal override IUIComponent GetContainerForItem(object item)
    {
        var field = new StatusBarItem();
        if (ItemContainerStyle != null)
        {
            field.Styles.Add(ItemContainerStyle);
        }

        return field;
    }

    protected internal override void PrepareContainer(IUIComponent container, object item)
    {
        base.PrepareContainer(container, item);
        if (container is not StatusBarItem field || ReferenceEquals(field, item))
        {
            return;
        }

        field.DataContext = item;
        field.ContentTemplate = ItemTemplate;
        field.ContentTemplateSelector = ItemTemplateSelector;
        field.Content = item;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new StatusBarAutomationPeer(this);
}
