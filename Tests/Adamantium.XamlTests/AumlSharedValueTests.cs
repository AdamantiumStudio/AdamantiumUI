using System.Linq;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// A setter writes the SAME reference into every element it matches, so nothing that must be personal could live in a
/// theme: a <c>ContextMenu</c> has one <c>PlacementTarget</c>, a <c>Popup</c> one placement, a <c>Transform</c> one
/// owner. <c>x:Shared="False"</c> is how a value says "build me per target"; the generator hands the setter a factory
/// instead of an instance, and <see cref="Setter.Apply"/> calls it once per element.
/// </summary>
[TestFixture]
public class AumlSharedValueTests
{
    private const string StyleSetHeader =
        "<StyleSet x:Namespace=\"Test.App\" xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\">";

    private static string StyleWith(string value) =>
        StyleSetHeader +
        "<Style Selector=\"Button\"><Setter Property=\"ContextMenu\"><Setter.Value>" + value +
        "</Setter.Value></Setter></Style></StyleSet>";

    [Test]
    public void AValueWithoutTheDirectiveStaysOneSharedInstance()
    {
        var code = AumlCodegenHarness.Generate(StyleWith("<ContextMenu/>"), out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Not.Contain("PerTargetValue"), "sharing is the default and must stay it");
    }

    [Test]
    public void SharedFalseEmitsAFactoryInsteadOfAnInstance()
    {
        var code = AumlCodegenHarness.Generate(StyleWith("<ContextMenu x:Shared=\"False\"/>"), out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Contain("PerTargetValue"), "the setter has to be handed a factory");
        Assert.That(code, Does.Contain("object Build_shared"), "and the factory has to build the value");
    }

    [Test]
    public void TheGeneratedFactoryCompiles()
    {
        var errors = AumlCodegenHarness.Compile(StyleWith("<ContextMenu x:Shared=\"False\"/>"));

        Assert.That(errors, Is.Empty, "generated code did not compile: " + string.Join(" | ", errors.Select(d => d.ToString())));
    }

    // ---- inside a template ----

    // What a template builds is recorded as its parts; what a per-target factory in it builds is not - that runs for each
    // target long after the template was built, and each call would add to the template's parts for as long as it lives.
    [Test]
    public void AFactoryInATemplateRecordsNoPartsOfIt()
    {
        var code = AumlCodegenHarness.Generate(StyleSetHeader +
            "<Style Selector=\"Button\"><Setter Property=\"Template\"><Setter.Value><ControlTemplate>" +
            "<Border><Border.ContextMenu><ContextMenu x:Shared=\"False\"><MenuItem/></ContextMenu></Border.ContextMenu>" +
            "</Border></ControlTemplate></Setter.Value></Setter></Style></StyleSet>", out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));

        var factory = code.IndexOf("object Build_shared", System.StringComparison.Ordinal);
        Assert.That(factory, Is.GreaterThan(0), "the menu has to be built by a factory");
        var factoryEnd = code.IndexOf("return ", factory, System.StringComparison.Ordinal);

        Assert.Multiple(() =>
        {
            Assert.That(code, Does.Contain(".AddPart("), "the template's own Border is not recorded as its part");
            Assert.That(code.Substring(factory, factoryEnd - factory), Does.Not.Contain("AddPart("),
                "the factory records what it builds for each target as the template's parts");
        });
    }

    // ---- the same directive on a resource DICTIONARY entry ----

    private const string DictionaryHeader =
        "<ResourceDictionary x:Namespace=\"Test.App\" xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\">";

    [Test]
    public void AKeyedEntryWithoutTheDirectiveIsStoredAsTheObject()
    {
        var code = AumlCodegenHarness.Generate(
            DictionaryHeader + "<ContextMenu x:Key=\"Menu\"/></ResourceDictionary>", out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Not.Contain("PerTargetValue"), "one dictionary entry, one object - that stays the default");
    }

    [Test]
    public void ASharedFalseEntryIsStoredAsAFactory()
    {
        var code = AumlCodegenHarness.Generate(
            DictionaryHeader + "<ContextMenu x:Key=\"Menu\" x:Shared=\"False\"/></ResourceDictionary>", out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Contain("object Build_shared"), "the entry has to be built by a factory");
        Assert.That(code, Does.Contain("PerTargetValue"), "and the dictionary has to store that factory");
        Assert.That(code, Does.Contain("Add(\"Menu\""), "under its key, like any other entry");
        Assert.That(System.Text.RegularExpressions.Regex.Matches(code, @"new [\w.:]*ContextMenu\(").Count, Is.EqualTo(1),
            "the entry is built besides its factory, for nothing");
    }

    [Test]
    public void TheGeneratedDictionaryEntryCompiles()
    {
        var errors = AumlCodegenHarness.Compile(
            DictionaryHeader + "<ContextMenu x:Key=\"Menu\" x:Shared=\"False\"/></ResourceDictionary>");

        Assert.That(errors, Is.Empty, "generated code did not compile: " + string.Join(" | ", errors.Select(d => d.ToString())));
    }

    // ---- the TYPE says it: [PerTarget] ----

    private const string KeyedSets = DictionaryHeader + "<CanvasInspectorSections x:Key=\"Sets\"/></ResourceDictionary>";

    private const string StyledSets =
        StyleSetHeader +
        "<Style Selector=\"InfiniteCanvas\"><Setter Property=\"InspectorSections\"><Setter.Value><CanvasInspectorSections/>" +
        "</Setter.Value></Setter></Style></StyleSet>";

    private const string DirectSets =
        DictionaryHeader +
        "<InfiniteCanvas x:Key=\"Canvas\"><InfiniteCanvas.InspectorSections><CanvasInspectorSections/>" +
        "</InfiniteCanvas.InspectorSections></InfiniteCanvas></ResourceDictionary>";

    [Test]
    public void AKeyedEntryOfAPerTargetTypeIsStoredAsAFactory()
    {
        var code = AumlCodegenHarness.Generate(KeyedSets, out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Contain("PerTargetValue"), "no directive written, the type asks for it");
        Assert.That(code, Does.Contain("Add(\"Sets\""));
    }

    [Test]
    public void ASetterValueOfAPerTargetTypeGetsAFactory()
    {
        var code = AumlCodegenHarness.Generate(StyledSets, out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Contain("PerTargetValue"), "every canvas under the style needs its own sets");
    }

    [Test]
    public void APerTargetTypeSetDirectlyStaysAnInstance()
    {
        var code = AumlCodegenHarness.Generate(DirectSets, out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Not.Contain("PerTargetValue"), "a property typed for the sets cannot take a factory");
    }

    [TestCase(KeyedSets)]
    [TestCase(StyledSets)]
    [TestCase(DirectSets)]
    public void TheCodeForAPerTargetTypeCompiles(string markup)
    {
        var errors = AumlCodegenHarness.Compile(markup);

        Assert.That(errors, Is.Empty, "generated code did not compile: " + string.Join(" | ", errors.Select(d => d.ToString())));
    }

    // The point of the whole thing: two calls, two objects. A shared value would hand back the same reference.
    [Test]
    public void TheFactoryBuildsAFreshValueEachTime()
    {
        var built = 0;
        var value = new PerTargetValue(() => { built++; return new object(); });

        var first = value.Create();
        var second = value.Create();

        Assert.That(built, Is.EqualTo(2), "each target must cost its own build");
        Assert.That(first, Is.Not.SameAs(second));
    }
}
