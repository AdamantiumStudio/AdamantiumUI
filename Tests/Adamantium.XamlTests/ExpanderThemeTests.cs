using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// The Expander under each theme. Two things are asked of every one of them: the parts the control drives by name are
/// there, and a FOLDED section costs nothing - the content host is collapsed rather than merely invisible, because a
/// hidden element is still measured and a page of thirty folded sections would build thirty pages for nothing.
/// </summary>
[TestFixture]
public class ExpanderThemeTests
{
    private FakeApp _app;
    private ThemeManager _themes;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        _themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = _themes;
        ((FakeContext)_app.UIContext).ThemeEngine = _themes;

        _themes.AddTheme(theme.Name, theme);
        _themes.SetTheme(theme);
    }

    private static Expander Built(Expander expander)
    {
        TreeLoop.Of(expander);
        expander.ApplyCurrentTheme();
        TreeLoop.Of(expander);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(expander);
        TreeLoop.Flush(expander);
        expander.Measure(new Size<double>(400, 400));
        expander.Arrange(new Rect(0, 0, 400, 400));
        return expander;
    }

    private static Theme MacOs() => new Adamantium.UI.Themes.MacOsTheme.MacOs();

    private static Theme Fluent() => new Adamantium.UI.Themes.FluentTheme.Fluent();

    private static Theme Graphite() => new Adamantium.UI.Themes.GraphiteTheme.Graphite();

    [Test]
    public void ItKeepsItsPartsUnderMacOs() => Parts(MacOs());

    [Test]
    public void ItKeepsItsPartsUnderFluent() => Parts(Fluent());

    [Test]
    public void ItKeepsItsPartsUnderGraphite() => Parts(Graphite());

    private void Parts(Theme theme)
    {
        Use(theme);
        var expander = Built(new Expander { Header = "Transform", Content = "body" });

        Assert.Multiple(() =>
        {
            Assert.That(expander.Template, Is.Not.Null, "a template that threw leaves the control with none at all");
            Assert.That(expander.GetTemplateChild("PART_Header"), Is.Not.Null, "the whole header is the button");
            Assert.That(expander.GetTemplateChild("PART_Reveal"), Is.Not.Null, "and the host that folds away");
        });
    }

    [Test]
    public void TheChevronFollowsTheWayTheContentOpens_UnderFluent()
    {
        Use(Fluent());
        var expander = Built(new Expander { Header = "Transform", Content = "body", IsExpanded = true });
        var turn = (Adamantium.UI.Core.Media.Transform)expander.GetTemplateChild("PART_GlyphTurn");
        var down = turn.RotationAngle;

        expander.ExpandDirection = ExpandDirection.Right;

        Assert.Multiple(() =>
        {
            Assert.That(down, Is.EqualTo(90), "open downward, it points down");
            Assert.That(turn.RotationAngle, Is.EqualTo(180), "open to the right, it points back at the header");
        });
    }

    [Test]
    public void UnderMacOs_WhichOpensOnlyDownward_TheChevronPointsDown()
    {
        Use(MacOs());
        var expander = Built(new Expander
            { Header = "Transform", Content = "body", IsExpanded = true, ExpandDirection = ExpandDirection.Up });

        var turn = (Adamantium.UI.Core.Media.Transform)expander.GetTemplateChild("PART_GlyphTurn");

        Assert.That(turn.RotationAngle, Is.EqualTo(90));
    }

    [Test]
    public void AFoldedSectionCostsNothingUnderMacOs() => FoldedCostsNothing(MacOs());

    [Test]
    public void AFoldedSectionCostsNothingUnderFluent() => FoldedCostsNothing(Fluent());

    [Test]
    public void AFoldedSectionCostsNothingUnderGraphite() => FoldedCostsNothing(Graphite());

    private void FoldedCostsNothing(Theme theme)
    {
        Use(theme);

        var body = new Adamantium.UI.Controls.Decorators.Border { Width = 200, Height = 150 };
        var expander = Built(new Expander { Header = "Transform", Content = body });

        var folded = expander.DesiredSize.Height;

        Assert.Multiple(() =>
        {
            Assert.That(((IUIComponent)expander.GetTemplateChild("PART_Reveal")).Visibility,
                Is.EqualTo(Visibility.Collapsed), "COLLAPSED, not hidden - a hidden host is still measured");
            Assert.That(folded, Is.LessThan(150), $"folded, the section is a header ({folded}), not a header plus a body");
        });

        expander.IsExpanded = true;

        // A child's Visibility change does not dirty the chain above it in this engine (the LayoutManager drains such a
        // node directly in the app), so the walk is dirtied by hand - as everywhere else these tests re-lay a subtree.
        for (IUIComponent node = (IUIComponent)expander.GetTemplateChild("PART_Reveal"); node != null; node = node.VisualParent)
            (node as IMeasurableComponent)?.InvalidateMeasure();

        expander.Measure(new Size<double>(400, 400), force: true);
        expander.Arrange(new Rect(0, 0, 400, 400));

        Assert.Multiple(() =>
        {
            Assert.That(((IUIComponent)expander.GetTemplateChild("PART_Reveal")).Visibility,
                Is.EqualTo(Visibility.Visible));
            Assert.That(expander.DesiredSize.Height, Is.GreaterThan(folded + 100), "opened, the body is in the size");
        });
    }
}
