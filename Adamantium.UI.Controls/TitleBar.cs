using System;
using System.Collections;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>
/// The custom-chrome caption bar: an icon + title on the left, optional window commands, and the min / max-restore /
/// close buttons, on the side the platform keeps them. Built into the <see cref="Window"/> default ControlTemplate, but a standalone control so
/// it can be reused elsewhere (e.g. a virtual/designer window). It drives the OWNING window it is hosted in - it resolves
/// that window from the visual tree and calls DragMove / Minimize / ToggleMaximizeRestore / Close on it.
/// </summary>
public class TitleBar : Control
{
    // Over a full screen the caption comes down while the pointer is at the top edge, and goes once it is below.
    private const double RevealEdge = 2;
    private const double RevealSlack = 8;

    private const double MinTitleRoom = 80;
    private const double MaxTitleRoom = 160;

    public static readonly AdamantiumProperty TitleProperty = AdamantiumProperty.Register(nameof(Title),
        typeof(string), typeof(TitleBar), new PropertyMetadata(string.Empty));

    public static readonly AdamantiumProperty IconProperty = AdamantiumProperty.Register(nameof(Icon),
        typeof(object), typeof(TitleBar), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ShowIconProperty = AdamantiumProperty.Register(nameof(ShowIcon),
        typeof(bool), typeof(TitleBar), new PropertyMetadata(true));

    public static readonly AdamantiumProperty ShowTitleProperty = AdamantiumProperty.Register(nameof(ShowTitle),
        typeof(bool), typeof(TitleBar), new PropertyMetadata(true));

    public static readonly AdamantiumProperty TitleAlignmentProperty = AdamantiumProperty.Register(nameof(TitleAlignment),
        typeof(HorizontalAlignment), typeof(TitleBar), new PropertyMetadata(HorizontalAlignment.Left, PropertyMetadataOptions.AffectsArrange));

    public static readonly AdamantiumProperty TitleCenteringProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(TitleCentering), typeof(Thickness), typeof(TitleBar), new PropertyMetadata(default(Thickness)));

    /// <summary>Content at the very start of the caption, before the window commands. Deliberately a neutral slot: the
    /// title bar shows what was put in it and knows nothing about what that is.</summary>
    public static readonly AdamantiumProperty LeadingContentProperty = AdamantiumProperty.Register(nameof(LeadingContent),
        typeof(object), typeof(TitleBar), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure));

    public object LeadingContent
    {
        get => GetValue(LeadingContentProperty);
        set => SetValue(LeadingContentProperty, value);
    }

    public static readonly AdamantiumProperty ShowMinButtonProperty = AdamantiumProperty.Register(nameof(ShowMinButton),
        typeof(bool), typeof(TitleBar), new PropertyMetadata(!Configuration.AreWindowsPlacedBySystem));

    public static readonly AdamantiumProperty ShowMaxRestoreButtonProperty = AdamantiumProperty.Register(nameof(ShowMaxRestoreButton),
        typeof(bool), typeof(TitleBar), new PropertyMetadata(!Configuration.AreWindowsPlacedBySystem));

    public static readonly AdamantiumProperty ShowCloseButtonProperty = AdamantiumProperty.Register(nameof(ShowCloseButton),
        typeof(bool), typeof(TitleBar), new PropertyMetadata(true));

    /// <summary>Which side the window buttons sit on. The TEMPLATE moves them - it puts the button panel in the far
    /// column and reverses the order inside it - so a theme can follow its platform's convention without any of this
    /// control's code knowing which platform that is.</summary>
    public static readonly AdamantiumProperty CaptionButtonPlacementProperty = AdamantiumProperty.Register(
        nameof(CaptionButtonPlacement), typeof(CaptionButtonPlacement), typeof(TitleBar),
        new PropertyMetadata(SystemCaptionButtonPlacement, PropertyMetadataOptions.AffectsMeasure));

    /// <summary>The side the operating system keeps window buttons on: where every theme has them until it, or the
    /// application, says otherwise.</summary>
    internal static CaptionButtonPlacement SystemCaptionButtonPlacement =>
        Configuration.IsApple ? CaptionButtonPlacement.Left : CaptionButtonPlacement.Right;

    public CaptionButtonPlacement CaptionButtonPlacement
    {
        get => GetValue<CaptionButtonPlacement>(CaptionButtonPlacementProperty);
        set => SetValue(CaptionButtonPlacementProperty, value);
    }

    static TitleBar()
    {
        FontSizeProperty.OverrideMetadata(typeof(TitleBar),
            new PropertyMetadata(13.0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));
    }

    // Reflects the owning window's maximized state (kept in sync via its StateChanged). The theme swaps the maximize
    // button's glyph (maximize <-> restore) off this via a trigger.
    public static readonly AdamantiumProperty IsWindowMaximizedProperty = AdamantiumProperty.Register(nameof(IsWindowMaximized),
        typeof(bool), typeof(TitleBar), new PropertyMetadata(false));

    public bool IsWindowMaximized
    {
        get => GetValue<bool>(IsWindowMaximizedProperty);
        set => SetValue(IsWindowMaximizedProperty, value);
    }

    // Reflects the owning window's full screen, kept in sync as IsWindowMaximized is: the theme hides the title bar off
    // this, as a full screen shows nothing but the content.
    public static readonly AdamantiumProperty IsWindowFullScreenProperty = AdamantiumProperty.Register(
        nameof(IsWindowFullScreen), typeof(bool), typeof(TitleBar), new PropertyMetadata(false));

    public bool IsWindowFullScreen
    {
        get => GetValue<bool>(IsWindowFullScreenProperty);
        set => SetValue(IsWindowFullScreenProperty, value);
    }

    /// <summary>Over a full screen, the caption is down: the pointer came to the top edge, as macOS shows its own. The theme
    /// shows the title bar off this, over the content.</summary>
    public static readonly AdamantiumProperty IsRevealedOverFullScreenProperty = AdamantiumProperty.Register(
        nameof(IsRevealedOverFullScreen), typeof(bool), typeof(TitleBar), new PropertyMetadata(false));

    public bool IsRevealedOverFullScreen
    {
        get => GetValue<bool>(IsRevealedOverFullScreenProperty);
        set => SetValue(IsRevealedOverFullScreenProperty, value);
    }

    /// <summary>What the maximize button does: maximize the window, or take it to a full screen of its own - the
    /// platform's way until the theme or the application says otherwise.</summary>
    public static readonly AdamantiumProperty MaximizeButtonActionProperty = AdamantiumProperty.Register(
        nameof(MaximizeButtonAction), typeof(CaptionMaximizeAction), typeof(TitleBar),
        new PropertyMetadata(SystemMaximizeButtonAction));

    /// <summary>What the operating system's maximize button does: on macOS a full screen of its own.</summary>
    internal static CaptionMaximizeAction SystemMaximizeButtonAction =>
        OperatingSystem.IsMacOS() ? CaptionMaximizeAction.FullScreen : CaptionMaximizeAction.Maximize;

    public CaptionMaximizeAction MaximizeButtonAction
    {
        get => GetValue<CaptionMaximizeAction>(MaximizeButtonActionProperty);
        set => SetValue(MaximizeButtonActionProperty, value);
    }

    /// <summary>Whether this title bar comes down over a full screen at the pointer, or the system shows its own there -
    /// macOS brings the window's own title bar down under its menu bar.</summary>
    public static readonly AdamantiumProperty RevealsOverFullScreenProperty = AdamantiumProperty.Register(
        nameof(RevealsOverFullScreen), typeof(bool), typeof(TitleBar), new PropertyMetadata(!OperatingSystem.IsMacOS()));

    public bool RevealsOverFullScreen
    {
        get => GetValue<bool>(RevealsOverFullScreenProperty);
        set => SetValue(RevealsOverFullScreenProperty, value);
    }

    // MahApps-style caption command bars: a collection of WindowCommand items shown LEFT (after the title) and RIGHT
    // (before the min/max/close buttons). Bindable from a view-model; the Window forwards its own collections here.
    public static readonly AdamantiumProperty LeftWindowCommandsProperty = AdamantiumProperty.Register(nameof(LeftWindowCommands),
        typeof(IEnumerable), typeof(TitleBar), new PropertyMetadata(null));

    public static readonly AdamantiumProperty RightWindowCommandsProperty = AdamantiumProperty.Register(nameof(RightWindowCommands),
        typeof(IEnumerable), typeof(TitleBar), new PropertyMetadata(null, OnRightWindowCommandsChanged));

    // Whether there are right commands at all. Updated whenever RightWindowCommands is (re)assigned.
    public static readonly AdamantiumProperty HasRightWindowCommandsProperty = AdamantiumProperty.Register(
        nameof(HasRightWindowCommands), typeof(bool), typeof(TitleBar), new PropertyMetadata(false));

    /// <summary>The right commands the caption has no room for: the "..." button offers them in its menu.</summary>
    public static readonly AdamantiumProperty OverflowWindowCommandsProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(OverflowWindowCommands), typeof(IEnumerable), typeof(TitleBar), new PropertyMetadata(null));

    /// <summary>Whether some right commands have no room; the theme shows the "..." button off this.</summary>
    public static readonly AdamantiumProperty HasOverflowWindowCommandsProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(HasOverflowWindowCommands), typeof(bool), typeof(TitleBar), new PropertyMetadata(false));

    /// <summary>What the "..." button takes of the caption when it is shown; the theme sets it.</summary>
    public static readonly AdamantiumProperty OverflowButtonWidthProperty = AdamantiumProperty.Register(
        nameof(OverflowButtonWidth), typeof(double), typeof(TitleBar),
        new PropertyMetadata(46.0, PropertyMetadataOptions.AffectsMeasure));

    public IEnumerable LeftWindowCommands
    {
        get => GetValue<IEnumerable>(LeftWindowCommandsProperty);
        set => SetValue(LeftWindowCommandsProperty, value);
    }

    public IEnumerable RightWindowCommands
    {
        get => GetValue<IEnumerable>(RightWindowCommandsProperty);
        set => SetValue(RightWindowCommandsProperty, value);
    }

    public bool HasRightWindowCommands
    {
        get => GetValue<bool>(HasRightWindowCommandsProperty);
        private set => SetValue(HasRightWindowCommandsProperty, value);
    }

    public IEnumerable OverflowWindowCommands
    {
        get => GetValue<IEnumerable>(OverflowWindowCommandsProperty);
        private set => SetReadOnlyValue(OverflowWindowCommandsProperty, value);
    }

    public bool HasOverflowWindowCommands
    {
        get => GetValue<bool>(HasOverflowWindowCommandsProperty);
        private set => SetReadOnlyValue(HasOverflowWindowCommandsProperty, value);
    }

    public double OverflowButtonWidth
    {
        get => GetValue<double>(OverflowButtonWidthProperty);
        set => SetValue(OverflowButtonWidthProperty, value);
    }

    internal double RightCommandsRoom { get; private set; } = double.PositiveInfinity;

    private static void OnRightWindowCommandsChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not TitleBar tb) return;
        tb.HasRightWindowCommands = tb.RightWindowCommands is IEnumerable en && en.GetEnumerator().MoveNext();
    }

    /// <summary>The window title shown in the caption (usually TemplateBound to Window.Title).</summary>
    public string Title
    {
        get => GetValue<string>(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Optional icon/logo content shown at the left of the caption.</summary>
    public object Icon
    {
        get => GetValue<object>(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public bool ShowIcon
    {
        get => GetValue<bool>(ShowIconProperty);
        set => SetValue(ShowIconProperty, value);
    }

    public bool ShowTitle
    {
        get => GetValue<bool>(ShowTitleProperty);
        set => SetValue(ShowTitleProperty, value);
    }

    public HorizontalAlignment TitleAlignment
    {
        get => GetValue<HorizontalAlignment>(TitleAlignmentProperty);
        set => SetValue(TitleAlignmentProperty, value);
    }

    /// <summary>What puts a centered title in the middle of the whole bar rather than of the room between its sides:
    /// the difference between the sides, on the narrower one. Zero unless <see cref="TitleAlignment"/> is Center; the bar
    /// measures it and the template sets it around the title row.</summary>
    public Thickness TitleCentering
    {
        get => GetValue<Thickness>(TitleCenteringProperty);
        private set => SetReadOnlyValue(TitleCenteringProperty, value);
    }

    public bool ShowMinButton
    {
        get => GetValue<bool>(ShowMinButtonProperty);
        set => SetValue(ShowMinButtonProperty, value);
    }

    public bool ShowMaxRestoreButton
    {
        get => GetValue<bool>(ShowMaxRestoreButtonProperty);
        set => SetValue(ShowMaxRestoreButtonProperty, value);
    }

    public bool ShowCloseButton
    {
        get => GetValue<bool>(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    private ButtonBase _minButton;
    private ButtonBase _maxButton;
    private ButtonBase _closeButton;
    private ItemsControl _rightCommands;
    private ButtonBase _rightOverflowButton;
    private ContextMenu _rightOverflowMenu;
    private IUIComponent _dragArea;    // the ONE draggable region; its bounds become the window's CaptionDragRect
    private IMeasurableComponent _titleRow;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        DetachParts();

        _minButton = GetTemplateChild("PART_MinButton") as ButtonBase;
        _maxButton = GetTemplateChild("PART_MaxButton") as ButtonBase;
        _closeButton = GetTemplateChild("PART_CloseButton") as ButtonBase;
        _rightOverflowButton = GetTemplateChild("PART_RightOverflowButton") as ButtonBase;
        _rightOverflowMenu = GetTemplateChild("PART_RightOverflowMenu") as ContextMenu;
        // Same as the ribbon's chevron: the button owns the close, so its own press must not light-dismiss first.
        if (_rightOverflowMenu != null) 
            _rightOverflowMenu.IgnoreTargetPress = true;
        _rightCommands = _rightOverflowButton != null ? GetTemplateChild("PART_RightCommands") as ItemsControl : null;
        _dragArea = GetTemplateChild("PART_DragArea") as IUIComponent;
        _titleRow = GetTemplateChild("PART_TitleRow") as IMeasurableComponent;

        // Caption drag is MANAGED (not a geometric HTCAPTION), so it respects z-order: the drag only starts when the
        // drag area is genuinely the topmost element under the pointer. Any overlay floating over the title bar (a popup,
        // a SlidePanel, an overlay button) is hit first and keeps its click. A press hands off to the native move loop via
        // DragMove(); a double-click toggles maximize/restore (the native NCLBUTTONDOWN handoff never sees WM_NCLBUTTONDBLCLK).
        if (_dragArea is IInputComponent dragInput) dragInput.PointerPressed += OnDragAreaPressed;
        if (_minButton != null) _minButton.Click += OnMinClick;
        if (_maxButton != null) _maxButton.Click += OnMaxClick;
        if (_closeButton != null) _closeButton.Click += OnCloseClick;
        if (_rightOverflowButton != null) _rightOverflowButton.Click += OnRightOverflowClick;
    }

    /// <summary>Let the template's parts go when the template does - see ScrollBar.OnRemoveTemplate.</summary>
    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        DetachParts();
    }

    private void DetachParts()
    {
        if (_dragArea is IInputComponent dragInput) dragInput.PointerPressed -= OnDragAreaPressed;
        if (_minButton != null) _minButton.Click -= OnMinClick;
        if (_maxButton != null) _maxButton.Click -= OnMaxClick;
        if (_closeButton != null) _closeButton.Click -= OnCloseClick;
        if (_rightOverflowButton != null) _rightOverflowButton.Click -= OnRightOverflowClick;
    }

    // A press on the drag strip: double-click toggles maximize/restore, a single press begins the native window move.
    // (e.Handled so the press doesn't also focus/interact with anything beneath the strip.)
    private void OnDragAreaPressed(object sender, PointerPressedEventArgs e)
    {
        var window = OwnerWindow;
        if (window == null || e.ChangedButton != MouseButtons.Left)
        {
            return;
        }

        e.Handled = true;
        if (e.ClickCount == 2)
        {
            DoubleClicked(window);
        }
        else
        {
            window.DragMove();
        }
    }

    // As the desktop is set: macOS lets the user have it minimize the window, or do nothing.
    private static void DoubleClicked(WindowBase window)
    {
        switch (Core.Resources.SystemAppearance.CaptionDoubleClick)
        {
            case Core.Resources.CaptionDoubleClickAction.Minimize:
                window.Minimize();
                break;
            case Core.Resources.CaptionDoubleClickAction.Maximize:
                window.ToggleMaximizeRestore();
                break;
        }
    }

    // "..." button: open the overflow menu against the button. Two-state - the second press puts the
    // list away - and what "open" means is asked of the MENU, which is the only thing that hears it close itself.
    private void OnRightOverflowClick(object sender, RoutedEventArgs e)
    {
        if (_rightOverflowMenu == null) return;

        if (_rightOverflowMenu.IsOpen)
        {
            _rightOverflowMenu.IsOpen = false;
            return;
        }

        _rightOverflowMenu.Open(_rightOverflowButton as UIComponent);
    }

    /// <summary>Told by the panel of the right commands which of them have no room.</summary>
    internal void SetOverflow(IReadOnlyList<object> hidden)
    {
        OverflowWindowCommands = hidden;
        HasOverflowWindowCommands = hidden.Count > 0;
        if (hidden.Count == 0 && _rightOverflowMenu != null)
        {
            _rightOverflowMenu.IsOpen = false;
        }
    }

    // The right commands get what the rest of the bar leaves, and that is known once the rest has been measured. A title
    // longer than the room it is always left is cut first, then the commands go into the menu.
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        var room = RoomForRightCommands(availableSize.Width);
        if (room == RightCommandsRoom || _rightCommands == null)
        {
            return size;
        }

        RightCommandsRoom = room;
        _rightCommands.ItemsHostPanel?.InvalidateMeasure();
        return base.MeasureOverride(availableSize);
    }

    private double RoomForRightCommands(double available)
    {
        if (_rightCommands == null || _dragArea?.VisualParent == null || double.IsInfinity(available))
        {
            return double.PositiveInfinity;
        }

        var sides = _dragArea.VisualParent.VisualChildren.OfType<IMeasurableComponent>()
            .Where(part => !ReferenceEquals(part, _dragArea)).Sum(part => part.DesiredSize.Width);
        var others = Padding.Left + Padding.Right + sides - _rightCommands.DesiredSize.Width -
                     (_rightOverflowButton?.DesiredSize.Width ?? 0);
        return Math.Max(0, available - others - TitleInset() - Math.Clamp(TitleWidth(), MinTitleRoom, MaxTitleRoom));
    }

    private double TitleWidth() =>
        _titleRow?.VisualChildren.OfType<IMeasurableComponent>().Sum(part => part.DesiredSize.Width) ?? 0;

    private double TitleInset() => _titleRow is { } row ? row.Margin.Left + row.Margin.Right : 0;

    // After arrange, publish the drag-area element's bounds (in window-client coords) as the window's ONE draggable
    // caption region. The worker's WM_NCHITTEST checks a point against this rect only - a plain Rect, safe to read from
    // the OS message thread. Everything outside it (commands, buttons) stays HTCLIENT and clickable.
    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        var window = OwnerWindow;
        if (window != null)
            window.CaptionDragRect = _dragArea != null ? RectRelativeTo(_dragArea, window) : default;
        TitleCentering = CenteringFor(size);
        return size;
    }

    private Thickness CenteringFor(Size<double> size)
    {
        if (TitleAlignment != HorizontalAlignment.Center || _dragArea == null)
        {
            return default;
        }

        var area = RectRelativeTo(_dragArea, this);
        var rowMargin = _titleRow?.Margin ?? default;
        var difference = (size.Width - area.Right) - area.X + rowMargin.Right - rowMargin.Left;

        var room = Math.Max(0, area.Width - rowMargin.Left - rowMargin.Right - TitleWidth());
        difference = Math.Clamp(difference, -room, room);
        return difference > 0 ? new Thickness(difference, 0, 0, 0) : new Thickness(0, 0, -difference, 0);
    }

    // element's bounds expressed in ancestor-local (here: window-client) coordinates, via the world transforms.
    private static Rect RectRelativeTo(IUIComponent element, IUIComponent ancestor)
    {
        var m = element.WorldTransform * Matrix4x4F.Invert(ancestor.WorldTransform);
        var sz = element.RenderSize;
        var p0 = Vector3F.TransformCoordinate(new Vector3F(0f, 0f, 0f), m);
        var p1 = Vector3F.TransformCoordinate(new Vector3F((float)sz.Width, (float)sz.Height, 0f), m);
        return new Rect(Math.Min(p0.X, p1.X), Math.Min(p0.Y, p1.Y), Math.Abs(p1.X - p0.X), Math.Abs(p1.Y - p0.Y));
    }

    private void OnMinClick(object sender, RoutedEventArgs e) => OwnerWindow?.Minimize();
    // A full screen of its own where that is the platform's way; with Option held, maximized, as on macOS.
    private void OnMaxClick(object sender, RoutedEventArgs e)
    {
        var window = OwnerWindow;
        if (window == null)
        {
            return;
        }

        var optionHeld = ((UIContext?.Keyboard.Modifiers ?? InputModifiers.None) & (InputModifiers.LeftAlt | InputModifiers.RightAlt)) != 0;
        if (MaximizeButtonAction == CaptionMaximizeAction.FullScreen && !optionHeld)
        {
            window.ToggleFullScreen();
        }
        else
        {
            window.ToggleMaximizeRestore();
        }
    }
    private void OnCloseClick(object sender, RoutedEventArgs e) => OwnerWindow?.Close();

    private WindowBase _window;

    // Track the owning window's state so the maximize button can toggle its glyph (maximize <-> restore). Subscribe once
    // the title bar is in the tree (the window is resolvable then); the state changes whether by our button, the caption
    // double-click, or the OS.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = OwnerWindow;
        if (_window != null)
        {
            _window.StateChanged += OnWindowStateChanged;
            _window.AddHandler(PointerEvents.PointerMovedEvent, (PointerEventHandler)OnWindowPointerMoved, true);
            _window.AddHandler(PointerEvents.PointerExitedEvent, (PointerEventHandler)OnWindowPointerExited, true);
            ShowState(_window.State);

            // Closing the application's own window is the system's to do.
            if (Configuration.AreWindowsPlacedBySystem &&
                ReferenceEquals(UIContext?.UIApplication?.MainWindow, _window))
            {
                SetCurrentValue(ShowCloseButtonProperty, false);
            }
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window != null)
        {
            _window.StateChanged -= OnWindowStateChanged;
            _window.RemoveHandler(PointerEvents.PointerMovedEvent, (PointerEventHandler)OnWindowPointerMoved);
            _window.RemoveHandler(PointerEvents.PointerExitedEvent, (PointerEventHandler)OnWindowPointerExited);
            _window = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    // Over a full screen: down at the top edge, up again once the pointer is below the caption.
    private void OnWindowPointerMoved(object sender, PointerEventArgs e)
    {
        if (!IsWindowFullScreen || !RevealsOverFullScreen || _window == null)
        {
            return;
        }

        var y = e.GetPosition(_window).Y;
        if (y <= RevealEdge)
        {
            IsRevealedOverFullScreen = true;
        }
        else if (IsRevealedOverFullScreen && y > _window.TitleBarHeight + RevealSlack)
        {
            IsRevealedOverFullScreen = false;
        }
    }

    private void OnWindowPointerExited(object sender, PointerEventArgs e) => IsRevealedOverFullScreen = false;

    private void OnWindowStateChanged(object sender, StateChangedEventArgs e) => ShowState(e.State);

    private void ShowState(WindowState state)
    {
        IsWindowMaximized = state == WindowState.Maximized;
        IsWindowFullScreen = state == WindowState.FullScreen;
        if (!IsWindowFullScreen)
        {
            IsRevealedOverFullScreen = false;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TitleBarAutomationPeer(this);

    // The window this title bar is hosted in. Walk up the visual tree (robust before RootVisual is wired), falling back
    // to RootVisual. Null if the title bar isn't inside a WindowBase (e.g. dropped in a virtual window) - buttons no-op.
    private WindowBase OwnerWindow
    {
        get
        {
            for (IUIComponent node = this; node != null; node = node.VisualParent)
                if (node is WindowBase window) return window;
            return RootVisual?.Window as WindowBase;
        }
    }
}
