using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Platforms.Apple;
using Adamantium.UI.Themes.Localization;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>A window's elements for VoiceOver and Switch Control. Nothing is made until they first ask; then they are
/// told of changes, a few times a second at most. On the loop: a question is answered at once, an action follows it.
/// </summary>
internal sealed class IOSAccessibility : IDisposable
{
    private static readonly TimeSpan TellEvery = TimeSpan.FromMilliseconds(250);

    private readonly AccessibleWindow _window;
    private readonly AssistiveAttention _attention;
    private readonly IDispatcherComponent _loop;
    private readonly IIOSAccessibilityTeller _teller;
    private readonly DispatcherTimer _timer;

    // The layers under the one in front, the last opened last.
    private readonly List<IOSAccessibilityLayer> _covered = [];

    private IOSAccessibilityTree _tree;

    // The tree as VoiceOver was last told of it.
    private IOSAccessibilityTree _told;
    private bool _isStale = true;

    // What is followed while they ask.
    private bool _isAsked;
    private LayoutManager _layout;
    private PopupLayer _popups;

    // Where VoiceOver is: the element, its place as VoiceOver knows it, and its place when last looked at.
    private IOSAccessibilityNode _focused;
    private Rect _toldPlace;
    private Rect _seenPlace;

    // Where the keyboard went, for VoiceOver to follow.
    private AutomationPeer _keyboardAt;

    // The item being scrolled to, by its list and its place there: once made, it is another peer.
    private AutomationPeer _awaitedList;
    private int _awaitedIndex = -1;

    /// <param name="window">The window as its peers tell it.</param>
    /// <param name="attention">Whether anything looks at it.</param>
    /// <param name="loop">What is on the loop where the elements act and are told of: the window itself.</param>
    /// <param name="teller">What tells of the changes.</param>
    public IOSAccessibility(AccessibleWindow window, AssistiveAttention attention, IDispatcherComponent loop,
        IIOSAccessibilityTeller teller)
    {
        _window = window;
        _attention = attention;
        _loop = loop;
        _teller = teller;
        _timer = new DispatcherTimer(loop) { Interval = TellEvery };
        _tree = new IOSAccessibilityTree(window);
        _told = _tree;
        _timer.Tick += OnTick;
    }

    /// <summary>The window's elements as they are now, for a question.</summary>
    public IOSAccessibilityTree Read()
    {
        _attention.TakeQuestion();
        if (!_isAsked)
        {
            _isAsked = true;
            Follow();
        }

        Renew();
        if (_told.Layer == null)
        {
            _told = _tree;
        }

        return _tree;
    }

    /// <summary>Where <paramref name="node"/> is seen, in the window's units; empty while it is not.</summary>
    public Rect FindPlace(IOSAccessibilityNode node) =>
        _window.Element is IRootVisualComponent root ? node.FindPlace(root) : Rect.Empty;

    /// <summary>Presses the element; false for one UIKit is to touch in its middle, as a field of text.</summary>
    public bool Press(IOSAccessibilityNode node)
    {
        if (!node.CanPress)
        {
            return false;
        }

        Act(() => AccessiblePeers.Press(node.Peer));
        return true;
    }

    public void Step(IOSAccessibilityNode node, int direction) =>
        Act(() => AccessiblePeers.Step(node.Peer, direction));

    public void ShowMenu(IOSAccessibilityNode node) => Act(node.Peer.ShowContextMenu);

    /// <summary>Opens what is shut, and shuts what is open.</summary>
    public void SwitchExpanded(IOSAccessibilityNode node)
    {
        if (node.FindExpander() is { } expander)
        {
            var isExpanded = expander.ExpandCollapseState == ExpandCollapseState.Expanded;
            Act(() => AccessiblePeers.SetExpanded(expander, !isExpanded));
        }
    }

    /// <summary>Scrolls what the element is in by a view; false where nothing goes that way.</summary>
    public bool Scroll(IOSAccessibilityNode node, UIAccessibilityScrollDirection direction)
    {
        var isAcross = direction is UIAccessibilityScrollDirection.Left or UIAccessibilityScrollDirection.Right;
        for (var peer = node.Peer; peer != null; peer = _window.FindParent(peer))
        {
            if (peer.GetPattern(PatternId.Scroll) is IScrollProvider scroll &&
                (isAcross ? scroll.HorizontallyScrollable : scroll.VerticallyScrollable))
            {
                Act(() => Scroll(scroll, isAcross, IsForward(direction) ? 1 : -1));
                return true;
            }
        }

        return false;
    }

    /// <summary>VoiceOver came to the element: it is brought into sight, and an item not made yet is made.</summary>
    public void Enter(IOSAccessibilityNode node)
    {
        _attention.TakeQuestion();
        _focused = node;
        _toldPlace = _seenPlace = FindPlace(node);
        StopAwaiting();
        if (node.IsUnmade)
        {
            _awaitedList = node.Peer.GetParent();
            _awaitedIndex = _awaitedList == null ? -1 : FindIndex(_awaitedList.GetChildren(), node.Peer);
            Act(((IScrollItemProvider)node.Peer.GetPattern(PatternId.ScrollItem)).ScrollIntoView);
        }
        else if (node.Peer is UIComponentAutomationPeer { Owner: var element } && _window.Element is { } window &&
                 IOSAccessiblePlace.IsCut(element, window))
        {
            Act(element.BringIntoView);
        }
    }

    /// <summary>VoiceOver left the element.</summary>
    public void Leave(IOSAccessibilityNode node)
    {
        if (ReferenceEquals(_focused, node))
        {
            _focused = null;
            _toldPlace = _seenPlace = Rect.Empty;
        }
    }

    /// <summary>Tells VoiceOver of what changed since it was last told. Once nothing looks any more, tells that and
    /// lets go: whoever still does asks anew.</summary>
    internal void TellChanges()
    {
        if (_attention.IsQuiet())
        {
            Forget();
            _teller.Tell(UIAccessibilityNotification.LayoutChanged, null);
            return;
        }

        Renew();
        var place = _focused == null ? Rect.Empty : FindPlace(_focused);
        if (!ReferenceEquals(_tree.Layer, _told.Layer))
        {
            _teller.Tell(UIAccessibilityNotification.ScreenChanged, _focused ?? _tree.FindFirstElement());
            _toldPlace = place;
        }
        else if (FindTarget() is var target && (target != null || !_tree.HasSameElements(_told) || HasSettled(place)))
        {
            _teller.Tell(UIAccessibilityNotification.LayoutChanged, target);
            _toldPlace = place;
        }

        // On the move it is looked at again, and told of once it stands.
        if (place != _toldPlace)
        {
            _timer.Start();
        }

        _seenPlace = place;
        _keyboardAt = null;
        _told = _tree;
    }

    public void Dispose()
    {
        _timer.Tick -= OnTick;
        _timer.Dispose();
        Forget();
    }

    private static bool IsForward(UIAccessibilityScrollDirection direction) =>
        direction is UIAccessibilityScrollDirection.Down or UIAccessibilityScrollDirection.Left
            or UIAccessibilityScrollDirection.Next;

    private static int FindIndex(IReadOnlyList<AutomationPeer> peers, AutomationPeer peer)
    {
        for (var index = 0; index < peers.Count; index++)
        {
            if (ReferenceEquals(peers[index], peer))
            {
                return index;
            }
        }

        return -1;
    }

    private void Scroll(IScrollProvider scroll, bool isAcross, int direction)
    {
        var view = isAcross ? scroll.HorizontalViewSize : scroll.VerticalViewSize;
        if (view is <= 0 or >= 100)
        {
            return;
        }

        // The percent is of the way there is to scroll, the view's size of the whole.
        var step = view / (100 - view) * 100;
        var was = isAcross ? scroll.HorizontalScrollPercent : scroll.VerticalScrollPercent;
        var percent = Math.Clamp(was + direction * step, 0, 100);
        scroll.SetScrollPercent(isAcross ? percent : IScrollProvider.NoScroll,
            isAcross ? IScrollProvider.NoScroll : percent);

        var count = (int)Math.Ceiling(100 / view - 0.01);
        var page = (int)Math.Round(percent / 100 * (count - 1)) + 1;
        _teller.TellScrolled(AccessibilityStrings.PageOfCount(page, count));
    }

    private void Renew()
    {
        if (!_isStale)
        {
            return;
        }

        var covered = _tree.Layer;
        _tree = _tree.Renew();
        _isStale = false;
        if (covered != null && !ReferenceEquals(covered, _tree.Layer))
        {
            FollowLayer(covered);
        }

        _teller.LetGoOfOthers(_tree);
    }

    // To another layer in front: VoiceOver is where it was in it, or nowhere yet in one just opened.
    private void FollowLayer(IUIComponent covered)
    {
        _covered.RemoveAll(layer => !IsOpen(layer.Content));
        var index = _covered.FindLastIndex(layer => ReferenceEquals(layer.Content, _tree.Layer));
        if (index < 0)
        {
            if (IsOpen(covered))
            {
                _covered.Add(new IOSAccessibilityLayer(covered, _focused));
            }

            _focused = null;
            return;
        }

        _focused = _tree.Find(_covered[index].Focused?.Peer);
        _covered.RemoveRange(index, _covered.Count - index);
    }

    private bool IsOpen(IUIComponent layer) =>
        ReferenceEquals(layer, _window.Element) || _popups?.Roots.Contains(layer) == true;

    private bool HasSettled(Rect place) => place != _toldPlace && place == _seenPlace;

    private IOSAccessibilityNode FindTarget()
    {
        if (FindAwaited() is { } awaited)
        {
            return awaited;
        }

        var keyboardAt = _tree.FindElementAround(_keyboardAt);
        return ReferenceEquals(keyboardAt, _focused) ? null : keyboardAt;
    }

    private IOSAccessibilityNode FindAwaited()
    {
        if (_awaitedIndex < 0)
        {
            return null;
        }

        var items = _awaitedList.GetChildren();
        var item = _awaitedIndex < items.Count ? items[_awaitedIndex] : null;
        if (item != null && IOSAccessibilityTree.IsUnmade(item))
        {
            return null;
        }

        StopAwaiting();
        return item == null ? null : _tree.FindElementIn(item);
    }

    private void StopAwaiting()
    {
        _awaitedList = null;
        _awaitedIndex = -1;
    }

    // Popups are laid out apart from the window, by the layer they are in.
    private void Follow()
    {
        AutomationEvents.Raised += OnRaised;
        if (_window.Element is { } window)
        {
            _layout = LayoutManager.GetOrCreate(window);
            _layout.LayoutUpdated += OnLaidOut;
        }

        if (_window.Element is IPopupHost { PopupLayer: { } popups })
        {
            _popups = popups;
            _popups.Changed += OnLaidOut;
        }
    }

    private void StopFollowing()
    {
        AutomationEvents.Raised -= OnRaised;
        if (_layout != null)
        {
            _layout.LayoutUpdated -= OnLaidOut;
        }

        if (_popups != null)
        {
            _popups.Changed -= OnLaidOut;
        }

        _layout = null;
        _popups = null;
    }

    private void OnLaidOut(object sender, EventArgs e) => TellSoon();

    private void OnRaised(object sender, AutomationEventArgs e)
    {
        if (!_window.Holds(e.Element))
        {
            return;
        }

        if (e.Event == AutomationEvent.FocusChanged)
        {
            _keyboardAt = e.Peer;
        }

        TellSoon();
    }

    private void OnTick(object sender, EventArgs e)
    {
        _timer.Stop();
        try
        {
            TellChanges();
        }
        catch (Exception error)
        {
            Serilog.Log.Logger.Warning(error, "Assistive technologies were not told of a change");
        }
    }

    private void TellSoon()
    {
        _isStale = true;
        if (!_timer.IsEnabled)
        {
            _timer.Start();
        }
    }

    // Until the next question: a node holds on to its element.
    private void Forget()
    {
        if (_isAsked)
        {
            _isAsked = false;
            StopFollowing();
        }

        _tree = new IOSAccessibilityTree(_window);
        _told = _tree;
        _isStale = true;
        _covered.Clear();
        _focused = null;
        _toldPlace = _seenPlace = Rect.Empty;
        _keyboardAt = null;
        StopAwaiting();
        _teller.LetGoOfOthers(_tree);
    }

    private void Act(Action act) => _loop.Dispatcher.Post(() =>
    {
        try
        {
            act();
        }
        catch (Exception e)
        {
            Serilog.Log.Logger.Warning(e, "An assistive technology's action failed");
        }
    });
}
