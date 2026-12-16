using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>An object held by the property - an aura, a shadow, a brush - chosen by its kind on its own line and opened
/// into the lines of the kind it is: none makes it nothing, another kind makes one anew.</summary>
public class ObjectProperty : CompositeProperty
{
    private DataTemplate _editor;
    private Type _listed;
    private bool _locked;

    /// <summary>The kinds a value can be made of: the concrete types the property takes.</summary>
    public IReadOnlyList<Type> Kinds { get; set; } = [];

    /// <summary>What lists the lines of the kind held: the kind is known only once a value is, long after the line was
    /// built, so the builder that built it lists them then.</summary>
    public PropertyDefinitionBuilder Builder { get; set; }

    protected internal override bool EditsWhole => true;

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Choice() });

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        // Filled once shown in a grid, whose words name the choices.
        if (editor is not DropDown drop || FindGrid(editor) is not { } grid)
        {
            return;
        }

        var none = MakeEmptyChoice(grid);
        var choices = ListChoices(value, grid, none);
        drop.ItemsSource = choices;
        drop.SelectedItem = value == null ? none : choices.FirstOrDefault(choice => choice.Type == value.GetType());
    }

    protected internal override object ReadEditor(IUIComponent editor) => (editor as DropDown)?.SelectedItem as ObjectKind;

    protected internal override bool TryConvert(object edited, Type target, object current, out object value)
    {
        if (edited is ObjectKind kind)
        {
            value = kind.Make(current);
            return true;
        }

        return base.TryConvert(edited, target, current, out value);
    }

    protected internal override void MeetValue(object value)
    {
        var kind = value?.GetType();
        var locked = value != null && IsLocked(value);
        if (kind == _listed && locked == _locked)
        {
            return;
        }

        _listed = kind;
        _locked = locked;
        Summary = kind?.Name;
        Children.Clear();
        if (kind == null || Builder == null || Binding is not Binding { Path.Path: { Length: > 0 } holder })
        {
            return;
        }

        // A component's own registered properties only: its plumbing - the parent it inherits from - is no part of it.
        var registered = typeof(IAdamantiumComponent).IsAssignableFrom(kind)
            ? AdamantiumPropertyMap.GetRegistered(kind).Select(property => property.Name).ToHashSet(StringComparer.Ordinal)
            : null;
        foreach (var line in Builder.Build(kind).Where(line => !line.IsReadOnly && Belongs(line, registered)))
        {
            ReadThrough(holder, line);
            line.IsReadOnly = locked;
            Children.Add(line);
        }
    }

    /// <summary>The choice that holds no object: nothing, here.</summary>
    protected virtual ObjectKind MakeEmptyChoice(PropertyGrid grid) => new(grid.NoneText, null, _ => null);

    /// <summary>The grid showing <paramref name="editor"/>, whose words the choices are named in.</summary>
    protected static PropertyGrid FindGrid(IUIComponent editor)
    {
        for (var node = editor; node != null; node = node.VisualParent)
        {
            if (node is PropertyGrid grid)
            {
                return grid;
            }
        }

        return null;
    }

    /// <summary>Whether the value held is not this line's to change - shared, frozen - so its lines only show it and a
    /// copy of its own is offered.</summary>
    protected virtual bool IsLocked(object value) => false;

    /// <summary>An object of its own, the same as <paramref name="value"/>, which the line can change.</summary>
    protected virtual object CopyOf(object value) => value;

    /// <summary>A new value of <paramref name="kind"/> in place of <paramref name="current"/>: made by its parameterless
    /// constructor; a kind may carry over what the two share.</summary>
    protected virtual object MakeAnew(Type kind, object current) => Activator.CreateInstance(kind);

    // A copy of its own first where the value held is locked, then nothing, then each kind.
    private List<ObjectKind> ListChoices(object value, PropertyGrid grid, ObjectKind none)
    {
        var choices = new List<ObjectKind>();
        if (value != null && IsLocked(value))
        {
            choices.Add(new ObjectKind(grid.OwnCopyText, null, CopyOf));
        }

        choices.Add(none);
        foreach (var kind in Kinds)
        {
            choices.Add(new ObjectKind(kind.Name, kind, current => MakeAnew(kind, current)));
        }

        return choices;
    }

    // A list it holds belongs too, registered or not: its items are what it is made of - a gradient's stops.
    private static bool Belongs(PropertyDefinition line, HashSet<string> registered) =>
        registered == null || line is ListProperty
                           || line.Binding is Binding { Path.Path: { } member } && registered.Contains(member);

    // The line and the lines under it read through the property that holds the object.
    private static void ReadThrough(string holder, PropertyDefinition line)
    {
        if (line.Binding is Binding { Path.Path: { Length: > 0 } member })
        {
            line.Binding = new Binding($"{holder}.{member}");
        }

        foreach (var child in line.Children)
        {
            ReadThrough(holder, child);
        }
    }
}
