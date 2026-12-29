using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>A small mark that says "there is something here": a count, or a dot with no number. Stands on its own and is
/// placed by its parent, typically over the corner of an icon or a button. A count of zero says nothing, so the badge
/// is not shown for it unless <see cref="ShowZero"/> asks. A press goes through it, to what is under; with
/// <c>IsHitTestVisible</c> on, it takes the pointer itself, for a tooltip of its own.</summary>
public class Badge : Control
{
    /// <summary>The number shown.</summary>
    public static readonly AdamantiumProperty CountProperty = AdamantiumProperty.Register(nameof(Count),
        typeof(int), typeof(Badge), new PropertyMetadata(0, OnShownChanged));

    /// <summary>The largest number shown as is; a greater count reads "<c>MaxCount</c>+".</summary>
    public static readonly AdamantiumProperty MaxCountProperty = AdamantiumProperty.Register(nameof(MaxCount),
        typeof(int), typeof(Badge), new PropertyMetadata(99, OnShownChanged));

    /// <summary>A dot with no number: "something new", when how much does not matter. A dot is shown whatever the
    /// count.</summary>
    public static readonly AdamantiumProperty IsDotProperty = AdamantiumProperty.Register(nameof(IsDot),
        typeof(bool), typeof(Badge), new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnShownChanged));

    /// <summary>Show a count of zero rather than nothing - where "none" is itself the news, as "0 errors" after a build.</summary>
    public static readonly AdamantiumProperty ShowZeroProperty = AdamantiumProperty.Register(nameof(ShowZero),
        typeof(bool), typeof(Badge), new PropertyMetadata(false, OnShownChanged));

    /// <summary>What the badge says: the count, capped by <see cref="MaxCount"/>.</summary>
    public static readonly AdamantiumProperty TextProperty = AdamantiumProperty.RegisterReadOnly(nameof(Text),
        typeof(string), typeof(Badge), new PropertyMetadata("0", PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether the badge has nothing to say: a zero count, not a dot, and <see cref="ShowZero"/> off. The theme
    /// hides it then; it takes no room.</summary>
    public static readonly AdamantiumProperty IsEmptyProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsEmpty), typeof(bool), typeof(Badge), new PropertyMetadata(true, PropertyMetadataOptions.AffectsMeasure));

    static Badge()
    {
        // The number stands on the badge's own plate: the color of the text around the badge is not for it.
        ForegroundProperty.OverrideMetadata(typeof(Badge),
            new PropertyMetadata(Brushes.Transparent, PropertyMetadataOptions.AffectsRender));
        // Laid over the corner of a button, a badge must not take the presses meant for it.
        IsHitTestVisibleProperty.OverrideMetadata(typeof(Badge), new PropertyMetadata(false));
    }

    public int Count
    {
        get => GetValue<int>(CountProperty);
        set => SetValue(CountProperty, value);
    }

    public int MaxCount
    {
        get => GetValue<int>(MaxCountProperty);
        set => SetValue(MaxCountProperty, value);
    }

    public bool IsDot
    {
        get => GetValue<bool>(IsDotProperty);
        set => SetValue(IsDotProperty, value);
    }

    public bool ShowZero
    {
        get => GetValue<bool>(ShowZeroProperty);
        set => SetValue(ShowZeroProperty, value);
    }

    public string Text
    {
        get => GetValue<string>(TextProperty);
        private set => SetReadOnlyValue(TextProperty, value);
    }

    public bool IsEmpty
    {
        get => GetValue<bool>(IsEmptyProperty);
        private set => SetReadOnlyValue(IsEmptyProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new BadgeAutomationPeer(this);

    private static void OnShownChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not Badge badge)
        {
            return;
        }

        badge.Text = badge.Count > badge.MaxCount ? badge.MaxCount + "+" : badge.Count.ToString();
        badge.IsEmpty = badge.Count == 0 && !badge.IsDot && !badge.ShowZero;
    }
}
