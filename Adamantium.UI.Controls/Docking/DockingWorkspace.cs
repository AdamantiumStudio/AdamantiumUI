using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Adamantium.UI.Controls.Docking;

/// <summary>The handle a view model keeps for the docking arrangement, calling <see cref="Save"/> and <see cref="Load(string)"/>
/// itself; where the layout is stored stays the application's business.</summary>
public class DockingWorkspace
{
    private DockingArea _area;

    /// <summary>Raised after a layout has been applied - the view model may want to write down that it worked, or
    /// enable the commands that only make sense once there is an arrangement.</summary>
    public event EventHandler Restored;

    /// <summary>A pane is about to close - set <see cref="PaneClosingEventArgs.Cancel"/> to refuse. The QUESTION comes
    /// from the control (a close can be asked for by the tab's own button as much as by a menu), and the ANSWER belongs
    /// to whoever owns the document's state, which is the view model. This is how it reaches one: a view model cannot
    /// see the area, and the area must not go looking for state inside the visual tree.</summary>
    public event Func<object, PaneClosingEventArgs, Task> PaneClosing;

    /// <summary>Raised after a pane has closed - for anything keeping its own list of what is open.</summary>
    public event EventHandler<PaneClosedEventArgs> PaneClosed;

    /// <summary>Raised when the view is built and an area has attached itself. This is when a view model may restore a
    /// saved arrangement: before it there is nothing to restore INTO, and a view model has no other way to know - it
    /// deliberately cannot see the view.</summary>
    public event EventHandler Ready;

    /// <summary>Raised as the window the area is in closes - what was not saved answered for - while the arrangement is
    /// still whole: the last moment to <see cref="Save"/> it.</summary>
    public event EventHandler WindowClosing;

    /// <summary>Whether an area is attached. False before the view is built, which is exactly when a view model would
    /// otherwise try to restore a layout into nothing.</summary>
    public bool IsReady => _area != null;

    /// <summary>The whole arrangement as text, or null when no area is attached yet.</summary>
    public string Save() => _area?.SaveLayout();

    /// <summary>Applies a saved arrangement. False when there is no area yet, or the text is not one this version can
    /// read - the caller keeps what is on screen, which on a first run is the authored arrangement.</summary>
    public bool Load(string state)
    {
        if (_area == null || !_area.LoadLayout(state)) return false;

        Restored?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary><see cref="Load(string)"/> without the panes of <paramref name="leftOut"/>. One left out is neither made
    /// again nor given a place: a document that could not be opened again, say, whose blank instance the layout would
    /// otherwise make from its type.</summary>
    public bool Load(string state, IReadOnlyCollection<string> leftOut) =>
        Load(DockingLayoutSerializer.WithoutPanes(state, leftOut));

    /// <summary>Back to the arrangement written in markup - "reset window layout". See <see cref="DockingArea.ResetLayout"/>.
    /// </summary>
    public bool Reset()
    {
        if (_area == null || !_area.ResetLayout()) return false;

        Restored?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Named arrangements - "Animation", "Debugging" - as text, for the application to keep where it keeps its
    /// settings and to fill again on start.</summary>
    public IDictionary<string, string> Layouts { get; } = new Dictionary<string, string>();

    /// <summary>Keeps the arrangement on screen under a name. False when there is no area yet.</summary>
    public bool SaveAs(string name)
    {
        if (string.IsNullOrEmpty(name) || Save() is not { } state) return false;

        Layouts[name] = state;
        return true;
    }

    /// <summary>Puts the arrangement saved under that name on screen.</summary>
    public bool Apply(string name) =>
        !string.IsNullOrEmpty(name) && Layouts.TryGetValue(name, out var state) && Load(state);

    /// <summary>The application's version of its panes - <see cref="DockingArea.LayoutVersion"/>. Raise it when a pane is
    /// renamed or removed, and answer <see cref="PaneMigrating"/> for layouts saved before.</summary>
    public int Version
    {
        get => _version;
        set
        {
            _version = value;
            if (_area != null) _area.LayoutVersion = value;
        }
    }

    private int _version;

    /// <summary>A pane id of a layout saved under an older <see cref="Version"/>: give it the id the pane has now.</summary>
    public event EventHandler<PaneMigratingEventArgs> PaneMigrating;

    /// <summary>Where pinned tabs live in every panel of the area - a row of their own or the one row. Null before an
    /// area has attached, and a write then is simply dropped: there is nothing yet to arrange.</summary>
    public PinnedTabsPlacement? PinnedTabsPlacement
    {
        get => _area?.PinnedTabsPlacement;
        set { if (_area != null) _area.PinnedTabsPlacement = value; }
    }

    // Closing is NOT proxied here. A menu, a toolbar button, anything standing next to the control has the area in
    // hand and calls DockingArea.ClosePane / CloseOtherPanes / … directly; passing that through the workspace would be
    // indirection with nothing in it. What a view model genuinely cannot do without is the QUESTION above - it has no
    // way to reach the area to subscribe.

    // Called by the attached property when the view is built. A workspace serves ONE area: two would make "save" mean
    // two different arrangements under one name.
    internal void Attach(DockingArea area)
    {
        // One area at a time: carry the arrangement and the outgoing area's floating windows to the new one, or each
        // re-entry stacks windows and resets the layout.
        string carried = null;
        List<DockingWindow> windows = null;
        if (_area != null && !ReferenceEquals(_area, area))
        {
            carried = _area.SaveLayout();
            _area.PaneClosing -= OnPaneClosing;
            _area.PaneClosed -= OnPaneClosed;
            _area.PaneMigrating -= OnPaneMigrating;
            _area.WindowClosing -= OnWindowClosing;
            windows = _area.TakeFloatingWindows();
        }

        _area = area;
        area.PaneClosing += OnPaneClosing;
        area.PaneClosed += OnPaneClosed;
        area.PaneMigrating += OnPaneMigrating;
        area.WindowClosing += OnWindowClosing;
        area.LayoutVersion = _version;

        // AFTER the wiring, so a pane the saved tree names and this area has not got is asked for through the events
        // the new area is now subscribed to (DockingArea.LoadLayout raises PaneRestoreRequested for exactly those).
        if (!string.IsNullOrEmpty(carried))
        {
            area.LoadLayout(carried, windows, carriedOver: true);
        }
        else
        {
            DockingArea.CloseWindows(windows);
        }

        Ready?.Invoke(this, EventArgs.Empty);
    }

    internal void Detach(DockingArea area)
    {
        area.PaneClosing -= OnPaneClosing;
        area.PaneClosed -= OnPaneClosed;
        area.PaneMigrating -= OnPaneMigrating;
        area.WindowClosing -= OnWindowClosing;
        if (ReferenceEquals(_area, area)) _area = null;
    }

    // Forwarded verbatim, refusal and WAITING included: the workspace decides nothing, it only lets the two sides talk.
    private Task OnPaneClosing(object sender, PaneClosingEventArgs e) =>
        PaneClosing?.Invoke(this, e) ?? Task.CompletedTask;

    private void OnPaneClosed(object sender, PaneClosedEventArgs e) => PaneClosed?.Invoke(this, e);

    private void OnPaneMigrating(object sender, PaneMigratingEventArgs e) => PaneMigrating?.Invoke(this, e);

    private void OnWindowClosing(object sender, EventArgs e) => WindowClosing?.Invoke(this, EventArgs.Empty);
}
