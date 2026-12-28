using System.Collections.Generic;
using System.Linq;
using Adamantium.Localization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>Values along something as a curve over the whole of the line, its points dragged up and down
/// (<see cref="CurveEditor"/>): its name and the value of the point chosen above it, words under it. The property holds
/// an <see cref="IReadOnlyList{T}"/> of <see cref="double"/>, or what the binding's converter makes one of; it is
/// replaced by a change, not written into.</summary>
public class CurveDefinition : PropertyDefinition
{
    public static readonly AdamantiumProperty MinimumProperty = AdamantiumProperty.Register(nameof(Minimum),
        typeof(double), typeof(CurveDefinition), new PropertyMetadata(0.0));

    public static readonly AdamantiumProperty MaximumProperty = AdamantiumProperty.Register(nameof(Maximum),
        typeof(double), typeof(CurveDefinition), new PropertyMetadata(1.0));

    public static readonly AdamantiumProperty StepProperty = AdamantiumProperty.Register(nameof(Step),
        typeof(double), typeof(CurveDefinition), new PropertyMetadata(0.01));

    public static readonly AdamantiumProperty DecimalsProperty = AdamantiumProperty.Register(nameof(Decimals),
        typeof(int), typeof(CurveDefinition), new PropertyMetadata(2));

    public static readonly AdamantiumProperty MarksProperty = AdamantiumProperty.Register(nameof(Marks),
        typeof(string), typeof(CurveDefinition), new PropertyMetadata(null, OnWordsChanged));

    private DataTemplate editor;
    private DataTemplate display;

    static CurveDefinition()
    {
        SpansRowProperty.OverrideMetadata(typeof(CurveDefinition), new PropertyMetadata(true));
    }

    /// <summary>The value at the curve's lower edge.</summary>
    public double Minimum
    {
        get => GetValue<double>(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>The value at its upper edge.</summary>
    public double Maximum
    {
        get => GetValue<double>(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>What a point is moved by; nought for no steps.</summary>
    public double Step
    {
        get => GetValue<double>(StepProperty);
        set => SetValue(StepProperty, value);
    }

    /// <summary>How many decimals of the chosen point's value are shown.</summary>
    public int Decimals
    {
        get => GetValue<int>(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    /// <summary>Words under the curve with spaces between, as far apart as each other: the first at its start, the last
    /// at its end; null for none.</summary>
    public string Marks
    {
        get => GetValue<string>(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate => editor ??= new DataTemplate(MakeEditor);

    /// <summary>A read-only curve: the same, its points still.</summary>
    protected internal override DataTemplate DefaultValueTemplate => display ??= new DataTemplate(MakeDisplay);

    protected internal override string TextOf(object value) => value is IReadOnlyList<double> values
        ? string.Join("  ", values.Select(NumberText))
        : base.TextOf(value);

    // A list goes to the property as it is, whatever kind of list is held there: the binding says whether it fits.
    protected internal override bool TryConvert(object edited, Type target, out object value)
    {
        value = edited;
        return edited is IReadOnlyList<double> || base.TryConvert(edited, target, out value);
    }

    protected internal override bool SameValue(object left, object right) =>
        left is IReadOnlyList<double> one && right is IReadOnlyList<double> other
            ? one.SequenceEqual(other)
            : base.SameValue(left, right);

    protected internal override void PrepareEditor(IUIComponent editor, object value) =>
        (editor as CurveLineEditor)?.Show(this, value);

    protected internal override object ReadEditor(IUIComponent editor) => (editor as CurveLineEditor)?.Curve.Values;

    /// <summary>One of the values as the line shows it.</summary>
    internal string NumberText(double value) =>
        value.ToString(Decimals > 0 ? "0." + new string('#', Decimals) : "0", Languages.Culture);

    private static TemplateResult MakeEditor() => new() { RootComponent = new CurveLineEditor() };

    private TemplateResult MakeDisplay()
    {
        var shown = new CurveLineEditor { IsEnabled = false, Definition = this };
        var result = new TemplateResult { RootComponent = shown };
        result.AddBinding(shown, nameof(CurveLineEditor.Values), new Binding { Mode = BindingMode.OneWay });
        return result;
    }
}
