using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls;

/// <summary>Builds inspector definitions from a type by reflection, one section per <c>[Category]</c>. Its output is the
/// same definitions markup would declare; separate from the grid so it can be replaced.</summary>
public class PropertyDefinitionBuilder
{
    private readonly ConditionalWeakTable<Type, StrongBox<object>> _pristine = new();
    private readonly Dictionary<Type, IReadOnlyList<Type>> _kinds = new();
    private List<Type> _madeTypes;

    /// <summary>How deep a nested object is opened into properties of its own. One level by default: a transform inside
    /// a component is worth showing, a whole object graph is not - and a cycle would never end.</summary>
    public int MaxDepth { get; set; } = 1;

    /// <summary>Properties to leave out whatever their attributes say - an escape hatch for a type you do not own.</summary>
    public HashSet<string> Skip { get; } = new(StringComparer.Ordinal);

    /// <summary>One section per object, named by its type - which for an entity's components is one section per
    /// component, the shape every inspector of that kind has.</summary>
    public IReadOnlyList<PropertySection> BuildSections(IEnumerable<object> targets)
    {
        var sections = new List<PropertySection>();
        if (targets == null) return sections;

        foreach (var target in targets)
        {
            if (target != null) sections.AddRange(BuildSectionsFor(target));
        }

        return sections;
    }

    /// <summary>The sections of one object: here one, named by its type, its properties found by reflection.</summary>
    protected virtual IReadOnlyList<PropertySection> BuildSectionsFor(object target)
    {
        var section = new PropertySection
        {
            Header = Caption(target.GetType().Name),
            Category = target.GetType().Name,
            Target = target,
            IsExpanded = true
        };

        foreach (var definition in Build(target.GetType())) section.Properties.Add(definition);
        return [section];
    }

    /// <summary>The sections a single type asks for: one per <c>[Category]</c>, or one for everything when the type
    /// names no categories.</summary>
    public IReadOnlyList<PropertySection> BuildSections(Type type, object target = null)
    {
        var sections = new List<PropertySection>();
        if (type == null) return sections;

        foreach (var group in ListProperties(type).GroupBy(CategoryOf))
        {
            var section = new PropertySection
            {
                Header = Caption(group.Key ?? type.Name),
                Category = group.Key,
                Target = target,
                IsExpanded = true
            };

            foreach (var property in group)
            {
                if (DefinitionFor(property, 0) is { } definition) section.Properties.Add(definition);
            }

            if (section.Properties.Count > 0) sections.Add(section);
        }

        return sections;
    }

    /// <summary>The definitions a type asks for, flat - categories ignored.</summary>
    public IReadOnlyList<PropertyDefinition> Build(Type type)
    {
        var definitions = new List<PropertyDefinition>();
        if (type == null) return definitions;

        foreach (var property in ListProperties(type))
        {
            if (DefinitionFor(property, 0) is { } definition) definitions.Add(definition);
        }

        return definitions;
    }

    /// <summary>The properties of <paramref name="type"/> an inspector shows: public, readable, not indexed, browsable
    /// and not in <see cref="Skip"/>.</summary>
    protected IEnumerable<PropertyInfo> ListProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .Where(p => p.CanRead)
            .Where(p => !Skip.Contains(p.Name))
            .Where(p => p.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false);

    /// <summary>Whether an object of <paramref name="type"/> at <paramref name="depth"/> is opened into lines of its own:
    /// while there is depth left (<see cref="MaxDepth"/>).</summary>
    protected virtual bool Opens(Type type, int depth) => depth < MaxDepth && !type.IsPrimitive;

    /// <summary>Whether a property of <paramref name="type"/> is an object line - its kind chosen, then opened into the
    /// lines of the kind held - instead of lines fixed by the type. None here.</summary>
    protected virtual bool ChoosesKind(Type type) => false;

    /// <summary>Whether a property of <paramref name="type"/> is a list line - items added by kind and taken out - when its
    /// items are objects some kind makes. None here.</summary>
    protected virtual bool ListsItems(Type type) => false;

    // The type of the items a list holds: T of the IList<T> it is.
    private static Type ItemTypeOf(Type list) =>
        list.GetInterfaces().Append(list)
            .FirstOrDefault(face => face.IsGenericType && face.GetGenericTypeDefinition() == typeof(IList<>))
            ?.GetGenericArguments()[0];

    /// <summary>The kinds a value of <paramref name="declared"/> can be made of: the public concrete types of the loaded
    /// assemblies it takes that a parameterless constructor makes, but those marked <c>[Browsable(false)]</c>.</summary>
    protected internal IReadOnlyList<Type> ListKinds(Type declared)
    {
        if (!_kinds.TryGetValue(declared, out var kinds))
        {
            kinds = ListMadeTypes().Where(declared.IsAssignableFrom).OrderBy(kind => kind.Name, StringComparer.Ordinal).ToList();
            _kinds.Add(declared, kinds);
        }

        return kinds;
    }

    // Every public concrete type a parameterless constructor makes, read once from the assemblies loaded.
    private List<Type> ListMadeTypes()
    {
        if (_madeTypes != null) return _madeTypes;

        _madeTypes = [];
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic))
        {
            Type[] types;
            try
            {
                types = assembly.GetExportedTypes();
            }
            catch (ReflectionTypeLoadException partly)
            {
                // An assembly with a type that will not load still offers those that do.
                types = partly.Types.Where(type => type != null).ToArray();
            }

            _madeTypes.AddRange(types.Where(type => type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }
                                                    && type.GetConstructor(Type.EmptyTypes) != null
                                                    && type.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false));
        }

        return _madeTypes;
    }

    /// <summary>The line of one property, bound by its name; null for one an inspector cannot show.</summary>
    protected PropertyDefinition Describe(PropertyInfo property) => DefinitionFor(property, 0);

    private PropertyDefinition DefinitionFor(PropertyInfo property, int depth)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        var definition = Create(property.Name, type, depth);
        if (definition == null) return null;

        definition.Header = property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? Caption(property.Name);
        definition.Binding = new Binding(property.Name);
        definition.Description = property.GetCustomAttribute<DescriptionAttribute>()?.Description;

        // A property with no setter is read-only whatever anything else says - the inspector must not offer an edit
        // that cannot land. And one that ALREADY said it cannot be edited (an object shown as text because there was
        // no depth left to open it) keeps that: a writable property does not make a line that has no editor editable.
        definition.IsReadOnly |= definition.WritesThroughSetter && (!property.CanWrite || property.SetMethod is not { IsPublic: true })
                                || property.GetCustomAttribute<ReadOnlyAttribute>()?.IsReadOnly == true;

        if (!definition.IsReadOnly) ReadDefault(definition, property);
        if (definition is CompositeDefinition { EditsWhole: false, HasDefault: true, DefaultValue: { } held })
        {
            GiveDefaults(definition.Children, held, property.Name.Length + 1);
        }

        return definition;
    }

    private static void GiveDefaults(IEnumerable<PropertyDefinition> lines, object held, int start)
    {
        foreach (var line in lines)
        {
            if (!line.IsReadOnly && line.Binding is Binding { Path.Path: { } path }
                && BoundValue.TryReadOnce(held, new Binding(path[start..]), out var value, out _))
            {
                line.DefaultValue = value;
            }

            GiveDefaults(line.Children, held, start);
        }
    }

    /// <summary>Gives <paramref name="definition"/> its default: the value on a fresh instance; a type without a
    /// parameterless constructor gets none.</summary>
    protected virtual void ReadDefault(PropertyDefinition definition, PropertyInfo property)
    {
        if (property.DeclaringType is not { } owner) return;

        if (!_pristine.TryGetValue(owner, out var cached))
        {
            object made;
            try
            {
                made = owner.GetConstructor(Type.EmptyTypes) != null ? Activator.CreateInstance(owner) : null;
            }
            catch
            {
                made = null;   // a constructor that needs the world is not a source of defaults
            }

            cached = new StrongBox<object>(made);
            _pristine.AddOrUpdate(owner, cached);
        }

        var sample = cached.Value;
        if (sample == null) return;

        try
        {
            definition.DefaultValue = property.GetValue(sample);
        }
        catch
        {
            // a getter that throws on an object nothing has been done to says nothing about a default either
        }
    }

    private PropertyDefinition Create(string name, Type type, int depth)
    {
        if (type == typeof(string)) return new StringDefinition();
        if (type == typeof(bool)) return new BooleanDefinition();
        if (type.IsEnum) return new SelectorDefinition { EnumType = type };
        if (IsNumber(type)) return Number(type);
        if (DateTimeValues.IsDate(type)) return new DateTimeDefinition { Format = DateTimeValues.FormatFor(type) };
        if (type == typeof(TimeSpan)) return new DurationDefinition();
        if (type == typeof(Color)) return new ColorDefinition();
        if (typeof(Brush).IsAssignableFrom(type))
            return new BrushDefinition { Kinds = ListKinds(type), Builder = this, IsExpanded = true };
        if (type == typeof(Thickness)) return new ThicknessDefinition();
        if (type == typeof(CornerRadius)) return new CornerRadiusDefinition();
        if (ListsItems(type) && ItemTypeOf(type) is { } item && ListKinds(item) is { Count: > 0 } items)
            return new ListDefinition { Kinds = items, Builder = this, IsExpanded = true };
        if (ChoosesKind(type)) return new ObjectDefinition { Kinds = ListKinds(type), Builder = this, IsExpanded = true };

        // Anything else is an object: opened into lines of its own while there is depth left, and shown as plain text
        // when there is not. Text rather than nothing, because "Material: Steel" still tells the reader something.
        if (!Opens(type, depth)) return new StringDefinition { IsReadOnly = true };

        var composite = new CompositeDefinition();
        foreach (var child in DescribeParts(type, depth + 1))
        {
            // The child's binding reads the nested object, so its path has to be qualified by the property that holds
            // it - "Position" plus "X" is what reads "Position.X" off the target.
            if (child.Binding is Binding inner && inner.Path?.Path is { Length: > 0 } member)
                child.Binding = new Binding($"{name}.{member}");

            composite.Children.Add(child);
        }

        return composite.Children.Count > 0 ? composite : new StringDefinition { IsReadOnly = true };
    }

    private IEnumerable<PropertyDefinition> DescribeParts(Type type, int depth)
    {
        // A value made of public fields is those and what can be written: a vector's X and Y, not its IsZero.
        var fields = type.IsValueType ? type.GetFields(BindingFlags.Public | BindingFlags.Instance) : [];
        var properties = ListProperties(type).Where(property => fields.Length == 0 || property.SetMethod is { IsPublic: true });
        return fields.Where(field => !Skip.Contains(field.Name))
            .Where(field => field.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false)
            .Select(field => DefinitionFor(field, depth))
            .Concat(properties.Select(property => DefinitionFor(property, depth)))
            .Where(part => part != null);
    }

    private PropertyDefinition DefinitionFor(FieldInfo field, int depth)
    {
        var definition = Create(field.Name, Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType, depth);
        definition.Header = Caption(field.Name);
        definition.Binding = new Binding(field.Name);
        definition.IsReadOnly |= field.IsInitOnly || field.GetCustomAttribute<ReadOnlyAttribute>()?.IsReadOnly == true;
        return definition;
    }

    private static NumericDefinition Number(Type type)
    {
        var integral = type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte)
                       || type == typeof(sbyte) || type == typeof(uint) || type == typeof(ulong)
                       || type == typeof(ushort);

        return new NumericDefinition
        {
            Decimals = integral ? 0 : 3,
            Step = integral ? 1 : 0.1,
            Minimum = type == typeof(byte) || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort)
                ? 0
                : Double.MinValue
        };
    }

    private static bool IsNumber(Type type) =>
        type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte)
        || type == typeof(sbyte) || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort)
        || type == typeof(float) || type == typeof(double) || type == typeof(decimal);

    private static string CategoryOf(PropertyInfo property) => property.GetCustomAttribute<CategoryAttribute>()?.Category;

    // "IsEnabled" reads as "Is Enabled" in an inspector, the way every other one shows it.
    private static string Caption(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;

        var text = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) text.Append(' ');
            text.Append(name[i]);
        }

        return text.ToString();
    }
}
