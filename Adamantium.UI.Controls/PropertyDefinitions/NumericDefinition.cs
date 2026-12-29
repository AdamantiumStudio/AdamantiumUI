using Adamantium.Localization;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A number, with the bounds and the step the property actually has - which is why they live here and not in
/// the template: a rotation is 0..360 and a scale is not.</summary>
public class NumericDefinition : PropertyDefinition
{
    public static readonly AdamantiumProperty MinimumProperty = AdamantiumProperty.Register(nameof(Minimum),
        typeof(Double), typeof(NumericDefinition), new PropertyMetadata(Double.MinValue));

    public static readonly AdamantiumProperty MaximumProperty = AdamantiumProperty.Register(nameof(Maximum),
        typeof(Double), typeof(NumericDefinition), new PropertyMetadata(Double.MaxValue));

    public static readonly AdamantiumProperty StepProperty = AdamantiumProperty.Register(nameof(Step),
        typeof(Double), typeof(NumericDefinition), new PropertyMetadata(1.0));

    public static readonly AdamantiumProperty DecimalsProperty = AdamantiumProperty.Register(nameof(Decimals),
        typeof(Int32), typeof(NumericDefinition), new PropertyMetadata(3));

    /// <summary>Whether the line has the up and down buttons. ON by default; they cost width, so a panel that is short of
    /// room turns them off and keeps the digits.</summary>
    public static readonly AdamantiumProperty ShowButtonsProperty = AdamantiumProperty.Register(nameof(ShowButtons),
        typeof(Boolean), typeof(NumericDefinition), new PropertyMetadata(true));

    /// <summary>Which side of the number the steppers sit on; left by default, since the row's reset and "..." buttons
    /// come and go on the right and would shift them.</summary>
    public static readonly AdamantiumProperty ButtonsPlacementProperty = AdamantiumProperty.Register(
        nameof(ButtonsPlacement), typeof(NumericButtonsPlacement), typeof(NumericDefinition),
        new PropertyMetadata(NumericButtonsPlacement.Left));

    public static readonly AdamantiumProperty UnitProperty = AdamantiumProperty.Register(nameof(Unit),
        typeof(String), typeof(NumericDefinition), new PropertyMetadata(null, OnWordsChanged));

    public static readonly AdamantiumProperty SnapsToStepProperty = AdamantiumProperty.Register(nameof(SnapsToStep),
        typeof(Boolean), typeof(NumericDefinition), new PropertyMetadata(false));

    /// <summary>Whether the property is an exact decimal written as invariant text - a position far out to the
    /// nanometer - edited with every digit as written (<see cref="NumericUpDown.IsExact"/>) rather than as a
    /// double.</summary>
    public static readonly AdamantiumProperty IsExactProperty = AdamantiumProperty.Register(nameof(IsExact),
        typeof(Boolean), typeof(NumericDefinition), new PropertyMetadata(false));

    private DataTemplate _editor;
    private DataTemplate _display;
    private String _numberFormat;
    private Int32 _formatDecimals = -1;

    public Double Minimum
    {
        get => GetValue<Double>(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public Double Maximum
    {
        get => GetValue<Double>(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public Double Step
    {
        get => GetValue<Double>(StepProperty);
        set => SetValue(StepProperty, value);
    }

    /// <summary>How many decimals the editor shows. Not how many the VALUE has - the property keeps its own precision.</summary>
    public Int32 Decimals
    {
        get => GetValue<Int32>(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    public Boolean ShowButtons
    {
        get => GetValue<Boolean>(ShowButtonsProperty);
        set => SetValue(ShowButtonsProperty, value);
    }

    public NumericButtonsPlacement ButtonsPlacement
    {
        get => GetValue<NumericButtonsPlacement>(ButtonsPlacementProperty);
        set => SetValue(ButtonsPlacementProperty, value);
    }

    public String Unit
    {
        get => GetValue<String>(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public Boolean SnapsToStep
    {
        get => GetValue<Boolean>(SnapsToStepProperty);
        set => SetValue(SnapsToStepProperty, value);
    }

    public Boolean IsExact
    {
        get => GetValue<Boolean>(IsExactProperty);
        set => SetValue(IsExactProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Number() });

    /// <summary>A read-only number: its text, as many decimals as the editor would show.</summary>
    protected internal override DataTemplate DefaultValueTemplate =>
        _display ??= new DataTemplate(() =>
        {
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var result = new TemplateResult { RootComponent = text };
            result.AddBinding(text, "Text", new Binding { Mode = BindingMode.OneWay, Converter = ValueText });
            return result;
        });

    protected internal override String TextOf(object value) =>
        IsExact && value is String text &&
        ExactDecimal.TryParse(text, System.Globalization.NumberFormatInfo.InvariantInfo, out var exact)
            ? WithUnit(exact.ToString(Languages.Culture.NumberFormat))
            : value is IConvertible convertible
                && convertible.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal
            ? WithUnit(Convert.ToDouble(convertible, System.Globalization.CultureInfo.InvariantCulture).ToString(NumberFormat, Languages.Culture))
            : base.TextOf(value);

    private String WithUnit(String number) => String.IsNullOrEmpty(Unit) ? number : number + " " + Unit;

    private String NumberFormat
    {
        get
        {
            var decimals = Decimals;
            if (_formatDecimals != decimals)
            {
                _numberFormat = decimals > 0 ? "0." + new String('#', decimals) : "0";
                _formatDecimals = decimals;
            }

            return _numberFormat;
        }
    }

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is not NumericUpDown numeric) return;

        numeric.Minimum = Minimum;
        numeric.Maximum = Maximum;
        numeric.SmallChange = Step;
        numeric.LargeChange = Step * 10;
        numeric.SnapsToSmallChange = SnapsToStep;
        numeric.AreButtonsVisible = ShowButtons;
        numeric.ButtonsPlacement = ButtonsPlacement;
        numeric.StringFormat = NumberFormat;
        numeric.Unit = Unit;
        numeric.IsExact = IsExact;
        // NULL, not zero, when there is nothing to show - the objects disagree. A zero here would be a number neither
        // of them holds, which is worse than an empty field: it reads as an answer.
        if (IsExact)
        {
            numeric.ExactValue = value as String ?? (value is IConvertible number and not String
                ? ExactDecimal.FromDouble(Convert.ToDouble(number,
                    System.Globalization.CultureInfo.InvariantCulture)).ToString()
                : null);
            return;
        }

        numeric.Value = value is IConvertible convertible
            ? Convert.ToDouble(convertible, System.Globalization.CultureInfo.InvariantCulture)
            : null;
    }

    protected internal override object ReadEditor(IUIComponent editor) => editor is NumericUpDown numeric
        ? IsExact ? numeric.ExactValue : numeric.Value
        : null;

    // An exact box emptied writes nothing - the line shows what it holds again - as an emptied number does.
    protected internal override bool TryConvert(object edited, Type target, out object value)
    {
        if (IsExact && edited == null)
        {
            value = null;
            return false;
        }

        return base.TryConvert(edited, target, out value);
    }
}
