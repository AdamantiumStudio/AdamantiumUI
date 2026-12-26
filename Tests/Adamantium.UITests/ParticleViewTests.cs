using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

[TestFixture]
public class ParticleViewTests
{
    // As an item of a list is: made of a template and attached before it joins the instance.
    [Test]
    public void AViewMadeOfATemplate_IsPlayed()
    {
        ParticleView sparks = null;
        var presenter = new ContentPresenter
        {
            ContentTemplate = new DataTemplate(() =>
            {
                sparks = new ParticleView { LifeMin = 0.1, LifeMax = 0.1 };
                return new TemplateResult { RootComponent = sparks };
            }),
            Content = new object()
        };
        presenter.Measure(new Size<double>(40, 40));
        var root = new VisualRoot(presenter, 40, 40);
        sparks.Burst(1);
        TreeLoop.GiveContext(root, TreeLoop.Context);
        ((IMeasurableComponent)root).Measure(new Size<double>(40, 40));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 40, 40));

        TreeLoop.Animations.Tick(0.2);

        Assert.That(sparks.IsQuiet, Is.True);
    }
}
