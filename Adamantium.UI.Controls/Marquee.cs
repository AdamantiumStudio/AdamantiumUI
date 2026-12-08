using Adamantium.Mathematics;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>Running text, as players show a song too long for its place: its <see cref="Content"/> - a string, or anything
/// <see cref="ContentTemplate"/> shows - laid out as long as it is along <see cref="Orientation"/>, and where it is longer
/// than the marquee, moved along it at <see cref="Speed"/> - to the left, or up - as <see cref="Mode"/> says: round and
/// round as a ribbon, its beginning again right after its end, <see cref="Gap"/> between them; or to its end and back.
/// It is held for <see cref="Pause"/> each time its beginning is in place. One that fits stands still; other content, or
/// content of another length - the next song - begins at its beginning. What goes past its edges is cut off there; room
/// around it is a margin's.</summary>
/// <remarks>A ribbon shows the content twice, side by side: content that is an element, which can stand in one place
/// only, runs to its end and back instead.</remarks>
public class Marquee : InputUIComponent
{
    public static readonly AdamantiumProperty ContentProperty = AdamantiumProperty.Register(nameof(Content),
        typeof(object), typeof(Marquee), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnContentChanged));

    public static readonly AdamantiumProperty ContentTemplateProperty = AdamantiumProperty.Register(nameof(ContentTemplate),
        typeof(DataTemplate), typeof(Marquee), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnContentChanged));

    public static readonly AdamantiumProperty ModeProperty = AdamantiumProperty.Register(nameof(Mode),
        typeof(MarqueeMode), typeof(Marquee),
        new PropertyMetadata(MarqueeMode.Loop, PropertyMetadataOptions.AffectsArrange, OnModeChanged));

    public static readonly AdamantiumProperty OrientationProperty = AdamantiumProperty.Register(nameof(Orientation),
        typeof(Orientation), typeof(Marquee),
        new PropertyMetadata(Orientation.Horizontal, PropertyMetadataOptions.AffectsMeasure, OnModeChanged));

    public static readonly AdamantiumProperty GapProperty = AdamantiumProperty.Register(nameof(Gap),
        typeof(double), typeof(Marquee), new PropertyMetadata(40.0, PropertyMetadataOptions.AffectsArrange, OnRunChanged));

    public static readonly AdamantiumProperty SpeedProperty = AdamantiumProperty.Register(nameof(Speed),
        typeof(double), typeof(Marquee), new PropertyMetadata(30.0, OnRunChanged));

    public static readonly AdamantiumProperty PauseProperty = AdamantiumProperty.Register(nameof(Pause),
        typeof(TimeSpan), typeof(Marquee), new PropertyMetadata(TimeSpan.FromSeconds(1.5), OnRunChanged));

    // What is shown, and the copy a ribbon shows after it: the same content by the same template.
    private readonly ContentPresenter _shown = new();
    private readonly ContentPresenter _copy = new() { Visibility = Visibility.Collapsed };
    // Content that is an element is a child of the marquee's own, as a decorator's is - not handed to a presenter, which
    // would let it go for good when other content came: it stands in one place, so it has no copy.
    private IMeasurableComponent _element;
    // Of the run there is now: the time into it, and how far the content is moved.
    private double _time;
    private double _offset;
    // How long the content was laid out last, along the way it runs: another length begins its run anew.
    private double _laidLength = -1;
    private bool _isTicking;
    // The animations the ticker was added to, and their Resets then: a reset drops every ticker, and this one is added
    // again.
    private AnimationManager _tickingOn;
    private long _tickingSince;

    public Marquee()
    {
        ClipToBounds = true;
        foreach (var presenter in new[] { _shown, _copy })
        {
            LogicalChildrenCollection.Add(presenter);
            VisualChildrenCollection.Add(presenter);
        }
    }

    [Content]
    public object Content
    {
        get => GetValue<object>(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    public DataTemplate ContentTemplate
    {
        get => GetValue<DataTemplate>(ContentTemplateProperty);
        set => SetValue(ContentTemplateProperty, value);
    }

    /// <summary>Round and round, as a ribbon - the default - or to its end and back.</summary>
    public MarqueeMode Mode
    {
        get => GetValue<MarqueeMode>(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>Across, moving to the left - the default - or down the marquee, moving up, as credits do.</summary>
    public Orientation Orientation
    {
        get => GetValue<Orientation>(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>Of a ribbon, the room between the content's end and its beginning coming again, in DIPs.</summary>
    public double Gap
    {
        get => GetValue<double>(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>How fast the content moves, in DIPs a second; 0, less, or no number holds it at its beginning.</summary>
    public double Speed
    {
        get => GetValue<double>(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    /// <summary>How long it is held each time its beginning is in place - and, run to its end and back, at its end too.
    /// </summary>
    public TimeSpan Pause
    {
        get => GetValue<TimeSpan>(PauseProperty);
        set => SetValue(PauseProperty, value);
    }

    /// <summary>The content shown first: the element, or the presenter of the content.</summary>
    internal IMeasurableComponent Shown => _element ?? _shown;

    /// <summary>The copy a ribbon shows after the content.</summary>
    internal ContentPresenter Copy => _copy;

    /// <summary>What automation reads - once: the content, or, once the content has run out of sight and its copy shows
    /// in its place, the copy.</summary>
    internal IMeasurableComponent Read => _element == null && _copy.Visibility == Visibility.Visible && _offset >= _laidLength
        ? _copy
        : Shown;

    /// <summary>How much longer the content is than the marquee, along the way it runs; 0 where it fits.</summary>
    internal double Overflow { get; private set; }

    /// <summary>How far the content is moved now - to the left, or up.</summary>
    internal double Offset => _offset;

    private bool IsVertical => Orientation == Orientation.Vertical;

    /// <summary>Running as a ribbon: round and round, the copy after it.</summary>
    internal bool IsRibbon => Mode == MarqueeMode.Loop && _element == null;

    // The way it travels each run before its beginning is back: to the copy's place as a ribbon, to its end otherwise.
    private double Travel => IsRibbon ? _laidLength + Math.Max(0, FiniteOrZero(Gap)) : Overflow;

    // A speed it moves at: none of a speed of 0, less, or no finite number.
    private double MovingSpeed => FiniteOrZero(Speed) is > 0 and var speed ? speed : 0;

    private double HoldTime => Math.Max(0, FiniteOrZero(Pause.TotalSeconds));

    protected override AutomationPeer OnCreateAutomationPeer() => new MarqueeAutomationPeer(this);

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        // As long as it is along the way it runs: what does not fit is moved along, not wrapped or cut short.
        var unbounded = IsVertical
            ? new Size<double>(availableSize.Width, double.PositiveInfinity)
            : new Size<double>(double.PositiveInfinity, availableSize.Height);
        var shown = Shown;
        shown.Measure(unbounded);
        _copy.Measure(unbounded);
        var desired = shown.DesiredSize;
        return IsVertical
            ? new Size<double>(desired.Width, Math.Min(desired.Height, availableSize.Height))
            : new Size<double>(Math.Min(desired.Width, availableSize.Width), desired.Height);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var shown = Shown;
        var desired = shown.DesiredSize;
        var length = IsVertical ? desired.Height : desired.Width;
        if (length != _laidLength)
        {
            _laidLength = length;
            Restart();
        }

        Overflow = Math.Max(0, length - (IsVertical ? finalSize.Height : finalSize.Width));
        var isRunning = Overflow > 0;
        if (!isRunning)
        {
            Restart();
        }

        // Past where it now runs to - a shorter way round: its beginning again, the time with it.
        if (_offset > (isRunning ? Travel : 0))
        {
            Restart();
        }

        shown.Arrange(PlaceAt(-_offset, length, finalSize));
        var copyShows = isRunning && IsRibbon;
        _copy.Visibility = copyShows ? Visibility.Visible : Visibility.Collapsed;
        if (copyShows)
        {
            _copy.Arrange(PlaceAt(-_offset + Travel, length, finalSize));
        }

        Tick();
        return finalSize;
    }

    // The content's place at <paramref name="along"/> on the way it runs, the whole marquee across it.
    private Rect PlaceAt(double along, double length, Size<double> finalSize) => IsVertical
        ? new Rect(0, along, finalSize.Width, length)
        : new Rect(along, 0, length, finalSize.Height);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Tick();
    }

    /// <summary>Moves the run on by <paramref name="seconds"/>: held, then moved round to its beginning again as a
    /// ribbon - or to its end, held, and back. Whether the content moved.</summary>
    internal bool Advance(double seconds)
    {
        var speed = MovingSpeed;
        var travel = Travel;
        if (Overflow == 0 || speed == 0 || travel <= 0)
        {
            _time = 0;
            return SetOffset(0);
        }

        var pause = HoldTime;
        var moving = travel / speed;
        var run = IsRibbon ? pause + moving : pause + moving + pause;
        _time = (_time + (double.IsFinite(seconds) ? Math.Max(0, seconds) : 0)) % run;
        // A ribbon's copy stands where the content began at the end of its way round: from there on it is the same picture.
        return SetOffset(_time <= pause ? 0 : Math.Min(travel, (_time - pause) * speed));
    }

    private static double FiniteOrZero(double value) => double.IsFinite(value) ? value : 0;

    private static void OnContentChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var marquee = (Marquee)component;
        var content = marquee.Content;
        var element = content as IMeasurableComponent;
        if (!ReferenceEquals(element, marquee._element))
        {
            if (marquee._element != null)
            {
                marquee.LogicalChildrenCollection.Remove(marquee._element);
                marquee.VisualChildrenCollection.Remove(marquee._element);
            }

            marquee._element = element;
            if (element != null)
            {
                marquee.LogicalChildrenCollection.Add(element);
                marquee.VisualChildrenCollection.Add(element);
            }
        }

        // Content that is no element is shown, and copied, by the template.
        var data = element == null ? content : null;
        marquee._shown.ContentTemplate = marquee.ContentTemplate;
        marquee._copy.ContentTemplate = marquee.ContentTemplate;
        marquee._shown.Content = data;
        marquee._copy.Content = data;
        marquee._shown.Visibility = element == null ? Visibility.Visible : Visibility.Collapsed;
        marquee._laidLength = -1;
    }

    // Another way of running, or another way along: from its beginning.
    private static void OnModeChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((Marquee)component).Restart();

    // Another speed, pause or gap: the run goes on from where the content is, not from where the time would put it now.
    // A ribbon whose narrower gap it had got past is at its beginning again - its copy where it began; held at its end,
    // it stays held as long as it was left to be.
    private static void OnRunChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var marquee = (Marquee)component;
        // Run to its end and back, a gap is nothing.
        if (e.Property == GapProperty && !marquee.IsRibbon)
        {
            return;
        }

        var speed = marquee.MovingSpeed;
        var offset = marquee._offset;
        if (speed == 0 || marquee.IsRibbon && offset >= marquee.Travel)
        {
            marquee.Restart();
        }
        else if (!marquee.IsRibbon && offset > 0 && offset >= marquee.Overflow)
        {
            // Held at its end: what was left of the hold, as the old speed and pause had it, is left of the new one.
            var oldSpeed = e.Property == SpeedProperty ? FiniteOrZero((double)e.OldValue) : speed;
            var oldPause = e.Property == PauseProperty ? Math.Max(0, FiniteOrZero(((TimeSpan)e.OldValue).TotalSeconds)) : marquee.HoldTime;
            var held = oldSpeed > 0 ? Math.Max(0, marquee._time - oldPause - marquee.Overflow / oldSpeed) : 0;
            marquee._time = marquee.HoldTime + marquee.Overflow / speed + Math.Min(held, marquee.HoldTime);
        }
        else if (offset > 0)
        {
            marquee._time = marquee.HoldTime + offset / speed;
        }
        else
        {
            marquee._time = Math.Min(marquee._time, marquee.HoldTime);
        }

        marquee.Tick();
    }

    private void Restart()
    {
        _time = 0;
        SetOffset(0);
    }

    private bool SetOffset(double offset)
    {
        if (offset == _offset)
        {
            return false;
        }

        _offset = offset;
        InvalidateArrange();
        return true;
    }

    // Each frame while it is shown, too wide and moving: one that fits, stands still, or is hidden takes no frames. Shown
    // again, it is laid out again, and its arrangement takes them up.
    private bool WantsFrames =>
        IsAttachedToVisualTree && Visibility == Visibility.Visible && Overflow > 0 && MovingSpeed > 0;

    private void Tick()
    {
        if (!WantsFrames || AnimationManager.Of(this) is not { } animations
            || _isTicking && ReferenceEquals(_tickingOn, animations) && _tickingSince == animations.Resets)
        {
            return;
        }

        _isTicking = true;
        _tickingOn = animations;
        _tickingSince = animations.Resets;
        var since = _tickingSince;
        animations.AddEndlessTicker(seconds =>
        {
            // One added again after a reset: the dropped one, were it called, leaves it to that one.
            if (!ReferenceEquals(animations, _tickingOn) || since != _tickingSince)
            {
                return true;
            }

            var goesOn = WantsFrames;
            if (goesOn)
            {
                Advance(seconds);
            }

            _isTicking = goesOn;
            return !goesOn;
        });
    }
}
