using System.Linq;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Markup;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A resource marker written with no key - <c>{ResourceReference }</c> mid-edit - fails the build and the
/// preview with a message naming it, where it used to crash the generator with an index out of range.</summary>
[TestFixture]
public class ResourceKeyMissingTests
{
    [TestCase("ResourceReference")]
    [TestCase("ObservableResource")]
    [TestCase("ThemeResource")]
    public void AMarkerWithNoKey_FailsTheBuildByName(string marker)
    {
        AumlCodegenHarness.Generate(
            AumlCodegenHarness.WindowHeader + $"><Border Background=\"{{{marker} }}\"/></Window>", out var errors);

        var messages = errors.Select(e => e.GetMessage()).ToList();
        Assert.That(messages, Has.Some.Contains($"{{{marker}}} on Background names no key"), string.Join(" | ", messages));
        Assert.That(messages, Has.None.Contains("AUML generation failed"), "a missing key is a mistake to report, not a crash");
    }

    [TestCase("ResourceReference")]
    [TestCase("ObservableResource")]
    [TestCase("ThemeResource")]
    public void AMarkerWithNoKey_IsReportedByThePreview_WhichShowsTheRest(string marker)
    {
        var result = AumlLoader.Load(
            "<Border xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\" " +
            $"Background=\"{{{marker} }}\" Width=\"40\"/>");

        Assert.That(result.Diagnostics, Has.Exactly(1).Items, string.Join(" | ", result.Diagnostics));
        Assert.That(result.Diagnostics[0], Does.Contain($"{{{marker}}} on Background names no key"));
        Assert.That(result.Root, Is.InstanceOf<Border>());
        Assert.That(((Border)result.Root).Width, Is.EqualTo(40));
    }

    [Test]
    public void AStyleSetterWithNoKey_IsReported_NotACrash()
    {
        var result = AumlLoader.Load(
            "<Border xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\"><Border.Style>" +
            "<Style Selector=\"Border\"><Setter Property=\"Background\" Value=\"{ThemeResource }\"/></Style></Border.Style></Border>");

        Assert.That(result.Diagnostics, Has.Some.Contains("{ThemeResource} on Value names no key"),
            string.Join(" | ", result.Diagnostics));
        Assert.That(result.Diagnostics, Has.None.Contains("Resolve error"));
    }

    [Test]
    public void AnAssemblyNotReferenced_IsNamedByTheBuild_NotACrash()
    {
        AumlCodegenHarness.Generate(
            AumlCodegenHarness.WindowHeader + " xmlns:web=\"clr-namespace:Not.Here;assembly=Not.Here\"><web:Page/></Window>",
            out var errors);

        var messages = errors.Select(e => e.GetMessage()).ToList();
        Assert.That(messages, Has.Some.Contains("Assembly Not.Here could not be found"), string.Join(" | ", messages));
        Assert.That(messages, Has.None.Contains("AUML generation failed"));
    }
}
