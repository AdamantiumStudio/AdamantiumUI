using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Adamantium.MVVM;

namespace Adamantium.UI.Core.Data;

/// <summary>The steps of a binding path: a member's name, or an index into what the step before it read - <c>Hours[0]</c>
/// is the step <c>Hours</c> and then the step <c>[0]</c>. Every reader of a path walks it through here, so a binding, a
/// grid's column and a tree's children all understand the same paths.</summary>
internal static class PathSegments
{
    /// <summary>What a collection says in <c>PropertyChanged</c> when its items change, as WPF's collections name it.</summary>
    public const string ItemsChanged = "Item[]";

    // How well a text fits a parameter: a whole number to an int above all, then any type it converts to, then a string,
    // then an object - so [5] goes to this[int] before this[DayOfWeek], and [Red] to this[Color] before this[string].
    private const int FitsInt = 4;
    private const int FitsConverted = 3;
    private const int FitsString = 2;
    private const int FitsObject = 1;

    // By type WEAKLY: a type of game code loaded to be unloaded again is not held here after its code is let go.
    private static readonly ConditionalWeakTable<Type, ConcurrentDictionary<string, PropertyAccessor>> _indexers = new();

    /// <summary>The path's steps; an index stays a step of its own, brackets included. A name left empty - <c>A..B</c>,
    /// <c>Parts[0].</c> - stays an empty step, which no type has, so the path is reported as broken there.</summary>
    public static string[] Split(string path)
    {
        if (path.IndexOf('[') < 0)
        {
            return path.Split('.');
        }

        var segments = new List<string>();
        var start = 0;
        var afterIndex = false;
        for (var i = 0; i < path.Length; i++)
        {
            if (path[i] == '.')
            {
                // Right after an index the dot starts the next name: "Parts[0].Mass" has no empty name in it.
                if (i > start || !afterIndex)
                {
                    segments.Add(path.Substring(start, i - start));
                }

                start = i + 1;
                afterIndex = false;
            }
            else if (path[i] == '[')
            {
                if (i > start)
                {
                    segments.Add(path.Substring(start, i - start));
                }

                var close = path.IndexOf(']', i);
                if (close < 0)
                {
                    // Left open: the rest is one step no type has, and the binding says so like any missing member.
                    segments.Add(path.Substring(i));
                    return segments.ToArray();
                }

                segments.Add(path.Substring(i, close - i + 1));
                // "Parts[0]Mass" lost its dot: an empty step, so the path is reported as broken there.
                if (close + 1 < path.Length && path[close + 1] is not ('.' or '['))
                {
                    segments.Add(string.Empty);
                }

                i = close;
                start = close + 1;
                afterIndex = true;
            }
        }

        if (start < path.Length || !afterIndex)
        {
            segments.Add(path.Substring(start));
        }

        return segments.ToArray();
    }

    /// <summary>Whether the step is an index, <c>[0]</c> or <c>[key]</c>; a bracket left open is not one.</summary>
    public static bool IsIndex(string segment) => segment is ['[', _, .., ']'];

    /// <summary>Whether a change a source announced under <paramref name="propertyName"/> may have changed the step: its own
    /// name, any change at all, or the items of a collection for an index.</summary>
    public static bool IsChangedBy(string segment, string propertyName) =>
        string.IsNullOrEmpty(propertyName) || propertyName == segment || (propertyName == ItemsChanged && IsIndex(segment));

    /// <summary>How the step is read and written on a <paramref name="type"/>; null when it has no such member or index.</summary>
    public static PropertyAccessor Find(Type type, string segment) =>
        IsIndex(segment)
            ? _indexers.GetValue(type, static _ => new ConcurrentDictionary<string, PropertyAccessor>())
                .GetOrAdd(segment, static (step, owner) => Indexer(owner, step), type)
            : PropertyAccessors.Find(type, segment);

    /// <summary>The step read off <paramref name="target"/>; null when the target is null, has no such step, or has one
    /// that cannot be read.</summary>
    public static object GetValue(object target, string segment) =>
        target != null && Find(target.GetType(), segment) is { CanRead: true } accessor ? accessor.GetValue(target) : null;

    // An index past the end, or a key the dictionary does not hold, reads as nothing - as a member that is not set yet
    // does - rather than throwing out of a binding.
    private static PropertyAccessor Indexer(Type type, string segment)
    {
        var whole = segment.Substring(1, segment.Length - 2).Trim();
        var texts = whole.Split(',');
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i] = texts[i].Trim();
        }

        if (type.IsArray)
        {
            return ArrayElement(type, segment, texts);
        }

        // "Smith, John" is one key to a dictionary keyed by text when no indexer takes two.
        return IndexerCall(type, segment, texts) ?? (texts.Length > 1 ? IndexerCall(type, segment, [whole]) : null);
    }

    // [2] of a list of one dimension, [1,2] of a grid of two: one whole number for each dimension.
    private static PropertyAccessor ArrayElement(Type type, string segment, string[] texts)
    {
        if (texts.Length != type.GetArrayRank())
        {
            return null;
        }

        var at = new int[texts.Length];
        for (var i = 0; i < texts.Length; i++)
        {
            if (!int.TryParse(texts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out at[i]))
            {
                return null;
            }
        }

        return new PropertyAccessor(segment, type.GetElementType(),
            target => Within((Array)target, at) ? ((Array)target).GetValue(at) : null,
            (target, value) => ((Array)target).SetValue(value, at));
    }

    // Between each dimension's own bounds: an array made with Array.CreateInstance may start at 1.
    private static bool Within(Array array, int[] at)
    {
        for (var i = 0; i < at.Length; i++)
        {
            if (at[i] < array.GetLowerBound(i) || at[i] > array.GetUpperBound(i))
            {
                return false;
            }
        }

        return true;
    }

    private static PropertyAccessor IndexerCall(Type type, string segment, string[] texts)
    {
        var own = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        // The type's own indexers first; one it has only through an interface - an explicit one - when none of its own
        // takes the texts. Such a one is only read: its setter is the interface's, and a read-only type answers it by
        // throwing.
        var indexer = Pick(own, texts, skipUntypedObject: false, out var arguments);
        var throughInterface = false;
        if (indexer == null)
        {
            indexer = Pick(InterfaceIndexers(type), texts, skipUntypedObject: HasTyped(own, texts.Length), out arguments);
            throughInterface = true;
        }

        if (indexer == null)
        {
            return null;
        }

        // A dictionary is asked whether it holds the key; a list, a string or any other sequence is bounded by its length.
        var holds = arguments.Length == 1
            ? type.GetMethod("ContainsKey", BindingFlags.Public | BindingFlags.Instance, [indexer.GetIndexParameters()[0].ParameterType])
            : null;
        var length = holds == null && arguments is [int]
            ? PropertyAccessors.Find(type, "Count") ?? PropertyAccessors.Find(type, "Length")
            : null;
        var number = arguments is [int position] ? position : 0;
        Action<object, object> set = !throughInterface && indexer.SetMethod is { IsPublic: true }
            ? (target, value) => indexer.SetValue(target, value, arguments)
            : null;

        return new PropertyAccessor(segment, indexer.PropertyType, target =>
        {
            try
            {
                if (holds != null ? holds.Invoke(target, arguments) is not true
                    : length != null && (number < 0 || length.GetValue(target) is int size && number >= size))
                {
                    return null;
                }

                return indexer.GetValue(target, arguments);
            }
            catch (TargetInvocationException exception) when (exception.InnerException is IndexOutOfRangeException
                                                              or ArgumentOutOfRangeException or KeyNotFoundException)
            {
                // A type that says nothing of its length or keys: what is not there reads as nothing all the same.
                return null;
            }
        }, set);
    }

    // The indexer whose parameters the texts fit best, by the Fits ranks; of two that fit alike, the one declared first.
    private static PropertyInfo Pick(IEnumerable<PropertyInfo> indexers, string[] texts, bool skipUntypedObject,
        out object[] bestArguments)
    {
        PropertyInfo best = null;
        bestArguments = null;
        var bestScore = 0;
        foreach (var indexer in indexers)
        {
            var parameters = indexer.GetIndexParameters();
            if (parameters.Length != texts.Length || indexer.GetMethod is not { IsPublic: true })
            {
                continue;
            }

            var arguments = new object[texts.Length];
            var score = 0;
            for (var i = 0; i < texts.Length && score >= 0; i++)
            {
                var fit = Fit(texts[i], parameters[i].ParameterType, skipUntypedObject, out arguments[i]);
                score = fit == 0 ? -1 : score + fit;
            }

            if (score > bestScore)
            {
                best = indexer;
                bestArguments = arguments;
                bestScore = score;
            }
        }

        return best;
    }

    // How well a text fits a parameter, and the value it gives it; 0 when it does not fit at all.
    private static int Fit(string text, Type wanted, bool skipUntypedObject, out object value)
    {
        value = text;
        if (wanted == typeof(string))
        {
            return FitsString;
        }

        if (wanted == typeof(object))
        {
            // IDictionary's this[object] beside the type's typed indexer would take a misspelled key and read nothing,
            // where the typed one says the key is wrong.
            return skipUntypedObject ? 0 : FitsObject;
        }

        if (wanted == typeof(int))
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            {
                return 0;
            }

            value = number;
            return FitsInt;
        }

        return TryConvert(text, wanted, out value) ? FitsConverted : 0;
    }

    private static bool HasTyped(PropertyInfo[] own, int count)
    {
        foreach (var property in own)
        {
            var parameters = property.GetIndexParameters();
            if (parameters.Length == count && Array.TrueForAll(parameters, parameter => parameter.ParameterType != typeof(object)))
            {
                return true;
            }
        }

        return false;
    }

    // Read through the interface, an explicit implementation is reached too: a dictionary only as IReadOnlyDictionary.
    private static IEnumerable<PropertyInfo> InterfaceIndexers(Type type)
    {
        foreach (var face in type.GetInterfaces())
        {
            foreach (var property in face.GetProperties())
            {
                if (property.GetIndexParameters().Length > 0)
                {
                    yield return property;
                }
            }
        }
    }

    // The text as the parameter's type, written the invariant way: an enum by a name it defines (several only for flags),
    // a number, a date, a Guid, a TimeSpan, or whatever a type's own TypeConverter makes of it. A key is never null: no
    // indexer is asked for a null key.
    private static bool TryConvert(string text, Type wanted, out object value)
    {
        value = null;
        var type = Nullable.GetUnderlyingType(wanted) ?? wanted;
        try
        {
            if (type.IsEnum)
            {
                // Names joined by commas are OR-ed together: one value for flags, another key altogether otherwise.
                var flags = type.IsDefined(typeof(FlagsAttribute), false);
                return (flags || !text.Contains(',')) && Enum.TryParse(type, text, out value)
                       && (flags || Enum.IsDefined(type, value));
            }

            if (type.IsPrimitive || type == typeof(decimal) || type == typeof(DateTime))
            {
                value = Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
                return true;
            }

            if (type == typeof(Guid))
            {
                if (!Guid.TryParse(text, out var guid))
                {
                    return false;
                }

                value = guid;
                return true;
            }

            if (type == typeof(TimeSpan))
            {
                if (!TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var span))
                {
                    return false;
                }

                value = span;
                return true;
            }

            if (ConverterOf(type) is { } converter && converter.CanConvertFrom(typeof(string)))
            {
                value = converter.ConvertFromInvariantString(text);
                return value != null;
            }

            return false;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A type may refuse the text any way it likes: this indexer simply does not take it.
            value = null;
            return false;
        }
    }

    // A type of code loaded to be unloaded again is asked for the converter it names itself, made here and not kept:
    // TypeDescriptor would remember the type. Any other type, through TypeDescriptor, which knows the built-in ones.
    private static TypeConverter ConverterOf(Type type)
    {
        if (!type.Assembly.IsCollectible)
        {
            return TypeDescriptor.GetConverter(type);
        }

        return type.GetCustomAttribute<TypeConverterAttribute>() is { ConverterTypeName: { Length: > 0 } name }
               && Type.GetType(name) is { } converterType && Activator.CreateInstance(converterType) is TypeConverter converter
            ? converter
            : null;
    }
}
