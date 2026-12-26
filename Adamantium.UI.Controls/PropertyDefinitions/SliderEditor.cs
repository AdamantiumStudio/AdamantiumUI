using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>What a <see cref="SliderDefinition"/> puts over its line: its name and its value, a slider under them, and
/// its words under that.</summary>
internal sealed class SliderEditor : Grid
{
    public static readonly AdamantiumProperty ValueProperty = AdamantiumProperty.Register(nameof(Value), typeof(object),
        typeof(SliderEditor), new PropertyMetadata(null, OnValueChanged));

    private const double MarksSize = 10;

    private readonly TextBlock name = new();
    private readonly TextBlock text = new() { Margin = new Thickness(8, 0, 0, 0) };
    private readonly Grid marks = new();
    private string marksShown;

    public SliderEditor()
    {
        Margin = new Thickness(6, 2, 4, 4);
        name.TextTrimming = global::Adamantium.Graphics.Fonts.TextTrimming.CharEllipses;
        text.FontWeight = global::Adamantium.Core.Shared.Fonts.FontWeight.SemiBold;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (var i = 0; i < 3; i++)
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        SetColumn(text, 1);
        SetRow(Slider, 1);
        SetColumnSpan(Slider, 2);
        SetRow(marks, 2);
        SetColumnSpan(marks, 2);
        Children.Add(name);
        Children.Add(text);
        Children.Add(Slider);
        Children.Add(marks);
    }

    /// <summary>What moves the value.</summary>
    public Slider Slider { get; } = new()
    {
        MinWidth = 0,
        IsMoveToPointEnabled = true,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    /// <summary>The line whose <see cref="Value"/> is shown where nothing fills the editor: a read-only
    /// one's.</summary>
    public SliderDefinition Definition { get; init; }

    /// <summary>The value of a read-only line.</summary>
    public object Value
    {
        get => GetValue<object>(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Shows <paramref name="value"/> as <paramref name="definition"/> says; null where the objects
    /// differ.</summary>
    public void Show(SliderDefinition definition, object value)
    {
        name.Text = definition.Header?.ToString();
        text.Text = definition.TextOf(value);
        ShowMarks(definition.Marks);
        Slider.Minimum = definition.Minimum;
        Slider.Maximum = definition.Maximum;
        Slider.TickFrequency = definition.Step;
        Slider.IsSnapToTickEnabled = definition.Step > 0;
        Slider.SmallChange = definition.Step;
        Slider.LargeChange = definition.Step * 10;
        Slider.IsFilled = definition.Rail == null;
        if (definition.Rail is { } rail)
            Slider.Background = rail;
        else
            Slider.ClearValue(Control.BackgroundProperty);

        Slider.Value = value is IConvertible number ? SliderDefinition.NumberOf(number) : definition.Minimum;
    }

    private static void OnValueChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is SliderEditor { Definition: { } definition } editor)
            editor.Show(definition, e.NewValue);
    }

    // Two columns for every space between words: each word but the first and the last stands over a pair's border.
    private void ShowMarks(string words)
    {
        if (words == marksShown)
            return;

        marksShown = words;
        marks.Children.Clear();
        marks.ColumnDefinitions.Clear();
        var shown = words?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var last = shown.Length - 1;
        for (var i = 0; i < last * 2; i++)
            marks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (var i = 0; i <= last; i++)
        {
            var isInside = i > 0 && i < last;
            var mark = new TextBlock
            {
                Text = shown[i],
                FontSize = MarksSize,
                HorizontalAlignment = isInside ? HorizontalAlignment.Center
                    : i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right
            };
            new ObservableResource("TextFillColorSecondary").Apply(mark, nameof(TextBlock.Foreground));
            SetColumn(mark, i == 0 ? 0 : i * 2 - 1);
            SetColumnSpan(mark, isInside ? 2 : 1);
            marks.Children.Add(mark);
        }
    }
}
