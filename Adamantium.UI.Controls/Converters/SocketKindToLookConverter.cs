using System;
using System.Collections;
using System.Globalization;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls.Converters;

/// <summary>A socket's kind into one part of its look, from the application's <see cref="NodeGraph.SocketKinds"/>
/// table. The parameter is the pin property being fed; an unknown or empty kind leaves that property at its default.
/// </summary>
internal class SocketKindToLookConverter : IValueConverter
{
    private readonly IEnumerable _kinds;

    public SocketKindToLookConverter(IEnumerable kinds) => _kinds = kinds;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (Find(value) is not { } entry) return AdamantiumProperty.UnsetValue;

        if (ReferenceEquals(parameter, CanvasNodePin.ShapeProperty)) return entry.Shape;
        if (ReferenceEquals(parameter, CanvasNodePin.WireThicknessProperty)) return Math.Max(0, entry.WireThickness);
        if (ReferenceEquals(parameter, CanvasNodePin.WireDashProperty)) return entry.WireDash;

        // The kind's brush itself, shared by its pins: nothing edits a pin's color in place.
        return entry.Color ?? AdamantiumProperty.UnsetValue;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        AdamantiumProperty.UnsetValue;

    private ICanvasSocketKind Find(object value)
    {
        if (_kinds == null || value is not string kind || string.IsNullOrEmpty(kind)) return null;

        foreach (var item in _kinds)
        {
            if (item is ICanvasSocketKind entry && entry.Kind == kind) return entry;
        }

        return null;
    }
}
