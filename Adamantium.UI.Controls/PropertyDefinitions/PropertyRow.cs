using Adamantium.Core.Commands;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>One inspector line drawn from a <see cref="PropertyDefinition"/>: name, grip and a live editor bound to each
/// inspected object. Parts: PART_Layout, PART_Name, PART_Grip, PART_Value, PART_Expander.</summary>
public class PropertyRow : Control
{
    public static readonly AdamantiumProperty IsReadOnlyProperty = AdamantiumProperty.Register(nameof(IsReadOnly),
        typeof(bool), typeof(PropertyRow),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty IndentProperty = AdamantiumProperty.Register(nameof(Indent),
        typeof(Double), typeof(PropertyRow),
        new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsArrange));

    public static readonly AdamantiumProperty HasChildrenProperty = AdamantiumProperty.Register(nameof(HasChildren),
        typeof(bool), typeof(PropertyRow), new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty IsExpandedProperty = AdamantiumProperty.Register(nameof(IsExpanded),
        typeof(bool), typeof(PropertyRow), new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty ValueProperty = AdamantiumProperty.Register(nameof(Value),
        typeof(object), typeof(PropertyRow), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure));

    /// <summary>The selected objects DISAGREE about this property. Shown as such rather than as an empty value - a
    /// blank field reads as "nothing", and the next keystroke would set four objects to what the user thought was one.</summary>
    public static readonly AdamantiumProperty IsMixedProperty = AdamantiumProperty.Register(nameof(IsMixed),
        typeof(bool), typeof(PropertyRow), new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty IsModifiedProperty = AdamantiumProperty.Register(nameof(IsModified),
        typeof(bool), typeof(PropertyRow), new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));

    /// <summary>Whether the line's default is of its objects, from <see cref="PropertyGrid.DefaultValueSource"/>, and
    /// not its definition's; with <see cref="IsModified"/>, a style tells such lines apart.</summary>
    public static readonly AdamantiumProperty HasDefaultFromSourceProperty = AdamantiumProperty.Register(
        nameof(HasDefaultFromSource), typeof(bool), typeof(PropertyRow), new PropertyMetadata(false));

    /// <summary>Whether this row ends with the "..." button. Mirrored off the definition, like the rest of what the
    /// template triggers on - a template binds to the ROW, and the definition is not in its way.</summary>
    public static readonly AdamantiumProperty ShowActionButtonProperty = AdamantiumProperty.Register(
        nameof(ShowActionButton), typeof(bool), typeof(PropertyRow),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));

    /// <summary>When this row offers its reset button. The PANEL's manner, mirrored here for the same reason the line
    /// above is: a template triggers on the ROW, and the grid is not in its way.</summary>
    public static readonly AdamantiumProperty ResetButtonProperty = AdamantiumProperty.Register(nameof(ResetButton),
        typeof(ResetButtonState), typeof(PropertyRow),
        new PropertyMetadata(ResetButtonState.Always, PropertyMetadataOptions.AffectsRender));

    /// <summary>Where the value comes from, when the grid tells it (<see cref="PropertyGrid.ShowValueOrigins"/>): the
    /// theme draws it as a tag beside the value, up to date as the value changes.</summary>
    public static readonly AdamantiumProperty OriginProperty = AdamantiumProperty.Register(nameof(Origin),
        typeof(ValuePriority), typeof(PropertyRow), new PropertyMetadata(ValuePriority.Default, PropertyMetadataOptions.AffectsRender));

    /// <summary>Whether the row is the heading of a <see cref="GroupDefinition"/>: its name across the whole width, the
    /// value after it.</summary>
    public static readonly AdamantiumProperty IsHeadingProperty = AdamantiumProperty.Register(nameof(IsHeading),
        typeof(bool), typeof(PropertyRow),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty HasActionTextProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(HasActionText), typeof(bool), typeof(PropertyRow), new PropertyMetadata(false));

    /// <summary>Whether the row is the heading of a group in a group.</summary>
    public static readonly AdamantiumProperty IsNestedHeadingProperty = AdamantiumProperty.Register(
        nameof(IsNestedHeading), typeof(bool), typeof(PropertyRow),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender));

    /// <summary>Whether the row is the heading of a group switched off.</summary>
    public static readonly AdamantiumProperty IsSwitchedOffProperty = AdamantiumProperty.Register(nameof(IsSwitchedOff),
        typeof(bool), typeof(PropertyRow), new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));

    private readonly List<BoundValue> _values = new();
    private int _agreeing;
    private int _edited;
    private Grid _layout;
    private IInputComponent _grip;
    private IInputComponent _expander;
    private ButtonBase _action;
    private string _actionIcon;
    private string _actionTip;
    private bool _actionInWords;
    private ICommand _actionCommand;
    private CommandSourceListener<PropertyRow> _actionListener;
    private ButtonBase _reset;
    private IInputComponent _editor;
    private ContentPresenter _valueHost;
    private ContentPresenter _nameHost;
    private Border _swatch;
    private GridLength _gripColumn;
    private GridLength _valueColumn;
    private bool _pendingEditor;
    private bool _writing;
    private bool _pushing;
    private bool _draggingGrip;
    private double _gripFrom;
    private double _widthFrom;

    public PropertyRow()
    {
        PointerPressed += OnRowPressed;
    }

    /// <summary>What this row draws.</summary>
    public PropertyDefinition Definition { get; internal set; }

    /// <summary>The grid it belongs to - the source of the shared name width and of the writes.</summary>
    public PropertyGrid Owner { get; internal set; }

    /// <summary>The objects the row reads and writes - one of them in the ordinary case, several while a multiple
    /// selection is being inspected.</summary>
    public IReadOnlyList<object> Targets { get; private set; } = Array.Empty<object>();

    /// <summary>The first of <see cref="Targets"/> - what a row of a single-object inspector is about.</summary>
    public object Target => Targets.Count > 0 ? Targets[0] : null;

    public bool IsReadOnly
    {
        get => GetValue<bool>(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>How far the NAME is pushed right - depth times the grid's indent. Only the name: the value half of a
    /// nested row still lines up with every other value, which is the whole point of a shared grip.</summary>
    public Double Indent
    {
        get => GetValue<Double>(IndentProperty);
        set => SetValue(IndentProperty, value);
    }

    public bool HasChildren
    {
        get => GetValue<bool>(HasChildrenProperty);
        set => SetValue(HasChildrenProperty, value);
    }

    public bool IsExpanded
    {
        get => GetValue<bool>(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public bool IsHeading
    {
        get => GetValue<bool>(IsHeadingProperty);
        set => SetValue(IsHeadingProperty, value);
    }

    /// <summary>Whether the action button says what it does in words - a heading's, with no icon -: only then is it wider
    /// than the square every other button of the grid is.</summary>
    public bool HasActionText
    {
        get => GetValue<bool>(HasActionTextProperty);
        private set => SetReadOnlyValue(HasActionTextProperty, value);
    }

    public bool IsNestedHeading
    {
        get => GetValue<bool>(IsNestedHeadingProperty);
        set => SetValue(IsNestedHeadingProperty, value);
    }

    public bool IsSwitchedOff
    {
        get => GetValue<bool>(IsSwitchedOffProperty);
        set => SetValue(IsSwitchedOffProperty, value);
    }

    /// <summary>What the row currently holds.</summary>
    public object Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool IsMixed
    {
        get => GetValue<bool>(IsMixedProperty);
        set => SetValue(IsMixedProperty, value);
    }

    /// <summary>The type the property holds, read off the objects rather than off <see cref="Value"/> - which is null
    /// exactly when the objects disagree, and that is the case where a typed value still has to be converted before it
    /// can be written to all of them. The property's declared type where it says more than <c>object</c> - an
    /// <c>int?</c> holding 5 can be emptied, an <c>int</c> cannot, and of several objects one that cannot be empty
    /// decides - and the type of what is held otherwise.</summary>
    public Type ValueType
    {
        get
        {
            Type found = null;
            foreach (var bound in _values)
            {
                if (bound.DeclaredType is not { } declared || declared.IsInterface || declared.IsAbstract) continue;
                if (declared.IsValueType && Nullable.GetUnderlyingType(declared) == null) return declared;

                found ??= declared;
            }

            if (found != null) return found;

            foreach (var bound in _values)
            {
                if (bound.Value != null) return bound.Value.GetType();
            }

            return null;
        }
    }

    public bool ShowActionButton
    {
        get => GetValue<bool>(ShowActionButtonProperty);
        set => SetValue(ShowActionButtonProperty, value);
    }

    public ResetButtonState ResetButton
    {
        get => GetValue<ResetButtonState>(ResetButtonProperty);
        set => SetValue(ResetButtonProperty, value);
    }

    /// <summary>Whether what the objects hold is anything other than the property's default. The theme reads it to show
    /// the button that puts the default back - and the mark itself is worth having: an inspector of forty rows says at
    /// a glance which four were touched.</summary>
    public bool IsModified
    {
        get => GetValue<bool>(IsModifiedProperty);
        set => SetValue(IsModifiedProperty, value);
    }

    public bool HasDefaultFromSource
    {
        get => GetValue<bool>(HasDefaultFromSourceProperty);
        set => SetValue(HasDefaultFromSourceProperty, value);
    }

    public ValuePriority Origin
    {
        get => GetValue<ValuePriority>(OriginProperty);
        set => SetValue(OriginProperty, value);
    }

    /// <summary>The live editor in the value half, or null on a read-only row.</summary>
    public IInputComponent Editor => _editor;

    /// <summary>Points the row at a definition and its objects. Called on creation and on every rebind.</summary>
    internal void Attach(PropertyGrid owner, PropertyDefinition definition, IReadOnlyList<object> targets, double indent)
    {
        // Same property, same objects - a REFRESH, not a rebind. Building the bindings again would cost the selection's
        // size twice over: every live value has to be let go one at a time, and letting one go is a search through the
        // rest. Measured on 50 000 objects, one write spent nearly five minutes there and nothing about what the row is
        // pointed at had changed.
        var rebind = !ReferenceEquals(Definition, definition) || !ReferenceEquals(Targets, targets);

        // A move on the line the row stood for is settled for that line, before the row stands for another.
        if (rebind)
            SettleInteraction();

        Owner = owner;
        Definition = definition;
        // The markup's line, not an item's copy of it: the designer finds what was written.
        Design.StandsFor(this, definition.AsWritten);
        Targets = targets ?? Array.Empty<object>();
        Indent = indent;

        HasChildren = definition is CompositeDefinition composite && composite.Children.Count > 0;
        IsHeading = definition is GroupDefinition;
        IsNestedHeading = definition is GroupDefinition { IsNested: true };
        IsReadOnly = definition.IsReadOnly || owner is { IsReadOnly: true };
        TakeResetButton();

        if (rebind)
        {
            Bind();
        }
        else
        {
            if (!ReferenceEquals(_defaults, owner?.DefaultValueSource)) AskDefault();
            Read();
        }

        var showsLines = definition is not CompositeDefinition holder || holder.ShowsLines(Value);
        IsSwitchedOff = !showsLines;
        IsExpanded = showsLines && definition is CompositeDefinition { IsExpanded: true };
        // A grid only showing offers no action either: an action writes as an editor does. A group's action is about its
        // lines, offered while they are shown.
        ShowActionButton = definition.ShowActionButton && owner is not { IsReadOnly: true } && (!IsHeading || IsExpanded);

        ApplyContent();
        ApplyNameWidth();
    }

    /// <summary>Writes what the editor holds. What the editors' own signals call, and what a test can call directly.</summary>
    public bool Commit()
    {
        if (_writing || _committing || Definition == null || IsReadOnly || _editor == null) return false;

        _committing = true;
        try
        {
            // A spinner, a slider or a curve's point still held, dragged or turned writes again soon: the line is
            // settled once it is let go.
            var interactive = _editor is NumericUpDown { IsInteracting: true }
                or SliderEditor { Slider.IsInteracting: true } or CurveLineEditor { Curve.IsInteracting: true };
            var written = Owner?.Write(this, Definition.ReadEditor(_editor), keepUnshown: true, interactive) ?? false;
            _interactionWritten |= written && interactive;
            return written;
        }
        finally
        {
            _committing = false;
        }
    }

    private bool _committing;

    // A write made while the spinner moved, not yet told settled.
    private bool _interactionWritten;

    private void OnEditorInteractionEnded(object sender, EventArgs e) => SettleInteraction();

    private void SettleInteraction()
    {
        if (!_interactionWritten)
            return;

        _interactionWritten = false;
        Owner?.CommitInteraction(this);
    }

    /// <summary>The object each target's write sets a property of, in the order of the targets.</summary>
    internal IReadOnlyList<object> WrittenObjects()
    {
        var written = new object[_values.Count];
        for (var i = 0; i < written.Length; i++)
            written[i] = _values[i].WrittenObject;
        return written;
    }

    /// <summary>The property the row's writes set on <see cref="WrittenObjects"/>.</summary>
    internal string WrittenProperty => _values.Count > 0 ? _values[0].WrittenProperty : null;

    // EVERY OBJECT'S OWN VALUE, not the row's. A write INTO a value edits the object that holds it and nothing else -
    // the row's copy belongs to the first of them, so a color written that way landed on one shape of a selection and
    // left the rest as they were.
    internal bool WriteInto(object edited)
    {
        if (_values.Count == 0 || Definition == null) return false;

        var all = true;
        var definition = Definition;
        var dispatcher = Dispatcher;

        foreach (var bound in _values)
        {
            var current = bound.Value;
            if (!definition.CanWriteInto(current, edited))
            {
                all = false;
                continue;
            }

            // Where the object lives, as its binding writes it; the row reads it again on its own loop once written.
            bound.ChangeSource(() =>
            {
                definition.WriteInto(current, edited);
                dispatcher?.Post(ShowHeld);
            });
        }

        return all;
    }

    internal void ShowHeld()
    {
        Read();
        ApplyContent();
    }

    /// <summary>Pushes one value into every object the row stands for, through their bindings.</summary>
    internal bool WriteValue(object value)
    {
        if (_values.Count == 0) return false;

        // Every object's write raises the very signal the row listens to, and answering each one re-reads ALL of them:
        // one value pushed to a selection of N costs N reads of N values. Measured on a selection of 50 000, a single
        // write took five minutes. The row already knows what it is writing, so their signals say nothing it does not
        // know - held off, and the row reads itself ONCE when the push is over.
        var landed = true;
        _pushing = true;
        try
        {
            foreach (var bound in _values)
            {
                if (bound.Write(value)) continue;

                landed = false;
                break;
            }
        }
        finally
        {
            _pushing = false;
        }

        Read();
        ApplyContent();
        return landed;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Unhook();

        _layout = GetTemplateChild("PART_Layout") as Grid;
        _grip = GetTemplateChild("PART_Grip") as IInputComponent;
        _expander = GetTemplateChild("PART_Expander") as IInputComponent;
        _valueHost = GetTemplateChild("PART_Value") as ContentPresenter;
        _nameHost = GetTemplateChild("PART_Name") as ContentPresenter;
        _swatch = GetTemplateChild("PART_Swatch") as Border;
        if (_layout is { ColumnDefinitions.Count: >= 3 })
        {
            _gripColumn = _layout.ColumnDefinitions[1].Width;
            _valueColumn = _layout.ColumnDefinitions[2].Width;
        }

        if (_grip != null)
        {
            _grip.PointerPressed += OnGripPressed;
            if (_grip is UIComponent grip) grip.Cursor = Cursors.SizeWE;
        }

        _action = GetTemplateChild("PART_Action") as ButtonBase;
        if (_action != null) _action.Click += OnActionPressed;

        _reset = GetTemplateChild("PART_Reset") as ButtonBase;
        if (_reset != null) _reset.Click += OnResetPressed;

        ApplyContent();
        ApplyNameWidth();
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        Unhook();

        _layout = null;
        _grip = null;
        _expander = null;
        _valueHost = null;
        _nameHost = null;
        _swatch = null;
    }

    private bool SpansRow => Definition is { SpansRow: true };

    /// <summary>Has the reset button stand as the grid says; none where the value has the whole line.</summary>
    internal void TakeResetButton()
    {
        if (SpansRow)
            ResetButton = ResetButtonState.Never;
        else if (Owner != null)
            ResetButton = Owner.ResetButton;
    }

    /// <summary>Puts the shared name width into the layout. Called by the grid whenever the grip moves - one number for
    /// every row, or the columns of an inspector turn into a staircase.</summary>
    internal void ApplyNameWidth()
    {
        if (_layout == null || Owner == null || _layout.ColumnDefinitions.Count < 3) return;

        var columns = _layout.ColumnDefinitions;
        var name = new GridLength(Owner.EffectiveNameWidth);
        if (IsHeading)
        {
            if (columns[0].Width.IsStar) return;
            columns[0].Width = new GridLength(1, GridUnitType.Star);
            columns[1].Width = new GridLength(0);
            columns[2].Width = GridLength.Auto;
        }
        else if (SpansRow)
        {
            if (columns[0].Width.IsAbsolute && columns[0].Width.Value == 0) return;
            columns[0].Width = new GridLength(0);
            columns[1].Width = new GridLength(0);
            columns[2].Width = _valueColumn;
        }
        else
        {
            if (!columns[0].Width.IsStar && Math.Abs(columns[0].Width.Value - name.Value) < 0.5) return;
            columns[0].Width = name;
            columns[1].Width = _gripColumn;
            columns[2].Width = _valueColumn;
        }

        // A column definition changing its width dirties NOTHING by itself, so the path is dirtied by hand - starting
        // at the LAYOUT, not at the row: one valid element on the way stops the pass before it reaches the grid.
        for (IUIComponent node = _layout; node != null; node = node.VisualParent)
        {
            (node as IMeasurableComponent)?.InvalidateMeasure();
            if (ReferenceEquals(node, Owner)) break;
        }
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var size = base.ArrangeOverride(finalSize);

        // The editor is built by the presenter during measure, so it can only be found once a pass has run.
        if (_pendingEditor) HookEditor();

        return size;
    }

    // How wide the name may be in this row with the value keeping the grid's minimum beside the grip and the buttons;
    // the grid gives every row the narrowest, so the columns stay one line. Unbounded before the row is laid out.
    internal double NameRoom()
    {
        if (_layout == null || Owner == null || _layout.ActualWidth <= 0 || IsHeading || SpansRow) return double.MaxValue;

        var columns = _layout.ColumnDefinitions;
        var others = 0.0;
        for (var i = 1; i < columns.Count; i++)
        {
            if (!columns[i].Width.IsStar) others += columns[i].ActualWidth;
        }

        return _layout.ActualWidth - others - Owner.MinValueColumnWidth;
    }

    // One live binding per inspected object. They are logical children so a value binding that reads an ancestor
    // instead of the object - which the author is free to write - resolves against the tree this row stands in.
    private void Bind()
    {
        ReleaseValues();

        // NOTHING TO READ, so the row holds nothing. Rows are reused as the grid rebuilds, and one that simply returned
        // here went on showing the value of whatever it stood for last - a list's name wearing the count of the list
        // before it.
        if (Definition?.Binding == null)
        {
            AskDefault();
            Read();
            return;
        }

        foreach (var target in Targets)
        {
            var bound = new BoundValue();
            AddLogicalChild(bound);
            bound.PointAt(target, Definition.Binding);

            // Objects without this property are skipped, not counted as disagreeing.
            if (!bound.Reads)
            {
                bound.Release();
                RemoveLogicalChild(bound);
                continue;
            }

            bound.Changed += OnBoundValueChanged;
            bound.Slot = _values.Count;
            _values.Add(bound);
        }

        AskDefault();
        Read();
    }

    private void ReleaseValues()
    {
        foreach (var bound in _values)
        {
            bound.Changed -= OnBoundValueChanged;
            bound.Release();
            RemoveLogicalChild(bound);
        }

        _values.Clear();
    }

    // The default the source gives: only where it gives every object one, and all the same. A line that only holds
    // others edits no value to have one.
    private void AskDefault()
    {
        _defaults = Owner?.DefaultValueSource;
        _default = null;
        var isGiven = false;
        if (_defaults != null && Definition is { Binding: not null } definition
                              && (!HasChildren || definition.EditsWhole))
        {
            foreach (var target in Targets)
            {
                if (!_defaults.TryGetDefaultValue(target, definition, out var value)
                    || isGiven && !Same(value, _default))
                {
                    isGiven = false;
                    _default = null;
                    break;
                }

                _default = value;
                isGiven = true;
            }
        }

        HasDefaultFromSource = isGiven;
    }

    // Whom the default was asked of: asked again only of another, not at every refresh.
    private IDefaultValueSource _defaults;
    private object _default;

    private bool HasDefault => HasDefaultFromSource || Definition is { HasDefault: true };

    // The common value, or nothing at all when the objects disagree.
    private void Read()
    {
        if (_values.Count == 0)
        {
            Value = null;
            IsMixed = false;
            IsModified = false;
            Origin = ValuePriority.Default;
            return;
        }

        var first = _values[0].Value;
        _agreeing = 0;
        _edited = 0;

        foreach (var bound in _values)
        {
            // The DEFINITION says what "the same" means: two brushes of one color are two instances, and comparing
            // them here would make the row report a difference nobody can see.
            bound.Agrees = bound.Slot == 0 || Same(bound.Value, first);
            bound.WasEdited = bound.IsEdited;

            if (bound.Agrees)
            {
                _agreeing++;
            }

            if (bound.WasEdited)
            {
                _edited++;
            }
        }

        Settle(first);
    }

    private void ReadOne(BoundValue bound)
    {
        var agrees = Same(bound.Value, _values[0].Value);
        if (agrees != bound.Agrees)
        {
            _agreeing += agrees ? 1 : -1;
            bound.Agrees = agrees;
        }

        var edited = bound.IsEdited;
        if (edited != bound.WasEdited)
        {
            _edited += edited ? 1 : -1;
            bound.WasEdited = edited;
        }

        Settle(_values[0].Value);
    }

    private void Settle(object first)
    {
        Origin = Owner is { ShowValueOrigins: true } && Definition != null ? Definition.ReadOrigin(Targets) : ValuePriority.Default;
        var atDefault = _agreeing < _values.Count && AllAtDefault();
        if (_agreeing < _values.Count && !atDefault)
        {
            Value = null;
            IsMixed = true;

            // Objects that disagree cannot ALL be at the default - at most one of them is, unless each holds it in its own
            // way (each at its own offset or kind), which is let through above. So the row is modified, and
            // resetting it is the one edit that makes them agree again.
            IsModified = !IsReadOnly && (HasDefault || _edited > 0);
            return;
        }

        Value = atDefault ? Default() : first;
        IsMixed = false;

        // Never on a read-only row. Modified means differs from the default when one is given, otherwise a local value
        // on a component - on any of them: a selection where one object was edited and two were not is a selection with
        // something to put back.
        IsModified = !IsReadOnly &&
            (HasDefault ? !Definition.SameAsDefault(first, Default()) : _edited > 0);
    }

    private bool Same(object value, object first) => Definition?.SameValue(value, first) ?? Equals(value, first);

    private bool AllAtDefault()
    {
        if (!HasDefault || Definition is not { } definition)
        {
            return false;
        }

        var fallback = Default();
        if (!definition.IsMetInManyWays(fallback))
        {
            return false;
        }

        foreach (var bound in _values)
        {
            if (!definition.SameAsDefault(bound.Value, fallback))
            {
                return false;
            }
        }

        return true;
    }

    // The default AS THE PROPERTY WOULD HOLD IT. Written in markup it arrives as text - `DefaultValue="80"` is the
    // string "80", not the number - and comparing that with what the object holds would mark every such row as edited
    // the moment it was shown. The same conversion a reset writes, so the two agree about what the value is.
    private object Default()
    {
        if (HasDefaultFromSource)
            return _default;

        return Definition != null && Definition.TryReadDefault(ValueType, out var value)
            ? value
            : Definition?.DefaultValue;
    }

    private void OnBoundValueChanged(object sender, EventArgs e)
    {
        if (_pushing)
        {
            return;
        }

        var value = Value;
        var mixed = IsMixed;
        var modified = IsModified;

        if (sender is BoundValue { Slot: > 0 } bound && bound.Slot < _values.Count &&
            ReferenceEquals(_values[bound.Slot], bound))
        {
            ReadOne(bound);
        }
        else
        {
            Read();
        }

        if (!Equals(value, Value) || mixed != IsMixed || modified != IsModified)
        {
            ApplyContent();
        }
    }

    // What the action button LOOKS like, which is the only thing a person has to go on before pressing it. A line that
    // names a picture gets that picture and its own words; one that names neither keeps the three dots and "More" the
    // theme put there, which is the honest look for "there is more here".
    private void ApplyTip()
    {
        var tip = Definition.ValueAsTip ? Definition.TextOf(Value) : null;

        ToolTip = string.IsNullOrEmpty(tip) ? Definition.Description : tip;
    }

    // What the action is run with: the line's own parameter, or what the row is about.
    private object ActionParameter => Definition.ActionCommandParameter ?? (Targets.Count == 1 ? Targets[0] : Targets);

    private void ApplyAction()
    {
        FollowActionCommand();
        if (_action == null) return;

        var icon = Definition.ActionIcon;

        // Only when changed: this runs on every refresh, and a new icon object would invalidate layout each time.
        if (_actionIcon == icon && _actionTip == Definition.ActionTip && _actionInWords == IsHeading) return;

        _actionIcon = icon;
        _actionTip = Definition.ActionTip;
        _actionInWords = IsHeading;

        if (string.IsNullOrEmpty(_actionTip)) _action.ClearValue(ToolTipService.ToolTipProperty);
        else ToolTipService.SetToolTip(_action, _actionTip);

        // A heading has the room to say it.
        HasActionText = string.IsNullOrEmpty(icon) && IsHeading && !string.IsNullOrEmpty(_actionTip);
        if (string.IsNullOrEmpty(icon))
        {
            _action.Content = HasActionText ? _actionTip : "...";
            return;
        }

        // LIVE against the theme, like every other picture in the application: a theme swap has to reach this one too,
        // and the line names a key precisely so the theme can answer differently.
        var image = new Image
        {
            Width = 11,
            Height = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        new Core.Resources.ObservableResource(icon).Apply(image, nameof(Image.Source));
        _action.Content = image;
    }

    // The button grayed while its command cannot run, as a command's button is - listened to as a button listens.
    private void FollowActionCommand()
    {
        var command = ShowActionButton ? Definition.ActionCommand : null;
        if (!ReferenceEquals(command, _actionCommand))
        {
            _actionCommand = command;
            _actionListener ??= new CommandSourceListener<PropertyRow>(this, static row => row.ShowWhetherActionCanRun());
            _actionListener.Listen(command);
        }

        ShowWhetherActionCanRun();
    }

    private void ShowWhetherActionCanRun()
    {
        if (_action == null)
            return;

        if (_actionCommand == null || _actionCommand.CanExecute(ActionParameter))
            _action.ClearValue(IsEnabledProperty);
        else
            _action.IsEnabled = false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _actionListener?.Attached();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _actionListener?.Detached();
    }

    /// <summary>Also lets go of the values it reads: they are not in the visual tree, and the objects shown, which
    /// outlive the row, would hold it through them.</summary>
    protected override void OnDiscarded()
    {
        base.OnDiscarded();
        ReleaseValues();
    }

    private void Unhook()
    {
        if (_grip != null) _grip.PointerPressed -= OnGripPressed;
        if (_action != null) _action.Click -= OnActionPressed;
        if (_reset != null) _reset.Click -= OnResetPressed;
        UnhookEditor();
    }

    private void ApplyContent()
    {
        if (Definition == null) return;

        if (_nameHost != null)
        {
            _nameHost.Content = SpansRow ? null : Definition.Header;
            _nameHost.ContentTemplate = null;
        }

        ApplyAction();
        ApplySwatch();

        // The tip is the description, or the value for lines that ask for it (long paths); an empty value falls back to
        // the description.
        ApplyTip();

        // The whole line of a COMPOSITE opens it, so the whole line says so. On the ROW, because that is the target:
        // the chevron carried the hand all along and everything beside it did not, which is exactly the part of it
        // nobody thought to press.
        Cursor = HasChildren ? Cursors.Hand : Cursors.Arrow;

        if (_expander is MeasurableUIComponent strip) strip.Margin = new Thickness(Math.Max(0, Indent), 0, 0, 0);
        if (_valueHost == null) return;

        // A composite row has no value of its own; a read-only one shows text. Everything else gets its editor, and
        // keeps it - the editor is the row, not a state of it. An editor with no empty state shows nothing for objects
        // that disagree; an unset value still gets an editor.
        Definition.Meet(ValueType);
        Definition.MeetValue(Value);
        var summarized = HasChildren && !Definition.EditsWhole;
        var shown = !summarized && (Definition.EditorCanShowNothing || !IsMixed);
        var template = !shown
            ? null
            : IsReadOnly ? Definition.ValueFor() : Definition.EditorFor() ?? Definition.ValueFor();
        var rebuilt = !ReferenceEquals(_valueHost.ContentTemplate, template);

        if (rebuilt) UnhookEditor();

        _valueHost.ContentTemplate = template;
        _valueHost.Content = summarized ? (Definition as CompositeDefinition)?.Summary : Shown(Value);

        // A group with nothing to sum up leaves no room for it: on a heading the summary stands at the edge, after the
        // group's button, and an empty one's margins would push the button off the reset buttons' column.
        _valueHost.Visibility = summarized && _valueHost.Content is null or "" ? Visibility.Collapsed : Visibility.Visible;

        if (rebuilt || _editor == null) _pendingEditor = template != null && !IsReadOnly;
        else Fill();
    }

    private void ApplySwatch()
    {
        if (_swatch == null) return;

        var color = (Definition as GroupDefinition)?.Swatch;
        _swatch.Visibility = color == null ? Visibility.Collapsed : Visibility.Visible;
        if (color is { } shown && (_swatch.Background as SolidColorBrush)?.Color != shown)
            _swatch.Background = new SolidColorBrush(shown);
    }

    // An element held by the object is shown by its type's name: given to the presenter it would be taken out of its tree.
    private static object Shown(object value) => value is IUIComponent element ? element.GetType().Name : value;

    private void Fill()
    {
        if (_editor == null || Definition == null) return;

        // Guarded, because filling the editor raises the very signals a user's change raises - and a write started from
        // a refresh would push the value the row has just read back into the model.
        _writing = true;
        try
        {
            Definition.PrepareEditor(_editor, Value);
            MarkMixed();
        }
        finally
        {
            _writing = false;
        }
    }

    // An empty editor says nothing on its own, and "nothing" is not what happened - the objects disagree, and for a
    // number it is not even a state the property can be in. So the editor's own prompt says which it is, and it goes
    // the moment they agree. ONLY then: a row whose objects hold one value shows that value like any other row, its
    // own placeholder while empty.
    internal void MarkMixed()
    {
        var prompt = IsMixed ? Owner?.MixedText : Definition?.Placeholder;

        switch (_editor)
        {
            case NumericUpDown numeric: numeric.Placeholder = prompt; break;
            case TextBoxBase box: box.Placeholder = prompt; break;
            case DropDown drop: drop.Placeholder = prompt; break;
            case DateTimeField dates: dates.Placeholder = prompt; break;
            case DurationField lengths: lengths.Placeholder = prompt; break;
        }
    }

    private static double LineHeightOf(MeasurableUIComponent editor)
    {
        if (editor is not Control control)
        {
            return 0;
        }

        var font = control.ResolveFont(control.FontFamily ?? control.DefaultFontFamily);
        var line = (font.LineAscent + font.LineDescent + font.LineGap) * control.FontSize / font.UnitsPerEm;
        var chrome = control.Padding.Top + control.Padding.Bottom + control.BorderThickness.Top + control.BorderThickness.Bottom;
        return Math.Ceiling(line + chrome);
    }

    private void HookEditor()
    {
        _pendingEditor = false;
        _editor = FindEditor(this);
        if (_editor == null) return;

        // A template with the whole line is as tall as it says: the first of its pictures would be cut to a line.
        var isOfWideTemplate = Definition is { SpansRow: true, EditorTemplate: not null };
        if (!isOfWideTemplate && _editor is not ToggleButton &&
            _editor is not TextBox { AcceptsReturn: true } and not SliderEditor and not CurveLineEditor &&
            _editor is MeasurableUIComponent sized && Owner is { EditorHeight: > 0 })
        {
            sized.Height = Math.Max(Owner.EditorHeight, LineHeightOf(sized));
        }

        Fill();

        // Each kind of editor says "the user changed me" its own way, and these are those the inspector ships.
        if (_editor is TextBox box)
        {
            box.EnterPressed += OnEditorEntered;
            box.LostFocus += OnEditorLostFocus;
        }

        if (_editor is NumericUpDown numeric)
        {
            numeric.ValueChanged += OnEditorValueChanged;
            numeric.InteractionEnded += OnEditorInteractionEnded;
        }

        if (_editor is SliderEditor { Slider: var slider })
        {
            slider.ValueChanged += OnEditorValueChanged;
            slider.InteractionEnded += OnEditorInteractionEnded;
        }

        if (_editor is CurveLineEditor { Curve: var curve })
        {
            curve.ValuesChanged += OnEditorValueChanged;
            curve.InteractionEnded += OnEditorInteractionEnded;
        }

        if (_editor is Selector selector) selector.SelectionChanged += OnEditorSelected;
        if (_editor is ToggleButton toggle) toggle.PropertyChanged += OnTogglePropertyChanged;
        if (_editor is ColorPickerButton swatch) swatch.PropertyChanged += OnSwatchPropertyChanged;
        if (_editor is DateTimeField or DurationField && Definition is DateTimeDefinition or DurationDefinition)
        {
            ((AdamantiumComponent)_editor).PropertyChanged += OnFieldPropertyChanged;
            _editor.LostFocus += OnFieldLeft;
            _editor.AddHandler(Keyboard.KeyDownEvent, new KeyEventHandler(OnFieldKey));
        }
    }

    private void UnhookEditor()
    {
        if (_editor == null) return;

        if (_editor is TextBox box)
        {
            box.EnterPressed -= OnEditorEntered;
            box.LostFocus -= OnEditorLostFocus;
        }

        if (_editor is NumericUpDown numeric)
        {
            numeric.ValueChanged -= OnEditorValueChanged;
            numeric.InteractionEnded -= OnEditorInteractionEnded;
        }

        if (_editor is SliderEditor { Slider: var slider })
        {
            slider.ValueChanged -= OnEditorValueChanged;
            slider.InteractionEnded -= OnEditorInteractionEnded;
        }

        if (_editor is CurveLineEditor { Curve: var curve })
        {
            curve.ValuesChanged -= OnEditorValueChanged;
            curve.InteractionEnded -= OnEditorInteractionEnded;
        }

        // A move cut off with its editor - the row rebuilt - is settled where it stood.
        SettleInteraction();

        if (_editor is Selector selector) selector.SelectionChanged -= OnEditorSelected;
        if (_editor is ToggleButton toggle) toggle.PropertyChanged -= OnTogglePropertyChanged;
        if (_editor is ColorPickerButton swatch) swatch.PropertyChanged -= OnSwatchPropertyChanged;
        if (_editor is DateTimeField or DurationField)
        {
            ((AdamantiumComponent)_editor).PropertyChanged -= OnFieldPropertyChanged;
            _editor.LostFocus -= OnFieldLeft;
            _editor.RemoveHandler(Keyboard.KeyDownEvent, new KeyEventHandler(OnFieldKey));
        }

        _editor = null;
    }

    // The OUTERMOST editor, and by kind before by focusability: a spinner contains a text box, so a hunt for "the first
    // focusable thing" finds the box inside it and the row would then read text out of a control that deals in numbers.
    private static IInputComponent FindEditor(IUIComponent root)
    {
        foreach (var child in root.VisualChildren)
        {
            // The swatch is named here for the same reason the spinner is: it CONTAINS a picker full of fields and
            // sliders, and a hunt for "the first focusable thing" would come back with one of those.
            if (child is NumericUpDown or DropDown or SegmentedControl or ToggleButton or TextBox or ColorPickerButton
                or DateTimeField or DurationField or SliderEditor or CurveLineEditor)
                return (IInputComponent)child;
            if (FindEditor(child) is { } nested) return nested;
        }

        return FirstFocusable(root);
    }

    private static IInputComponent FirstFocusable(IUIComponent root)
    {
        foreach (var child in root.VisualChildren)
        {
            if (child is IInputComponent { Focusable: true } editor) return editor;
            if (FirstFocusable(child) is { } nested) return nested;
        }

        return null;
    }

    private void OnEditorEntered(object sender, KeyEventArgs e) => e.Handled = !Commit();

    private void OnEditorLostFocus(object sender, RoutedEventArgs e) => Commit();

    private void OnEditorValueChanged(object sender, EventArgs e) => Commit();

    private void OnEditorSelected(object sender, EventArgs e) => Commit();

    private void OnTogglePropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property != ToggleButton.IsCheckedProperty) return;

        // Not while the row fills itself: that raises the same signal as a click and would write back to every object.
        if (_writing) return;

        // A click on an indeterminate box lands on FALSE - that is the three-state cycle - while the row's rule for a
        // boolean the objects disagree on is TRUE, because leaving them disagreeing is the one thing nobody clicked
        // for. One rule whichever way the row is flipped.
        if (IsMixed && Owner != null) Owner.ToggleRow(this);
        else Commit();
    }

    private void OnFieldPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if ((e.Property == DateTimeField.ValueProperty || e.Property == DurationField.ValueProperty) && e.NewValue != null)
            Commit();
        else if (e.Property == DateTimePickerBase.IsDropDownOpenProperty && e.NewValue is false
                 && sender is DateTimePickerBase { IsFocused: false })
            CommitEmptied();
    }

    private void OnFieldLeft(object sender, RoutedEventArgs e) => CommitEmptied();

    private void OnFieldKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) CommitEmptied();
    }

    private void CommitEmptied()
    {
        if (_editor is DateTimePickerBase { IsDropDownOpen: true }) return;
        if (_editor is DateTimeField { Value: null } or DurationField { Value: null } && Value != null) Commit();
    }

    // A color is chosen by DRAGGING inside the picker, so this fires all the way through the gesture rather than once
    // at the end. That is wanted: the object being inspected follows the pointer, which is the whole reason a color is
    // picked visually instead of typed.
    private void OnSwatchPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == ColorPickerButton.SelectedColorProperty) Commit();
    }

    /// <summary>Writes the property's default back to every object the row stands for, through the same path as an
    /// edit.</summary>
    public bool ResetToDefault()
    {
        if (Owner == null) return false;

        // What the markup SAYS is untouched, where it says anything - a plain number written back like any other edit.
        // Otherwise the written value is simply dropped, and what the object would hold without it comes back: the
        // theme's brush, the style's size. Writing a type's default over those would not be a reset - it would be one
        // more edit, and the one nobody asked for.
        return HasDefault
            ? Owner.Write(this, Default(), keepUnshown: false)
            : Owner.Reset(this);
    }

    // Drops what was written into every object the row stands for. Held off in the middle, exactly as a push is: each
    // object's clearing raises the signal the row listens to, and answering each one re-reads them all.
    internal bool ResetValues()
    {
        if (_values.Count == 0) return false;

        var dropped = false;
        _pushing = true;
        try
        {
            foreach (var bound in _values)
            {
                dropped |= bound.Reset();
            }
        }
        finally
        {
            _pushing = false;
        }

        if (dropped)
        {
            Read();
            ApplyContent();
        }

        return dropped;
    }

    /// <summary>Runs the definition's action with the row's objects, unless the definition names its own
    /// parameter.</summary>
    public bool RunAction()
    {
        if (Definition?.ActionCommand is not { } command) return false;

        var parameter = ActionParameter;
        if (!command.CanExecute(parameter)) return false;

        // The row acted on: a file the application picks its own way, told to the line as written, goes to this item.
        Owner?.NoteActing(this);
        command.Execute(parameter);
        return true;
    }

    private void OnActionPressed(object sender, RoutedEventArgs e)
    {
        if (RunAction()) e.Handled = true;
    }

    private void OnResetPressed(object sender, RoutedEventArgs e)
    {
        if (ResetToDefault()) e.Handled = true;
    }

    private void OnRowPressed(object sender, PointerPressedEventArgs e)
    {
        if (!HasChildren || e.ChangedButton != MouseButtons.Left || Owner == null || OnAButton(e.OriginalSource as IUIComponent))
        {
            return;
        }

        Owner.ToggleComposite(this);
        e.Handled = true;
    }

    private bool OnAButton(IUIComponent from)
    {
        while (from != null && !ReferenceEquals(from, this))
        {
            if (from is Primitives.ButtonBase) return true;

            from = from.VisualParent;
        }

        return false;
    }

    private void OnGripPressed(object sender, PointerPressedEventArgs e)
    {
        if (Owner == null || e.ChangedButton != MouseButtons.Left)
        {
            return;
        }

        _draggingGrip = true;
        _gripFrom = e.GetPosition(this).X;
        _widthFrom = Owner.NameColumnWidth;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_draggingGrip || Owner == null)
        {
            return;
        }

        Owner.NameColumnWidth = _widthFrom + (e.GetPosition(this).X - _gripFrom);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.ChangedButton != MouseButtons.Left || !_draggingGrip)
        {
            return;
        }

        _draggingGrip = false;
        e.Pointer.Capture(null);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PropertyRowAutomationPeer(this);
}
