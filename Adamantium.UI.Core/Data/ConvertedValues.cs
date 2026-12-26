using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Adamantium.UI.Core.Data;

/// <summary>A loop's converted values, weakly keyed by the source object: one instance per item across rebinds,
/// converted again when the raw input or the converter changes. ONE entry per slot, the converter stored in it rather than
/// in the key: a converter made per element handed every realized element a new key, and each source held every brush
/// ever converted for it - thousands a visit. The loop's thread's only: each instance converts for itself.</summary>
internal sealed class ConvertedValues
{
    private readonly ConditionalWeakTable<object,
        Dictionary<(Type, string, object, CultureInfo), (IValueConverter Converter, object Raw, object Converted)>> _bySource = new();

    /// <summary>What <paramref name="converter"/> makes of <paramref name="raw"/>, read from <paramref name="source"/>'s
    /// <paramref name="property"/>: the value converted before when nothing it was made from changed.</summary>
    public object Convert(object source, string property, IValueConverter converter, object raw, Type targetType,
        object parameter, CultureInfo culture)
    {
        var cache = _bySource.GetOrCreateValue(source);
        var key = (targetType, property, parameter, culture);
        if (cache.TryGetValue(key, out var entry) && ReferenceEquals(entry.Converter, converter) && Equals(entry.Raw, raw))
            return entry.Converted;

        var converted = converter.Convert(raw, targetType, parameter, culture);
        cache[key] = (converter, raw, converted);
        return converted;
    }
}
