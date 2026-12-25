using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using Adamantium.ProceduralGeometry;
using Adamantium.Core.Commands;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Templates;
using Adamantium.Localization;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>A single-select drop-down: the header shows the selection, a light-dismissing popup lists
/// <see cref="DropDownItem"/>s, and <see cref="EnumType"/> binds an enum directly. <see cref="IsEditable"/> lets a value
/// be typed into the header, as a font or a size is.</summary>
public class DropDown : Selector
{
    public static readonly AdamantiumProperty IsDropDownOpenProperty = AdamantiumProperty.Register(nameof(IsDropDownOpen),
        typeof(bool), typeof(DropDown), new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender, OnIsDropDownOpenChanged));

    public static readonly AdamantiumProperty MaxDropDownHeightProperty = AdamantiumProperty.Register(nameof(MaxDropDownHeight),
        typeof(double), typeof(DropDown), new PropertyMetadata(320.0));

    public static readonly AdamantiumProperty DropDownWidthProperty = AdamantiumProperty.Register(nameof(DropDownWidth),
        typeof(double), typeof(DropDown), new PropertyMetadata(double.NaN));

    public static readonly AdamantiumProperty PlaceholderProperty = AdamantiumProperty.Register(nameof(Placeholder),
        typeof(object), typeof(DropDown), new PropertyMetadata(null, OnPlaceholderChanged));

    // What the header shows: the selected item, or the placeholder when nothing is selected. Read-only for the template.
    public static readonly AdamantiumProperty DisplayContentProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(DisplayContent), typeof(object), typeof(DropDown), new PropertyMetadata(null));

    // Bind ItemsSource to an enum's values with no ceremony: EnumType="{x:Type local:MyEnum}" (or {x:Enum ...}). Selecting
    // a row sets SelectedItem to the enum value; display is the value's ToString (use ItemTemplate for friendly names).
    public static readonly AdamantiumProperty EnumTypeProperty = AdamantiumProperty.Register(nameof(EnumType),
        typeof(Type), typeof(DropDown), new PropertyMetadata(null, OnEnumTypeChanged));

    // Header chrome (like the other controls': set by the theme, TemplateBound by the default template).
    // Header hover fill (projected by the template trigger), like ButtonBase.
    public static readonly AdamantiumProperty BackgroundPointerOverProperty = AdamantiumProperty.Register(
        nameof(BackgroundPointerOver), typeof(Brush), typeof(DropDown), new PropertyMetadata(default(Brush)));

    public static readonly AdamantiumProperty CommandProperty = AdamantiumProperty.Register(nameof(Command),
        typeof(ICommand), typeof(DropDown), new PropertyMetadata(null, OnCommandChanged));

    public static readonly AdamantiumProperty IsEditableProperty = AdamantiumProperty.Register(nameof(IsEditable),
        typeof(bool), typeof(DropDown), new PropertyMetadata(false, OnIsEditableChanged));

    public static readonly AdamantiumProperty FindsAsTypedProperty = AdamantiumProperty.Register(nameof(FindsAsTyped),
        typeof(bool), typeof(DropDown), new PropertyMetadata(false));

    private Popup _popup;
    private TextBox _text;
    private bool _writingText;
    private bool _edited;
    private bool _awaitsFirstPress;
    private CommandSourceListener<DropDown> _commandListener;
    private bool _showingAnswer;
    private object _answer;

    static DropDown()
    {
        // A drop-down is a keyboard-focus target (it Focus()es itself on open) - opt in, since the base default is false.
        FocusableProperty.OverrideMetadata(typeof(DropDown), new PropertyMetadata(true));
    }

    /// <summary>Closes the list when focus leaves the drop-down; a click on one of its rows does not count as leaving.</summary>
    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        if (!IsDropDownOpen) return;
        if (UIContext?.Focus.Focused is DropDownItem row && ReferenceEquals(row.Owner, this)) return;
        IsDropDownOpen = false;
    }

    // An editable one's box is what takes the keyboard, as a spin box's does: the drop-down itself is no stop.
    private static void OnIsEditableChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var dropDown = (DropDown)a;
        dropDown.SetCurrentValue(FocusableProperty, !(bool)e.NewValue);
        dropDown.ShowText();
    }

    // The box's own keys: the arrows walk an open list, F4 drops it, Escape gives back what was shown and the keyboard
    // to the field the drop-down acts for. An open list's Escape is the popup's.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        _awaitsFirstPress = false;
        if (e.Handled || !IsEditable || !IsWithin(e.OriginalSource as IUIComponent, _text)) return;

        switch (e.Key)
        {
            case Key.DownArrow or Key.UpArrow when IsDropDownOpen:
                StepHighlight(e.Key == Key.DownArrow ? 1 : -1);
                break;
            case Key.F4:
                IsDropDownOpen = !IsDropDownOpen;
                break;
            case Key.Escape when !IsDropDownOpen:
                _edited = false;
                ShowText();
                FocusManager.FocusToReturnTo(this)?.Focus();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEnabled)
            return;

        // What is typed into the box is the box's: a space is a space in a font's name.
        if (IsEditable && IsWithin(e.OriginalSource as IUIComponent, _text))
            return;

        // A space among the letters of a name is one of them: it comes as text next.
        if (e.Key == Key.Space && Typed.IsGoing)
            return;

        if (!IsDropDownOpen)
        {
            // Enter and Space open it - NOT an arrow. In this engine the arrows are how the keyboard moves BETWEEN
            // controls, so a closed drop-down that answered one would both open itself unasked and swallow the key,
            // trapping the walk on it. Opening is a choice; passing over is not.
            if (e.Key is not (Key.Enter or Key.Space))
                return;

            IsDropDownOpen = true;   // opening sets the highlight to the current value (see OnIsDropDownOpenChanged)
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.DownArrow:
            case Key.UpArrow:
                StepHighlight(e.Key == Key.DownArrow ? 1 : -1);
                e.Handled = true;
                break;
            case Key.Home or Key.End or Key.PageUp or Key.PageDown:
                HighlightFar(e.Key);
                e.Handled = true;
                break;
            case Key.Enter or Key.Space:
                Commit();
                e.Handled = true;
                break;
            case Key.Escape:
                IsDropDownOpen = false;   // nothing to put back: walking the list never changed the value
                e.Handled = true;
                break;
        }
    }

    /// <summary>The row the arrows are on. -1 = none. Only meaningful while the list is open; committed by Enter.</summary>
    private int _highlightedIndex = -1;

    // One row along, clamped at the ends - the same step the wheel takes over a CLOSED drop-down, except that there the
    // step IS the choice (there is no list to walk and nothing to commit later).
    private void StepHighlight(int delta)
    {
        var count = Items.Count;
        if (count == 0) return;

        var from = _highlightedIndex < 0 ? (delta > 0 ? -1 : count) : _highlightedIndex;
        var next = NextSelectable(from, delta);
        if (next >= 0) Highlight(next);
    }

    private void HighlightFar(Key key)
    {
        if (Items.Count == 0) return;

        var from = Math.Max(0, _highlightedIndex);
        var (target, back) = key switch
        {
            Key.Home => (0, 1),
            Key.End => (Items.Count - 1, -1),
            Key.PageUp => (PageAway(from, -1), 1),
            _ => (PageAway(from, 1), -1)
        };
        var next = NearestSelectable(target, back);
        if (next >= 0) Highlight(next);
    }

    private void OnTyped(object sender, TextInputEventArgs e)
    {
        if (e.Handled || IsEditable || !IsEnabled || Items.Count == 0) return;

        var from = IsDropDownOpen ? _highlightedIndex : SelectedIndex;
        var found = Typed.Find(e.Text, from, Items.Count, at => ReadShownText(Items[at]), IsSelectable);
        if (found < 0) return;

        e.Handled = true;
        if (IsDropDownOpen)
        {
            Highlight(found);
        }
        else if (found != SelectedIndex)
        {
            SelectSingle(found);
        }
    }

    // An item its template draws is found by what its row shows: an enum's value by its name in the user's language.
    private string ReadShownText(object item) =>
        !TryGetShownMember(item, out _) && ReadTemplateText(item) is { Length: > 0 } text ? text : SearchTextOf(item);

    /// <summary>What the first text the item template shows of an item says, its triggers applied; empty without one, or
    /// for an item that is an element itself.</summary>
    internal string ReadTemplateText(object item)
    {
        if (item is null or IUIComponent || ItemTemplate?.Build(this) is not { RootComponent: { } root } row)
        {
            return string.Empty;
        }

        root.DataContext = item;
        // A text the template writes out is a label, the same for every item.
        var shown = FindFirstText(root) is { } block &&
                    BindingEngine.GetBindingExpression(block, TextBlock.TextProperty) != null
            ? block.Text ?? string.Empty
            : string.Empty;
        // Not left on it: the row would listen to the item for as long as the item lives.
        root.DataContext = null;
        row.Destroy();
        return shown;
    }

    private static TextBlock FindFirstText(IUIComponent element)
    {
        if (element.Visibility != Visibility.Visible)
        {
            return null;
        }

        if (element is TextBlock block)
        {
            return block;
        }

        foreach (var child in element.VisualChildren)
        {
            if (FindFirstText(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private int SelectableOrNone(int index) => index >= 0 && IsSelectable(index) ? index : -1;

    private protected override bool IsSelectable(int index) =>
        ItemContainerGenerator.Inspect(index, container => container is not DropDownItem { IsEnabled: false });

    // The pointer's highlight follows the pointer and leaves the list where it is; the keyboard's, the value's on opening
    // and a typed prefix's bring their row into view.
    private void Highlight(int index, bool show = true)
    {
        if (_highlightedIndex == index) return;
        SetHighlight(_highlightedIndex, false);
        _highlightedIndex = index;
        SetHighlight(_highlightedIndex, true);
        // By index, so of two equal items the highlighted one is shown; made when the list is laid out, if it is not yet.
        if (show && IsDropDownOpen) ScrollIndexIntoView(index);
    }

    // A row written in markup is its own item: it holds its highlight made or not.
    private void SetHighlight(int index, bool highlighted)
    {
        if (index < 0) return;
        var row = ItemContainerGenerator.ContainerFromIndex(index) as DropDownItem
                  ?? (index < Items.Count ? Items[index] as DropDownItem : null);
        if (row != null) row.IsHighlighted = highlighted;
    }

    // A row made for an item as the list scrolls, after the highlight was set, takes it by its index.
    internal override void OnContainerPlaced(IUIComponent container, int index)
    {
        if (container is DropDownItem row) row.IsHighlighted = index == _highlightedIndex;
    }

    // Enter takes the highlighted row - which is the ONLY moment the value changes, so everything bound to it hears
    // about the choice once, not once per arrow key.
    private void Commit()
    {
        if (_highlightedIndex >= 0 && _highlightedIndex != SelectedIndex && IsSelectable(_highlightedIndex))
            SelectSingle(_highlightedIndex);
        IsDropDownOpen = false;
    }

    public DropDown()
    {
        SelectionChanged += (_, _) =>
        {
            UpdateDisplayContent();
            MarkUnshownRows();
            RunCommand();
        };
        PointerWheelChanged += OnHeaderWheel;
        AddHandler(Keyboard.TextInputEvent, new TextInputEventHandler(OnTyped));
    }

    // A row of markup the list never showed is no container the selection reaches: it is told itself, so what it says
    // of itself - to automation too - is what the list holds.
    private void MarkUnshownRows()
    {
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i] is DropDownItem row && ItemContainerGenerator.IndexFromContainer(row) < 0)
            {
                row.IsSelected = ReferenceEquals(row, SelectedItem);
            }
        }
    }

    // Wheel over the CLOSED drop-down steps the selection: down = next item, up = previous. Off unless asked for - see
    // StepsWithMouseWheel. When the list is open we leave the event alone so the popup can scroll instead.
    private void OnHeaderWheel(object sender, PointerWheelEventArgs e)
    {
        if (!StepsWithMouseWheel || !IsEnabled || IsDropDownOpen) return;
        var count = Items.Count;
        if (count == 0) return;
        var from = SelectedIndex < 0 ? (e.Delta < 0 ? -1 : count) : SelectedIndex;   // start at an edge when unset
        var next = NextSelectable(from, e.Delta < 0 ? 1 : -1);
        if (next < 0 || next == SelectedIndex) return;
        SelectedIndex = next;
        e.Handled = true;
    }

    /// <summary>Whether the wheel over the closed list steps the selection; off by default, so scrolling a settings panel does
    /// not rewrite every drop-down it passes.</summary>
    public static readonly AdamantiumProperty StepsWithMouseWheelProperty = AdamantiumProperty.Register(
        nameof(StepsWithMouseWheel), typeof(bool), typeof(DropDown), new PropertyMetadata(false));

    public bool StepsWithMouseWheel
    {
        get => GetValue<bool>(StepsWithMouseWheelProperty);
        set => SetValue(StepsWithMouseWheelProperty, value);
    }

    /// <summary>Whether the popup list is open. Toggled by clicking the header; set false on pick or outside click.</summary>
    public bool IsDropDownOpen
    {
        get => GetValue<bool>(IsDropDownOpenProperty);
        set => SetValue(IsDropDownOpenProperty, value);
    }

    /// <summary>Cap on the popup list height; a longer list scrolls. Default 320.</summary>
    public double MaxDropDownHeight
    {
        get => GetValue<double>(MaxDropDownHeightProperty);
        set => SetValue(MaxDropDownHeightProperty, value);
    }

    /// <summary>The popup list's width, never less than the box's. Unset (NaN), it fits the rows it shows.</summary>
    public double DropDownWidth
    {
        get => GetValue<double>(DropDownWidthProperty);
        set => SetValue(DropDownWidthProperty, value);
    }

    /// <summary>Shown in the header when nothing is selected (a hint like "Select...").</summary>
    public object Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>What the header presents: <see cref="Selector.SelectedItem"/>, else <see cref="Placeholder"/>. Read-only.</summary>
    public object DisplayContent
    {
        get => GetValue(DisplayContentProperty);
        private set => SetReadOnlyValue(DisplayContentProperty, value);
    }

    public static readonly AdamantiumProperty DisplayContentTemplateProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(DisplayContentTemplate), typeof(DataTemplate), typeof(DropDown), new PropertyMetadata(null));

    /// <summary>How the header presents <see cref="DisplayContent"/>: <see cref="ItemsControl.ItemTemplate"/> for an item,
    /// none for the placeholder. Computed, as WPF's SelectionBoxItemTemplate; the header's presenter asks
    /// <see cref="ItemsControl.ItemTemplateSelector"/> itself, in the tree.</summary>
    public DataTemplate DisplayContentTemplate
    {
        get => GetValue<DataTemplate>(DisplayContentTemplateProperty);
        private set => SetReadOnlyValue(DisplayContentTemplateProperty, value);
    }

    /// <summary>Set to an enum type to auto-fill the list with its values (SelectedItem becomes the chosen enum value).</summary>
    public Type EnumType
    {
        get => GetValue<Type>(EnumTypeProperty);
        set => SetValue(EnumTypeProperty, value);
    }

    public Brush BackgroundPointerOver
    {
        get => GetValue<Brush>(BackgroundPointerOverProperty);
        set => SetValue(BackgroundPointerOverProperty, value);
    }

    /// <summary>What a choice runs, given the chosen item's value, as a font box sets the font of the text being edited.
    /// The value a routed command answers with is shown as the choice - one no item has shows in the header as it
    /// is, none shows <see cref="Placeholder"/> - without running it; <see cref="Selector.SelectedValue"/> then follows
    /// the command, not a binding. While the command cannot run, the drop-down is disabled.</summary>
    public ICommand Command
    {
        get => GetValue<ICommand>(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>Whether a value can be typed into the header, as Word's font and size boxes take one. Enter takes it: the
    /// item that reads the same, ignoring case, or - with a <see cref="Command"/> - the text as a value of the items'
    /// type, run as a pick is ("13" for a size no item has). Such a value stays in the box while
    /// <see cref="Selector.SelectedValue"/> holds it. Escape, or leaving the box, gives back what was shown.</summary>
    public bool IsEditable
    {
        get => GetValue<bool>(IsEditableProperty);
        set => SetValue(IsEditableProperty, value);
    }

    /// <summary>Whether an editable drop-down is a box to find a row by its name in, as a search is: the first press
    /// in the box selects all it says, so what is typed replaces it; typing opens the list, on the first row that starts
    /// so, else on the first that says it anywhere; Enter takes that row.</summary>
    public bool FindsAsTyped
    {
        get => GetValue<bool>(FindsAsTypedProperty);
        set => SetValue(FindsAsTypedProperty, value);
    }

    // A box that finds as typed takes its first press whole: the keyboard comes to it with all it says selected, and the
    // caret is not put down over that. A press that makes the window active comes after the keyboard, which the window
    // gave the box on its own: it is the first all the same.
    protected override void OnPreviewPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPreviewPointerPressed(e);
        if (e.Handled || !FindsAsTyped || !IsEditable || !IsEnabled || _text == null || e.ChangedButton != MouseButtons.Left
            || !IsWithin(e.OriginalSource as IUIComponent, _text))
            return;

        var isFocused = ReferenceEquals(UIContext?.Focus.Focused, _text);
        if (isFocused && !_awaitsFirstPress)
            return;

        if (!isFocused)
        {
            _text.Focus();
        }

        _awaitsFirstPress = false;
        e.Handled = true;
    }

    // However the keyboard comes to a box that finds as typed - a press, Tab -, all it says is selected.
    private void OnTextGotFocus(object sender, RoutedEventArgs e)
    {
        if (!FindsAsTyped || _text == null)
            return;

        _text.SelectAll();
        _awaitsFirstPress = true;
    }

    private static void OnCommandChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var dropDown = (DropDown)a;
        dropDown._commandListener ??= new CommandSourceListener<DropDown>(dropDown, static d => d.UpdateCommandState());
        dropDown._commandListener.Listen(e.NewValue as ICommand);
        dropDown.UpdateCommandState();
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

    // The choice is written in the editable box the new language's way; one half typed is left.
    protected override void OnLanguageChanged(string previous) => ShowText();

    // Whether the command can run; a list with none can be used.
    private bool _canExecute = true;

    protected override bool IsEnabledCore => base.IsEnabledCore && _canExecute;

    private void UpdateCommandState()
    {
        var state = CommandManager.QueryFrom(Command, null, this, null);
        _canExecute = state.CanExecute;
        CoerceValue(IsEnabledProperty);
        if (Command is not RoutedCommand)
        {
            // An answer belongs to the command that gave it.
            if (_answer != null)
            {
                _answer = null;
                UpdateDisplayContent();
            }

            return;
        }

        _showingAnswer = true;
        try
        {
            SetCurrentValue(SelectedValueProperty, state.Value);
        }
        finally
        {
            _showingAnswer = false;
        }

        _answer = SelectedItem == null ? state.Value : null;
        UpdateDisplayContent();
    }

    private void RunCommand()
    {
        if (!_followingItems && !_showingAnswer && SelectedItem != null && Command is { } command)
        {
            _answer = null;
            CommandManager.ExecuteFrom(command, SelectedValue, this, null);
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        // The list card lives in the popup's lazily-built ChildTemplate, so base.OnApplyTemplate cannot find
        // PART_ItemsPresenter yet - it is connected when the content arrives on first open.
        _popup = GetTemplateChild("PART_Popup") as Popup;
        if (_popup != null)
        {
            _popup.PlacementTarget = this;              // position against the control (== the header)
            _popup.KeepOpen = false;                    // click-outside-to-close, owned by Popup now
            _popup.IgnoreTargetPress = true;            // a header press is handled by us (toggle) - don't dismiss+reopen
            _popup.DataContext = this;                  // the card binds our ActualWidth / MaxDropDownHeight through it
            _popup.Closed -= OnPopupClosed;
            _popup.Closed += OnPopupClosed;
            _popup.DismissRequested -= OnPopupEscaped;
            _popup.DismissRequested += OnPopupEscaped;
            _popup.ContentBuilt -= OnPopupContentBuilt;
            _popup.ContentBuilt += OnPopupContentBuilt;
            _popup.IsOpen = IsDropDownOpen;
            // A new template under an open list - a theme switched - shows the highlighted row in the new list too.
            if (IsDropDownOpen && _highlightedIndex >= 0) ScrollIndexIntoView(_highlightedIndex);
        }

        DetachText();
        _text = GetTemplateChild("PART_EditableTextBox") as TextBox;
        if (_text != null)
        {
            _text.EnterPressed += OnTextEnterPressed;
            _text.LostFocus += OnTextLostFocus;
            _text.GotFocus += OnTextGotFocus;
            _text.PropertyChanged += OnTextChanged;
        }

        UpdateDisplayContent();
    }

    /// <summary>Let the template's parts go when the template does - see ScrollBar.OnRemoveTemplate.</summary>
    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        if (_popup != null)
        {
            _popup.Closed -= OnPopupClosed;
            _popup.DismissRequested -= OnPopupEscaped;
            _popup.ContentBuilt -= OnPopupContentBuilt;
        }
        _popup = null;
        DetachText();
    }

    private void DetachText()
    {
        if (_text == null) return;
        _text.EnterPressed -= OnTextEnterPressed;
        _text.LostFocus -= OnTextLostFocus;
        _text.GotFocus -= OnTextGotFocus;
        _text.PropertyChanged -= OnTextChanged;
        _text = null;
    }

    // The box shows what the header would - the choice, or the value the command answers - unless something is being
    // typed into it.
    private void ShowText()
    {
        if (!IsEditable || _text == null || _edited) return;

        _text.Placeholder = Placeholder?.ToString();
        var text = SelectedItem != null
            ? TextOf(SelectedItem)
            : Convert.ToString(ValueOfNoItem, Languages.Culture) ?? string.Empty;
        if (_text.Text == text) return;

        _writingText = true;
        try
        {
            _text.Text = text;
        }
        finally
        {
            _writingText = false;
        }
    }

    // Typing in an open list moves its highlight to the first row that starts so, and off every row when none does -
    // Enter then takes what is typed, not a row passed on the way.
    private void OnTextChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty || _writingText) return;

        _edited = true;
        if (FindsAsTyped && !IsDropDownOpen && ReferenceEquals(UIContext?.Focus.Focused, _text)) IsDropDownOpen = true;
        if (IsDropDownOpen) Highlight(SelectableOrNone(IndexOf(_text.Text, prefix: true)));
    }

    private void OnTextEnterPressed(object sender, KeyEventArgs e)
    {
        if (IsDropDownOpen && _highlightedIndex >= 0)
        {
            _edited = false;
            Commit();
            ShowText();
            e.Handled = true;
            return;
        }

        e.Handled = IsDropDownOpen;
        IsDropDownOpen = false;
        CommitText();
    }

    // Leaving the box gives back what was shown, and puts the list away unless one of its rows took the keyboard.
    private void OnTextLostFocus(object sender, RoutedEventArgs e)
    {
        _edited = false;
        ShowText();
        if (IsDropDownOpen && !(UIContext?.Focus.Focused is DropDownItem row && ReferenceEquals(row.Owner, this)))
        {
            IsDropDownOpen = false;
        }
    }

    internal string TypedText => _text?.Text;

    // As if typed and Enter pressed.
    internal void TakeText(string text)
    {
        if (_text == null || !IsEnabled) return;

        _text.Text = text ?? string.Empty;
        CommitText();
    }

    private void CommitText()
    {
        var typed = _text.Text.Trim();
        _edited = false;
        var index = typed.Length == 0 ? -1 : IndexOf(typed, prefix: false);
        if (index >= 0 && !IsSelectable(index))
        {
            FocusManager.FocusToReturnTo(this)?.Focus();
        }
        else if (index >= 0 && index != SelectedIndex)
        {
            SelectSingle(index);
        }
        else if (index < 0 && typed.Length > 0 && Command is { } command && ValueOfText(typed) is { } value)
        {
            _answer = null;
            CommandManager.ExecuteFrom(command, value, this, null);
        }
        else
        {
            FocusManager.FocusToReturnTo(this)?.Focus();
        }

        ShowText();
    }

    // The row that reads as the text, ignoring case, or holds the value it parses to; with prefix, the first that
    // starts so.
    private int IndexOf(string text, bool prefix)
    {
        if (text.Length == 0) return -1;

        var value = prefix ? null : ValueOfText(text);
        for (var i = 0; i < Items.Count; i++)
        {
            var shown = TextOf(Items[i]);
            if (prefix ? shown.StartsWith(text, StringComparison.CurrentCultureIgnoreCase)
                    : shown.Equals(text, StringComparison.CurrentCultureIgnoreCase) ||
                      (value != null && Equals(value, ValueOf(Items[i]))))
            {
                return i;
            }
        }

        // A box that finds as typed finds a name by any part of it, once none starts so.
        if (prefix && FindsAsTyped)
        {
            for (var i = 0; i < Items.Count; i++)
            {
                var shown = TextOf(Items[i]);
                if (shown.Contains(text, StringComparison.CurrentCultureIgnoreCase)) return i;
            }
        }

        return -1;
    }

    // The text as a value of the type the items' values are - a size's number, a font's name; null when it is none.
    private object ValueOfText(string text)
    {
        var type = Items.Count > 0 ? ValueOf(Items[0])?.GetType() : null;
        if (type == null || type == typeof(string)) return text;

        var converter = TypeDescriptor.GetConverter(type);
        if (!converter.CanConvertFrom(typeof(string))) return null;

        try
        {
            return converter.ConvertFromString(null, Languages.Culture, text);
        }
        catch (Exception exception) when (exception is FormatException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private static bool IsWithin(IUIComponent node, IUIComponent ancestor)
    {
        if (ancestor == null) return false;
        for (var n = node; n != null; n = n.VisualParent)
            if (ReferenceEquals(n, ancestor)) return true;
        return false;
    }

    // The items host only exists once the popup has built its deferred content - connect it then.
    private void OnPopupContentBuilt(object sender, EventArgs e)
    {
        if (((Popup)sender).FindContentChild("PART_ItemsPresenter") is ItemsPresenter presenter)
        {
            ConnectPresenter(presenter);
        }
    }

    // Clicking the header toggles the list. The popup's contents live in the overlay layer (not our visual subtree), so a
    // click on an item is hit-tested there and never reaches this handler - only header clicks do.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || e.ChangedButton != MouseButtons.Left)
        {
            return;
        }

        // A press in an editable one's box puts the caret there; the list drops from its arrow.
        if (IsEditable && IsWithin(e.OriginalSource as IUIComponent, _text))
        {
            return;
        }

        e.Handled = true;
        if (!IsEditable)
        {
            Focus();
        }
        else if (!ReferenceEquals(UIContext?.Focus.Focused, _text))
        {
            // Into the box, unless the keyboard is there already - with what is typed in it.
            _text?.Focus();
        }

        IsDropDownOpen = !IsDropDownOpen;
    }

    // One highlight shared by mouse and keyboard: the pointer moving onto a row moves it, so Enter commits that row.
    internal void HighlightFromContainer(DropDownItem container)
    {
        if (!container.IsEnabled) return;

        var index = ItemContainerGenerator.IndexFromContainer(container);
        if (index >= 0) Highlight(index, show: false);
    }

    // A row was clicked: select its item and dismiss. A row given in markup is its own item: chosen while the list was
    // never opened - by automation - it has no container generated yet, nor the list's being off.
    internal void SelectFromContainer(DropDownItem container)
    {
        if (!IsEnabled || !container.IsEnabled) return;

        var index = ItemContainerGenerator.IndexFromContainer(container);
        if (index < 0) index = Items.IndexOf(container);
        if (index >= 0) SelectSingle(index);
        IsDropDownOpen = false;
    }

    // If a template (or selector) is applied AFTER the selection was formatted (property order in markup is not
    // guaranteed), DisplayContent could hold a stale friendly-string that the template would then try to bind against.
    // Re-format the header whenever the item template or its selector changes.
    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ItemTemplateProperty || e.Property == ItemTemplateSelectorProperty ||
            e.Property == DisplayMemberPathProperty || e.Property == SelectedValueProperty && IsEditable)
            UpdateDisplayContent();
    }

    private bool _followingItems;

    // Items changed under the choice: it follows its item - or its value - to where it now stands, and is cleared when
    // gone, never left showing a row the list no longer has; an added row never takes it away. A choice named before
    // the list came waits for it. Nobody picked anything, so no command runs.
    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        bool followed;
        _followingItems = true;
        try
        {
            base.OnItemsChanged(e);
            followed = FollowSelection(e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Move);
        }
        finally
        {
            _followingItems = false;
        }

        // A list that lost the command's value shows the value again, as the command reports it.
        if (followed && Command is RoutedCommand)
        {
            UpdateCommandState();
        }
        else
        {
            UpdateDisplayContent();
        }
    }

    // Moves the choice to where its item or value now stands; true where it moved or was cleared.
    private bool FollowSelection(bool nothingRemoved)
    {
        var selected = SelectedItem;
        if (Items.Count == 0)
        {
            if (selected == null || AwaitsSelection) return false;

            SelectSingle(-1);
            return true;
        }

        var pending = TakePendingSelectionIndex();
        if (pending >= 0)
        {
            SelectSingle(pending);
            return true;
        }

        var index = SelectedIndex;
        if (selected != null && index >= 0 && index < Items.Count && Equals(Items[index], selected)) return false;

        var found = selected != null ? IndexOfItem(selected) : -1;
        if (found < 0 && SelectedValue != null) found = IndexOfValue(SelectedValue);

        if (found >= 0)
        {
            SelectSingle(found);
            return true;
        }

        if (selected == null || nothingRemoved) return false;

        SelectSingle(-1);
        return true;
    }

    private DropDownItem _shown;

    private void UpdateDisplayContent()
    {
        // The header holds what the picked row HOLDS, read once - so a row whose words change, the language switched
        // under it, has to be read again.
        var shown = SelectedItem as DropDownItem;
        if (!ReferenceEquals(shown, _shown))
        {
            if (_shown != null) _shown.PropertyChanged -= OnShownChanged;
            _shown = shown;
            if (_shown != null) _shown.PropertyChanged += OnShownChanged;
        }

        // The item template is for an item: the placeholder, or nothing, is not one, and a bare value has no member to
        // show.
        var item = SelectedItem != null || (ValueOfNoItem != null && string.IsNullOrEmpty(DisplayMemberPath));
        DisplayContentTemplate = item ? ItemTemplate : null;
        DisplayContent = SelectedItem != null ? FormatForDisplay(SelectedItem) : ValueOfNoItem ?? Placeholder;
        ShowText();
    }

    private void OnShownChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == ContentControl.ContentProperty) UpdateDisplayContent();
    }

    private object ValueOfNoItem => _answer ?? (IsEditable && SelectedItem == null && Items.Count > 0 ? SelectedValue : null);

    private string TextOf(object item)
    {
        var shown = item is not DropDownItem && TryGetShownMember(item, out var member)
            ? member
            : FormatForDisplay(item);
        return Convert.ToString(shown, Languages.Culture) ?? string.Empty;
    }

    // What actually shows for an item. With a user ItemTemplate the raw item flows through (the template formats it). With
    // no template, an ENUM value shows its friendly name from [Display(Name)] / [Description] - the thing WPF ignored - so
    // an enum-bound dropdown reads well out of the box while SelectedItem stays the real enum value. Anything else ToStrings.
    private object FormatForDisplay(object item)
    {
        // An item authored as its own container is a CONTROL, and a control can only be in one place: handing it to the
        // header takes the row OUT of the list. Measured while arrowing through an open list - the highlighted row
        // vanished for a frame and the header jumped to its size. Show what the row holds, not the row itself.
        if (item is DropDownItem container) item = container.Content;

        // A template (fixed OR selector-chosen) renders the raw item itself, so pass it through untouched - flattening an
        // enum to its friendly string here would hand the template/selector a string instead of the real value.
        if (ItemTemplate != null || ItemTemplateSelector != null || item is not Enum value) return item;

        return EnumNames.Of(value);
    }

    private static void OnPlaceholderChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
        => ((DropDown)a).UpdateDisplayContent();

    private static void OnEnumTypeChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is DropDown dd && e.NewValue is Type { IsEnum: true } enumType)
            dd.ItemsSource = Enum.GetValues(enumType);
    }

    private static void OnIsDropDownOpenChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var dd = (DropDown)a;
        var open = (bool)e.NewValue;
        if (dd._popup != null) dd._popup.IsOpen = open;

        // The list always opens on the current value and closes with no highlight left behind - one place for it,
        // whether it was opened by the keyboard, by a click on the header, or set from code.
        // Opened over something typed, on the first row that starts so.
        if (open)
        {
            dd.Highlight(dd._edited ? dd.IndexOf(dd._text.Text, prefix: true) : dd.SelectedIndex);
        }
        else
        {
            dd.Highlight(-1);
            dd.ForgetPendingScroll();   // a scroll still waiting does not wait for the next opening
        }
        AutomationEvents.RaiseExpandCollapse(dd, open);
    }

    private void OnPopupEscaped(object sender, RoutedEventArgs e)
    {
        if (!IsEditable || !_edited) return;

        _edited = false;
        ShowText();
    }

    // The popup light-dismissed (a click outside the control + list) - reflect it so the next header click reopens.
    private void OnPopupClosed(object sender, EventArgs e) => IsDropDownOpen = false;

    // --- Container seam: items host as DropDownItem in the popup list ----------------------------------------------

    protected internal override bool IsItemItsOwnContainer(object item) => item is DropDownItem;

    protected internal override IUIComponent GetContainerForItem(object item)
    {
        var container = new DropDownItem { Owner = this };   // back-ref: the popup detaches the container's visual tree
        
        if (ItemContainerStyle != null)
            container.Styles.Add(ItemContainerStyle);
        
        return container;
    }

    protected internal override void PrepareContainer(IUIComponent container, object item)
    {
        if (container is DropDownItem row && !ReferenceEquals(row, item))
        {
            row.DataContext = item;
            row.ContentTemplate = ItemTemplate;
            row.ContentTemplateSelector = ItemTemplateSelector;
            row.Content = FormatForDisplay(item);   // friendly enum name when no ItemTemplate; raw item otherwise
            ApplyContainerSelection(row, item);
        }
    }

    protected internal override void ClearContainer(IUIComponent container)
    {
        if (container is DropDownItem row)
        {
            row.DataContext = null;
            row.IsSelected = false;
            row.IsHighlighted = false;   // containers are recycled: a stale highlight would follow one into another row
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DropDownAutomationPeer(this);
}
