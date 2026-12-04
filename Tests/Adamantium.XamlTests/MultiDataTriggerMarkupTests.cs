using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A MultiDataTrigger written in markup: built and compiled by the generator, and built by the designer's
/// loader, its conditions' bindings read against the host's data.</summary>
[TestFixture]
public class MultiDataTriggerMarkupTests
{
    private const string Body =
        "<Border Classes=\"Pair\"><Border.Styles><Style Selector=\"Border.Pair\"><MultiDataTrigger>" +
        "<MultiDataTrigger.Conditions>" +
        "<Condition Binding=\"{Binding Kind}\" Value=\"Fire\"/><Condition Binding=\"{Binding IsOn}\" Value=\"true\"/>" +
        "</MultiDataTrigger.Conditions>" +
        "<Setter Property=\"Background\" Value=\"Red\"/></MultiDataTrigger></Style></Border.Styles></Border>";

    // A condition of the wrong kind would leave the trigger never holding without a word: the build says it.
    [TestCase("MultiDataTrigger", "<Condition Property=\"IsEnabled\" Value=\"true\"/>", "MultiDataTrigger's Condition tests a Binding")]
    [TestCase("MultiTrigger", "<Condition Binding=\"{Binding IsOn}\" Value=\"true\"/>", "MultiTrigger's Condition tests a Property")]
    public void AConditionOfTheWrongKind_IsWarnedOf(string trigger, string condition, string warning)
    {
        var warnings = AumlCodegenHarness.Warnings(AumlCodegenHarness.WindowHeader + "><Border Classes=\"Pair\"><Border.Styles>" +
            $"<Style Selector=\"Border.Pair\"><{trigger}><{trigger}.Conditions>{condition}</{trigger}.Conditions>" +
            $"<Setter Property=\"Background\" Value=\"Red\"/></{trigger}></Style></Border.Styles></Border></Window>");

        Assert.That(warnings, Has.Some.Contains(warning), string.Join(" | ", warnings));
    }

    [Test]
    public void ARightCondition_IsNotWarnedOf()
    {
        var warnings = AumlCodegenHarness.Warnings(AumlCodegenHarness.WindowHeader + ">" + Body + "</Window>");

        Assert.That(warnings, Has.None.Contains("Condition tests"), string.Join(" | ", warnings));
    }

    [Test]
    public void TheGeneratedCode_Compiles()
    {
        var errors = AumlCodegenHarness.Compile(AumlCodegenHarness.WindowHeader + ">" + Body + "</Window>");

        Assert.That(errors, Is.Empty, string.Join(" | ", errors.Select(d => d.ToString())));
    }

    [Test]
    public void TheLoader_BuildsIt_AndItHoldsOnlyWhileBothMatch()
    {
        var result = AumlLoader.Load(Body.Replace("<Border ",
            "<Border xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\" "));
        var border = (Border)result.Root;
        Assert.That(border, Is.Not.Null, string.Join(" | ", result.Diagnostics));

        border.DataContext = new { Kind = "Fire", IsOn = false };
        var oneOfTwo = (border.Background as SolidColorBrush)?.Color == Colors.Red;
        border.DataContext = new { Kind = "Fire", IsOn = true };
        var both = (border.Background as SolidColorBrush)?.Color == Colors.Red;

        Assert.Multiple(() =>
        {
            Assert.That(oneOfTwo, Is.False);
            Assert.That(both, Is.True);
        });
    }

    // A condition on a property of an ancestor - {Ancestor} is a binding as {Binding} is - next to one on the data.
    private const string OnAnAncestor =
        "<StackPanel Width=\"42\"><Border Classes=\"Pair\"><Border.Styles><Style Selector=\"Border.Pair\"><MultiDataTrigger>" +
        "<MultiDataTrigger.Conditions>" +
        "<Condition Binding=\"{Binding IsOn}\" Value=\"true\"/><Condition Binding=\"{Ancestor StackPanel, Width}\" Value=\"42\"/>" +
        "</MultiDataTrigger.Conditions>" +
        "<Setter Property=\"Background\" Value=\"Red\"/></MultiDataTrigger></Style></Border.Styles></Border></StackPanel>";

    // {Ancestor} and {Self} go wherever a binding does: a trigger's condition, a DataTrigger, a MultiBinding's input.
    [Test]
    public void AncestorAndSelf_AsBindings_Compile()
    {
        var errors = AumlCodegenHarness.Compile(AumlCodegenHarness.WindowHeader + "><StackPanel>" + OnAnAncestor +
            "<Border Classes=\"Wide\"><Border.Styles><Style Selector=\"Border.Wide\">" +
            "<DataTrigger Binding=\"{Self Width}\" Value=\"42\"><Setter Property=\"Background\" Value=\"Red\"/></DataTrigger>" +
            "</Style></Border.Styles></Border>" +
            "<TextBlock Text=\"{MultiBinding {Binding Name}, {Ancestor StackPanel, Width}, {Self Height}}\"/>" +
            "</StackPanel></Window>");

        Assert.That(errors, Is.Empty, string.Join(" | ", errors.Select(d => d.ToString())));
    }

    [Test]
    public void TheLoader_FeedsAMultiBinding_FromAnAncestorAndTheElementItself()
    {
        var result = AumlLoader.Load("<StackPanel xmlns=\"http://adamantium/ui\" Width=\"42\">" +
            "<Border Height=\"3\" Tag=\"{MultiBinding {Ancestor StackPanel, Width}, {Self Height}}\"/></StackPanel>");
        var panel = (Adamantium.UI.Controls.Panels.StackPanel)result.Root;
        Assert.That(panel, Is.Not.Null, string.Join(" | ", result.Diagnostics));

        Assert.That(((Border)panel.Children[0]).Tag, Is.EqualTo(new object[] { 42d, 3d }));
    }

    // A MultiBinding's inputs written in braces - {Binding}, {Ancestor}, {Self} - beside its converter: the generator takes
    // what is not named as an input, not as a property it has none of.
    [TestCase("Tag=\"{MultiBinding {Binding Tag}, {Ancestor StackPanel, Width}, {Self Height}}\"/>")]
    // ...and written as elements, an <Ancestor/> and a <Self/> beside a <Binding/>.
    [TestCase("><Border.Tag><MultiBinding><Binding Path=\"Tag\"/><Ancestor AncestorType=\"StackPanel\" Path=\"Width\"/>" +
              "<Self Path=\"Height\"/></MultiBinding></Border.Tag></Border>")]
    public void AncestorAndSelf_FeedAMultiBinding_InBracesAndAsElements(string border)
    {
        var written = "<Border Height=\"3\" " + border;
        var compiled = AumlCodegenHarness.Project(new System.Collections.Generic.Dictionary<string, string>
        {
            ["MainWindow.auml"] = AumlCodegenHarness.WindowHeader + "><StackPanel Width=\"42\">" + written + "</StackPanel></Window>",
        });
        var loaded = AumlLoader.Load("<StackPanel xmlns=\"http://adamantium/ui\" Width=\"42\">" + written + "</StackPanel>");
        var panel = (Adamantium.UI.Controls.Panels.StackPanel)loaded.Root;

        Assert.Multiple(() =>
        {
            Assert.That(compiled.Errors, Is.Empty, AumlCodegenHarness.Errors(compiled.Errors));
            Assert.That(panel, Is.Not.Null, string.Join(" | ", loaded.Diagnostics));
            Assert.That(((Border)panel?.Children[0])?.Tag, Is.EqualTo(new object[] { null, 42d, 3d }));
        });
    }

    // An input that is not a binding is an error, where it used to be dropped and leave the MultiBinding reading nothing.
    [Test]
    public void AnInputThatIsNotABinding_IsReported_NotDropped()
    {
        const string border = "<Border><Border.Tag><MultiBinding><Binding/><Border/></MultiBinding></Border.Tag></Border>";
        var compiled = AumlCodegenHarness.Project(new System.Collections.Generic.Dictionary<string, string>
        {
            ["MainWindow.auml"] = AumlCodegenHarness.WindowHeader + "><StackPanel>" + border + "</StackPanel></Window>",
        });
        var loaded = AumlLoader.Load("<StackPanel xmlns=\"http://adamantium/ui\">" + border + "</StackPanel>");

        Assert.Multiple(() =>
        {
            Assert.That(compiled.Errors.Select(e => e.GetMessage()), Has.Some.Contains("MultiBinding: 'Border' is not a binding"),
                AumlCodegenHarness.Errors(compiled.Errors));
            Assert.That(loaded.Diagnostics.Select(d => d.ToString()), Has.Some.Contains("MultiBinding: 'Border' is not a binding"),
                string.Join(" | ", loaded.Diagnostics));
        });
    }

    [Test]
    public void TheLoader_BuildsAConditionOnAnAncestor_AndItHoldsWithTheData()
    {
        var result = AumlLoader.Load(OnAnAncestor.Replace("<StackPanel ",
            "<StackPanel xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\" "));
        var panel = (Adamantium.UI.Controls.Panels.StackPanel)result.Root;
        Assert.That(panel, Is.Not.Null, string.Join(" | ", result.Diagnostics));
        var border = (Border)panel.Children[0];

        border.DataContext = new { IsOn = false };
        var dataOff = (border.Background as SolidColorBrush)?.Color == Colors.Red;
        border.DataContext = new { IsOn = true };
        var both = (border.Background as SolidColorBrush)?.Color == Colors.Red;

        Assert.Multiple(() =>
        {
            Assert.That(dataOff, Is.False);
            Assert.That(both, Is.True);
        });
    }
}
