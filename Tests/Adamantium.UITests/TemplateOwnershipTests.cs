using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>
/// A template owns what it builds, and only that. A control built inside it may have applied its own template already
/// - code made from markup applies it as the control is made - and those parts are that control's: a tab strip whose
/// parts were taken over by the row-details template no longer knew its own tab control and refused every tab.
/// </summary>
[TestFixture]
public class TemplateOwnershipTests
{
    private static (ContentControl Inner, Border Part) InnerWithItsTemplate()
    {
        var part = new Border();
        var inner = new ContentControl
        {
            Template = new ControlTemplate(() => new TemplateResult { RootComponent = part })
        };
        return (inner, part);
    }

    [Test]
    public void ADataTemplate_LeavesTheParts_OfATemplateBuiltInsideIt()
    {
        var (inner, part) = InnerWithItsTemplate();
        Assume.That(part.TemplatedParent, Is.SameAs(inner), "the inner template must be applied before, or this proves nothing");
        var host = new ContentPresenter();

        new DataTemplate(() => new TemplateResult { RootComponent = new Border { Child = inner } }).Build(host);

        Assert.Multiple(() =>
        {
            Assert.That(inner.TemplatedParent, Is.SameAs(host), "what the data template built is its own");
            Assert.That(part.TemplatedParent, Is.SameAs(inner), "the inner control's part stays the inner control's");
        });
    }

    [Test]
    public void AControlTemplate_LeavesTheParts_OfATemplateBuiltInsideIt()
    {
        var (inner, part) = InnerWithItsTemplate();
        var outer = new ContentControl();

        new ControlTemplate(() => new TemplateResult { RootComponent = new Border { Child = inner } }).Build(outer);

        Assert.Multiple(() =>
        {
            Assert.That(inner.TemplatedParent, Is.SameAs(outer));
            Assert.That(part.TemplatedParent, Is.SameAs(inner));
        });
    }

    // Taken down - a window's template on a theme swap - a template lets go of its own parts only: the tab control in the
    // window's content restyles after it, and its page host, cut off from it, parked the page where no host looks.
    [Test]
    public void AControlTemplateTakenDown_LeavesTheParts_OfATemplateBuiltInsideIt()
    {
        var (inner, part) = InnerWithItsTemplate();
        Assume.That(part.TemplatedParent, Is.SameAs(inner), "the inner template must be applied before, or this proves nothing");
        var outer = new ContentControl();
        var built = new ControlTemplate(() => new TemplateResult { RootComponent = new Border { Child = inner } }).Build(outer);

        built.Destroy();

        Assert.Multiple(() =>
        {
            Assert.That(inner.TemplatedParent, Is.Null, "its own part is let go");
            Assert.That(part.TemplatedParent, Is.SameAs(inner), "the inner control's part stays the inner control's");
        });
    }

    // The window's case: content presented into the template - a tab control and its page host - is not the template's,
    // and taking the template down leaves it, and its parts, as they were.
    [Test]
    public void AControlTemplateTakenDown_LeavesTheContentItPresents()
    {
        var (content, part) = InnerWithItsTemplate();
        Assume.That(part.TemplatedParent, Is.SameAs(content), "the content's template must be applied before");
        var presenter = new ContentPresenter();
        var outer = new ContentControl();
        var built = new ControlTemplate(() => new TemplateResult { RootComponent = new Border { Child = presenter } }).Build(outer);
        presenter.Content = content;
        presenter.Measure(new Size<double>(100, 100));
        Assume.That(content.VisualParent, Is.SameAs(presenter), "the content must be presented under the template");
        var presentedBy = content.TemplatedParent;

        built.Destroy();

        Assert.Multiple(() =>
        {
            Assert.That(presenter.TemplatedParent, Is.Null, "the template's own presenter is let go");
            Assert.That(content.TemplatedParent, Is.SameAs(presentedBy), "the content is not the template's");
            Assert.That(part.TemplatedParent, Is.SameAs(content), "nor are the content's parts");
        });
    }
}
