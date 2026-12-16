using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls;

/// <summary>An element's inspector as a live visual tree explorer shows it: a section per type that declares its
/// properties, most derived first, then one of its data context; an object held is one line, never opened.</summary>
public class ElementPropertiesBuilder : PropertyDefinitionBuilder
{
    /// <inheritdoc />
    /// <remarks>A value with no editor of its own opens into lines that write it; an object never: an element held, a
    /// cursor or a context is a line of text.</remarks>
    protected override bool Opens(Type type, int depth) => type.IsValueType && base.Opens(type, depth);

    /// <inheritdoc />
    /// <remarks>A list of the objects that make up its look and motion - transitions, a gradient's stops; not of elements,
    /// nor of plain values.</remarks>
    protected override bool ListsItems(Type type) =>
        typeof(System.Collections.IList).IsAssignableFrom(type) && !typeof(IUIComponent).IsAssignableFrom(type);

    /// <inheritdoc />
    /// <remarks>An object an element holds as a value of its look - an aura, a shadow, an easing - that some kind can be
    /// made of; not an element, a list, text markup reads, or any object at all.</remarks>
    protected override bool ChoosesKind(Type type) =>
        (type.IsClass || type.IsInterface) && type != typeof(string) && type != typeof(object)
        && !typeof(IUIComponent).IsAssignableFrom(type) && !typeof(System.Collections.IEnumerable).IsAssignableFrom(type)
        && type.GetCustomAttribute<Adamantium.Core.TypeParsing.TypeParserAttribute>() == null && ListKinds(type).Count > 0;

    /// <inheritdoc />
    protected override IReadOnlyList<PropertySection> BuildSectionsFor(object target)
    {
        if (target is not IAdamantiumComponent)
        {
            return base.BuildSectionsFor(target);
        }

        var type = target.GetType();
        var wrappers = FindWrappers(type);
        // One line per name: an attached property registered under a public one's name is read through the same wrapper.
        var registered = AdamantiumPropertyMap.GetRegistered(type).DistinctBy(property => property.Name).ToList();
        var sections = new List<PropertySection>();
        for (var declaring = type; declaring != null; declaring = declaring.BaseType)
        {
            var section = new PropertySection
            {
                Header = declaring.Name, Category = declaring.Name, Target = target, IsExpanded = true
            };

            foreach (var property in registered)
            {
                if (wrappers.TryGetValue(property.Name, out var wrapper) && wrapper.DeclaringType == declaring
                    && Describe(wrapper) is { } definition)
                {
                    definition.Header = property.Name;
                    section.Properties.Add(definition);
                }
            }

            if (section.Properties.Count > 0)
            {
                sections.Add(section);
            }
        }

        if (target is IFundamentalUIComponent { DataContext: { } data } && BuildDataSection(target, data) is { } held)
        {
            sections.Add(held);
        }

        return sections;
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

    // What the data context holds, headed by its type, each line read through the element's DataContext.
    private PropertySection BuildDataSection(object element, object data)
    {
        var section = new PropertySection
        {
            Header = $"{nameof(IFundamentalUIComponent.DataContext)} · {data.GetType().Name}",
            Category = nameof(IFundamentalUIComponent.DataContext), Target = element, IsExpanded = true
        };

        foreach (var property in ListProperties(data.GetType()))
        {
            if (Describe(property) is { } definition)
            {
                definition.Header = property.Name;
                ReadThrough(nameof(IFundamentalUIComponent.DataContext), definition);
                section.Properties.Add(definition);
            }
        }

        return section.Properties.Count > 0 ? section : null;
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
