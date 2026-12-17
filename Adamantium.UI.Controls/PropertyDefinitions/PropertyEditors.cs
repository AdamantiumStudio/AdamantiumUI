using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

// Every editor in an inspector is the SAME HEIGHT, and that height is the row's: they stretch into it rather than
// standing at whatever their own content asks for.
internal static class PropertyEditors
{
    public static TextBox Field() => new()
    {
        BorderThickness = new Thickness(0),
        Padding = new Thickness(4, 0, 4, 0),
        MinWidth = 0,
        MinHeight = 0,
        VerticalAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    // Drag sideways with the middle button to run the value up and down - what a property panel in a 3D tool does, and
    // the fastest way there is to nudge a position or a mass. On by default HERE and off in a form elsewhere.
    public static NumericUpDown Number() => new()
    {
        MinWidth = 0,
        MinHeight = 0,
        IsDragScrubEnabled = true,
        VerticalAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    public static DropDown Choice() => new()
    {
        MinWidth = 0,
        MinHeight = 0,
        BorderThickness = new Thickness(0),

        // Own padding too: the theme's is cut for a taller drop-down and would push the text below a row-height box.
        Padding = new Thickness(8, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    /// <summary>Segments at their own width, left in the cell: stretched to it they would change size with the column.</summary>
    public static SegmentedControl Segments() => new()
    {
        MinHeight = 0,
        VerticalAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Left
    };

    public static DateTimePickerBase Picker(DateTimePickerBase picker)
    {
        picker.MinWidth = 0;
        picker.MinHeight = 0;
        picker.BorderThickness = new Thickness(0);
        picker.Padding = new Thickness(4, 0, 4, 0);
        picker.VerticalAlignment = VerticalAlignment.Stretch;
        picker.HorizontalAlignment = HorizontalAlignment.Stretch;
        return picker;
    }

    public static DurationField Duration() => new()
    {
        MinWidth = 0,
        MinHeight = 0,
        BorderThickness = new Thickness(0),
        Padding = new Thickness(4, 0, 4, 0),
        VerticalAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    // No border of its own: the swatch IS the control, and a frame around a color changes how the color reads.
    public static ColorPickerButton Swatch() => new()
    {
        MinWidth = 0,
        MinHeight = 0,
        VerticalAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    public static ToggleSwitch Switch() => new()
    {
        MinWidth = 0,
        MinHeight = 0,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center
    };

    public static DataTemplate Box(bool live) => new(() =>
    {
        var check = new CheckBox
        {
            IsHitTestVisible = live,
            MinWidth = 0,
            MinHeight = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };

        var result = new TemplateResult { RootComponent = check };

        // The READ-ONLY box follows the value by binding, because nothing fills it. The live one is filled by the
        // definition itself, and a binding there would fight the write-back.
        if (!live) result.AddBinding(check, "IsChecked", new Core.Data.Binding { Mode = Core.Data.BindingMode.OneWay });

        return result;
    });
}
