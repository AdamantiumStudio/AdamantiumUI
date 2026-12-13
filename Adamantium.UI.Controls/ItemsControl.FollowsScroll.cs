using Adamantium.UI.Core;

namespace Adamantium.UI.Controls;

public partial class ItemsControl
{
    public static readonly AdamantiumProperty FollowsScrollProperty = AdamantiumProperty.Register(nameof(FollowsScroll),
        typeof(bool), typeof(ItemsControl), new PropertyMetadata(false, (a, _) => ((ItemsControl)a).WatchEnd()));

    // The list's own scroll viewer while it follows its end; whether it follows now - the reader's own scrolling says,
    // standing at the end or not - and the sizes last seen, a change of which is the content's, not the reader's.
    private ScrollViewer _followed;
    private bool _following = true;
    private Mathematics.Vector2<double> _seenOffset;
    private Size<double> _seenExtent;
    private Size<double> _seenViewport;
    private bool _endPosted;

    /// <summary>Whether a vertical list keeps its end in view as it grows - an output, a log - while it stands at its end.
    /// Scrolled up, it stays where it was until it is brought to the end again. Off by default.</summary>
    public bool FollowsScroll
    {
        get => GetValue<bool>(FollowsScrollProperty);
        set => SetValue(FollowsScrollProperty, value);
    }

    /// <summary>The list's own scroll viewer from its template - none of the page around it.</summary>
    protected virtual ScrollViewer ScrollHost => GetTemplateChild("PART_ScrollHost") as ScrollViewer;

    private void WatchEnd()
    {
        var viewer = FollowsScroll ? ScrollHost : null;
        if (ReferenceEquals(viewer, _followed))
        {
            return;
        }

        StopWatchingEnd();
        _followed = viewer;
        // Turned on - or the template made anew - it follows only standing at the end: the reader up the list stays.
        _following = viewer == null || StandsAtEnd(viewer.ScrollOffset.Y, viewer.ExtentSize, viewer.ViewportSize);
        if (viewer != null)
        {
            _seenOffset = viewer.ScrollOffset;
            _seenExtent = viewer.ExtentSize;
            _seenViewport = viewer.ViewportSize;
            viewer.ScrollChanged += OnFollowedScrollChanged;
        }
    }

    private void StopWatchingEnd()
    {
        if (_followed != null)
        {
            _followed.ScrollChanged -= OnFollowedScrollChanged;
            _followed = null;
        }
    }

    // The offset moved: the reader scrolled - or the list went to its end - and it follows from now on if it stands at the
    // end; the scroll viewer tells no move of less than a pixel of its bar, so the end may be the one before the sizes
    // changed. The content's or the window's size changed while it follows: to the end again - once the change is
    // through, not inside it, and not while the reader pulls the list past its end.
    private void OnFollowedScrollChanged(object sender, EventArgs e)
    {
        var viewer = (ScrollViewer)sender;
        var offset = viewer.ScrollOffset.Y;
        var scrolled = !viewer.ScrollOffset.Equals(_seenOffset);
        var resized = !viewer.ExtentSize.Equals(_seenExtent) || !viewer.ViewportSize.Equals(_seenViewport);
        var atEnd = StandsAtEnd(offset, viewer.ExtentSize, viewer.ViewportSize);
        if (scrolled)
        {
            _following = atEnd || (resized && StandsAtEnd(offset, _seenExtent, _seenViewport));
        }
        else if (!resized)
        {
            _following = atEnd;
        }

        _seenOffset = viewer.ScrollOffset;
        _seenExtent = viewer.ExtentSize;
        _seenViewport = viewer.ViewportSize;
        if (!resized || !_following || atEnd || _endPosted)
        {
            return;
        }

        _endPosted = true;
        PostToLoop(() =>
        {
            _endPosted = false;
            if (_followed is { } followed && _following && followed.OverscrollOffset.Equals(default(Mathematics.Vector2<double>)))
            {
                followed.SetScrollOffset(new Mathematics.Vector2<double>(followed.ScrollOffset.X,
                    EndOf(followed.ExtentSize, followed.ViewportSize)));
                // The list's own move, told or not: not the reader's.
                _seenOffset = followed.ScrollOffset;
            }
        });
    }

    // Within half a pixel of it: the end, however the offset rounds.
    private static bool StandsAtEnd(double offset, Size<double> extent, Size<double> viewport) =>
        offset >= EndOf(extent, viewport) - 0.5;

    private static double EndOf(Size<double> extent, Size<double> viewport) => Math.Max(0, extent.Height - viewport.Height);
}
