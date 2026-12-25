using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The markers of a picker's square and bars. White puts the ring on the square's corner, and a ring clipped
/// by the square there was all but gone - and white on white on top of that.</summary>
[TestFixture]
public class ColorPickerMarkerTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void Fresh() => Use(new Fluent());

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;

        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static ColorPicker Built(Color color)
    {
        var picker = new ColorPicker
        {
            SelectedColor = color,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };

        // In a window: the pointer is located against the root.
        var window = new Window { Width = 800, Height = 500, Content = picker };
        for (var i = 0; i < 4; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        return picker;
    }

    // Gray stands on the left edge, so half of the ring is outside the square - the half that has to take a press too.
    [Test]
    public void TheHalfOfTheRingOutsideTheSquare_CanBeTaken()
    {
        var gray = new Color(128, 128, 128, 255);
        var picker = Built(gray);
        var area = (MeasurableUIComponent)picker.GetTemplateChild("PART_SVArea");
        var ring = (MeasurableUIComponent)picker.GetTemplateChild("PART_SVThumb");
        // Against the window, which the pointer is located in: the window's own frame stands around the picker.
        var window = (Adamantium.UI.Core.IInputComponent)picker.RootVisual;

        var onRing = Origin(ring, null);
        Assert.That(onRing.X + 2, Is.LessThan(Origin(area, null).X), "the press point is not outside the square");

        var held = PointerPointProperties.FromMouse(InputModifiers.LeftMouseButton);
        TreeLoop.Context.Pointers.SetExternalMousePosition(window, new PixelPoint(onRing.X + 2, onRing.Y + ring.ActualHeight / 2));
        ((IObservableComponent)picker).RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Left,
            InputModifiers.LeftMouseButton, 0) { RoutedEvent = PointerEvents.PointerPressedEvent, Properties = held });

        var corner = Origin(area, null);
        TreeLoop.Context.Pointers.SetExternalMousePosition(window, new PixelPoint(corner.X + area.ActualWidth, corner.Y));
        ((IObservableComponent)picker).RaiseEvent(new PointerEventArgs(TreeLoop.Context.Pointers.MousePointer, InputModifiers.LeftMouseButton, 0)
        {
            RoutedEvent = PointerEvents.PointerMovedEvent,
            Properties = held
        });

        Assert.That(picker.SelectedColor, Is.Not.EqualTo(gray), "the press on the ring did not start a drag");
    }

    // Nothing shows through a transparent color: one dragged over it is picked opaque.
    [Test]
    public void AColorDraggedOverATransparentOne_IsOpaque()
    {
        var picker = Built(new Color(0, 0, 0, 0));
        var area = (MeasurableUIComponent)picker.GetTemplateChild("PART_SVArea");
        var window = (Adamantium.UI.Core.IInputComponent)picker.RootVisual;
        var corner = Origin(area, null);

        TreeLoop.Context.Pointers.SetExternalMousePosition(window, new PixelPoint(corner.X + area.ActualWidth / 2, corner.Y + area.ActualHeight / 2));
        ((IObservableComponent)picker).RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Left,
            InputModifiers.LeftMouseButton, 0)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent,
            Properties = PointerPointProperties.FromMouse(InputModifiers.LeftMouseButton)
        });

        Assert.That(picker.SelectedColor.A, Is.EqualTo(255));
    }

    private static Vector2<double> Origin(IUIComponent element, IUIComponent within)
    {
        var origin = Vector2<double>.Zero;
        for (var node = element; node != null && node != within; node = node.VisualParent)
        {
            origin += new Vector2<double>(node.Bounds.X, node.Bounds.Y);
        }

        return origin;
    }

    // White, opaque and without a hue: each marker is at the end of what it moves along.
    [Test]
    public void EveryMarkerAtAnEnd_IsWhole([Values("Fluent", "Graphite", "MacOs")] string theme,
        [Values("SV", "Hue", "Alpha")] string part)
    {
        Use(theme switch
        {
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            _ => new Fluent()
        });
        var picker = Built(new Color(255, 255, 255, 255));
        var area = (MeasurableUIComponent)picker.GetTemplateChild($"PART_{part}Area");
        var marker = (MeasurableUIComponent)picker.GetTemplateChild($"PART_{part}Thumb");

        Assert.Multiple(() =>
        {
            Assert.That(Origin(marker, picker).Y + marker.ActualHeight / 2,
                Is.EqualTo(Origin(area, picker).Y).Within(0.5));
            for (var parent = marker.VisualParent; parent != null && parent != picker; parent = parent.VisualParent)
            {
                Assert.That(parent.ClipToBounds, Is.False, $"{parent.GetType().Name} cuts the marker");
            }
        });
    }

    [Test]
    public void TheRingOfWhite_StandsWholeOnTheCorner()
    {
        var picker = Built(new Color(255, 255, 255, 255));

        var area = (MeasurableUIComponent)picker.GetTemplateChild("PART_SVArea");
        var ring = (MeasurableUIComponent)picker.GetTemplateChild("PART_SVThumb");

        Assert.Multiple(() =>
        {
            Assert.That(ring.Bounds.X, Is.EqualTo(area.Bounds.X - ring.ActualWidth / 2).Within(0.5), "not centered on the left edge");
            Assert.That(ring.Bounds.Y, Is.EqualTo(area.Bounds.Y - ring.ActualHeight / 2).Within(0.5), "not centered on the top edge");

            for (var parent = ring.VisualParent; parent != null && parent != picker; parent = parent.VisualParent)
            {
                Assert.That(parent.ClipToBounds, Is.False, $"{parent.GetType().Name} cuts the ring at the edge");
            }
        });
    }
}
