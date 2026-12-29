using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>Describes one line of a <see cref="PropertyGrid"/>; <see cref="PropertyRow"/> draws it. Serves several targets
/// at once and joins its section's logical tree, so bindings resolve as on any element.</summary>
public abstract class PropertyDefinition : FundamentalUIComponent
{
    private PropertyValueText _valueText;

    public static readonly AdamantiumProperty HeaderProperty = AdamantiumProperty.Register(nameof(Header),
        typeof(object), typeof(PropertyDefinition), new PropertyMetadata(null, OnHeaderChanged));

    private static void OnHeaderChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not PropertyDefinition definition) return;

        // An element as the header stays the line's as written: an item's copy shows it, and does not take it.
        if (definition.Original == null) definition.ChangeLogicalChild(HeaderProperty, e.OldValue, e.NewValue);
        OnWordsChanged(component, e);
    }

    /// <summary>What this line reads and writes - a REAL binding against the object being inspected, with converters,
    /// formats, modes and <c>MultiBinding</c>. Not a member name, which can carry none of them.</summary>
    public static readonly AdamantiumProperty BindingProperty = AdamantiumProperty.Register(nameof(Binding),
        typeof(BindingBase), typeof(PropertyDefinition), new PropertyMetadata(null));

    public static readonly AdamantiumProperty DescriptionProperty = AdamantiumProperty.Register(nameof(Description),
        typeof(String), typeof(PropertyDefinition), new PropertyMetadata(null, OnWordsChanged));

    /// <summary>What an editor that has a placeholder says while it is empty: the value an empty one stands for, such as a
    /// name taken from the system. Objects that disagree say that instead.</summary>
    public static readonly AdamantiumProperty PlaceholderProperty = AdamantiumProperty.Register(nameof(Placeholder),
        typeof(String), typeof(PropertyDefinition), new PropertyMetadata(null, OnWordsChanged));

    public String Placeholder
    {
        get => GetValue<String>(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>Whether the row's tip is its own VALUE rather than the description, for one longer than its cell - a path,
    /// an address. Falls back to the description while the value is empty.</summary>
    public static readonly AdamantiumProperty ValueAsTipProperty = AdamantiumProperty.Register(nameof(ValueAsTip),
        typeof(bool), typeof(PropertyDefinition), new PropertyMetadata(false));

    public static readonly AdamantiumProperty IsReadOnlyProperty = AdamantiumProperty.Register(nameof(IsReadOnly),
        typeof(bool), typeof(PropertyDefinition), new PropertyMetadata(false, OnRowStateChanged));

    /// <summary>Whether the line is shown at all. Bindable like everything else here, which is what an inspector with a
    /// "show advanced" switch is made of.</summary>
    public static readonly AdamantiumProperty IsVisibleProperty = AdamantiumProperty.Register(nameof(IsVisible),
        typeof(bool), typeof(PropertyDefinition), new PropertyMetadata(true, OnIsVisibleChanged));

    /// <summary>Whether the value has the whole line, its name and its reset button left out: for one that is wide by
    /// itself, as a row of pictures to choose from. The name is still what the line is found and read out by.</summary>
    public static readonly AdamantiumProperty SpansRowProperty = AdamantiumProperty.Register(nameof(SpansRow),
        typeof(bool), typeof(PropertyDefinition), new PropertyMetadata(false, OnRowStateChanged));

    /// <summary>Whether the line ends with the "..." button. OFF by default: a button on every line of an inspector is
    /// a column of buttons that mostly do nothing, and a line that offers one had better mean it.</summary>
    public static readonly AdamantiumProperty ShowActionButtonProperty = AdamantiumProperty.Register(
        nameof(ShowActionButton), typeof(bool), typeof(PropertyDefinition),
        new PropertyMetadata(false, OnRowStateChanged));

    /// <summary>What the "..." button runs: the application's own business, for everything a cell cannot hold - a file to
    /// pick, a longer form to open, a value computed from elsewhere.</summary>
    public static readonly AdamantiumProperty ActionCommandProperty = AdamantiumProperty.Register(nameof(ActionCommand),
        typeof(ICommand), typeof(PropertyDefinition), new PropertyMetadata(null));

    /// <summary>The property's untouched value; a row holding anything else offers to reset to it. Null is a valid
    /// default, so the slot starts unset and <see cref="HasDefault"/> tracks whether one was given.</summary>
    public static readonly AdamantiumProperty DefaultValueProperty = AdamantiumProperty.Register(nameof(DefaultValue),
        typeof(object), typeof(PropertyDefinition),
        new PropertyMetadata(AdamantiumProperty.UnsetValue, OnDefaultValueChanged));

    /// <summary>Whether a default was ever given. The definition keeps it; a row reads it to know whether resetting is
    /// something it can offer at all.</summary>
    public static readonly AdamantiumProperty HasDefaultProperty = AdamantiumProperty.Register(nameof(HasDefault),
        typeof(bool), typeof(PropertyDefinition), new PropertyMetadata(false));

    /// <summary>What the command is given; null means the objects the line is pointed at.</summary>
    public static readonly AdamantiumProperty ActionCommandParameterProperty = AdamantiumProperty.Register(
        nameof(ActionCommandParameter), typeof(object), typeof(PropertyDefinition), new PropertyMetadata(null));

    /// <summary>Theme key of the action button's icon; empty keeps the "..." used for "there is more". An immediate
    /// action should show what it does.</summary>
    public static readonly AdamantiumProperty ActionIconProperty = AdamantiumProperty.Register(nameof(ActionIcon),
        typeof(String), typeof(PropertyDefinition), new PropertyMetadata(null, OnWordsChanged));

    /// <summary>What the action button says it will do, on hover. Empty keeps the theme's "More", and it is a promise
    /// the button has to keep.</summary>
    public static readonly AdamantiumProperty ActionTipProperty = AdamantiumProperty.Register(nameof(ActionTip),
        typeof(String), typeof(PropertyDefinition), new PropertyMetadata(null, OnWordsChanged));

    /// <summary>What the value looks like when nobody is editing it. Null means the default look for its kind.</summary>
    public static readonly AdamantiumProperty ValueTemplateProperty = AdamantiumProperty.Register(nameof(ValueTemplate),
        typeof(DataTemplate), typeof(PropertyDefinition), new PropertyMetadata(null));

    /// <summary>What it turns into while it IS being edited. Null means the default editor for its kind.</summary>
    public static readonly AdamantiumProperty EditorTemplateProperty = AdamantiumProperty.Register(
        nameof(EditorTemplate), typeof(DataTemplate), typeof(PropertyDefinition), new PropertyMetadata(null));

    protected PropertyDefinition()
    {
        Children.CollectionChanged += OnChildrenChanged;
    }

    /// <summary>Raised when something a row has to redraw itself for changed - visibility, or the children collection.</summary>
    internal event EventHandler LayoutChanged;

    // Says the line has to be built again: an event can only be raised by the type that declares it, and what a kind of
    // line changes shape for is the kind's own business.
    private protected void Relayout() => LayoutChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Raised when what a row SAYS for this line changed - its name, tip or button - and the row only has to read
    /// it again: a language switch changes every one of them at once.</summary>
    internal event EventHandler WordsChanged;

    public object Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public BindingBase Binding
    {
        get => GetValue<BindingBase>(BindingProperty);
        set => SetValue(BindingProperty, value);
    }

    /// <summary>What this definition holds on <paramref name="target"/>, read once through its binding.</summary>
    public object ReadValue(object target) => BoundValue.ReadOnce(target, Binding);

    /// <summary>Writes <paramref name="value"/> to <paramref name="target"/> once through this definition's binding: for
    /// a caller with no row to write through, such as an undo putting a value back.</summary>
    public bool WriteValue(object target, object value) => WriteValue(target, value, BindingEngine.GetSourceThread(this));

    /// <summary>As <see cref="WriteValue(object, object)"/>, on <paramref name="sourceThread"/> when the target lives on
    /// another thread, whether or not this definition is in a tree that names it.</summary>
    public bool WriteValue(object target, object value, ISourceThread sourceThread) =>
        BoundValue.WriteOnce(target, Binding, value, sourceThread);

    /// <summary>The single object this line describes, or null with several selected; lets a line bind to its target's
    /// state, e.g. <c>IsVisible="{Self Inspected.HasLabel}"</c>. DataContext stays the panel's view-model.</summary>
    public static readonly AdamantiumProperty InspectedProperty = AdamantiumProperty.Register(nameof(Inspected),
        typeof(object), typeof(PropertyDefinition), new PropertyMetadata(null));

    public object Inspected
    {
        get => GetValue(InspectedProperty);
        internal set => SetValue(InspectedProperty, value);
    }

    /// <summary>The line of a list this one is an item's copy of; null for a line written as it is.</summary>
    public PropertyDefinition Original { get; private set; }

    /// <summary>The line as written in the inspector: this one, or the one an item's copy was made from. What an edit is
    /// reported as: one line however many items it was copied for, still standing when the edited item is gone.</summary>
    public PropertyDefinition AsWritten
    {
        get
        {
            var line = this;
            while (line.Original != null) line = line.Original;
            return line;
        }
    }

    /// <summary>This line and those under it, copied for one item of a list and pointed at it for good. A kind of line has
    /// to be made without arguments to be listed.</summary>
    /// <param name="item">The item the copies are pointed at.</param>
    /// <param name="copies">Told each copy, by the line it was made from.</param>
    /// <param name="making">Which making of its list's copies it belongs to.</param>
    internal PropertyDefinition CopyFor(object item, Dictionary<PropertyDefinition, PropertyDefinition> copies, object making)
    {
        var copy = (PropertyDefinition)Activator.CreateInstance(GetType(), nonPublic: true);
        copy.Original = this;
        copy.Making = making;

        foreach (var property in AdamantiumPropertyMap.GetRegisteredArray(GetType()))
        {
            if (!IsCopied(property)) continue;

            // EVERY SLOT as it stands - set by hand, by a theme's or a resource's expression, by a style - and the binding
            // under them at its own level: what outranks what is the copy's to work out, as the line's was.
            foreach (var priority in HeldPriorities)
            {
                var value = GetValueAt(property, priority);
                if (!ReferenceEquals(value, AdamantiumProperty.UnsetValue)) copy.SetValue(property, value, priority);
            }

            if (BindingEngine.GetBindingExpression(this, property) is { BindingBase: { } bound } expression)
                copy.SetBinding(property, (BindingBase)bound.Clone(), expression.Priority);
        }

        copy.Inspected = item;
        copies[this] = copy;

        // A line written in a file of its own comes with that file's lines already in it: they give place to the
        // copies.
        for (var i = copy.Children.Count - 1; i >= 0; i--)
        {
            var made = copy.Children[i];
            copy.Children.RemoveAt(i);
            made.Release();
        }

        foreach (var child in Children) copy.Children.Add(child.CopyFor(item, copies, making));

        // A list inside makes its items' lines as part of this making, until it makes them again itself. Taken once its
        // lines are in: their coming is no reason to make anything again.
        if (copy is ItemsDefinition inner) inner.TakeMaking(making);
        return copy;
    }

    /// <summary>Which making of its list's copies an item's line belongs to: the list makes them all again - a line of
    /// it written again - as another. Null for a line written as it is.</summary>
    internal object Making { get; set; }

    /// <summary>The slots a copy takes as they stand: set by hand or by markup, by a theme's or a resource's expression
    /// (Template), by a style.</summary>
    internal static readonly ValuePriority[] HeldPriorities = [ValuePriority.Local, ValuePriority.Template, ValuePriority.Style];

    /// <summary>What an item's copy takes over: whatever the line is given - its data context and attached settings too -
    /// but not what it is pointed at, nor its name, which is the line as written's alone.</summary>
    internal static bool IsCopied(AdamantiumProperty property) =>
        property != InspectedProperty && property != NameProperty && !property.ReadOnly;

    /// <summary>Lets go of what this line holds once no grid shows it: its bindings, and the lines a list made for its
    /// items.</summary>
    internal virtual void Release()
    {
        IsReleased = true;
        BindingEngine.ClearBindings(this);

        // What a copy took over from the line as written, given back: a value shared with it - its Classes - would
        // otherwise go on holding the copy.
        if (Original != null)
        {
            foreach (var property in AdamantiumPropertyMap.GetRegisteredArray(GetType()))
            {
                if (!IsCopied(property)) continue;

                foreach (var priority in HeldPriorities)
                {
                    if (IsSet(property, priority)) ClearValue(property, priority);
                }
            }
        }

        Inspected = null;
        ClearValue(DataContextProperty);
        foreach (var child in Children) child.Release();
    }

    /// <summary>Let go of: a grid hearing it lets go of it too.</summary>
    internal bool IsReleased { get; private set; }

    /// <summary>One line about what the property means - a tooltip, and the status line in an editor.</summary>
    public String Description
    {
        get => GetValue<String>(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public bool ValueAsTip
    {
        get => GetValue<bool>(ValueAsTipProperty);
        set => SetValue(ValueAsTipProperty, value);
    }

    public bool IsReadOnly
    {
        get => GetValue<bool>(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public bool IsVisible
    {
        get => GetValue<bool>(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    public bool SpansRow
    {
        get => GetValue<bool>(SpansRowProperty);
        set => SetValue(SpansRowProperty, value);
    }

    public bool ShowActionButton
    {
        get => GetValue<bool>(ShowActionButtonProperty);
        set => SetValue(ShowActionButtonProperty, value);
    }

    public ICommand ActionCommand
    {
        get => GetValue<ICommand>(ActionCommandProperty);
        set => SetValue(ActionCommandProperty, value);
    }

    public String ActionIcon
    {
        get => GetValue<String>(ActionIconProperty);
        set => SetValue(ActionIconProperty, value);
    }

    public String ActionTip
    {
        get => GetValue<String>(ActionTipProperty);
        set => SetValue(ActionTipProperty, value);
    }

    public object ActionCommandParameter
    {
        get => GetValue(ActionCommandParameterProperty);
        set => SetValue(ActionCommandParameterProperty, value);
    }

    public object DefaultValue
    {
        get
        {
            var value = GetValue(DefaultValueProperty);
            return ReferenceEquals(value, AdamantiumProperty.UnsetValue) ? null : value;
        }
        set => SetValue(DefaultValueProperty, value);
    }

    public bool HasDefault
    {
        get => GetValue<bool>(HasDefaultProperty);
        set => SetValue(HasDefaultProperty, value);
    }

    public DataTemplate ValueTemplate
    {
        get => GetValue<DataTemplate>(ValueTemplateProperty);
        set => SetValue(ValueTemplateProperty, value);
    }

    public DataTemplate EditorTemplate
    {
        get => GetValue<DataTemplate>(EditorTemplateProperty);
        set => SetValue(EditorTemplateProperty, value);
    }

    /// <summary>Properties nested under this one. A vector is one line with three children; a plain property has none.
    /// [Content], so they are written as the child elements they look like.</summary>
    [Content]
    public PropertyDefinitions Children { get; } = new();

    /// <summary>The editor this line puts in the value cell. Null means it cannot be edited through the UI.</summary>
    protected internal virtual DataTemplate DefaultEditorTemplate => null;

    /// <summary>What the value looks like when it CANNOT be edited. Null means plain text.</summary>
    protected internal virtual DataTemplate DefaultValueTemplate => null;

    protected internal DataTemplate EditorFor() => EditorTemplate ?? DefaultEditorTemplate;

    /// <summary>Told the type a row's objects hold, just before that row asks for its editor - for a line whose editor
    /// depends on it. A line shown in several rows is told before each.</summary>
    protected internal virtual void Meet(Type valueType) { }

    /// <summary>Whether the line shows an editor of its own beside the lines under it: an object's kind, chosen where
    /// its own lines are listed.</summary>
    protected internal virtual bool EditsWhole => false;

    /// <summary>Whether an edit replaces the value through the property's setter, so a property without one is read-only;
    /// a list edited inside the one held needs none.</summary>
    protected internal virtual bool WritesThroughSetter => true;

    /// <summary>Meets the value the row reads: a line whose lines follow the value's kind lists them here.</summary>
    protected internal virtual void MeetValue(object value) { }

    protected internal DataTemplate ValueFor() => ValueTemplate ?? DefaultValueTemplate;

    /// <summary>A converter showing a value as <see cref="TextOf"/> words it, for a value template made of text.</summary>
    private protected PropertyValueText ValueText => _valueText ??= new PropertyValueText(this);

    /// <summary>Fills the editor with the value. Called whenever the row is (re)bound - the editor is LIVE, so this
    /// runs on every refresh, not once at the start of an edit.</summary>
    protected internal virtual void PrepareEditor(IUIComponent editor, object value) { }

    /// <summary>Reads back what the editor holds. Null means "nothing to say" and the previous value stands.</summary>
    protected internal virtual object ReadEditor(IUIComponent editor) => null;

    /// <summary>Turns what the editor produced into what the property will take - a string into an int, a chosen item
    /// into its underlying value. Returns false to refuse, which leaves the row in edit with what was typed.</summary>
    protected internal virtual bool TryConvert(object edited, Type target, out object value) =>
        BoundValue.TryConvert(edited, target, out value);

    /// <summary>...knowing the value the objects hold now, or null while they disagree - for a line whose text does not
    /// say all of its value, which keeps the rest from it.</summary>
    protected internal virtual bool TryConvert(object edited, Type target, object current, out object value) =>
        TryConvert(edited, target, out value);

    /// <summary>Whether two selected objects hold the same value, so a multi-selection row shows it. Override for object
    /// values (brushes) without giving the type an equality the render cache relies on not having.</summary>
    protected internal virtual bool SameValue(object left, object right) => Equals(left, right);

    /// <summary>Whether what the objects hold is the line's default - <see cref="SameValue"/> unless the default is a
    /// moment that each object holds in an offset of its own.</summary>
    protected internal virtual bool SameAsDefault(object value, object fallback) => SameValue(value, fallback);

    /// <summary>Reads what the line would show of <paramref name="target"/>, and of what type that is; false where it
    /// has no such member.</summary>
    public bool TryReadValue(object target, out object value, out Type type) =>
        BoundValue.TryReadOnce(target, Binding, out value, out type);

    /// <summary>Whether objects holding different values can all be at <paramref name="fallback"/> - a date or a time,
    /// held by each at an offset or of a kind of its own. False by default.</summary>
    protected internal virtual bool IsMetInManyWays(object fallback) => false;

    /// <summary>Turns <see cref="DefaultValue"/> into what the property holds. Text is read as markup writes it - in no
    /// language - so the default does not move with the language.</summary>
    protected internal virtual bool TryReadDefault(Type target, out object value) =>
        DefaultValue is string && target != null && !target.IsInstanceOfType(DefaultValue)
            && BoundValue.TryConvert(DefaultValue, target, true, out value)
        || TryConvert(DefaultValue, target, out value);

    /// <summary>The value as a person would read it, which is what <see cref="ValueAsTip"/> shows. A number or a string
    /// says itself; an OBJECT does not - a brush painted from a file has a file to name.</summary>
    protected internal virtual String TextOf(object value) => value?.ToString();

    /// <summary>The value as automation reads it: the invariant culture's text by default; a line whose value has a form
    /// of its own, a date or a length, reads in that form, and that text written back keeps what the form does not show.</summary>
    protected internal virtual String AutomationTextOf(object value) =>
        System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Whether the editor can show no value while staying usable, for rows of disagreeing objects; a color
    /// swatch cannot, so its row stays blank.</summary>
    protected internal virtual bool EditorCanShowNothing => true;

    /// <summary>Writes the edit into the current value in place (e.g. recolors a shared brush) and returns true; false
    /// means the value is replaced.</summary>
    protected internal virtual bool WriteInto(object current, object edited) => CanWriteInto(current, edited);

    /// <summary>Whether <see cref="WriteInto"/> takes the edit into <paramref name="current"/>: asked on the UI's thread,
    /// so the write itself can go where the object lives.</summary>
    protected internal virtual bool CanWriteInto(object current, object edited) => false;

    /// <summary>Writes the edit to <paramref name="owner"/> - a new brush no row reads yet - where
    /// <paramref name="binding"/> finds what the line shows; false when it is refused or changes nothing.</summary>
    internal virtual bool WriteOn(object owner, BindingBase binding, object edited, Type type)
    {
        var current = BoundValue.ReadOnce(owner, binding);
        return WriteInto(current, edited)
            || TryConvert(edited, type, current, out var value) && !SameValue(current, value)
                && BoundValue.WriteOnce(owner, binding, value, null);
    }

    /// <summary>Where the value of this line comes from on <paramref name="targets"/>: a line bound straight to an
    /// element's registered property asks the element; <see cref="ValuePriority.Default"/> when no one slot gave it.</summary>
    internal ValuePriority ReadOrigin(IReadOnlyList<object> targets)
    {
        var origins = ListOrigins(targets);
        return origins.Count == targets.Count && origins.Distinct().Count() == 1 ? origins[0] : ValuePriority.Default;
    }

    /// <summary>Whether each of <paramref name="targets"/> is at the line's default: an element's property nothing gave a
    /// value, another object's holding the default known of it, a line of lines when all of them are.</summary>
    internal bool IsLeftAtDefault(IReadOnlyList<object> targets, IDefaultValueSource defaults = null)
    {
        var origins = ListOrigins(targets);
        if (origins.Count > 0)
        {
            return origins.Count == targets.Count && origins.All(origin => origin == ValuePriority.Default);
        }

        if (this is ItemsDefinition || targets.Count == 0)
        {
            return false;
        }

        var hasValue = this is not CompositeDefinition || EditsWhole;
        if (hasValue && (IsReadOnly || !targets.All(target => HoldsDefault(target, defaults))))
        {
            return false;
        }

        return hasValue && this is not GroupDefinition
            || Children.Count > 0 && Children.All(child => !child.IsVisible || child.IsLeftAtDefault(targets, defaults));
    }

    private bool HoldsDefault(object target, IDefaultValueSource defaults)
    {
        object own = null;
        var isGiven = defaults != null && Binding != null && defaults.TryGetDefaultValue(target, this, out own);
        if (!isGiven && !HasDefault || !TryReadValue(target, out var value, out var type))
        {
            return false;
        }

        var fallback = isGiven ? own : TryReadDefault(type, out var held) ? held : DefaultValue;
        return SameAsDefault(value, fallback);
    }

    // One for each target whose registered, writable property this line shows.
    private List<ValuePriority> ListOrigins(IReadOnlyList<object> targets)
    {
        var origins = new List<ValuePriority>();
        if (this is ItemsDefinition || Binding is not Binding { Path.Path: { Length: > 0 } member } || member.Contains('.'))
        {
            return origins;
        }

        foreach (var target in targets)
        {
            if (target is IAdamantiumComponent element && element.GetProperty(member) is { ReadOnly: false } property)
            {
                origins.Add(FindOrigin(element, property));
            }
        }

        return origins;
    }

    private static ValuePriority FindOrigin(IAdamantiumComponent element, AdamantiumProperty property) =>
        element.GetValueSource(property) switch
        {
            // An edit lands in the binding's slot (SetCurrentValue) with no binding there: a value written by hand.
            ValuePriority.Binding when BindingEngine.GetBindingExpression(element, property) == null => ValuePriority.Local,
            // A type's default is a default too.
            ValuePriority.TypeDefault => ValuePriority.Default,
            var source => source
        };

    private static void OnIsVisibleChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as PropertyDefinition)?.LayoutChanged?.Invoke(component, EventArgs.Empty);

    private protected static void OnWordsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as PropertyDefinition)?.WordsChanged?.Invoke(component, EventArgs.Empty);

    private static void OnRowStateChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as PropertyDefinition)?.LayoutChanged?.Invoke(component, EventArgs.Empty);

    // Being ASSIGNED is what gives a property a default, whatever it was assigned - null included.
    private static void OnDefaultValueChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not PropertyDefinition definition) return;

        definition.HasDefault = !ReferenceEquals(e.NewValue, AdamantiumProperty.UnsetValue);
        definition.LayoutChanged?.Invoke(component, EventArgs.Empty);
    }

    private void OnChildrenChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        // A child is a definition like any other, so it JOINS the tree too - otherwise the three lines of a vector
        // would be the only ones in the inspector whose bindings resolve against nothing.
        foreach (var child in e.OldItems?.OfType<PropertyDefinition>() ?? Enumerable.Empty<PropertyDefinition>())
            RemoveLogicalChild(child);

        foreach (var child in e.NewItems?.OfType<PropertyDefinition>() ?? Enumerable.Empty<PropertyDefinition>())
            AddLogicalChild(child);

        OnLinesChanged();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The lines under this one changed, just before the grid is told to build again.</summary>
    private protected virtual void OnLinesChanged()
    {
    }
}
