using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Render marks are an instance's: a scope joins the instance of the root that claims it, and what moves in a
/// drawing reaches the instance its holder draws in.</summary>
[TestFixture]
public class RenderMarksTests
{
    // A stage claims its scope before its root is of an instance: the scope joins the instance once the root does.
    [Test]
    public void AScopeClaimedBeforeItsRootIsOfAnInstance_JoinsItWhenTheRootDoes()
    {
        var root = new Border();
        var scope = new RenderDirtyScope();
        root.ClaimRenderScope(scope);
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());

        root.UIContext = context;

        Assert.That(context.RenderMarks.All(), Does.Contain(scope));
    }

    // A stage makes its scope its window's; a root of another instance claiming it does not take it there.
    [Test]
    public void AStagesScope_StaysWithItsWindow_WhenARootOfAnotherInstanceClaimsIt()
    {
        var window = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
        var other = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
        var scope = new RenderDirtyScope();
        window.RenderMarks.Add(scope);
        var root = new Border { UIContext = other };

        root.ClaimRenderScope(scope);

        Assert.Multiple(() =>
        {
            Assert.That(window.RenderMarks.All(), Does.Contain(scope));
            Assert.That(other.RenderMarks.All(), Does.Not.Contain(scope));
        });
    }

    // A transform a drawing holds has no element to name: the instance the drawing is shown in re-captures its moves.
    [Test]
    public void ATransformADrawingHolds_IsAMoveInTheInstanceTheDrawingIsShownIn()
    {
        var transform = new Transform();
        var shape = new GeometryDrawing
        {
            Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)), Brush = new SolidColorBrush(Colors.White)
        };
        var image = new Image
        {
            Source = new DrawingImage { Drawing = new DrawingGroup { Transform = transform, Children = { shape } } },
            UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession())
        };
        image.Measure(new Size<double>(16, 16));
        var marks = image.UIContext.RenderMarks;
        marks.Clear();

        transform.TranslateX = 5;

        Assert.That(marks.Default.IsTransformUnknown, Is.True, "the move reached no scope of the image's instance");
    }
}
