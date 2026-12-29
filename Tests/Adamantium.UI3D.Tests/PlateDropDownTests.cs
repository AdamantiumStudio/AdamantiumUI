using System.Linq;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>A drop-down on a plate is picked from as in a window: a press on its header opens the list in the plate's
/// plane, a press on a row selects it and closes the list.</summary>
[TestFixture]
public class PlateDropDownTests
{
    [Test]
    public void APressOnARow_SelectsIt_AndClosesTheList()
    {
        var ui = new UniverseUI();
        ui.BeginFrame();
        var dropDown = new DropDown { Width = 120, Items = { new DropDownItem { Content = "Candle" } } };
        dropDown.Items.Add(new DropDownItem { Content = "Warm" });
        dropDown.Items.Add(new DropDownItem { Content = "Daylight" });
        var plate = new UIRoot3D { Content = new StackPanel { Children = { dropDown } } };
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(plate);
        overlay.UpdateLayout(400, 300);
        plate.StandAt(100, 50, 0, Matrix4x4<double>.Identity);
        var output = new TestOutput();
        var input = new SceneControlsInput(ui, new ControlsInspection(ui.Dispatcher));
        input.Show(overlay, output);

        Click(output, input, Middle(dropDown), 1);
        overlay.UpdateLayout(400, 300);
        overlay.LayoutPopups();
        var opened = dropDown.IsDropDownOpen;
        var warm = (DropDownItem)dropDown.Items[1];
        Click(output, input, Middle(warm), 10);

        Assert.Multiple(() =>
        {
            Assert.That(opened, Is.True, "the header's press opens the list");
            Assert.That(dropDown.SelectedIndex, Is.EqualTo(1), "the row pressed is the value");
            Assert.That(dropDown.IsDropDownOpen, Is.False, "and the list closes");
        });
    }

    // Where the middle of an element shows: the plate stands square to the view, so its world place is the screen's.
    private static Vector2F Middle(IUIComponent element)
    {
        var corner = element.WorldTransform.TranslationVector;
        return new Vector2F(corner.X + (float)element.RenderSize.Width / 2, corner.Y + (float)element.RenderSize.Height / 2);
    }

    private static void Click(TestOutput output, SceneControlsInput input, Vector2F at, uint timestamp)
    {
        foreach (var (type, step) in new[] { (InputType.Move, 0u), (InputType.Down, 1u), (InputType.Up, 2u) })
        {
            output.Point(new MouseInput
            {
                InputType = type, Button = type == InputType.Move ? UniverseMouseButton.None : UniverseMouseButton.Left,
                Position = at, Timestamp = timestamp + step, ClickCount = type == InputType.Down ? 1 : 0
            });
            output.Frame();
            input.ReadInput();
        }
    }
}
