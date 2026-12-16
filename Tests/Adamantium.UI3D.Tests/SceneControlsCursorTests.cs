using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>The cursor a scene's control asks for is shown by the universe's output, not by the window's mouse; off the
/// plates the game's own comes back.</summary>
[TestFixture]
public class SceneControlsCursorTests
{
    [Test]
    public void AControlsCursor_IsTheOutputs_AndTheGamesComesBackOffThePlate()
    {
        var ui = new UniverseUI();
        ui.BeginFrame();
        var grip = new Border { Width = 100, Height = 40, Background = Brushes.Red, Cursor = Cursors.Hand };
        var root = new UIRoot3D { Content = grip };
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(root);
        overlay.UpdateLayout(400, 300);
        root.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        var output = new TestOutput { Cursor = OutputCursor.CrossHair };
        var input = new SceneControlsInput(ui, new ControlsInspection(ui.Dispatcher));
        input.Show(overlay, output);

        Move(output, input, 150, 120, 1);
        var over = output.Cursor;
        Move(output, input, 20, 20, 2);

        Assert.Multiple(() =>
        {
            Assert.That(over, Is.EqualTo(OutputCursor.Hand), "the control's, over it");
            Assert.That(output.Cursor, Is.EqualTo(OutputCursor.CrossHair), "the game's again, off the plate");
        });
    }

    private static void Move(TestOutput output, SceneControlsInput input, float x, float y, uint timestamp)
    {
        output.Point(new MouseInput
        {
            InputType = InputType.Move, Button = UniverseMouseButton.None, Position = new Vector2F(x, y), Timestamp = timestamp
        });
        output.Frame();
        input.ReadInput();
    }
}
