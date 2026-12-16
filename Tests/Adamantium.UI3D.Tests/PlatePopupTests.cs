using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A popup a plate's control opens is the plate's: drawn in its plane, kept inside the camera's view as a window
/// keeps one inside itself, found under the pointer, and closed by a press beside the plates.</summary>
[TestFixture]
public class PlatePopupTests
{
    private const double ViewWidth = 400;
    private const double ViewHeight = 300;

    [Test]
    public void APlatesPopup_StandsInThePlatesPlane_BelowItsTarget()
    {
        var scene = Open(plateX: 100, plateY: 50);

        var corner = Corner(scene.Card);
        Assert.Multiple(() =>
        {
            Assert.That(scene.Card.RenderParent, Is.SameAs(scene.Plate), "drawn in the plate");
            Assert.That(corner.X, Is.EqualTo(100 + (100 - 80) / 2.0).Within(0.5), "centered under the target");
            Assert.That(corner.Y, Is.EqualTo(50 + 40).Within(0.5), "right below the target");
        });
    }

    [Test]
    public void APlatesPopup_IsKeptInsideTheCamerasView_AsAWindowKeepsIt()
    {
        var scene = Open(plateX: 100, plateY: 220);

        var corner = Corner(scene.Card);
        Assert.That(corner.Y + scene.Card.RenderSize.Height, Is.LessThanOrEqualTo(ViewHeight + 0.5),
            "a card that would run off the bottom of the view is held inside it");
    }

    [Test]
    public void APlatesPopup_IsFoundUnderThePointer_AndHeldAsTheScenesControl()
    {
        var scene = Open(plateX: 100, plateY: 50);

        var hit = PointerDevice.HitTestTopmost(scene.Overlay, new Vector2<double>(120, 150));
        Assert.Multiple(() =>
        {
            Assert.That(scene.Overlay.PopupRoots, Does.Contain(scene.Card));
            Assert.That(hit, Is.SameAs(scene.Card), "the card, over the empty scene below the plate");
            Assert.That(scene.Overlay.Holds(scene.Card), Is.True, "a control of the scene: its press is not the game's");
        });
    }

    [Test]
    public void APressBesideThePlates_ClosesAPopupAStrayPressTakesAway()
    {
        var scene = Open(plateX: 100, plateY: 50, keepOpen: false);

        scene.Overlay.PressedOutside();

        Assert.That(scene.Popup.IsOpen, Is.False);
    }

    private static Vector3F Corner(IUIComponent card) => card.WorldTransform.TranslationVector;

    private static PlatePopupScene Open(double plateX, double plateY, bool keepOpen = true)
    {
        var ui = new UniverseUI();
        ui.BeginFrame();
        var target = new Border { Width = 100, Height = 40, Background = Brushes.Red };
        var card = new Border { Width = 80, Height = 200, Background = Brushes.Blue };
        var popup = new Popup { Child = card, PlacementTarget = target, KeepOpen = keepOpen };
        var content = new StackPanel();
        content.Children.Add(target);
        content.Children.Add(popup);
        var plate = new UIRoot3D { Content = content };
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(plate);
        overlay.UpdateLayout(ViewWidth, ViewHeight);
        plate.StandAt(plateX, plateY, 0, Matrix4x4<double>.Identity);
        popup.IsOpen = true;
        overlay.LayoutPopups();
        return new PlatePopupScene(overlay, plate, popup, card);
    }
}
