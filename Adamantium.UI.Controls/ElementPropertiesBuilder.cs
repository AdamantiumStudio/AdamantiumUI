using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls;

/// <summary>Builds the inspector of an element as a live visual tree explorer shows it: its registered properties grouped
/// by the type that declares them, its own type first, then what its data context holds.</summary>
public class ElementPropertiesBuilder : PropertyDefinitionBuilder
{
    /// <inheritdoc />
    protected override PropertySection BuildSection(object target)
    {
        if (target is not IAdamantiumComponent)
        {
            return base.BuildSection(target);
        }

        var type = target.GetType();
        var section = new PropertySection { Header = type.Name, Category = type.Name, Target = target, IsExpanded = true };
        var wrappers = FindWrappers(type);
        var first = true;
        for (var declaring = type; declaring != null; declaring = declaring.BaseType)
        {
            var group = new CompositeProperty { Header = declaring.Name, IsExpanded = first };
            foreach (var property in AdamantiumPropertyMap.GetRegistered(type))
            {
                if (wrappers.TryGetValue(property.Name, out var wrapper) && wrapper.DeclaringType == declaring
                    && Describe(wrapper) is { } definition)
                {
                    definition.Header = property.Name;
                    group.Children.Add(definition);
                }
            }

            if (group.Children.Count > 0)
            {
                section.Properties.Add(group);
                first = false;
            }
        }

        if (target is IFundamentalUIComponent { DataContext: { } data } && BuildDataGroup(data) is { } held)
        {
            section.Properties.Add(held);
        }

        return section;
    }

    /// <inheritdoc />
    /// <remarks>None for an element: a fresh one is not made to read them off, which for a window would open one.
    /// </remarks>
    protected override void ReadDefault(PropertyDefinition definition, PropertyInfo property)
    {
    }

    // The public property each registered one is read and written through, by name: the most derived where one hides another.
    private Dictionary<string, PropertyInfo> FindWrappers(Type type)
    {
        var wrappers = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
        foreach (var property in ListProperties(type))
        {
            if (!wrappers.TryGetValue(property.Name, out var found)
                || CountAncestors(property.DeclaringType) > CountAncestors(found.DeclaringType))
            {
                wrappers[property.Name] = property;
            }
        }

        return wrappers;
    }

    private static int CountAncestors(Type type)
    {
        var depth = 0;
        for (var at = type; at != null; at = at.BaseType)
        {
            depth++;
        }

        return depth;
    }

    // What the data context holds, by its own type, each line read through the element's DataContext.
    private CompositeProperty BuildDataGroup(object data)
    {
        var group = new CompositeProperty
        {
            Header = nameof(IFundamentalUIComponent.DataContext), Summary = data.GetType().Name, IsExpanded = true
        };

        foreach (var property in ListProperties(data.GetType()))
        {
            if (Describe(property) is { } definition)
            {
                definition.Header = property.Name;
                ReadThrough(nameof(IFundamentalUIComponent.DataContext), definition);
                group.Children.Add(definition);
            }
        }

        return group.Children.Count > 0 ? group : null;
    }

    // The line and the lines under it bound through the element's property named so.
    private static void ReadThrough(string holder, PropertyDefinition definition)
    {
        if (definition.Binding is Binding { Path.Path: { Length: > 0 } member })
        {
            definition.Binding = new Binding($"{holder}.{member}");
        }

        foreach (var child in definition.Children)
        {
            ReadThrough(holder, child);
        }
    }
}
