using System;
using System.Globalization;
using Adamantium.ECS;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Sandbox.Converters;

/// <summary>An entity's owner: shown while the entity hangs under one, collapsed for a root of its scene.</summary>
public class AttachedVisibilityConverter : ValueConverter
{
    public override object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Entity ? Visibility.Visible : Visibility.Collapsed;

    public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("Whether a light is attached is not set by the plate.");
}
