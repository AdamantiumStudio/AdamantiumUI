using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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

    // By type WEAKLY: a type of game code loaded to be unloaded again is not held here after its code is let go.
    private static readonly ConditionalWeakTable<Type, ConcurrentDictionary<string, PropertyAccessor>> _indexers = new();

    /// <summary>The path's steps; an index stays a step of its own, brackets included.</summary>
    public static string[] Split(string path)
    {
        if (path.IndexOf('[') < 0)
        {
            return path.Split('.');
        }

        var segments = new List<string>();
        var start = 0;
        for (var i = 0; i < path.Length; i++)
        {
            if (path[i] == '.')
            {
                AddName(path, start, i, segments);
                start = i + 1;
            }
            else if (path[i] == '[')
            {
                AddName(path, start, i, segments);
                var close = path.IndexOf(']', i);
                if (close < 0)
                {
                    // Left open: the rest is one step no type has, and the binding says so like any missing member.
                    segments.Add(path.Substring(i));
                    return segments.ToArray();
                }

                segments.Add(path.Substring(i, close - i + 1));
                i = close;
                start = close + 1;
            }
        }

        AddName(path, start, path.Length, segments);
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

    /// <summary>The step read off <paramref name="target"/>; null when the target is null or has no such step.</summary>
    public static object GetValue(object target, string segment) =>
        target == null ? null : Find(target.GetType(), segment)?.GetValue(target);

    private static void AddName(string path, int start, int end, List<string> segments)
    {
        if (end > start)
        {
            segments.Add(path.Substring(start, end - start));
        }
    }

    // An index past the end, or a key the dictionary does not hold, reads as nothing - as a member that is not set yet
    // does - rather than throwing out of a binding.
    private static PropertyAccessor Indexer(Type type, string segment)
    {
        var text = segment.Substring(1, segment.Length - 2).Trim();
        var isNumber = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number);

        if (type.IsArray)
        {
            if (!isNumber || type.GetArrayRank() != 1)
            {
                return null;
            }

            return new PropertyAccessor(segment, type.GetElementType(),
                target => number >= 0 && number < ((Array)target).Length ? ((Array)target).GetValue(number) : null,
                (target, value) => ((Array)target).SetValue(value, number));
        }

        if (Pick(type, text, isNumber, number, out var key) is not { } indexer)
        {
            return null;
        }

        var arguments = new[] { key };
        // A dictionary is asked whether it holds the key; a list, a string or any other sequence is bounded by its length.
        var holds = type.GetMethod("ContainsKey", BindingFlags.Public | BindingFlags.Instance, [key.GetType()]);
        var length = holds == null && key is int
            ? PropertyAccessors.Find(type, "Count") ?? PropertyAccessors.Find(type, "Length")
            : null;
        Action<object, object> set = indexer.SetMethod is { IsPublic: true }
            ? (target, value) => indexer.SetValue(target, value, arguments)
            : null;

        return new PropertyAccessor(segment, indexer.PropertyType, target =>
        {
            if (holds != null ? holds.Invoke(target, arguments) is not true
                : length != null && (number < 0 || length.GetValue(target) is int size && number >= size))
            {
                return null;
            }

            try
            {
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

    // The type's indexer the text can be given to: one taking an int for a number, else one taking a string, else one
    // taking a type the text converts to (an enum, say).
    private static PropertyInfo Pick(Type type, string text, bool isNumber, int number, out object key)
    {
        key = null;
        PropertyInfo byString = null;
        PropertyInfo byOther = null;
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var parameters = property.GetIndexParameters();
            if (parameters.Length != 1 || property.GetMethod is not { IsPublic: true })
            {
                continue;
            }

            var parameterType = parameters[0].ParameterType;
            if (parameterType == typeof(int) && isNumber)
            {
                key = number;
                return property;
            }

            if (parameterType == typeof(string))
            {
                byString ??= property;
            }
            else
            {
                byOther ??= property;
            }
        }

        if (byString != null)
        {
            key = text;
            return byString;
        }

        if (byOther == null)
        {
            return null;
        }

        var wanted = byOther.GetIndexParameters()[0].ParameterType;
        try
        {
            key = wanted.IsEnum ? Enum.Parse(wanted, text) : Convert.ChangeType(text, wanted, CultureInfo.InvariantCulture);
            return byOther;
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or ArgumentException or OverflowException)
        {
            return null;
        }
    }
}
