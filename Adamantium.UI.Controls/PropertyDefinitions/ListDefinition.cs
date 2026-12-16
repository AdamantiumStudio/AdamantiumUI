using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A list the property holds - transitions, a gradient's stops - its items each a line of their own: an item of
/// a kind added from its line's list, one taken out from the item's own.</summary>
public class ListDefinition : CompositeDefinition
{
    private DataTemplate _editor;
    private readonly List<object> _listed = [];
    private bool _listing;

    /// <summary>The kinds an item can be made of.</summary>
    public IReadOnlyList<Type> Kinds { get; set; } = [];

    /// <summary>What lists the lines of each item's kind, once an item is there to have one.</summary>
    public PropertyDefinitionBuilder Builder { get; set; }

    protected internal override bool EditsWhole => true;

    protected internal override bool WritesThroughSetter => false;

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Choice() });

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is not DropDown drop)
        {
            return;
        }

        var count = (value as ICollection)?.Count ?? 0;
        var held = new ObjectKind($"{count} × {ItemName()}", null, current => current);
        var choices = new List<ObjectKind> { held };
        choices.AddRange(Kinds.Select(kind => new ObjectKind($"+ {kind.Name}", kind, _ => Activator.CreateInstance(kind))));
        drop.ItemsSource = choices;
        drop.SelectedItem = held;
    }

    protected internal override object ReadEditor(IUIComponent editor) => (editor as DropDown)?.SelectedItem as ObjectKind;

    protected internal override bool CanWriteInto(object current, object edited) =>
        current is IList && edited is ObjectKind { Type: not null };

    protected internal override bool WriteInto(object current, object edited)
    {
        if (!CanWriteInto(current, edited))
        {
            return false;
        }

        ((IList)current).Add(((ObjectKind)edited).Make(null));
        return true;
    }

    /// <inheritdoc />
    /// <remarks>With no list there yet, an item added makes one, of the type the property holds.</remarks>
    protected internal override bool TryConvert(object edited, Type target, object current, out object value)
    {
        if (edited is ObjectKind kind)
        {
            value = current;
            if (kind.Type == null || current != null || target == null || target.GetConstructor(Type.EmptyTypes) == null)
            {
                return kind.Type == null;
            }

            var made = (IList)Activator.CreateInstance(target);
            made.Add(kind.Make(null));
            value = made;
            return true;
        }

        return base.TryConvert(edited, target, current, out value);
    }

    protected internal override void MeetValue(object value)
    {
        var items = (value as IEnumerable)?.Cast<object>().ToList() ?? [];
        if (_listing || items.SequenceEqual(_listed, ReferenceEqualityComparer.Instance))
        {
            return;
        }

        // As many items in another list - a gradient copied for an edit: the lines stay, the one being edited with them.
        _listed.Clear();
        _listed.AddRange(items);
        if (value is IList held && items.Count > 0 && items.Count == Children.Count)
        {
            foreach (var line in Children.OfType<ListItemDefinition>())
            {
                line.List = held;
            }

            return;
        }

        _listing = true;
        try
        {
            Summary = $"{items.Count} × {ItemName()}";
            Children.Clear();
            if (value is not IList list || Binding is not Binding { Path.Path: { Length: > 0 } holder })
            {
                return;
            }

            for (var index = 0; index < items.Count; index++)
            {
                Children.Add(new ListItemDefinition(this, list, index)
                {
                    Header = index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Binding = new Binding($"{holder}[{index}]"),
                    Kinds = Kinds,
                    Builder = Builder,
                    IsExpanded = true
                });
            }
        }
        finally
        {
            _listing = false;
        }
    }

    // What an item is called: the one kind there is, else what they share.
    private string ItemName() => Kinds.Count == 1 ? Kinds[0].Name : FindCommonBase()?.Name ?? string.Empty;

    private Type FindCommonBase()
    {
        var common = Kinds.FirstOrDefault();
        while (common != null && !Kinds.All(common.IsAssignableFrom))
        {
            common = common.BaseType;
        }

        return common;
    }
}
