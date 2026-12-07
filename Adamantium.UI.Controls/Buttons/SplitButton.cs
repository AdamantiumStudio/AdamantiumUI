using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using Adamantium.Core.Commands;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Buttons;

/// <summary>A button of two halves: its body runs <see cref="Command"/> and raises <see cref="Click"/>, its arrow
/// (the template's <c>PART_DropDownArea</c>) drops the list of its items. Enter and Space press the body; Alt+Down and
/// F4 open the list.</summary>
public class SplitButton : DropDownButton
{
    public static readonly AdamantiumProperty CommandProperty = AdamantiumProperty.Register(nameof(Command),
        typeof(ICommand), typeof(SplitButton), new PropertyMetadata(null, OnCommandChanged));

    public static readonly AdamantiumProperty CommandParameterProperty = AdamantiumProperty.Register(
        nameof(CommandParameter), typeof(object), typeof(SplitButton), new PropertyMetadata(null, OnCommandParameterChanged));

    public static readonly AdamantiumProperty CommandTargetProperty = AdamantiumProperty.Register(nameof(CommandTarget),
        typeof(IInputComponent), typeof(SplitButton), new PropertyMetadata(null, OnCommandParameterChanged));

    public static readonly AdamantiumProperty IsPressedProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsPressed), typeof(bool), typeof(SplitButton), new PropertyMetadata(false));

    public static readonly AdamantiumProperty IsBodyEnabledProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsBodyEnabled), typeof(bool), typeof(SplitButton), new PropertyMetadata(true));

    public static readonly AdamantiumProperty IsPointerOverDropDownProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsPointerOverDropDown), typeof(bool), typeof(SplitButton), new PropertyMetadata(false));

    public static readonly AdamantiumProperty SelectionModeProperty = AdamantiumProperty.Register(nameof(SelectionMode),
        typeof(SplitButtonSelectionMode), typeof(SplitButton),
        new PropertyMetadata(SplitButtonSelectionMode.None, OnSelectionModeChanged));

    public static readonly AdamantiumProperty SelectedItemsProperty = AdamantiumProperty.Register(nameof(SelectedItems),
        typeof(IList), typeof(SplitButton),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedItemsChanged));

    public static readonly AdamantiumProperty ClearSelectionCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ClearSelectionCommand), typeof(ICommand), typeof(SplitButton), new PropertyMetadata(null));

    public static readonly RoutedEvent ClickEvent = EventManager.RegisterRoutedEvent(nameof(Click),
        RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(SplitButton));

    private CommandSourceListener<SplitButton> _commandListener;
    private InputUIComponent _dropDownArea;
    // The rows ticked, applied or not: kept between openings, applied as SelectedItems when the body is pressed.
    private readonly HashSet<object> _ticked = [];
    private bool _isApplying;

    public SplitButton()
    {
        SetReadOnlyValue(ClearSelectionCommandProperty, new ClearSplitButtonSelection(this));
    }

    /// <summary>What picking a row does: acting, or ticking it among those the body applies.</summary>
    public SplitButtonSelectionMode SelectionMode
    {
        get => GetValue<SplitButtonSelectionMode>(SelectionModeProperty);
        set => SetValue(SelectionModeProperty, value);
    }

    /// <summary>The rows' items applied by the body, in the list's order, where it is
    /// <see cref="SplitButtonSelectionMode.Multiple"/>. Settable and two-way: a view-model's own collection is written
    /// in place, and what it holds is ticked. Left null, the button makes a collection of objects of its own, which a
    /// binding gives back to a property that takes one.</summary>
    public IList SelectedItems
    {
        get => GetValue<IList>(SelectedItemsProperty);
        set => SetValue(SelectedItemsProperty, value);
    }

    /// <summary>Unticks every row and applies that, as the theme's reset in the list does.</summary>
    public ICommand ClearSelectionCommand => GetValue<ICommand>(ClearSelectionCommandProperty);

    /// <summary>The list's reset (the template's <c>PART_Reset</c>) while the list is open: automation reaches it.</summary>
    internal IUIComponent ResetPart =>
        IsDropDownOpen && GetTemplateChild("PART_Popup") is Popup popup ? popup.FindContentChild("PART_Reset") as IUIComponent : null;

    /// <summary>What the body runs.</summary>
    public ICommand Command
    {
        get => GetValue<ICommand>(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <summary>Where a <see cref="RoutedCommand"/> of the body starts; null starts it from the button.</summary>
    public IInputComponent CommandTarget
    {
        get => GetValue<IInputComponent>(CommandTargetProperty);
        set => SetValue(CommandTargetProperty, value);
    }

    /// <summary>Whether the body is held down.</summary>
    public bool IsPressed
    {
        get => GetValue<bool>(IsPressedProperty);
        private set => SetReadOnlyValue(IsPressedProperty, value);
    }

    /// <summary>Whether the body can be pressed - false while <see cref="Command"/> cannot run. The arrow and the list
    /// stay reachable.</summary>
    public bool IsBodyEnabled
    {
        get => GetValue<bool>(IsBodyEnabledProperty);
        private set => SetReadOnlyValue(IsBodyEnabledProperty, value);
    }

    /// <summary>Whether the pointer is over the arrow - the theme lights the half a click would press.</summary>
    public bool IsPointerOverDropDown
    {
        get => GetValue<bool>(IsPointerOverDropDownProperty);
        private set => SetReadOnlyValue(IsPointerOverDropDownProperty, value);
    }

    /// <summary>Raised when the body is clicked, after <see cref="Command"/> ran.</summary>
    public event RoutedEventHandler Click
    {
        add => AddHandler(ClickEvent, value);
        remove => RemoveHandler(ClickEvent, value);
    }

    /// <summary>Clicks the body, if it is enabled.</summary>
    public void PerformClick()
    {
        if (IsEnabled && IsBodyEnabled) OnClick();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _dropDownArea = GetTemplateChild("PART_DropDownArea") as InputUIComponent;
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        _dropDownArea = null;
    }

    /// <summary>The body was clicked: applies what is ticked, where rows select, runs <see cref="Command"/> and raises
    /// <see cref="Click"/>.</summary>
    protected virtual void OnClick()
    {
        if (SelectsItems)
        {
            Open(false);
            Apply();
        }

        RunBody();
    }

    // What the body does once what is ticked is applied: Command, Click, and automation told.
    private void RunBody()
    {
        CommandManager.ExecuteFrom(Command, CommandParameter, this, CommandTarget);
        RaiseEvent(new RoutedEventArgs(ClickEvent, this) { RoutedEvent = ClickEvent });
        if (AutomationEvents.IsListening)
        {
            AutomationEvents.Raise(this, AutomationEvent.Invoked);
        }
    }

    protected override void OnHeaderPressed(PointerPressedEventArgs e)
    {
        if (OverDropDown(e))
        {
            base.OnHeaderPressed(e);
            return;
        }

        Open(false);
        if (!IsBodyEnabled) return;

        e.Pointer.Capture(this);
        IsPressed = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.ChangedButton != MouseButtons.Left || !ReferenceEquals(e.Pointer.Captured, this))
        {
            return;
        }

        e.Handled = true;
        var wasPressed = IsPressed;
        IsPressed = false;
        e.Pointer.Capture(null);
        IsPointerOverDropDown = OverDropDown(e);
        if (wasPressed && IsEnabled && IsBodyEnabled && !IsDropDownOpen && OverBody(e))
        {
            OnClick();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (ReferenceEquals(e.Pointer.Captured, this))
        {
            IsPressed = IsBodyEnabled && !IsDropDownOpen && e.Properties.IsLeftButtonPressed && OverBody(e);
            return;
        }

        IsPointerOverDropDown = OverDropDown(e);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        IsPointerOverDropDown = false;
        if (ReferenceEquals(e.Pointer.Captured, this)) IsPressed = false;
    }

    protected override void OnDropDownOpenChanged(bool open)
    {
        base.OnDropDownOpenChanged(open);
        if (open) IsPressed = false;
    }

    protected override void OnPointerCaptureLost(PointerEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        IsPressed = false;
    }

    protected override bool OpensOn(Key key) => false;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Rows that select: Space ticks the one the arrows are on, Enter is the body - what is ticked is applied. A body
        // that cannot run leaves Enter to the list.
        if (SelectsItems && IsDropDownOpen && e.Key == Key.Enter && !e.Handled && IsEnabled && IsBodyEnabled)
        {
            if (!e.IsRepeated) OnClick();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
        if (e.Handled || !IsEnabled || !IsBodyEnabled || IsDropDownOpen || e.IsRepeated)
        {
            return;
        }

        if (e.Key == Key.Space)
        {
            IsPressed = true;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            OnClick();
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key != Key.Space || !IsPressed)
        {
            return;
        }

        IsPressed = false;
        e.Handled = true;
        if (IsEnabled && IsBodyEnabled) OnClick();
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        IsPressed = false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _commandListener?.Attached();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _commandListener?.Detached();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SplitButtonAutomationPeer(this);

    protected override bool SelectsItems => SelectionMode == SplitButtonSelectionMode.Multiple;

    protected override bool IsItemSelected(object item) => _ticked.Contains(item);

    // A row picked where rows select: ticked or unticked, applied when the body is pressed. Rows are told apart by their
    // items' equality.
    protected override void OnItemPicked(object item)
    {
        if (!SelectsItems) return;

        if (!_ticked.Remove(item)) _ticked.Add(item);
        RefreshSelection();
    }

    /// <summary>Every row unticked, and that applied as the body applies it: the list closes, <see cref="Command"/>
    /// runs. Only where rows select and the body can be pressed.</summary>
    internal void ClearSelection()
    {
        if (!CanClearSelection) return;

        _ticked.Clear();
        RefreshSelection();
        Open(false);
        Apply();
        RunBody();
    }

    internal bool CanClearSelection => IsEnabled && IsBodyEnabled && SelectsItems;

    // What is ticked written into SelectedItems - the list's rows in its order, then what is ticked and not among them
    // now, as a list being filled anew has not - into the view-model's own collection where one is bound, by the fewest
    // changes, without telling the button back. With none, the button makes its own; one that cannot take it is said.
    private void Apply()
    {
        var applied = new List<object>();
        foreach (var item in Items)
        {
            if (_ticked.Contains(item)) applied.Add(item);
        }

        foreach (var item in _ticked)
        {
            if (!applied.Contains(item)) applied.Add(item);
        }

        _isApplying = true;
        try
        {
            switch (SelectedItems)
            {
                case null:
                    SetCurrentValue(SelectedItemsProperty, new Adamantium.Core.Collections.TrackingCollection<object>(applied));
                    break;
                case { IsReadOnly: false, IsFixedSize: false } list when Takes(list, applied):
                    Reconcile(list, applied);
                    break;
                default:
                    Core.Diagnostics.PropertyTrace.Log(
                        $"{nameof(SplitButton)}.{nameof(SelectedItems)} cannot take what is ticked; it was not applied.");
                    break;
            }
        }
        finally
        {
            _isApplying = false;
        }
    }

    // Whether a typed list takes every item: checked before anything of it changes.
    private static bool Takes(IList list, List<object> items)
    {
        var type = Array.Find(list.GetType().GetInterfaces(),
            face => face.IsGenericType && face.GetGenericTypeDefinition() == typeof(IList<>))?.GetGenericArguments()[0];
        return type == null ||
               items.TrueForAll(item => item == null ? !type.IsValueType || Nullable.GetUnderlyingType(type) != null : type.IsInstanceOfType(item));
    }

    // The list made to hold exactly what is applied, in its order, by the fewest removals and insertions: others
    // listening to it see what changed, not a list emptied and filled.
    private static void Reconcile(IList list, List<object> applied)
    {
        for (var index = list.Count - 1; index >= 0; index--)
        {
            if (!applied.Contains(list[index])) list.RemoveAt(index);
        }

        for (var index = 0; index < applied.Count; index++)
        {
            if (index < list.Count && Equals(list[index], applied[index])) continue;

            var at = list.IndexOf(applied[index]);
            if (at >= 0) list.RemoveAt(at);
            list.Insert(index, applied[index]);
        }

        // Copies the view-model held twice, left past the end.
        while (list.Count > applied.Count) list.RemoveAt(list.Count - 1);
    }

    // The ticks taken from what is applied: a collection given, or changed by the view-model.
    private void TickApplied()
    {
        _ticked.Clear();
        foreach (var item in SelectedItems ?? Array.Empty<object>())
        {
            _ticked.Add(item);
        }

        RefreshSelection();
    }

    private static void OnSelectionModeChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var button = (SplitButton)a;
        button.RefreshSelection();
        button.RefreshRows();
        (button.ClearSelectionCommand as ClearSplitButtonSelection)?.RaiseCanExecuteChanged();
    }

    // Followed until the button is discarded: a view-model's collection outlives its view.
    private static void OnSelectedItemsChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var button = (SplitButton)a;
        button.Follow(SelectedItemsProperty, e.NewValue as INotifyCollectionChanged, button.OnAppliedChanged);
        if (!button._isApplying) button.TickApplied();
    }

    // A change made by another - the view-model, another button - is merged into the ticks: what the user ticked and did
    // not apply yet stays.
    private void OnAppliedChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (_isApplying) return;

        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            TickApplied();
            return;
        }

        foreach (var item in e.OldItems ?? Array.Empty<object>()) _ticked.Remove(item);
        foreach (var item in e.NewItems ?? Array.Empty<object>()) _ticked.Add(item);
        RefreshSelection();
    }

    // A row taken out of the list loses a tick not applied yet; what is applied is the view-model's, kept as it is - a
    // list emptied to be filled anew tells removals too.
    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);
        if (e.Action is not (NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace)) return;

        foreach (var item in e.OldItems ?? Array.Empty<object>())
        {
            if (SelectedItems?.Contains(item) != true) _ticked.Remove(item);
        }
    }

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsEnabledProperty)
        {
            (ClearSelectionCommand as ClearSplitButtonSelection)?.RaiseCanExecuteChanged();
        }
    }

    private static void OnCommandChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var button = (SplitButton)a;
        button._commandListener ??= new CommandSourceListener<SplitButton>(button, static b => b.UpdateCanExecute());
        button._commandListener.Listen(e.NewValue as ICommand);
        button.UpdateCanExecute();
    }

    private static void OnCommandParameterChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e) =>
        ((SplitButton)a).UpdateCanExecute();

    private void UpdateCanExecute()
    {
        var state = CommandManager.QueryFrom(Command, CommandParameter, this, CommandTarget);
        IsBodyEnabled = state.CanExecute;
        if (!state.CanExecute) IsPressed = false;
        (ClearSelectionCommand as ClearSplitButtonSelection)?.RaiseCanExecuteChanged();
        OnCommandState(state);
    }

    /// <summary>Takes what the element a routed command reaches says of it beyond whether it can run.</summary>
    protected virtual void OnCommandState(CommandState state)
    {
    }

    private bool OverBody(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        return at.X >= 0 && at.Y >= 0 && at.X <= RenderSize.Width && at.Y <= RenderSize.Height && !OverDropDown(e);
    }

    private bool OverDropDown(PointerEventArgs e)
    {
        if (_dropDownArea == null) return false;

        var point = e.GetPosition(_dropDownArea);
        return point.X >= 0 && point.X < _dropDownArea.ActualWidth && point.Y >= 0 && point.Y < _dropDownArea.ActualHeight;
    }
}
