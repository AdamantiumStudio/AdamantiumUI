using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core.Markup;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A markup file whose root is a kind of <see cref="IMarkupSingleton"/>: one of each kind to an assembly, made a
/// class filled from the markup and named to the assembly; a second of the same kind refused, one of another kind not.
/// </summary>
[TestFixture]
public class MarkupSingletonTests
{
    private const string Header =
        "xmlns=\"clr-namespace:Adamantium.XamlTests.Singletons;assembly=Adamantium.XamlTests\"";

    [Test]
    public void OneOfAKind_IsAClassFilledFromItsMarkup_NamedToTheAssembly()
    {
        var project = AumlCodegenHarness.Project(new Dictionary<string, string>
        {
            ["Routes.auml"] = $"<RouteMap {Header}><Stop Name=\"Harbour\"/><Stop Name=\"Mill\"/></RouteMap>",
        });
        Assert.That(project.Errors, Is.Empty, AumlCodegenHarness.Errors(project.Errors));

        var assembly = project.Load();
        var kind = typeof(Singletons.RouteMap);
        var named = MarkupSingletonAttribute.Of(assembly, kind);
        var stops = ((Singletons.RouteMap)System.Activator.CreateInstance(named!)!).Stops;

        Assert.Multiple(() =>
        {
            Assert.That(named?.Name, Is.EqualTo("Routes"), "the file's class");
            Assert.That(stops, Has.Count.EqualTo(2), "filled from the markup as it is made");
        });
    }

    [Test]
    public void ASecondOfTheSameKind_IsRefused_NamingBothFiles()
    {
        var project = AumlCodegenHarness.Project(new Dictionary<string, string>
        {
            ["Routes.auml"] = $"<RouteMap {Header}/>",
            ["MoreRoutes.auml"] = $"<RouteMap {Header}/>",
        });

        var refused = project.GeneratorDiagnostics.Where(d => d.Id == "AUI012").ToList();

        Assert.Multiple(() =>
        {
            Assert.That(refused, Has.Count.EqualTo(1), AumlCodegenHarness.Errors(project.Errors));
            Assert.That(refused.Single().GetMessage(), Does.Contain("Routes.auml").And.Contain("MoreRoutes.auml"));
        });
    }

    [Test]
    public void OnesOfDifferentKinds_StandSideBySide()
    {
        var project = AumlCodegenHarness.Project(new Dictionary<string, string>
        {
            ["Routes.auml"] = $"<RouteMap {Header}/>",
            ["Legend.auml"] = $"<LegendMap {Header}/>",
        });
        Assert.That(project.Errors, Is.Empty, AumlCodegenHarness.Errors(project.Errors));

        var assembly = project.Load();

        Assert.Multiple(() =>
        {
            Assert.That(MarkupSingletonAttribute.Of(assembly, typeof(Singletons.RouteMap))?.Name, Is.EqualTo("Routes"));
            Assert.That(MarkupSingletonAttribute.Of(assembly, typeof(Singletons.LegendMap))?.Name, Is.EqualTo("Legend"));
        });
    }
}
