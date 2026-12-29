using System.Globalization;
using System.Linq;
using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="CurveEditor"/>: its value is the curve's values with spaces between, invariant
/// culture, set the same way - as many as there are.</summary>
public class CurveEditorAutomationPeer : UIComponentAutomationPeer, IValueProvider
{
    public CurveEditorAutomationPeer(CurveEditor owner) : base(owner)
    {
    }

    private CurveEditor Editor => (CurveEditor)Owner;

    public override AutomationControlType ControlType => AutomationControlType.Custom;

    public string Value => Editor.Values is { } values
        ? string.Join(' ', values.Select(static value => value.ToString("0.######", CultureInfo.InvariantCulture)))
        : string.Empty;

    public bool IsReadOnly => !Editor.IsEnabled;

    public void SetValue(string value)
    {
        var parts = (value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != (Editor.Values?.Count ?? 0))
            throw new FormatException($"'{value}' is no curve of {Editor.Values?.Count ?? 0} values.");

        var values = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])
                || !(values[i] >= Editor.Minimum && values[i] <= Editor.Maximum))
                throw new FormatException(
                    $"'{parts[i]}' is no value from {Editor.Minimum} to {Editor.Maximum}.");
        }

        Editor.SetCurrentValue(CurveEditor.ValuesProperty, values);
    }
}
