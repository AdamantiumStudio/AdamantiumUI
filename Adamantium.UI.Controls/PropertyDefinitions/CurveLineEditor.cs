using System.Collections.Generic;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>What a <see cref="CurveDefinition"/> puts over its line: its name and the value of the point chosen, the
/// curve under them, and its words under that.</summary>
internal sealed class CurveLineEditor : Grid
{
    public static readonly AdamantiumProperty ValuesProperty =
        AdamantiumProperty.Register(nameof(Values), typeof(object),
        typeof(CurveLineEditor), new PropertyMetadata(null, OnValuesChanged));

    private const double CurveHeight = 84;

    private readonly TextBlock name = new();
    private readonly TextBlock text = new() { Margin = new Thickness(8, 0, 0, 0) };
    private readonly LineMarks marks = new();
    private CurveDefinition shown;

    public CurveLineEditor()
    {
        Margin = new Thickness(6, 2, 4, 4);
        name.TextTrimming = global::Adamantium.Graphics.Fonts.TextTrimming.CharEllipses;
        text.FontWeight = global::Adamantium.Core.Shared.Fonts.FontWeight.SemiBold;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (var i = 0; i < 3; i++)
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        SetColumn(text, 1);
        SetRow(Curve, 1);
        SetColumnSpan(Curve, 2);
        SetRow(marks, 2);
        SetColumnSpan(marks, 2);
        Children.Add(name);
        Children.Add(text);
        Children.Add(Curve);
        Children.Add(marks);
        Curve.ValuesChanged += OnCurveChanged;
        Curve.ChosenPointChanged += OnCurveChanged;
    }

    /// <summary>What the points are dragged on.</summary>
    public CurveEditor Curve { get; } = new()
    {
        Height = CurveHeight,
        Margin = new Thickness(0, 4, 0, 2),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    /// <summary>The line whose <see cref="Values"/> are shown where nothing fills the editor: a read-only
    /// one's.</summary>
    public CurveDefinition Definition { get; init; }

    /// <summary>The values of a read-only line.</summary>
    public object Values
    {
        get => GetValue<object>(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    /// <summary>Shows <paramref name="value"/> as <paramref name="definition"/> says; null where the objects
    /// differ.</summary>
    public void Show(CurveDefinition definition, object value)
    {
        // Another line's point means nothing here: a row shows one line after another.
        if (!ReferenceEquals(shown, definition))
            Curve.ChosenPoint = -1;

        shown = definition;
        name.Text = definition.Header?.ToString();
        marks.Show(definition.Marks);
        Curve.Minimum = definition.Minimum;
        Curve.Maximum = definition.Maximum;
        Curve.Step = definition.Step;
        Curve.Values = value as IReadOnlyList<double>;
        ShowText();
    }

    private static void OnValuesChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is CurveLineEditor { Definition: { } definition } editor)
            editor.Show(definition, e.NewValue);
    }

    private void OnCurveChanged(object sender, EventArgs e) => ShowText();

    private void ShowText() => text.Text = Curve.ChosenPoint >= 0 && Curve.Values is { } values
        ? shown?.NumberText(values[Curve.ChosenPoint])
        : null;
}
