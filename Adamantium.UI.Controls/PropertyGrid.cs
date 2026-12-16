using System.Collections;
using System.Collections.Specialized;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>What was written, and to what. A null <see cref="Property"/> means every property of that object.</summary>
public class PropertyValuesChangedEventArgs : EventArgs
{
    public PropertyValuesChangedEventArgs(object target = null, PropertyDefinition property = null,
        IReadOnlyList<object> targets = null)
    {
        Target = target;
        Property = property;
        Targets = targets ?? (target == null ? Array.Empty<object>() : new[] { target });
    }

    public object Target { get; }

    public PropertyDefinition Property { get; }

    /// <summary>EVERY object the write goes to. One line of an inspector can be pointed at a whole selection, and
    /// something recording the change - undo - has to know about all of them, not only the first.</summary>
    public IReadOnlyList<object> Targets { get; }

    /// <summary>Whether <see cref="Value"/> is known: a value written through the line's binding, once written. Not for
    /// a value taken back, nor for one written into the parts of the object the property holds.</summary>
    public bool HasValue { get; private set; }

    /// <summary>The value written to every target. Reading the targets back says the same only once they have taken it:
    /// a target living on another thread (<see cref="Binding.WorkOnSourceThread"/>) takes it there, later.</summary>
    public object Value { get; private set; }

    /// <summary>The object each target's write sets a property of, in the order of <see cref="Targets"/>: the target
    /// itself, or the object its line's path leads to - <c>Body.Mass</c> writes the body. Null for a target the line
    /// writes nothing on.</summary>
    public IReadOnlyList<object> WrittenObjects =>
        _writtenObjects ??= RowStillHere() ? Row.WrittenObjects() : Array.Empty<object>();

    /// <summary>The property of the <see cref="WrittenObjects"/> the write sets: <c>Mass</c> for <c>Body.Mass</c>, the
    /// struct's own for a path into one - <c>Size</c> for <c>Box.Size.X</c>.</summary>
    public string WrittenProperty => _writtenProperty ??= RowStillHere() ? Row.WrittenProperty : null;

    // The row written, which says both when asked: paths are walked only for whoever reads them.
    internal PropertyRow Row { get; init; }

    /// <summary>The line the edited row showed: <see cref="Property"/> itself, or the item's own copy of it in a list -
    /// what to read words off that are the item's, such as a header bound to it. <see cref="Property"/> is what to
    /// write back through.</summary>
    public PropertyDefinition Line { get; init; }

    // The row still stands for this line: one reused for another since has nothing to say about it.
    private bool RowStillHere() =>
        Row != null && ReferenceEquals(Row.Definition, Line ?? Property) && ReferenceEquals(Row.Targets, Targets);

    private IReadOnlyList<object> _writtenObjects;
    private string _writtenProperty;

    /// <summary>Whether the value is still being moved - a spinner held, dragged or turned - and another write of the
    /// same line follows; <see cref="PropertyGrid.ValueCommitted"/> says when it is settled. What is costly to keep - a
    /// file written - waits for that.</summary>
    public bool IsInteractive { get; internal set; }

    /// <summary>What the editor gave to be written, told already before the write (<see cref="PropertyGrid.ValueChanging"/>)
    /// - so whatever the value names can be readied before the targets take it: a file it names made first. What is
    /// written may still differ, converted on its way (<see cref="Value"/>); null for a value taken back.</summary>
    public object ValueToWrite { get; internal set; }

    internal void Wrote(object value)
    {
        Value = value;
        HasValue = true;
    }
}

/// <summary>An inspector: names and values split by a draggable grip, in folding sections. Declared as
/// <see cref="PropertyDefinition"/>s, drawn as <see cref="PropertyRow"/>s; one definition serves every selected object.</summary>
public class PropertyGrid : Control
{
    public static readonly AdamantiumProperty SelectedObjectProperty = AdamantiumProperty.Register(
        nameof(SelectedObject), typeof(object), typeof(PropertyGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnSelectedObjectChanged));

    /// <summary>The objects being inspected together. An editor almost always has several things selected, and one
    /// definition then stands for the same property on all of them: it shows their common value, says so when they
    /// differ, and writes to every one of them.</summary>
    public static readonly AdamantiumProperty SelectedObjectsProperty = AdamantiumProperty.Register(
        nameof(SelectedObjects), typeof(IEnumerable), typeof(PropertyGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnSelectedObjectChanged));

    /// <summary>Width of the NAME half. One number for the whole inspector - a per-section width would let the columns
    /// of two sections drift apart, and the thing stops reading as a table.</summary>
    public static readonly AdamantiumProperty NameColumnWidthProperty = AdamantiumProperty.Register(
        nameof(NameColumnWidth), typeof(Double), typeof(PropertyGrid),
        new PropertyMetadata(140.0, PropertyMetadataOptions.AffectsMeasure, OnNameColumnWidthChanged));

    public static readonly AdamantiumProperty MinNameColumnWidthProperty = AdamantiumProperty.Register(
        nameof(MinNameColumnWidth), typeof(Double), typeof(PropertyGrid), new PropertyMetadata(60.0));

    public static readonly AdamantiumProperty MinValueColumnWidthProperty = AdamantiumProperty.Register(
        nameof(MinValueColumnWidth), typeof(Double), typeof(PropertyGrid), new PropertyMetadata(60.0));

    public static readonly AdamantiumProperty IndentProperty = AdamantiumProperty.Register(nameof(Indent),
        typeof(Double), typeof(PropertyGrid), new PropertyMetadata(14.0, PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How tall every editor in the inspector stands, check boxes aside: taller only where the editor's font
    /// needs more for a line.</summary>
    public static readonly AdamantiumProperty EditorHeightProperty = AdamantiumProperty.Register(nameof(EditorHeight),
        typeof(Double), typeof(PropertyGrid), new PropertyMetadata(20.0, PropertyMetadataOptions.AffectsMeasure));

    /// <summary>What an editor says while the selected objects hold more than one value between them, shown as the
    /// prompt of an empty editor. Only then: a row they all agree on shows that value like any other row.
    /// <para>One phrase rather than the values themselves - a hundred objects selected is the ordinary case, and
    /// listing what each holds would fill the row with a line nobody can read. The theme says it in the application's
    /// language.</para></summary>
    public static readonly AdamantiumProperty MixedTextProperty = AdamantiumProperty.Register(nameof(MixedText),
        typeof(String), typeof(PropertyGrid), new PropertyMetadata(null, OnMixedTextChanged));

    public static readonly AdamantiumProperty NoneTextProperty = AdamantiumProperty.Register(nameof(NoneText),
        typeof(String), typeof(PropertyGrid), new PropertyMetadata("None"));

    public static readonly AdamantiumProperty RemoveTextProperty = AdamantiumProperty.Register(nameof(RemoveText),
        typeof(String), typeof(PropertyGrid), new PropertyMetadata("Remove"));

    /// <summary>Whether every line only shows its value, as a line whose property is read-only does: nothing is written,
    /// reset or toggled from the grid.</summary>
    public static readonly AdamantiumProperty IsReadOnlyProperty = AdamantiumProperty.Register(nameof(IsReadOnly),
        typeof(bool), typeof(PropertyGrid),
        new PropertyMetadata(false, static (grid, _) => ((PropertyGrid)grid).Rebuild()));

    /// <summary>When lines show their reset button; Always by default (dimmed when nothing to reset), so lines do not
    /// change shape.</summary>
    public static readonly AdamantiumProperty ResetButtonProperty = AdamantiumProperty.Register(nameof(ResetButton),
        typeof(ResetButtonState), typeof(PropertyGrid),
        new PropertyMetadata(ResetButtonState.Always, OnResetButtonChanged));

    /// <summary>The sections or the objects to inspect. When <see cref="Sections"/> holds sections with a
    /// <see cref="PropertySection.DataType"/>, each of them is pointed at the items of its type - several edited together
    /// - and shown in its own
    /// place, beside the sections written for no type; the items no section is written for are shown only with
    /// <see cref="AutoGenerateSections"/>, and sections in the source are not shown at all. Otherwise this
    /// replaces <see cref="Sections"/>: an item that is not a section is an object to inspect, and the grid builds its
    /// own section for it. Changed on another thread - a game world's - the grid follows on its own.</summary>
    public static readonly AdamantiumProperty SectionsSourceProperty = AdamantiumProperty.Register(
        nameof(SectionsSource), typeof(IEnumerable), typeof(PropertyGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnSectionsSourceChanged));

    /// <summary>Builds the sections from the type of the selected objects instead of <see cref="Sections"/>. Each grid
    /// builds its own, so two views of one view-model never fight over the same sections.</summary>
    public static readonly AdamantiumProperty AutoGenerateSectionsProperty = AdamantiumProperty.Register(
        nameof(AutoGenerateSections), typeof(Boolean), typeof(PropertyGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnSelectedObjectChanged));

    /// <summary>With <see cref="SectionsSource"/> and sections written for a <see cref="PropertySection.DataType"/>: the
    /// items of the source of this type that no section is written for get a section built from their own type, one an
    /// item - the components of a game's code, say, whose types no markup knows. Other such items stay unshown, as
    /// without <see cref="AutoGenerateSections"/>.</summary>
    public static readonly AdamantiumProperty AutoGenerateSectionsForProperty = AdamantiumProperty.Register(
        nameof(AutoGenerateSectionsFor), typeof(Type), typeof(PropertyGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnSelectedObjectChanged));

    /// <summary>As <see cref="AutoGenerateSectionsFor"/>, for the items whose own type is marked with this attribute -
    /// the components an application's library marks as its users' to add, say, of no one base type.</summary>
    public static readonly AdamantiumProperty AutoGenerateSectionsForMarkedProperty = AdamantiumProperty.Register(
        nameof(AutoGenerateSectionsForMarked), typeof(Type), typeof(PropertyGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnSelectedObjectChanged));

    /// <summary>What builds the sections the grid builds itself; unset, one reading each object's public properties
    /// (<see cref="PropertyDefinitionBuilder"/>) - an element's registered ones by <see cref="ElementPropertiesBuilder"/>.
    /// </summary>
    public static readonly AdamantiumProperty DefinitionBuilderProperty = AdamantiumProperty.Register(
        nameof(DefinitionBuilder), typeof(PropertyDefinitionBuilder), typeof(PropertyGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnDefinitionBuilderChanged));

    /// <summary>A style given to every section the grid builds itself - from <see cref="AutoGenerateSections"/>,
    /// <see cref="AutoGenerateSectionsFor"/> or <see cref="AutoGenerateSectionsForMarked"/> - as an items control gives
    /// its containers theirs: no markup writes those
    /// sections, so this is where their accent or menu is said.</summary>
    public static readonly AdamantiumProperty GeneratedSectionStyleProperty = AdamantiumProperty.Register(
        nameof(GeneratedSectionStyle), typeof(Style), typeof(PropertyGrid),
        new PropertyMetadata(null, OnGeneratedSectionStyleChanged));

    /// <summary>With <see cref="SectionsSource"/>: picks, for an item no written section claims, a template whose root is
    /// a <see cref="PropertySection"/>, and the item gets a section of its own made from it - one an item, where a
    /// section written for a <see cref="PropertySection.DataType"/> serves all of them together. For things that are
    /// never edited together: each of a game's components the code does not load, say. As with any data template, the
    /// item is the section's DataContext as well as its <see cref="PropertySection.Target"/>.</summary>
    public static readonly AdamantiumProperty SectionTemplateSelectorProperty = AdamantiumProperty.Register(
        nameof(SectionTemplateSelector), typeof(DataTemplateSelector), typeof(PropertyGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnSectionTemplateSelectorChanged));

    /// <summary>Gives every section shown its header's <see cref="PropertySection.Icon"/> by the object it shows -
    /// written and made sections alike - where the section names none itself; a section with no object gets none. Taken
    /// back once it gives none, or is cleared. None by default.</summary>
    public static readonly AdamantiumProperty SectionIconsProperty = AdamantiumProperty.Register(
        nameof(SectionIcons), typeof(IPropertySectionIcons), typeof(PropertyGrid),
        new PropertyMetadata(null, (d, _) => ((PropertyGrid)d).Rebuild()));

    /// <summary>How a section draws an icon <see cref="SectionIcons"/> gives it - the application's own things, which the
    /// theme cannot know; a section's own icon is drawn by the theme's. The sections stand in the grid's template, where
    /// the application's styles do not reach. None by default: the theme's draws them all.</summary>
    public static readonly AdamantiumProperty SectionIconTemplateSelectorProperty = AdamantiumProperty.Register(
        nameof(SectionIconTemplateSelector), typeof(DataTemplateSelector), typeof(PropertyGrid),
        new PropertyMetadata(null, (d, _) => ((PropertyGrid)d).Rebuild()));

    /// <summary>Shows only properties whose name contains this, ignoring case; a matching section keeps all its lines.
    /// Folded parts holding matches open while searching.</summary>
    public static readonly AdamantiumProperty SearchTextProperty = AdamantiumProperty.Register(nameof(SearchText),
        typeof(String), typeof(PropertyGrid), new PropertyMetadata(null, OnSearchTextChanged));

    /// <summary>Whether the inspector carries its search field. An inspector of five rows does not need one.
    /// <para>Taking the field away drops whatever was being searched for: an inspector left narrowed down with nothing
    /// on it to widen it again is a trap, and looks like an inspector that has lost most of its properties.</para>
    /// </summary>
    public static readonly AdamantiumProperty ShowSearchProperty = AdamantiumProperty.Register(nameof(ShowSearch),
        typeof(Boolean), typeof(PropertyGrid),
        new PropertyMetadata(true, PropertyMetadataOptions.AffectsMeasure, OnShowSearchChanged));

    /// <summary>Whether each row of an inspected element tells where its value comes from - a binding, a style, the
    /// element itself (<see cref="ValueOrigin"/>) - beside the value.</summary>
    public static readonly AdamantiumProperty ShowValueOriginsProperty = AdamantiumProperty.Register(
        nameof(ShowValueOrigins), typeof(Boolean), typeof(PropertyGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnRowsFilterChanged));

    /// <summary>Whether the rows of an inspected element's properties nothing gave a value - at their default - are
    /// left out, the ones set shown.</summary>
    public static readonly AdamantiumProperty HideDefaultValuesProperty = AdamantiumProperty.Register(
        nameof(HideDefaultValues), typeof(Boolean), typeof(PropertyGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnRowsFilterChanged));

    /// <summary>Executed after each value written or taken back, with the change as its parameter: what
    /// <see cref="ValueChanged"/> says, for a view model bound from markup.</summary>
    public static readonly AdamantiumProperty ValueChangedCommandProperty = AdamantiumProperty.Register(
        nameof(ValueChangedCommand), typeof(ICommand), typeof(PropertyGrid), new PropertyMetadata(null));

    /// <summary>Executed once a written value is settled, with the change as its parameter: what
    /// <see cref="ValueCommitted"/> says, for a view model bound from markup.</summary>
    public static readonly AdamantiumProperty ValueCommittedCommandProperty = AdamantiumProperty.Register(
        nameof(ValueCommittedCommand), typeof(ICommand), typeof(PropertyGrid), new PropertyMetadata(null));

    /// <summary>Executed BEFORE each value is written or taken back, with the change as its parameter: what
    /// <see cref="ValueChanging"/> says, for a view model bound from markup - the moment the value about to be replaced
    /// can still be read, as an undo needs it.</summary>
    public static readonly AdamantiumProperty ValueChangingCommandProperty = AdamantiumProperty.Register(
        nameof(ValueChangingCommand), typeof(ICommand), typeof(PropertyGrid), new PropertyMetadata(null));

    private readonly List<PropertyRow> _rows = new();
    private readonly List<PropertySection> _openedBySearch = new();
    private readonly Dictionary<PropertySection, BindingExpressionBase> _foldingHeldBySearch = new();
    private HashSet<PropertyDefinition> _watched = new(ReferenceEqualityComparer.Instance);
    private HashSet<PropertyDefinition> _watching = new(ReferenceEqualityComparer.Instance);
    private readonly List<INotifyCollectionChanged> _followed = new();

    // The lists among the lines, and those a pass showed: one not shown lets go of its items' lines.
    // A list in a section no longer shown - another object selected - lets go of them too.
    private HashSet<ItemsProperty> _lists = new(ReferenceEqualityComparer.Instance);
    private HashSet<ItemsProperty> _lastLists = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ItemsProperty> _listsShown = new(ReferenceEqualityComparer.Instance);
    private readonly List<PropertyDefinition> _letGo = new();

    // What a build ran one more pass for, for what its own reading of the lines brought.
    private readonly HashSet<ReadingAnswer> _answeredReading = new();

    // A list's own lines: not shown - each item's copies are - so what they change is not built for; a file picked for
    // one of them is.
    private readonly HashSet<PropertyDefinition> _listLines = new(ReferenceEqualityComparer.Instance);
    private PropertyDefinition _acting;

    // The row of each item's line built this pass.
    private readonly Dictionary<PropertyDefinition, PropertyRow> _rowOfItemLine = new(ReferenceEqualityComparer.Instance);

    // Items' lines changed outside a build: the rows are built again by the next measure, once for however many changed.
    private bool _rowsStale;
    // The sections made for each item of the source: a builder may give one item several - an element, one per type.
    private readonly Dictionary<object, IReadOnlyList<PropertySection>> _built = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PropertySection> _templated = new(ReferenceEqualityComparer.Instance);
    private readonly List<PropertySection> _dropped = [];
    private readonly List<object> _sourceItems = [];
    private readonly HashSet<object> _claimed = new(ReferenceEqualityComparer.Instance);
    private readonly CrossThreadChanges<NotifyCollectionChangedEventArgs> _sourceChanges;

    /// <summary>How many times the whole panel has been torn down and put back - most of what an inspector costs, and
    /// nothing else said it was happening, so a click that rebuilt the panel looked exactly like a click that did
    /// nothing.</summary>
    public static long Rebuilds;
    private bool _rebuilding;
    private bool _rebuildAgain;
    private Panel _host;
    private TextBox _search;
    private PropertyRow _selected;
    private PropertyDefinitionBuilder _builder;
    private IReadOnlyList<PropertySection> _generated = [];
    private Type _generatedFor;

    static PropertyGrid()
    {
        FocusableProperty.OverrideMetadata(typeof(PropertyGrid), new PropertyMetadata(true));
    }

    public PropertyGrid()
    {
        Sections.CollectionChanged += OnSectionsChanged;
        _sourceChanges = new CrossThreadChanges<NotifyCollectionChangedEventArgs>(_ => Rebuild())
        {
            DispatcherOf = () => Dispatcher
        };
    }

    /// <summary>The sections, in display order. [Content], so an inspector is written as the list of sections it is.</summary>
    [Content]
    public PropertySections Sections { get; } = new();

    public IEnumerable SectionsSource
    {
        get => GetValue<IEnumerable>(SectionsSourceProperty);
        set => SetValue(SectionsSourceProperty, value);
    }

    public Boolean AutoGenerateSections
    {
        get => GetValue<Boolean>(AutoGenerateSectionsProperty);
        set => SetValue(AutoGenerateSectionsProperty, value);
    }

    public Type AutoGenerateSectionsFor
    {
        get => GetValue<Type>(AutoGenerateSectionsForProperty);
        set => SetValue(AutoGenerateSectionsForProperty, value);
    }

    public Type AutoGenerateSectionsForMarked
    {
        get => GetValue<Type>(AutoGenerateSectionsForMarkedProperty);
        set => SetValue(AutoGenerateSectionsForMarkedProperty, value);
    }

    public PropertyDefinitionBuilder DefinitionBuilder
    {
        get => GetValue<PropertyDefinitionBuilder>(DefinitionBuilderProperty);
        set => SetValue(DefinitionBuilderProperty, value);
    }

    public Style GeneratedSectionStyle
    {
        get => GetValue<Style>(GeneratedSectionStyleProperty);
        set => SetValue(GeneratedSectionStyleProperty, value);
    }

    public DataTemplateSelector SectionTemplateSelector
    {
        get => GetValue<DataTemplateSelector>(SectionTemplateSelectorProperty);
        set => SetValue(SectionTemplateSelectorProperty, value);
    }

    public IPropertySectionIcons SectionIcons
    {
        get => GetValue<IPropertySectionIcons>(SectionIconsProperty);
        set => SetValue(SectionIconsProperty, value);
    }

    public DataTemplateSelector SectionIconTemplateSelector
    {
        get => GetValue<DataTemplateSelector>(SectionIconTemplateSelectorProperty);
        set => SetValue(SectionIconTemplateSelectorProperty, value);
    }

    /// <summary>The object being inspected. A section may name its own <see cref="PropertySection.Target"/>; the rest
    /// read this one.</summary>
    public object SelectedObject
    {
        get => GetValue(SelectedObjectProperty);
        set => SetValue(SelectedObjectProperty, value);
    }

    public IEnumerable SelectedObjects
    {
        get => GetValue<IEnumerable>(SelectedObjectsProperty);
        set => SetValue(SelectedObjectsProperty, value);
    }

    /// <summary>Everything a row stands for right now: the several, or the one, or nothing.</summary>
    public IReadOnlyList<object> Targets
    {
        get
        {
            if (SelectedObjects == null)
                return SelectedObject == null ? Array.Empty<object>() : new[] { SelectedObject };

            var many = new List<object>();
            foreach (var item in SelectedObjects)
            {
                if (item != null) many.Add(item);
            }

            return many;
        }
    }

    public Double NameColumnWidth
    {
        get => GetValue<Double>(NameColumnWidthProperty);
        set => SetValue(NameColumnWidthProperty, value);
    }

    public Double MinNameColumnWidth
    {
        get => GetValue<Double>(MinNameColumnWidthProperty);
        set => SetValue(MinNameColumnWidthProperty, value);
    }

    public Double MinValueColumnWidth
    {
        get => GetValue<Double>(MinValueColumnWidthProperty);
        set => SetValue(MinValueColumnWidthProperty, value);
    }

    /// <summary>Pixels of indent per level of nesting, applied to the NAME half only.</summary>
    public Double Indent
    {
        get => GetValue<Double>(IndentProperty);
        set => SetValue(IndentProperty, value);
    }

    public Double EditorHeight
    {
        get => GetValue<Double>(EditorHeightProperty);
        set => SetValue(EditorHeightProperty, value);
    }

    public String MixedText
    {
        get => GetValue<String>(MixedTextProperty);
        set => SetValue(MixedTextProperty, value);
    }

    /// <summary>What an object line's list of kinds calls holding nothing; the theme gives it in the user's language.</summary>
    public String NoneText
    {
        get => GetValue<String>(NoneTextProperty);
        set => SetValue(NoneTextProperty, value);
    }

    /// <summary>What a list item's choices call taking it out of its list.</summary>
    public String RemoveText
    {
        get => GetValue<String>(RemoveTextProperty);
        set => SetValue(RemoveTextProperty, value);
    }

    public ResetButtonState ResetButton
    {
        get => GetValue<ResetButtonState>(ResetButtonProperty);
        set => SetValue(ResetButtonProperty, value);
    }

    public bool IsReadOnly
    {
        get => GetValue<bool>(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public String SearchText
    {
        get => GetValue<String>(SearchTextProperty);
        set => SetValue(SearchTextProperty, value);
    }

    public ICommand ValueChangedCommand
    {
        get => GetValue<ICommand>(ValueChangedCommandProperty);
        set => SetValue(ValueChangedCommandProperty, value);
    }

    public ICommand ValueCommittedCommand
    {
        get => GetValue<ICommand>(ValueCommittedCommandProperty);
        set => SetValue(ValueCommittedCommandProperty, value);
    }

    public ICommand ValueChangingCommand
    {
        get => GetValue<ICommand>(ValueChangingCommandProperty);
        set => SetValue(ValueChangingCommandProperty, value);
    }

    public Boolean ShowSearch
    {
        get => GetValue<Boolean>(ShowSearchProperty);
        set => SetValue(ShowSearchProperty, value);
    }

    public Boolean ShowValueOrigins
    {
        get => GetValue<Boolean>(ShowValueOriginsProperty);
        set => SetValue(ShowValueOriginsProperty, value);
    }

    public Boolean HideDefaultValues
    {
        get => GetValue<Boolean>(HideDefaultValuesProperty);
        set => SetValue(HideDefaultValuesProperty, value);
    }

    /// <summary>Drops the search and shows every property again. What Escape does, wherever the focus is in the
    /// inspector.</summary>
    public void ClearSearch()
    {
        if (String.IsNullOrEmpty(SearchText)) return;

        SearchText = null;
        _search?.Focus();
    }


    /// <summary>The row the pointer or the keyboard is on.</summary>
    public PropertyRow SelectedRow => _selected;

    /// <summary>Raised after a value has been written.</summary>
    public event EventHandler<PropertyValuesChangedEventArgs> ValueChanged;

    /// <summary>Raised once a written value is settled: right after a write that is not
    /// <see cref="PropertyValuesChangedEventArgs.IsInteractive"/>, and once when a spinner held, dragged or turned is let
    /// go - with no value then, the line's last write being the value.</summary>
    public event EventHandler<PropertyValuesChangedEventArgs> ValueCommitted;

    /// <summary>Raised BEFORE a value is written - the one moment at which what is about to be replaced can still be
    /// read. Not cancellable: it exists so a change can be REMEMBERED, not refused.</summary>
    public event EventHandler<PropertyValuesChangedEventArgs> ValueChanging;

    /// <summary>Rebuilds every section's rows - after the sections change, the object changes, or a composite folds.</summary>
    public void Rebuild()
    {
        Rebuilds++;

        // One pass at a time: a nested rebuild would add sections twice, and a duplicate child loops the paint order.
        // A request from inside reruns afterwards.
        if (_rebuilding)
        {
            _rebuildAgain = true;
            return;
        }

        // This build reads every line as it is now: one asked of the next measure is not needed.
        _rowsStale = false;
        RunPass(RebuildCore);
    }

    // One pass over the rows at a time: what the lines ask of it meanwhile - built again - is done once it ends.
    private void RunPass(Action pass)
    {
        _rebuilding = true;
        _answeredReading.Clear();
        try
        {
            _rebuildAgain = false;
            pass();
            while (_rebuildAgain)
            {
                _rebuildAgain = false;
                RebuildCore();
            }
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private void RebuildCore()
    {
        // BEFORE the guard, and over every definition rather than over the rows: a line that is hidden has no row, so a
        // row could never hear the change that brings it back. This is what makes IsVisible mean anything after the
        // first pass - an inspector whose lines come and go with what is selected asks for exactly that.
        Watch();
        UnfollowItems();

        if (_host == null)
        {
            ForgetListsNotShown();
            return;
        }

        _host.Children.Clear();
        _rows.Clear();
        _rowOfItemLine.Clear();

        var wanted = SearchText?.Trim();
        var searching = !String.IsNullOrEmpty(wanted);

        // The sections the search forced open are opened again from scratch every pass, so whatever is still in the
        // list is a section the user had folded himself before this search started - give it back.
        if (!searching) ReleaseOpened();

        var displayed = DisplayedSections().ToList();
        foreach (var section in displayed)
        {
            // A section named for what is being looked for keeps all of its properties: asking for "Transform" means
            // the whole of it, not the one row that happens to repeat the word.
            var whole = searching && Carries(section.Header as String, wanted);

            // Reuse the panel and rows where the shape is unchanged; a row is re-aimed at new targets and keeps its
            // template, the expensive part.
            var rows = section.Content as StackPanel;
            if (rows == null)
            {
                rows = new StackPanel { Orientation = Orientation.Vertical };
                section.Content = rows;
            }

            // A section may inspect something of its own - all the source's objects of its type; the rest follow the
            // selection - all of it.
            var targets = section.Target == null ? Targets
                : section.Targets is { Count: > 1 } several ? several
                : new[] { section.Target };
            var at = 0;
            GiveIcon(section, targets.Count > 0 ? targets[0] : null);

            foreach (var definition in section.Properties)
            {
                AddRow(rows, definition, targets, 0, whole ? null : wanted, ref at);
            }

            // Whatever the last pass left beyond what this one wanted. Taken off the END, so the rows that stayed keep
            // their places and their templates.
            while (rows.Children.Count > at)
            {
                var leaving = rows.Children[^1];
                rows.Children.RemoveAt(rows.Children.Count - 1);
                DiscardedVisuals.PublishSubtree(leaving);
            }

            // A section with nothing in it is not an empty section, it is one the search has no answer from - and a
            // column of empty headers reads as a result.
            if ((searching || HideDefaultValues) && rows.Children.Count == 0) continue;

            _host.Children.Add(section);

            // SetCurrentValue, not the setter: folding state is two-way bindable, and a Local value written from here
            // would outrank the binding and leave the section deaf to its own view-model ever after. A bound one rests
            // while the search holds the section open, so the object it is bound to keeps its own folding, and reads
            // it again - from whatever the section shows by then - when the search ends.
            if (searching && !section.IsExpanded)
            {
                _openedBySearch.Add(section);
                if (BindingEngine.GetBindingExpression(section, Expander.IsExpandedProperty) is { } folding)
                {
                    folding.CloseConnection();
                    _foldingHeldBySearch[section] = folding;
                }

                section.SetCurrentValue(Expander.IsExpandedProperty, true);
            }
        }

        // A section written for a type with no object, not shown, lets go of its rows: they went on reading the last one.
        foreach (var section in Sections)
        {
            if (section.DataType == null || section.Target != null || displayed.Contains(section)
                || section.Content is not StackPanel idle) continue;

            while (idle.Children.Count > 0)
            {
                var leaving = idle.Children[^1];
                idle.Children.RemoveAt(idle.Children.Count - 1);
                DiscardedVisuals.PublishSubtree(leaving);
            }
        }

        // Refresh every line's bindings now that the sections are in the tree: definitions from resources could not
        // resolve {Ancestor} earlier.
        foreach (var row in _rows)
        {
            if (row.Definition is { } line && BindingEngine.HasBindings(line)) BindingEngine.RefreshBindings(line);
        }

        ForgetListsNotShown();
        DiscardDropped();
    }

    // A list folded, out of the search or no longer selected lets go of its items' lines: they hold the items. Lines
    // let go of during the pass - an item gone - are no longer heard either.
    private void ForgetListsNotShown()
    {
        foreach (var list in _lists)
        {
            if (!_listsShown.Contains(list)) list.ForgetItems();
        }

        _listsShown.Clear();

        foreach (var definition in _watched)
        {
            if (definition.IsReleased) _letGo.Add(definition);
        }

        foreach (var definition in _letGo)
        {
            Follow((nameof(_watched), definition), null);
            _watched.Remove(definition);
        }

        _letGo.Clear();
    }

    /// <summary>Also discards the sections it built that are out of the tree, such as those a search leaves out: the
    /// discard of its tree does not reach them.</summary>
    protected override void OnDiscarded()
    {
        base.OnDiscarded();

        // Its lists' items' lines go with it, and the items they hold.
        _acting = null;
        foreach (var list in _lists) list.ForgetItems();
        foreach (var list in _lastLists) list.ForgetItems();
        _lists.Clear();
        _lastLists.Clear();

        _dropped.AddRange(_built.Values.SelectMany(sections => sections));
        _dropped.AddRange(_generated);
        _built.Clear();
        _generated = [];
        DiscardDropped();
    }

    private void DiscardDropped()
    {
        foreach (var section in _dropped)
        {
            _openedBySearch.Remove(section);
            _foldingHeldBySearch.Remove(section);
            _templated.Remove(section);
            if (section.VisualParent == null)
            {
                DiscardedVisuals.PublishSubtree(section);
            }
        }

        _dropped.Clear();
    }

    private void ReleaseOpened()
    {
        foreach (var section in _openedBySearch)
        {
            if (_foldingHeldBySearch.Remove(section, out var folding)) folding.EstablishConnection();
            else section.SetCurrentValue(Expander.IsExpandedProperty, false);
        }

        _openedBySearch.Clear();
    }

    private static bool Carries(String text, String wanted) =>
        text != null && text.Contains(wanted, StringComparison.CurrentCultureIgnoreCase);

    // Whether this definition, or anything under it, answers the search. A composite whose CHILD matches has to stand:
    // hiding the parent would hide the answer.
    private static bool Answers(PropertyDefinition definition, String wanted)
    {
        if (Carries(definition.Header as String, wanted)) return true;
        if (definition is not CompositeProperty composite) return false;

        foreach (var child in composite.Children)
        {
            if (Answers(child, wanted)) return true;
        }

        return false;
    }

    /// <summary>What a definition holds on ONE object, read through its binding. For a question asked once - a test, a
    /// report; a row on screen keeps its bindings live instead.</summary>
    public object ValueOf(object target, PropertyDefinition definition) => definition?.ReadValue(target);

    /// <summary>What a BINDING answers on one object, asked once. The same question
    /// <see cref="ValueOf(object, PropertyDefinition)"/> asks, for a
    /// caller holding a binding that belongs to no line of its own - an items list naming each of its items.</summary>
    public object Read(object target, BindingBase binding) => BoundValue.ReadOnce(target, binding);

    /// <summary>Writes one value to ONE object through a definition's binding - the mirror of
    /// <see cref="ValueOf(object, PropertyDefinition)"/>; <see cref="PropertyDefinition.WriteValue(object, object)"/>
    /// does it with no grid at hand.</summary>
    public bool WriteTo(object target, PropertyDefinition definition, object value) =>
        definition != null && definition.WriteValue(target, value);

    /// <summary>What a definition holds across SEVERAL objects: their common value, or nothing at all when they differ -
    /// which <paramref name="mixed"/> is what says. A blank cell with no explanation would read as "empty", and the user
    /// would overwrite four objects thinking he was filling one in.</summary>
    public object ValueOf(IReadOnlyList<object> targets, PropertyDefinition definition, out bool mixed)
    {
        mixed = false;
        if (targets == null || targets.Count == 0 || definition == null) return null;

        var first = ValueOf(targets[0], definition);
        for (var i = 1; i < targets.Count; i++)
        {
            if (Equals(ValueOf(targets[i], definition), first)) continue;

            mixed = true;
            return null;
        }

        return first;
    }

    /// <summary>Writes what a row's editor produced to every object the row stands for. Called by the row when its
    /// editor says the user changed something - there is no edit MODE to enter or leave: the editors are live.</summary>
    public bool Write(PropertyRow row, object edited) => Write(row, edited, keepUnshown: true);

    internal bool Write(PropertyRow row, object edited, bool keepUnshown, bool interactive = false)
    {
        // In a pass: a value written may change a line's own lines - another kind chosen - and the build that asks for
        // runs once the write is over, not under the row still writing it.
        if (!_rebuilding)
        {
            var wrote = false;
            RunPass(() => wrote = Write(row, edited, keepUnshown, interactive));
            return wrote;
        }

        if (row?.Definition == null || row.IsReadOnly) return false;

        // A line of a brush: the brush's own line is written, with a new brush - the one held stays as it is.
        if (FindBrushRow(row) is { } whole)
        {
            var made = CopyBrush(whole, row, (brush, binding) => row.Definition.WriteOn(brush, binding, edited, row.ValueType));
            if (made != null) return Write(whole, made, keepUnshown, interactive);

            if (edited == null) row.ShowHeld();
            return false;
        }

        var about = Describe(row);
        about.IsInteractive = interactive;
        about.ValueToWrite = edited;

        // BEFORE anything is written, because that is the only moment the previous value still exists. Whoever wants to
        // take the edit back needs it: a color or a width leaves no trace in a comparison of where things are, so the
        // only way to undo one is to have read it while it was still there. The grid says so and keeps nothing - what
        // becomes of it is not an inspector's business.
        OnValueChanging(about);

        // INTO the value first, where the definition says the value is an object with parts rather than a thing to be
        // replaced. Nothing is written through the binding then: the property still points at the same object, which is
        // the whole point - everything else holding it follows.
        if (row.WriteInto(edited))
        {
            Changed(about);
            RefreshWritten(row);
            return true;
        }

        // Every selected object gets the SAME value - that is what editing a multiple selection means.
        if (!row.Definition.TryConvert(edited, row.ValueType, keepUnshown && !row.IsMixed ? row.Value : null, out var value) ||
            !row.WriteValue(value))
        {
            if (edited == null) row.ShowHeld();
            return false;
        }

        about.Wrote(value);
        Changed(about);
        RefreshWritten(row);
        return true;
    }

    // The row of the brush that the row shows a part of - its color, a stop of its gradient; none for any other row.
    private PropertyRow FindBrushRow(PropertyRow row) =>
        _rows.FirstOrDefault(other => ReferenceEquals(other.Targets, row.Targets)
                                      && other.Definition is BrushProperty brush && brush.Shows(row.Definition));

    private static Brush CopyBrush(PropertyRow whole, PropertyRow part, Func<object, BindingBase, bool> change) =>
        (whole.Definition as BrushProperty)?.CopyWith(whole.Value as Brush, part.Definition, change);

    // The rows of what was written read again: the line's, or for an item's copy, every copy of its line showing that
    // item - an object listed twice shows the write twice.
    private void RefreshWritten(PropertyRow row)
    {
        if (row.Definition.Original == null) Refresh(null, row.Definition);
        else Refresh(row.Targets[0], row.Definition.AsWritten);
    }

    /// <summary>Says the value a row's spinner was moving is settled: <see cref="ValueCommitted"/> for its line, its last
    /// write being the value.</summary>
    internal void CommitInteraction(PropertyRow row)
    {
        if (row?.Definition != null)
            OnValueCommitted(Describe(row));
    }

    // What a write of the row is about, before it is written: the objects it goes to and what it sets on each - the line
    // as written, not an item's copy of it.
    private static PropertyValuesChangedEventArgs Describe(PropertyRow row) =>
        new(row.Targets.Count > 0 ? row.Targets[0] : null, row.Definition.AsWritten, row.Targets)
        {
            Row = row,
            Line = row.Definition
        };

    // Told as changed, and as settled unless more of the same move follows.
    private void Changed(PropertyValuesChangedEventArgs about)
    {
        OnValueChanged(about);
        if (!about.IsInteractive)
            OnValueCommitted(about);
    }

    private void OnValueChanging(PropertyValuesChangedEventArgs about)
    {
        ValueChanging?.Invoke(this, about);
        CommandManager.ExecuteFrom(ValueChangingCommand, about, this, null);
    }

    private void OnValueChanged(PropertyValuesChangedEventArgs about)
    {
        ValueChanged?.Invoke(this, about);
        CommandManager.ExecuteFrom(ValueChangedCommand, about, this, null);
    }

    private void OnValueCommitted(PropertyValuesChangedEventArgs about)
    {
        ValueCommitted?.Invoke(this, about);
        CommandManager.ExecuteFrom(ValueCommittedCommand, about, this, null);
    }

    /// <summary>Takes back what was written into one line, where the objects themselves know what was written - the
    /// value is dropped rather than replaced, so a style's or a theme's answer comes back. Reported like any other
    /// edit: whoever keeps the undo of a write keeps the undo of taking it back.</summary>
    public bool Reset(PropertyRow row)
    {
        if (row?.Definition == null || row.IsReadOnly) return false;

        if (FindBrushRow(row) is { } whole)
            return CopyBrush(whole, row, BoundValue.ResetOnce) is { } made && Write(whole, made);

        var about = Describe(row);

        OnValueChanging(about);

        if (!row.ResetValues()) return false;

        Changed(about);
        RefreshWritten(row);
        return true;
    }

    /// <summary>Flips a boolean row. What the box in the row does, offered for a keyboard shortcut or a test.</summary>
    public bool ToggleRow(PropertyRow row)
    {
        if (row?.Definition == null || row.IsReadOnly) return false;

        // Mixed goes to TRUE, not to "the opposite of nothing": with three objects half on and half off, the one thing
        // the user cannot have meant is to leave them disagreeing.
        var current = !row.IsMixed && row.Value as bool? == true;
        return Write(row, !current);
    }

    /// <summary>Opens or folds a composite row, showing or hiding its children.</summary>
    public void ToggleComposite(PropertyRow row)
    {
        if (row?.Definition is not CompositeProperty composite) return;

        var written = (CompositeProperty)composite.AsWritten;
        if (!ReferenceEquals(written, composite)
            && BindingEngine.GetBindingExpression(composite, CompositeProperty.IsExpandedProperty) is { } folding)
        {
            // An item's copy that reads its folding off its item folds that item alone: through its binding when that
            // writes back, over it otherwise - read again, a one-way binding would put the folding back.
            if (folding.BindingBase is Binding { Mode: BindingMode.TwoWay } or Self { Mode: BindingMode.TwoWay }
                or Ancestor { Mode: BindingMode.TwoWay } or MultiBinding { Mode: BindingMode.TwoWay })
                composite.SetCurrentValue(CompositeProperty.IsExpandedProperty, !composite.IsExpanded);
            else
                composite.IsExpanded = !composite.IsExpanded;
        }
        else
        {
            // On the line as written, as folding lives there: an item's copy follows it, and so do the copies made again.
            written.IsExpanded = !composite.IsExpanded;
            if (!ReferenceEquals(written, composite)) composite.IsExpanded = written.IsExpanded;
        }

        Rebuild();
    }

    internal void SelectRow(PropertyRow row) => _selected = row;

    /// <summary>Re-reads one property, or every one when told nothing in particular. A list's line names the rows of every
    /// item's copy of it - the line an edit is reported as.</summary>
    public void Refresh(object target = null, PropertyDefinition definition = null)
    {
        // A value read again may change a line's own lines - a list given an item: read in a pass, the build it asks
        // for runs once every row is read.
        if (!_rebuilding)
        {
            RunPass(() => Refresh(target, definition));
            return;
        }

        foreach (var row in _rows)
        {
            if (definition != null && !ReferenceEquals(row.Definition, definition)
                && !ReferenceEquals(row.Definition.AsWritten, definition)) continue;
            if (target != null && !row.Targets.Contains(target)) continue;

            row.Attach(this, row.Definition, row.Targets, row.Indent);
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        UnhookSearch();

        _host = GetTemplateChild("PART_Sections") as Panel;
        _search = GetTemplateChild("PART_Search") as TextBox;

        if (_search != null)
        {
            _search.Text = SearchText;
            _search.PropertyChanged += OnSearchTyped;
            _search.KeyDown += OnSearchKeyDown;
        }

        Rebuild();
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        UnhookSearch();

        _search = null;
        _host = null;
    }

    private void UnhookSearch()
    {
        if (_search == null) return;

        _search.PropertyChanged -= OnSearchTyped;
        _search.KeyDown -= OnSearchKeyDown;
    }

    private void OnSearchTyped(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty) SearchText = _search?.Text;
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || String.IsNullOrEmpty(SearchText)) return;

        ClearSearch();
        e.Handled = true;
    }

    // Escape anywhere in the inspector, not only in the field: a search is narrowed down, then a row is clicked, and by
    // then the field no longer has the focus - and the way out has to be the same key it was a moment ago.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled || e.Key != Key.Escape || String.IsNullOrEmpty(SearchText)) return;

        ClearSearch();
        e.Handled = true;
    }

    private static void OnShowSearchChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is PropertyGrid grid && e.NewValue is false) grid.ClearSearch();
    }

    // The rows are built again: which are shown, and what each tells beside its value.
    private static void OnRowsFilterChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as PropertyGrid)?.Rebuild();

    private static void OnSearchTextChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not PropertyGrid grid) return;

        var wanted = e.NewValue as String;
        if (grid._search != null && grid._search.Text != wanted) grid._search.Text = wanted;

        grid.Rebuild();
    }

    /// <summary>The sections actually shown: <see cref="Sections"/>, those from <see cref="SectionsSource"/>, or both
    /// when sections are written for a <see cref="PropertySection.DataType"/>. Asking points those sections at the
    /// items of the source as it stands.</summary>
    public IEnumerable<PropertySection> Displayed => DisplayedSections();

    private IEnumerable<PropertySection> DisplayedSections()
    {
        if (SectionsSource == null)
        {
            if (AutoGenerateSections) return GeneratedSections();

            // A section written for a type has nothing to show without a source to find its object in.
            if (!Sections.Any(s => s.DataType != null)) return Sections;

            foreach (var section in Sections)
            {
                if (section.DataType != null)
                {
                    section.Target = null;
                    section.Targets = null;
                }
            }

            // The designer has no source to give: every section is shown, empty, so the layout can be seen.
            if (Design.IsDesignMode) return Sections;

            return Sections.Where(s => s.DataType == null).ToList();
        }

        ReadSource();
        var many = new List<PropertySection>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var typed = Sections.Any(s => s.DataType != null);
        _claimed.Clear();

        if (typed)
        {
            foreach (var section in Sections)
            {
                if (section.DataType == null)
                {
                    many.Add(section);
                    continue;
                }

                var ofType = Unclaimed(section.DataType);
                section.Targets = ofType;
                section.Target = ofType.Count > 0 ? ofType[0] : null;
                if (section.Target == null)
                {
                    continue;
                }

                foreach (var item in ofType)
                {
                    _claimed.Add(item);
                }
                many.Add(section);
            }
        }

        foreach (var item in _sourceItems)
        {
            if (item is PropertySection section)
            {
                if (!typed) many.Add(section);
            }
            else if (item != null && !_claimed.Contains(item) && TemplatedSectionFor(item) is { } templated)
            {
                many.Add(templated);
                seen.Add(item);
            }
            else if (item != null && !_claimed.Contains(item) && (!typed || AutoGenerateSections ||
                         AutoGenerateSectionsFor?.IsInstanceOfType(item) == true || IsMarkedToGenerate(item)))
            {
                many.AddRange(SectionsFor(item));
                seen.Add(item);
            }
        }

        foreach (var gone in _built.Keys.Where(item => !seen.Contains(item)).ToList())
        {
            _dropped.AddRange(_built[gone]);
            _built.Remove(gone);
        }

        return many;
    }

    // Under the source's own lock where it has one: a world adding a component on its own thread is never seen halfway.
    private void ReadSource()
    {
        _sourceItems.Clear();
        var source = SectionsSource;
        object[] copy;
        int count;
        using (var gate = SourceGate.Hold(source))
        {
            copy = gate.Copy(source, out count);
            if (copy == null)
            {
                foreach (var item in source) _sourceItems.Add(item);
                return;
            }
        }

        for (var i = 0; i < count; i++) _sourceItems.Add(copy[i]);
        SourceGate.Return(copy);
    }

    private bool IsMarkedToGenerate(object item) =>
        AutoGenerateSectionsForMarked is { } marker && item.GetType().IsDefined(marker, false);

    private List<object> Unclaimed(Type type)
    {
        var ofType = new List<object>();
        foreach (var item in _sourceItems)
        {
            if (item != null && !_claimed.Contains(item) && type.IsInstanceOfType(item)) ofType.Add(item);
        }

        return ofType;
    }

    // The sections the builder makes for the item, made once and kept while the item is in the source.
    private IReadOnlyList<PropertySection> SectionsFor(object item)
    {
        if (!_built.TryGetValue(item, out var sections))
        {
            sections = ChooseBuilder().BuildSections([item]);
            foreach (var section in sections)
            {
                Restyle(section, null, GeneratedSectionStyle);
            }

            _built.Add(item, sections);
        }

        return sections;
    }

    // The builder given, or the grid's own reading public properties.
    private PropertyDefinitionBuilder ChooseBuilder() => DefinitionBuilder ?? (_builder ??= new PropertyDefinitionBuilder());

    private static void OnDefinitionBuilderChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        // The sections built go, to be built again by the builder now given.
        var grid = (PropertyGrid)d;
        foreach (var built in grid._built.Where(pair => !pair.Value.Any(grid._templated.Contains)).ToList())
        {
            grid._dropped.AddRange(built.Value);
            grid._built.Remove(built.Key);
        }

        grid._generatedFor = null;
        grid.Rebuild();
    }

    /// <summary>Whether the grid keeps <paramref name="section"/> as one made from a section template.</summary>
    internal bool KeepsTemplatedSection(PropertySection section) => _templated.Contains(section);

    private PropertySection TemplatedSectionFor(object item)
    {
        if (_built.TryGetValue(item, out var built))
        {
            return built is [var only] && _templated.Contains(only) ? only : null;
        }

        if (SectionTemplateSelector?.SelectTemplate(item, this) is not { } template)
        {
            return null;
        }

        var section = template.Build(null).RootComponent as PropertySection ??
                  throw new InvalidOperationException(
                      $"The section template for {item.GetType().Name} must make a {nameof(PropertySection)}.");
        section.DataContext = item;
        section.Target = item;
        section.Targets = [item];
        _built.Add(item, [section]);
        _templated.Add(section);
        return section;
    }

    private static void OnSectionTemplateSelectorChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        // Every section made for an item goes: one the grid built may now have a template picked for it, and the other way.
        var grid = (PropertyGrid)d;
        grid._dropped.AddRange(grid._built.Values.SelectMany(sections => sections));
        grid._built.Clear();
        grid.Rebuild();
    }

    private static void Restyle(PropertySection section, Style old, Style style)
    {
        if (old != null)
        {
            section.Styles.Remove(old);
        }

        if (style != null)
        {
            section.Styles.Add(style);
        }
    }

    private static void OnGeneratedSectionStyleChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        var grid = (PropertyGrid)d;
        var old = e.OldValue as Style;
        var style = e.NewValue as Style;
        foreach (var section in grid._built.Values.SelectMany(sections => sections)
                     .Where(section => !grid._templated.Contains(section)).Concat(grid._generated))
        {
            Restyle(section, old, style);
        }
    }

    // At Template, as a container's values from its parent: what the section names itself - in markup, by a binding -
    // stands over the icon, the icon over the theme's. Taken back once none is given, so the section's own shows again.
    // The application's way of drawing goes only with an icon of the application's: the section's own is the theme's.
    private void GiveIcon(PropertySection section, object target)
    {
        var icon = target != null ? SectionIcons?.IconOf(target) : null;
        if (icon == null)
        {
            section.ClearValue(PropertySection.IconProperty, ValuePriority.Template);
        }
        else if (!Equals(section.GetValue(PropertySection.IconProperty), icon))
        {
            section.SetValue(PropertySection.IconProperty, icon, ValuePriority.Template);
        }

        var given = icon != null && Equals(section.GetValue(PropertySection.IconProperty), icon);
        if (given && SectionIconTemplateSelector is { } templates)
        {
            section.SetValue(PropertySection.IconTemplateSelectorProperty, templates, ValuePriority.Template);
        }
        else
        {
            section.ClearValue(PropertySection.IconTemplateSelectorProperty, ValuePriority.Template);
        }
    }

    private IReadOnlyList<PropertySection> GeneratedSections()
    {
        var type = SharedType(Targets);
        if (type != _generatedFor)
        {
            _generatedFor = type;
            _dropped.AddRange(_generated);
            _generated = type == null ? [] : ChooseBuilder().BuildSections(type);
            foreach (var section in _generated)
            {
                Restyle(section, null, GeneratedSectionStyle);
            }
        }

        return _generated;
    }

    private static Type SharedType(IReadOnlyList<object> targets)
    {
        Type shared = null;
        foreach (var target in targets)
        {
            if (target == null)
            {
                continue;
            }

            var type = target.GetType();
            if (shared == null)
            {
                shared = type;
                continue;
            }

            while (!shared.IsAssignableFrom(type))
            {
                shared = shared.BaseType;
            }
        }

        return shared;
    }

    private void AddRow(Panel host, PropertyDefinition definition, IReadOnlyList<object> targets, int depth,
        String wanted, ref int at)
    {
        // WHAT THE LINE IS ABOUT, before anything is asked of it: a line can be written to depend on the state of the
        // very thing it describes - IsVisible="{Self Inspected.HasLabel}" - and that binding has to have been given its
        // object before its answer is read one line below. Nothing for a multiple selection: the line then stands for
        // several things at once and no single one of them is what it is about.
        definition.Inspected = targets.Count == 1 ? targets[0] : null;

        // ...and its own bindings settled RIGHT HERE, before the answer is read one line below. This one line only -
        // flushing the whole queue would push every pending binding in the application through, per row, per pass.
        if (BindingEngine.HasBindings(definition)) BindingEngine.RefreshBindings(definition);

        if (!definition.IsVisible) return;

        var searching = !String.IsNullOrEmpty(wanted);

        // A list with no line of its own: its items stand where it would, each line asked by the search itself.
        if (definition is ItemsProperty { ShowOwnLine: false } bare)
        {
            AddItemRows(host, bare, targets, depth - 1, wanted, ref at);
            return;
        }

        if (searching && !Answers(definition, wanted)) return;
        if (HideDefaultValues && definition.ReadOrigin(targets) == ValueOrigin.Default) return;

        // The row already at this place, if there is one. Re-aimed rather than replaced - see the note where the panel
        // is kept.
        PropertyRow row;
        if (at < host.Children.Count && host.Children[at] is PropertyRow standing)
        {
            row = standing;
        }
        else
        {
            row = new PropertyRow();
            host.Children.Insert(Math.Min(at, host.Children.Count), row);
        }

        at++;

        row.Attach(this, definition, targets, depth * Indent);
        _rows.Add(row);
        if (definition.Original != null || definition is ItemHeaderLine) _rowOfItemLine[definition] = row;

        if (definition is not CompositeProperty composite) return;

        // A folded composite opens while a search is running: its children are where the answer is, and leaving it shut
        // would hide what the search just found. A composite whose OWN name is the answer keeps all of its children.
        if (!composite.IsExpanded && !searching) return;

        var inside = searching && Carries(composite.Header as String, wanted) ? null : wanted;

        if (definition is ItemsProperty items)
        {
            AddItemRows(host, items, targets, depth, inside, ref at);
            return;
        }

        foreach (var child in composite.Children) AddRow(host, child, targets, depth + 1, inside, ref at);
    }

    // A group of rows PER ELEMENT, each from the item's own lines: copies of the list's, pointed at that item for as long
    // as it is listed (ItemsProperty.LinesFor). A line shared by all the items would say for every item what the last
    // one it was pointed at holds, and hear that one alone.
    private void AddItemRows(Panel host, ItemsProperty items, IReadOnlyList<object> targets, int depth, String wanted,
        ref int at)
    {
        // ONE object's list, not several. Two selected nodes have two lists of sockets and no common one, and showing
        // either of them under a heading that claims to be about both would be a lie an edit then acts on.
        if (targets.Count != 1 || ValueOf(targets[0], items) is not IEnumerable source) return;

        FollowItems(source);
        _listsShown.Add(items);
        items.BeginPass();

        var index = 0;
        foreach (var item in source)
        {
            if (item == null) continue;

            index++;

            var lines = items.LinesFor(item, out var made);
            lines.Heading.Number = index;
            if (made) WatchItem(lines);

            // Without headings, the item's lines stand where its heading would.
            if (items.ShowItemHeadings) AddRow(host, lines.Heading, lines.Targets, depth + 1, wanted, ref at);

            var lineDepth = items.ShowItemHeadings ? depth + 2 : depth + 1;
            foreach (var line in lines.Lines) AddRow(host, line, lines.Targets, lineDepth, wanted, ref at);
        }

        items.EndPass();
    }

    // The collections an ItemsProperty is showing, for as long as it is showing them. A socket added or dropped is a
    // ROW appearing or going, which no amount of re-reading values can do - the rows have to be built again.
    private void FollowItems(IEnumerable source)
    {
        if (source is not INotifyCollectionChanged live || _followed.Contains(live)) return;

        Follow((nameof(_followed), live), live, OnFollowedChanged);
        _followed.Add(live);
    }

    private void UnfollowItems()
    {
        foreach (var live in _followed)
        {
            Follow((nameof(_followed), live), null);
        }

        _followed.Clear();
    }

    private void OnFollowedChanged(object sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    // Every line the sections hold, the lines made for list items included, heard from pass to pass: only one that came
    // is followed and only one that went is let go of - a list of two hundred items is eight hundred lines.
    private void Watch()
    {
        _watching.Clear();
        _listLines.Clear();
        (_lastLists, _lists) = (_lists, _lastLists);
        _lists.Clear();

        foreach (var section in DisplayedSections())
        {
            foreach (var definition in section.Properties) Collect(definition);
        }

        // A list whose section is no longer shown lets go of its items' lines: they are not heard from here on.
        foreach (var list in _lastLists)
        {
            if (!_lists.Contains(list)) list.ForgetItems();
        }

        _lastLists.Clear();

        foreach (var definition in _watched)
        {
            if (!_watching.Contains(definition)) Follow((nameof(_watched), definition), null);
        }

        foreach (var definition in _watching)
        {
            if (!_watched.Contains(definition)) Hear(definition);
        }

        (_watched, _watching) = (_watching, _watched);
        _watching.Clear();
    }

    // A list's own lines are not shown - each item's copies of them are - so what changes on one is not built for: it
    // reaches the copies, and the copies are heard. A file picked for one is heard (OnPicturePicked).
    private void Collect(PropertyDefinition definition)
    {
        _watching.Add(definition);

        if (definition is not ItemsProperty list)
        {
            foreach (var child in definition.Children) Collect(child);
            return;
        }

        _lists.Add(list);
        foreach (var child in list.Children) CollectListLine(child);
        foreach (var lines in list.Items) CollectItem(lines);
    }

    private void CollectListLine(PropertyDefinition line)
    {
        _watching.Add(line);
        _listLines.Add(line);
        foreach (var child in line.Children) CollectListLine(child);
    }

    private void CollectItem(ItemLines lines)
    {
        Collect(lines.Heading);
        foreach (var line in lines.Lines) Collect(line);
    }

    // An item's lines made during a pass: heard from now on.
    private void WatchItem(ItemLines lines)
    {
        CollectItem(lines);

        foreach (var definition in _watching)
        {
            if (_watched.Add(definition)) Hear(definition);
        }

        _watching.Clear();
    }

    private void Hear(PropertyDefinition definition)
    {
        definition.LayoutChanged += OnDefinitionLayoutChanged;
        definition.WordsChanged += OnDefinitionWordsChanged;
        if (definition is ImageSourceProperty picture) picture.Picked += OnPicturePicked;
        Follow((nameof(_watched), definition), () =>
        {
            definition.LayoutChanged -= OnDefinitionLayoutChanged;
            definition.WordsChanged -= OnDefinitionWordsChanged;
            if (definition is ImageSourceProperty shown)
            {
                shown.Picked -= OnPicturePicked;
            }
        });
    }

    // A line changing while the grid builds is the grid's own reading of it - a binding found late, settled as its row
    // is made: one more pass, once for each line. The same line asking again is a value handed out new on every read,
    // which would never let the build end.
    // Outside a build, a change of an item's line is built by the next measure, once for all of them: a list's copies
    // change together - their choices replaced, a setting of the line as written - and each building at once would be a
    // build per item.
    private void OnDefinitionLayoutChanged(object sender, EventArgs e)
    {
        // A line let go of says what it gives back as it goes: nothing to build for.
        var line = (PropertyDefinition)sender;
        if (line.IsReleased) return;

        // A list's line as written is not shown; built once by the next measure, with the copies it reached, the pass
        // finds a binding it was given since they were made (ItemsProperty.BeginPass). A copy standing as a list inside
        // an item's line is only settling its own bindings: nothing to build for.
        if (_listLines.Contains(line))
        {
            if (line.Original == null) RebuildOnMeasure();
            return;
        }

        if (_rebuilding)
        {
            // Counted by the line as written and the making of its copies (ReadingAnswer).
            if (_answeredReading.Add(new ReadingAnswer(line.AsWritten, line.Making))) _rebuildAgain = true;
            return;
        }

        if (line.Original != null || line is ItemHeaderLine) RebuildOnMeasure();
        else Rebuild();
    }

    // The layout's own "once a frame": the rows marked stale, built again when the grid is measured.
    private void RebuildOnMeasure()
    {
        _rowsStale = true;
        InvalidateMeasure();
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        if (_rowsStale) Rebuild();
        return base.MeasureOverride(availableSize);
    }

    // An item's line has one row, found at once: a language switched changes every copy's words, and each looking
    // through every row for its own would be the rows times the copies.
    private void OnDefinitionWordsChanged(object sender, EventArgs e)
    {
        var line = (PropertyDefinition)sender;
        if (line.IsReleased) return;

        if (_listLines.Contains(line))
        {
            if (line.Original == null) RebuildOnMeasure();
            return;
        }

        if (line.Original == null && line is not ItemHeaderLine)
        {
            Refresh(definition: line);
            return;
        }

        if (_rowOfItemLine.TryGetValue(line, out var row) && ReferenceEquals(row.Definition, line))
            row.Attach(this, line, row.Targets, row.Indent);
    }

    // A file chosen through the line's own button is written exactly as a typed path is: the same before/after report,
    // so an edit made by pointing at a file can be taken back like any other.
    private void OnPicturePicked(ImageSourceProperty definition, String path)
    {
        // THE FIRST ROW THIS LINE HAS, and then out. Writing a picture can change which lines apply - a plain surface
        // becomes one painted with a picture - so the panel is rebuilt from under this very walk, and every row after
        // this point belongs to the pass that has just been thrown away.
        for (var i = 0; i < _rows.Count; i++)
        {
            if (!ReferenceEquals(_rows[i].Definition, definition)) continue;

            Write(_rows[i], path);
            return;
        }

        // A list's line as written, told by an application that picks the file its own way: the item whose button was
        // pressed - its own copy of the line, wherever its row stands now - else the first item's copy.
        var written = definition.AsWritten;
        var acting = _acting is { IsReleased: false } line && ReferenceEquals(line.AsWritten, written) ? line : null;
        PropertyRow first = null;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (acting != null && ReferenceEquals(row.Definition, acting))
            {
                Write(row, path);
                return;
            }

            if (first == null && ReferenceEquals(row.Definition?.AsWritten, written)) first = row;
        }

        if (first != null) Write(first, path);
    }

    /// <summary>The line of the row whose action button was last pressed.</summary>
    internal void NoteActing(PropertyRow row) => _acting = row.Definition;

    private void OnSectionsChanged(object sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    private static void OnSelectedObjectChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as PropertyGrid)?.Rebuild();

    private static void OnSectionsSourceChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not PropertyGrid grid)
        {
            return;
        }

        grid._sourceChanges.TakeThisThread();
        grid._sourceChanges.Clear();
        grid.Follow(SectionsSourceProperty, grid.SectionsSource as INotifyCollectionChanged, grid.OnSourceChanged);
        grid.Rebuild();
    }

    private void OnSourceChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (_sourceChanges.Defer(e)) return;
        Rebuild();
    }

    // Told to the rows that are already standing, rather than rebuilding them: a panel's manner can be changed while
    // somebody is looking at it, and every line answers the same way.
    private static void OnResetButtonChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not PropertyGrid grid) return;

        foreach (var row in grid._rows) row.ResetButton = grid.ResetButton;
    }

    // The phrase changes with the language, and a row already saying it has to say the new one.
    private static void OnMixedTextChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not PropertyGrid grid) return;

        foreach (var row in grid._rows) row.MarkMixed();
    }

    private static void OnNameColumnWidthChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not PropertyGrid grid) return;

        var wanted = Math.Max(grid.MinNameColumnWidth, (double)e.NewValue);
        var room = grid.ActualWidth - grid.MinValueColumnWidth;
        if (room > grid.MinNameColumnWidth && wanted > room) wanted = room;

        if (Math.Abs(wanted - (double)e.NewValue) > 0.01)
        {
            grid.NameColumnWidth = wanted;
            return;
        }

        grid.FitNameWidth();
    }

    /// <summary>The name width every row is laid out with: <see cref="NameColumnWidth"/>, narrowed while the grid is too
    /// narrow for it, so the values keep <see cref="MinValueColumnWidth"/> beside the grip and the buttons.</summary>
    internal double EffectiveNameWidth { get; private set; } = 140.0;

    // One width for every row - the narrowest any row can give - or the columns turn into a staircase.
    private void FitNameWidth()
    {
        var wanted = Math.Max(0, NameColumnWidth);
        var room = double.MaxValue;
        foreach (var row in _rows) room = Math.Min(room, row.NameRoom());

        var fitted = room == double.MaxValue ? wanted : Math.Max(Math.Min(MinNameColumnWidth, wanted), Math.Min(wanted, room));
        if (Math.Abs(fitted - EffectiveNameWidth) < 0.5) return;

        EffectiveNameWidth = fitted;
        foreach (var row in _rows) row.ApplyNameWidth();
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var size = base.ArrangeOverride(finalSize);

        // Only once the rows are laid out is it known how wide they stand.
        FitNameWidth();
        return size;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PropertyGridAutomationPeer(this);
}
