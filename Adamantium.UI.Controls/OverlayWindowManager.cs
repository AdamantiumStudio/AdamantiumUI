using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.Navigation;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls;

/// <summary>Manages overlay windows for one parent window. Each is its own card-sized popup, so clicks outside fall
/// through; windows cascade, raise on interaction, and a modal one gets a dim scrim.</summary>
public sealed class OverlayWindowManager
{
    private static readonly ConditionalWeakTable<IPopupHost, OverlayWindowManager> Managers = new();

    /// <summary>The manager for a parent window, created on first use.</summary>
    public static OverlayWindowManager GetFor(IPopupHost host) => Managers.GetValue(host, h => new OverlayWindowManager(h));

    private readonly IPopupHost _host;
    private readonly List<OverlayWindow> _windows = [];   // order = back-to-front; pinned windows always sort to the end (top)
    private OverlayWindow _active;   // the last-interacted window (drives IsActive + the Escape target)
    private bool _hostHooked;
    private PointerPressedEventHandler _previewDown;

    private OverlayWindowManager(IPopupHost host)
    {
        _host = host;
        // Its windows go with the window they are shown over: whoever awaits one is answered, its view model let go.
        if (host is IWindow window) window.Closed += (_, _) => CloseAll();
    }

    private void CloseAll()
    {
        foreach (var window in _windows.ToArray()) window.Close();
    }

    /// <summary>Open windows, back-to-front. The last one is the front-most; it is the active one unless it was shown not
    /// activated.</summary>
    public IReadOnlyList<OverlayWindow> Windows => _windows;

    /// <summary>The last-interacted window, or null when none is active.</summary>
    public OverlayWindow ActiveWindow => _active;

    /// <summary>Shows a window on the overlay and completes when it closes, with its <see cref="OverlayWindow.Result"/>.</summary>
    public Task<object> ShowAsync(OverlayWindow window)
    {
        // Where the window opens: Manual -> its explicit Left/Top (Relative anchors the card's top-left at the offset);
        // CenterOwner (default) -> centered, cascaded so several don't stack exactly. After opening, any Left/Top change
        // (a drag or a bound view model) re-places the card via OverlayWindow.OnPositionChanged.
        // A corner -> its Left/Top the room from that corner's edges, the card's same corner anchored there.
        var corner = window.StartupLocation switch
        {
            OverlayStartupLocation.TopRight => PlacementCorner.TopRight,
            OverlayStartupLocation.BottomLeft => PlacementCorner.BottomLeft,
            OverlayStartupLocation.BottomRight => PlacementCorner.BottomRight,
            _ => PlacementCorner.TopLeft
        };
        var manual = window.StartupLocation != OverlayStartupLocation.CenterOwner;
        var placement = manual ? PlacementMode.Relative : PlacementMode.Center;
        var offset = manual ? new Vector2<double>((float)window.Left, (float)window.Top) : CascadeOffset(_windows.Count);

        // A modal window gets a full-window dim scrim BENEATH it (which absorbs + dims the content behind); a normal window
        // gets none, so the window behind stays usable.
        if (window.IsModal)
        {
            var scrimBrush = window.OverlayBrush ?? new SolidColorBrush(Color.FromBgra(0x99000000));
            var scrimSurface = new Border { Background = scrimBrush };
            scrimSurface.PointerPressed += (_, e) =>
            {
                if (e.ChangedButton == MouseButtons.Left && window.CloseOnOverlay && window.CanClose)
                {
                    window.Close();
                }
            };
            window.ScrimPopup = new Popup { FillWindow = true, Child = scrimSurface };
            _host.PopupLayer.Add(window.ScrimPopup);
        }

        // The card popup: centered on the parent window, then offset for the cascade (and, later, the drag).
        window.HostPopup = new Popup
        {
            PlacementTarget = (UIComponent)_host,
            Placement = placement,
            RelativeCorner = corner,
            HorizontalOffset = offset.X,
            VerticalOffset = offset.Y,
            Child = window
        };

        // Where the keyboard was before this window took over, so closing puts it back (see FocusReturn). The card is
        // added to the popup layer directly rather than through Popup.IsOpen, so that path's own return never runs.
        var focus = window.HostPopup.PlacementTarget.UIContext?.Focus;
        var focusReturn = new FocusReturn();
        focusReturn.Capture(focus);

        _windows.Add(window);
        (_host as IFundamentalUIComponent)?.AddLogicalChild(window.HostPopup);
        if (CommandManager.GetCommandTarget(focus?.Focused) is { } target)
        {
            CommandManager.SetCommandTarget(window.HostPopup, target);
        }
        _host.PopupLayer.Add(window.HostPopup);
        Normalize();
        KeepPinnedOnTop(window);
        if (window.ShowActivated)
        {
            SetActive(window);
        }

        EnsureHostHooks();

        var tcs = new TaskCompletionSource<object>();
        void OnClosed(object sender, EventArgs e)
        {
            window.Closed -= OnClosed;
            var wasActive = window.IsActive;
            window.SetActive(false);   // shown again later, it starts inactive
            _host.PopupLayer.Remove(window.HostPopup);
            (_host as IFundamentalUIComponent)?.RemoveLogicalChild(window.HostPopup);
            if (window.ScrimPopup != null) _host.PopupLayer.Remove(window.ScrimPopup);

            // The popups are this manager's, made for this showing: they go. The window is not - whoever made it may show
            // it again - so it is taken out of its popup first, as a discarded popup discards its content.
            window.HostPopup.Child = null;
            DiscardedVisuals.PublishSubtree(window.HostPopup);
            if (window.ScrimPopup != null) DiscardedVisuals.PublishSubtree(window.ScrimPopup);
            window.HostPopup = null;
            window.ScrimPopup = null;
            _windows.Remove(window);
            // Only an active one hands on: one never activated leaves the active window and the keyboard where they are.
            // The front-most of those shown activated becomes active and takes the keyboard; with none, the captured
            // return point gets it.
            if (wasActive || _windows.Count == 0)
            {
                // Not one hidden with its owner: nothing seen would have the keyboard.
                var next = _windows.LastOrDefault(w => w.ShowActivated && w.Visibility == Visibility.Visible);
                SetActive(next);
                if (next != null)
                {
                    next.TakeKeyboardBack();
                }
                else
                {
                    focusReturn.Restore(window);
                }
            }
            if (_windows.Count == 0) RemoveHostHooks();
            tcs.TrySetResult(window.Result);
        }
        window.Closed += OnClosed;

        window.NotifyShown(this, _host);
        return tcs.Task;
    }

    /// <summary>Shows a window without awaiting its result.</summary>
    public void Show(OverlayWindow window) => _ = ShowAsync(window);

    /// <summary>Raises a window above the others, keeping pinned windows on top.</summary>
    internal void BringToFront(OverlayWindow window)
    {
        if (!_windows.Contains(window))
        {
            return;
        }

        // The front-most one only becomes the active one: a press in it reorders nothing.
        if (!ReferenceEquals(_windows[^1], window))
        {
            _windows.Remove(window);
            _windows.Add(window);
            Normalize();
            RaiseInLayer(window);
            KeepPinnedOnTop(window);
        }

        SetActive(window);
    }

    // The front-most / last-interacted window is "active" (full accent title bar); the rest dim, like inactive OS windows.
    private void SetActive(OverlayWindow window)
    {
        _active = window;
        foreach (var w in _windows)
            w.SetActive(ReferenceEquals(w, window));
    }

    /// <summary>Re-sorts the layer after a window's pin state changed (raise it to the top of its new group).</summary>
    internal void OnPinnedChanged(OverlayWindow window) => BringToFront(window);

    /// <summary>A window hidden - its owner not shown - is no longer the active one: the keys pressed elsewhere are not
    /// its.</summary>
    internal void LetGoOf(OverlayWindow window)
    {
        if (ReferenceEquals(_active, window)) SetActive(null);
    }

    // A freshly-raised NON-pinned window sits above the pinned ones; re-raise the pinned windows so they stay on top - and
    // the modal ones over them: a dialog that holds the window is never covered.
    private void KeepPinnedOnTop(OverlayWindow justRaised)
    {
        if (!justRaised.IsPinned)
        {
            foreach (var w in _windows)
                if (w.IsPinned && !w.IsModal) RaiseInLayer(w);
        }

        foreach (var w in _windows)
            if (w.IsModal) RaiseInLayer(w);
    }

    private void RaiseInLayer(OverlayWindow window)
    {
        if (window.HostPopup == null) return;
        if (window.ScrimPopup != null)
        {
            _host.PopupLayer.BringToFront(window.ScrimPopup);
        }
        _host.PopupLayer.BringToFront(window.HostPopup);
    }

    // Stable partition: unpinned windows first, then pinned (on top of them), modal last (on top of all), each group keeping
    // its relative order.
    private void Normalize()
    {
        var reordered = new List<OverlayWindow>(_windows.Count);
        foreach (var w in _windows) if (!w.IsPinned && !w.IsModal) reordered.Add(w);
        foreach (var w in _windows) if (w.IsPinned && !w.IsModal) reordered.Add(w);
        foreach (var w in _windows) if (w.IsModal) reordered.Add(w);
        _windows.Clear();
        _windows.AddRange(reordered);
    }

    // Each new window steps down-right from the last so it doesn't open exactly on top; wrapped so a long run stays on
    // screen (ComputePosition clamps every window inside the parent anyway).
    private static Vector2<double> CascadeOffset(int index)
    {
        const float step = 32f;
        var i = index % 6;
        return new Vector2<double>(i * step, i * step);
    }

    private void EnsureHostHooks()
    {
        if (_hostHooked || _host is not InputUIComponent input) return;
        input.KeyDown += OnHostKeyDown;
        // Preview tunnels from the window root, so this catches EVERY press - even one a content control handles - letting a
        // click on the window behind deactivate the overlays (like clicking away from an OS window). See OnHostPreviewDown.
        _previewDown ??= OnHostPreviewDown;
        input.AddHandler(PointerEvents.PreviewPointerPressedEvent, _previewDown, handledEventsToo: true);
        _hostHooked = true;
    }

    private void RemoveHostHooks()
    {
        if (!_hostHooked || _host is not InputUIComponent input) return;
        input.KeyDown -= OnHostKeyDown;
        if (_previewDown != null) input.RemoveHandler(PointerEvents.PreviewPointerPressedEvent, _previewDown);
        _hostHooked = false;
    }

    private void OnHostKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        var active = ActiveWindow;
        if (active is { CloseByEscape: true, CanClose: true })
        {
            e.Handled = true;
            active.Close();
        }
    }

    /// <summary>The front-most modal window shown over <paramref name="host"/>, which holds its keyboard; null for none.
    /// </summary>
    internal static OverlayWindow FrontModalOver(IPopupHost host) =>
        host != null && Managers.TryGetValue(host, out var manager)
            ? manager._windows.LastOrDefault(w => w.IsModal && w.Visibility == Visibility.Visible)
            : null;

    // A press inside any overlay (its card - or its modal scrim, which must not deactivate the modal) keeps it active; the
    // overlay's own handler raises it. A press anywhere else is on the window content behind, so deactivate them all.
    private void OnHostPreviewDown(object sender, PointerPressedEventArgs e)
    {
        if (_active == null || e.OriginalSource is not IUIComponent src) return;
        foreach (var w in _windows)
            if (IsWithin(src, w) || (w.ScrimPopup?.Child is IUIComponent scrim && IsWithin(src, scrim)))
                return;
        SetActive(null);
    }

    private static bool IsWithin(IUIComponent node, IUIComponent ancestor)
    {
        for (var n = node; n != null; n = n.VisualParent)
            if (ReferenceEquals(n, ancestor)) return true;
        return false;
    }
}
