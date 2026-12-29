using System.Collections.Specialized;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>Repeats its <see cref="PropertyDefinition.Children"/> lines for every item of the collection it reads: each
/// item gets its own copies (<see cref="PropertyDefinition.CopyFor"/>), bound against it for as long as it is listed.</summary>
public class ItemsDefinition : CompositeDefinition
{
    public static readonly AdamantiumProperty ItemHeaderProperty = AdamantiumProperty.Register(nameof(ItemHeader),
        typeof(BindingBase), typeof(ItemsDefinition), new PropertyMetadata(null, OnItemHeaderChanged));

    public static readonly AdamantiumProperty ItemActionProperty = AdamantiumProperty.Register(nameof(ItemAction),
        typeof(ICommand), typeof(ItemsDefinition), new PropertyMetadata(null, OnItemActionChanged));

    public static readonly AdamantiumProperty ItemActionIconProperty = AdamantiumProperty.Register(
        nameof(ItemActionIcon), typeof(String), typeof(ItemsDefinition), new PropertyMetadata(null, OnItemButtonChanged));

    public static readonly AdamantiumProperty ItemActionTipProperty = AdamantiumProperty.Register(
        nameof(ItemActionTip), typeof(String), typeof(ItemsDefinition), new PropertyMetadata(null, OnItemButtonChanged));

    public static readonly AdamantiumProperty ShowItemHeadingsProperty = AdamantiumProperty.Register(
        nameof(ShowItemHeadings), typeof(bool), typeof(ItemsDefinition), new PropertyMetadata(true, OnLayoutChanged));

    public static readonly AdamantiumProperty ShowOwnLineProperty = AdamantiumProperty.Register(nameof(ShowOwnLine),
        typeof(bool), typeof(ItemsDefinition), new PropertyMetadata(true, OnLayoutChanged));

    private readonly Dictionary<object, ItemLines> _items = new(ListedItemComparer.Instance);
    private readonly List<PropertyDefinition> _templates = new();
    private readonly List<BindingBase> _templateBindings = new();
    private long _pass;
    private bool _makeAgain;
    private object _making = new();

    // Its lines written again: the copies are made again by the pass the grid is about to build.
    private protected override void OnLinesChanged() => _makeAgain = true;

    // Each heading reads it: read another way, they are other headings.
    private static void OnItemHeaderChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as ItemsDefinition)?.MakeItemsAgain();

    // The button beside each item's name is the list's, given to each heading at once with nothing made again. Only a
    // button come or gone changes the shape of the headings: they are made again.
    private static void OnItemActionChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not ItemsDefinition items) return;

        if ((e.OldValue == null) != (e.NewValue == null))
        {
            items.MakeItemsAgain();
            return;
        }

        foreach (var lines in items.Items) lines.Heading.ActionCommand = items.ItemAction;
    }

    private static void OnItemButtonChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not ItemsDefinition items) return;

        foreach (var lines in items.Items)
        {
            lines.Heading.ActionIcon = items.ItemActionIcon;
            lines.Heading.ActionTip = items.ItemActionTip;
        }
    }

    // Only where the rows stand changes: the lines stay as made.
    private static void OnLayoutChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as ItemsDefinition)?.Relayout();

    // Made again by the next pass over the list, not now: the rows standing keep lines that still read their items
    // until it comes, whatever asks for it and when.
    private void MakeItemsAgain()
    {
        _makeAgain = true;
        Relayout();
    }

    /// <summary>The items listed by the last pass, with their lines - an item listed twice, twice.</summary>
    internal IEnumerable<ItemLines> Items
    {
        get
        {
            foreach (var first in _items.Values)
            {
                for (var lines = first; lines != null; lines = lines.Next) yield return lines;
            }
        }
    }

    /// <summary>A pass over the items starts: the ones it does not list are let go of at its <see cref="EndPass"/>. A line
    /// as written given a binding since its copies were made, or one taken away, makes the copies again.</summary>
    internal void BeginPass()
    {
        _pass++;
        if (_makeAgain || _items.Count > 0 && !SameBindings()) ForgetItems();
    }

    // The bindings of the lines as written, in a fixed order: what the copies were made with.
    private void RememberBindings()
    {
        _templateBindings.Clear();
        foreach (var template in _templates)
        {
            foreach (var property in AdamantiumPropertyMap.GetRegisteredArray(template.GetType()))
            {
                if (IsCopied(property)) _templateBindings.Add(BindingEngine.GetBindingExpression(template, property)?.BindingBase);
            }
        }
    }

    private bool SameBindings()
    {
        var at = 0;
        foreach (var template in _templates)
        {
            foreach (var property in AdamantiumPropertyMap.GetRegisteredArray(template.GetType()))
            {
                if (!IsCopied(property)) continue;
                if (at >= _templateBindings.Count
                    || !ReferenceEquals(_templateBindings[at++], BindingEngine.GetBindingExpression(template, property)?.BindingBase))
                    return false;
            }
        }

        return at == _templateBindings.Count;
    }

    /// <summary>The lines of the item's next listing in this pass - one object listed twice is two groups of lines - made
    /// the first time; <paramref name="made"/> says they were made now.</summary>
    internal ItemLines LinesFor(object item, out bool made)
    {
        // The listings this pass has reached are marked with it: the next one is the first not marked yet.
        _items.TryGetValue(item, out var lines);
        ItemLines previous = null;
        while (lines != null && lines.Pass == _pass)
        {
            previous = lines;
            lines = lines.Next;
        }

        made = lines == null;
        if (made)
        {
            lines = Make(item);
            if (previous == null) _items[item] = lines;
            else previous.Next = lines;
        }
        else if (item is ValueType && !ReferenceEquals(lines.Item, item))
        {
            // A value read again is a new copy of it, equal as listing goes and maybe not in every field: read this one.
            lines.PointAt(item);
        }

        lines.Pass = _pass;
        return lines;
    }

    private ItemLines Make(object item)
    {
        FollowTemplates();

        var copies = new Dictionary<PropertyDefinition, PropertyDefinition>(ReferenceEqualityComparer.Instance);
        var own = new PropertyDefinition[Children.Count];
        for (var index = 0; index < own.Length; index++)
        {
            own[index] = Children[index].CopyFor(item, copies, _making);
            AddLogicalChild(own[index]);
        }

        var heading = new ItemHeaderLine(this, item) { Making = _making };
        AddLogicalChild(heading);

        return new ItemLines(item, heading, own, copies);
    }

    /// <summary>Lets go of the listings this pass did not reach: an item gone, or listed fewer times.</summary>
    internal void EndPass()
    {
        List<object> gone = null;
        foreach (var pair in _items)
        {
            // A pass reaches an item's listings in order, so those it reached come first.
            ItemLines reached = null;
            var lines = pair.Value;
            while (lines != null && lines.Pass == _pass)
            {
                reached = lines;
                lines = lines.Next;
            }

            if (lines == null) continue;

            if (reached == null) (gone ??= new List<object>()).Add(pair.Key);
            else reached.Next = null;

            LetGoFrom(lines);
        }

        if (gone != null)
        {
            foreach (var item in gone) _items.Remove(item);
        }

        // Nothing listed, nothing to keep copies of: the lines as written are followed again with the next item.
        if (_items.Count == 0) UnfollowTemplates();
    }

    /// <summary>Lets go of every item: the list is not shown, or its lines were written again.</summary>
    internal void ForgetItems()
    {
        _makeAgain = false;

        // A new making only where lines are let go of: a list with none yet keeps the one it was given.
        if (_items.Count > 0) _making = new object();
        foreach (var first in _items.Values) LetGoFrom(first);
        _items.Clear();
        UnfollowTemplates();
    }

    private void LetGoFrom(ItemLines lines)
    {
        for (; lines != null; lines = lines.Next) LetGo(lines);
    }

    internal override void Release()
    {
        ForgetItems();
        base.Release();
    }

    private void LetGo(ItemLines lines)
    {
        // Its bindings closed BEFORE it leaves the tree: taken out first, a line would read its bindings again against no
        // data context and ask for a build in the middle of being let go of.
        lines.Heading.Release();
        RemoveLogicalChild(lines.Heading);
        foreach (var line in lines.Lines)
        {
            line.Release();
            RemoveLogicalChild(line);
        }
    }

    // The lines as written are what each item's copies are made from: one of them set or cleared later is set or
    // cleared on every copy that does not bind it itself, and one given other lines under it makes the copies again.
    private void FollowTemplates()
    {
        if (_templates.Count > 0) return;

        foreach (var child in Children) FollowTemplate(child);
        RememberBindings();
    }

    private void FollowTemplate(PropertyDefinition template)
    {
        template.PropertyChanged += OnTemplateChanged;
        template.Children.CollectionChanged += OnTemplateLinesChanged;
        _templates.Add(template);

        foreach (var child in template.Children) FollowTemplate(child);
    }

    private void UnfollowTemplates()
    {
        foreach (var template in _templates)
        {
            template.PropertyChanged -= OnTemplateChanged;
            template.Children.CollectionChanged -= OnTemplateLinesChanged;
        }

        _templates.Clear();
    }

    private void OnTemplateChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        var template = (PropertyDefinition)sender;
        var property = e.Property;

        if (!IsCopied(property)) return;

        // Each copy binds on its own, against its own item: a binding given or taken since they were made makes them
        // again. One still being given says so before it is registered - the grid's next pass (BeginPass) finds it.
        if (!SameBindings())
        {
            MakeItemsAgain();
            return;
        }

        // Every slot the template holds is set as it stands on each copy, and taken off where it no longer stands: what
        // outranks what is the copy's. The slot its own binding writes is its own.
        var boundAt = BindingEngine.GetBindingExpression(template, property)?.Priority;
        foreach (var lines in Items)
        {
            if (!lines.Copies.TryGetValue(template, out var copy)) continue;

            foreach (var priority in HeldPriorities)
            {
                if (priority == boundAt) continue;

                var value = template.GetValueAt(property, priority);
                if (!ReferenceEquals(value, AdamantiumProperty.UnsetValue)) copy.SetValue(property, value, priority);
                else if (copy.IsSet(property, priority)) copy.ClearValue(property, priority);
            }
        }
    }

    internal void TakeMaking(object making)
    {
        _making = making;
        _makeAgain = false;
    }

    private void OnTemplateLinesChanged(object sender, NotifyCollectionChangedEventArgs e) => MakeItemsAgain();

    /// <summary>What each item is CALLED, read off the item itself - the socket's own name over its two lines. Nothing
    /// numbers them instead, which is what a list whose items have no names of their own wants.</summary>
    public BindingBase ItemHeader
    {
        get => GetValue<BindingBase>(ItemHeaderProperty);
        set => SetValue(ItemHeaderProperty, value);
    }

    /// <summary>What the button beside each item's name does, given that item: drop the second of three sockets, say,
    /// where a count could only take the last one off.</summary>
    public ICommand ItemAction
    {
        get => GetValue<ICommand>(ItemActionProperty);
        set => SetValue(ItemActionProperty, value);
    }

    /// <summary>The picture on that button - see <see cref="PropertyDefinition.ActionIcon"/>. Stated on the LIST, because
    /// the lines the button sits on are made as the grid builds.</summary>
    public String ItemActionIcon
    {
        get => GetValue<String>(ItemActionIconProperty);
        set => SetValue(ItemActionIconProperty, value);
    }

    public String ItemActionTip
    {
        get => GetValue<String>(ItemActionTipProperty);
        set => SetValue(ItemActionTipProperty, value);
    }

    /// <summary>Whether each item gets a line of its name (<see cref="ItemHeader"/>) and button (<see cref="ItemAction"/>)
    /// over its lines; on by default. Off for a list whose item is ONE composite line that names and folds it itself.</summary>
    public bool ShowItemHeadings
    {
        get => GetValue<bool>(ShowItemHeadingsProperty);
        set => SetValue(ShowItemHeadingsProperty, value);
    }

    /// <summary>Whether the list has a line of its own - its name, its button, its folding - its items under it; on by
    /// default. Off, its items stand where it would: a section that IS the list.</summary>
    public bool ShowOwnLine
    {
        get => GetValue<bool>(ShowOwnLineProperty);
        set => SetValue(ShowOwnLineProperty, value);
    }
}
