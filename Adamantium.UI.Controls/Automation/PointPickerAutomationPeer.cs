using System;
using System.Globalization;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="PointPicker"/>: its value is the point chosen as <c>x, y</c> - shares of the
/// picture's width and height, invariant culture - empty for none, set the same way; invoked, the point is activated.
/// </summary>
public class PointPickerAutomationPeer : UIComponentAutomationPeer, IValueProvider, IInvokeProvider
{
    public PointPickerAutomationPeer(PointPicker owner) : base(owner)
    {
    }

    private PointPicker Picker => (PointPicker)Owner;

    public override AutomationControlType ControlType => AutomationControlType.Custom;

    public string Value => Picker.Point is { } point
        ? string.Create(CultureInfo.InvariantCulture, $"{point.X:0.######}, {point.Y:0.######}")
        : string.Empty;

    public bool IsReadOnly => false;

    public void SetValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Picker.SetCurrentValue(PointPicker.PointProperty, null);
            return;
        }

        var parts = value.Split(',');
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            || x is not (>= 0 and <= 1) || y is not (>= 0 and <= 1))
        {
            throw new FormatException($"'{value}' is no point: x, y - each nought to one.");
        }

        Picker.SetCurrentValue(PointPicker.PointProperty, new Vector2<double>(x, y));
    }

    public void Invoke() => Picker.Activate();
}
