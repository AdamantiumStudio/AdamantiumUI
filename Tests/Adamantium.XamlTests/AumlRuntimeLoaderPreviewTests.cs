using System.Linq;
using Adamantium.Core.TypeParsing;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// What the designer shows is built by the runtime loader, not by the generated code, so it has to build the same tree
/// from the same markup. Each case here previewed wrong or not at all: one value it could not apply took the whole
/// document down, and the designer then called a perfectly visual control "not previewable".
/// </summary>
[TestFixture]
public class AumlRuntimeLoaderPreviewTests
{
    private const string Namespaces =
        "xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\"";

    // A mistake mid-edit is told by its name and costs only what it is in, not the whole preview.
    [TestCase("Bacground=\"Red\"", "Bacground")]
    [TestCase("Grid.Rw=\"1\"", "Grid.Rw")]
    [TestCase("Gri.Row=\"1\"", "Gri")]
    [TestCase("Background=\"{Bindin A}\"", "Bindin")]
    [TestCase("Background=\"{Binding A, Converter={Convertr}}\"", "Convertr")]
    [TestCase("Background=\"{Binding A, Converter={BooleanToVisibilityConverter Bogus=1}}\"", "Bogus")]
    [TestCase("Background=\"{Binding A, Converter={BooleanToVisibilityConverter 1}}\"", "BooleanToVisibilityConverter")]
    [TestCase("Background=\"{Button Foo}\"", "Button")]
    public void AMistypedName_IsReported_AndTheRestIsShown(string attribute, string name)
    {
        var result = AumlLoader.Load($"<Border {Namespaces} {attribute} Width=\"40\"/>");

        var messages = string.Join(" | ", result.Diagnostics);
        Assert.That(result.Diagnostics, Has.Some.Contains(name), messages);
        Assert.That(result.Diagnostics, Has.None.Contains("Resolve error"));
        Assert.That(result.Root, Is.InstanceOf<Border>(), messages);
        Assert.That(((Border)result.Root).Width, Is.EqualTo(40), messages);
    }

    [TestCase("<d:Border Bacground=\"Red\"/>", "Bacground")]
    [TestCase("<d:Bordr/>", "Bordr")]
    public void AMistypedName_OfAClrNamespace_IsReported_AndTheRestIsShown(string element, string name)
    {
        var result = AumlLoader.Load(
            $"<Border {Namespaces} xmlns:d=\"clr-namespace:Adamantium.UI.Controls.Decorators\" Width=\"40\">" +
            $"{element}</Border>");

        var messages = string.Join(" | ", result.Diagnostics);
        Assert.That(result.Diagnostics, Has.Some.Contains(name), messages);
        Assert.That(result.Diagnostics, Has.None.Contains("Resolve error"));
        Assert.That(result.Root, Is.InstanceOf<Border>(), messages);
    }

    [TestCase("{Bindin A}")]
    [TestCase("{ThemeResource }")]
    public void AValueMistypedInALiveEdit_TakesBackThePreviousOne(string value)
    {
        var load = AumlLoader.Load($"<Border {Namespaces} Background=\"Red\" Width=\"40\"/>");
        var border = (Border)load.Root;
        var unset = new Border().Background.ToString();
        Assert.That(border.Background.ToString(), Is.Not.EqualTo(unset));

        AumlLoader.Reconcile(border, load, $"<Border {Namespaces} Background=\"{value}\" Width=\"40\"/>");

        Assert.That(border.Background.ToString(), Is.EqualTo(unset));
        Assert.That(border.Width, Is.EqualTo(40));
    }

    [Test]
    public void APhraseNotFound_IsReported_AndLeavesTheContentEmpty()
    {
        var result = AumlLoader.Load($"<ContentControl {Namespaces} Content=\"{{Localize Strings.NoSuchKey}}\"/>");

        Assert.That(result.Diagnostics, Is.Not.Empty);
        Assert.That(((ContentControl)result.Root).Content, Is.Null);
    }

    [Test]
    public void AMistypedRoot_IsReported_NotACrash()
    {
        var result = AumlLoader.Load($"<Bordr {Namespaces}/>");

        Assert.That(result.Diagnostics, Has.Some.Contains("Bordr"));
        Assert.That(result.Diagnostics, Has.None.Contains("Resolve error"));
    }

    [Test]
    public void ALiveResourceMarker_ConnectsItself_InsteadOfBeingAssigned()
    {
        var result = AumlLoader.Load($"<Border {Namespaces} Background=\"{{ObservableResource Accent}}\"/>");

        Assert.That(result.Root, Is.InstanceOf<Border>(), string.Join(" | ", result.Diagnostics));
        Assert.That(result.Diagnostics.Any(d => d.Contains("cannot be converted")), Is.False, string.Join(" | ", result.Diagnostics));
    }

    [Test]
    public void AnAncestorBinding_TakesItsTypeAndPath_FromThePositionalArguments()
    {
        var result = AumlLoader.Load(
            $"<StackPanel {Namespaces}><Button Command=\"{{Ancestor StackPanel, DataContext.Run}}\"/></StackPanel>");

        Assert.That(result.Root, Is.InstanceOf<StackPanel>(), string.Join(" | ", result.Diagnostics));
        Assert.That(result.Diagnostics, Is.Empty);
    }

    [Test]
    public void AValueTheLoaderCannotApply_IsReported_AndTheRestStillBuilds()
    {
        var result = AumlLoader.Load(
            $"<StackPanel {Namespaces}><Border Width=\"wide\"/><Border/></StackPanel>");

        Assert.That(result.Root, Is.InstanceOf<StackPanel>());
        Assert.That(((StackPanel)result.Root).Children.Count, Is.EqualTo(2));
        Assert.That(result.Diagnostics, Is.Not.Empty);
    }

    [Test]
    public void AnAttachedProperty_IsSetThroughItsOwner()
    {
        var result = AumlLoader.Load($"<Grid {Namespaces}><Border Grid.Row=\"1\" Grid.Column=\"2\"/></Grid>");

        var border = (Border)((Grid)result.Root).Children[0];
        Assert.That(Grid.GetRow(border), Is.EqualTo(1));
        Assert.That(Grid.GetColumn(border), Is.EqualTo(2));
    }

    [Test]
    public void AnElementName_IsCarried_AndABindingMayUseIt()
    {
        var result = AumlLoader.Load(
            $"<StackPanel {Namespaces}><TextBlock x:Name=\"Source\" Text=\"a\"/>" +
            "<TextBlock Text=\"{Binding Text, ElementName=Source}\"/></StackPanel>");

        var source = (TextBlock)((StackPanel)result.Root).Children[0];
        Assert.That(source.Name, Is.EqualTo("Source"));
        Assert.That(result.Diagnostics, Is.Empty);
    }

    [Test]
    public void InlineResources_AreKeyedIntoADictionary()
    {
        // A View root, as the views that carry their own resources are: the transformer resolves every type in it.
        var result = AumlLoader.Load(
            $"<View x:Namespace=\"Test.App\" {Namespaces}><ResourceContext.Resources>" +
            "<SolidColorBrush x:Key=\"Accent\" Color=\"Red\"/><SolidColorBrush x:Key=\"Ink\" Color=\"Blue\"/>" +
            "</ResourceContext.Resources></View>");

        var resources = ResourceContext.GetResources((Adamantium.UI.Core.AdamantiumComponent)result.Root);
        Assert.That(resources, Is.Not.Null, string.Join(" | ", result.Diagnostics));
        Assert.That(resources["Accent"], Is.InstanceOf<SolidColorBrush>());
        Assert.That(resources["Ink"], Is.InstanceOf<SolidColorBrush>());
    }

    // By its short name, as the generator finds it: System.Console holds a private nested Interop+Kernel32+Color, and
    // the loader used to take that one and fail on its missing namespace.
    [Test]
    public void AColorElement_IsTheEnginesColor_NotANestedTypeOfTheSameName()
    {
        var result = AumlLoader.Load(
            $"<View x:Namespace=\"Test.App\" {Namespaces}><ResourceContext.Resources>" +
            "<Color x:Key=\"Accent\">#FF0000FF</Color>" +
            "</ResourceContext.Resources></View>");

        Assert.That(result.Diagnostics, Has.None.Contains("Resolve error"));
        Assert.That(result.Diagnostics, Has.None.Contains("Color"));
        var resources = ResourceContext.GetResources((Adamantium.UI.Core.AdamantiumComponent)result.Root);
        Assert.That(resources["Accent"], Is.EqualTo(TypeParser.Parse<Adamantium.Mathematics.Color>("#FF0000FF")),
            "parsed from its text, not left at its default");
    }

    [Test]
    public void AValueTypeElement_IsParsedFromItsText()
    {
        var result = AumlLoader.Load(
            $"<View x:Namespace=\"Test.App\" {Namespaces}><ResourceContext.Resources>" +
            "<Thickness x:Key=\"Gap\">1 2 3 4</Thickness>" +
            "</ResourceContext.Resources></View>");

        var resources = ResourceContext.GetResources((Adamantium.UI.Core.AdamantiumComponent)result.Root);
        Assert.That(resources["Gap"], Is.EqualTo(new Adamantium.Mathematics.Thickness(1, 2, 3, 4)), string.Join(" | ", result.Diagnostics));
    }

    [Test]
    public void ADataTemplate_BuildsItsContent_WithItsNamedParts()
    {
        var result = AumlLoader.Load(
            $"<ContentControl {Namespaces}><ContentControl.ContentTemplate><DataTemplate>" +
            "<TextBlock x:Name=\"Label\" Text=\"x\"/></DataTemplate></ContentControl.ContentTemplate></ContentControl>");

        var template = ((ContentControl)result.Root).ContentTemplate;
        Assert.That(template, Is.Not.Null, string.Join(" | ", result.Diagnostics));
        var built = template.Build(null);
        Assert.That(built.RootComponent, Is.InstanceOf<TextBlock>());
        Assert.That(built.GetComponentByName("Label"), Is.SameAs(built.RootComponent));
        Assert.That(template.Build(null).RootComponent, Is.Not.SameAs(built.RootComponent), "every build makes its own copy");
    }

    [Test]
    public void AControlTemplate_FollowsTheControl_ThroughItsTemplateBindings()
    {
        var result = AumlLoader.Load(
            $"<ControlTemplate {Namespaces} TargetType=\"Button\"><Border Background=\"{{TemplateBinding Background}}\"/></ControlTemplate>");

        var template = (ControlTemplate)result.Root;
        Assert.That(template.TargetType, Is.EqualTo(typeof(Button)), string.Join(" | ", result.Diagnostics));
        var button = new Button { Background = Brushes.Green };
        var border = (Border)template.Build(button).RootComponent;
        Assert.That(border.Background, Is.SameAs(Brushes.Green));
    }

    [Test]
    public void AControlTemplate_FollowsTheControl_OnAnAttachedProperty()
    {
        var result = AumlLoader.Load(
            $"<ControlTemplate {Namespaces} TargetType=\"Button\"><Border ToolTipService.ToolTip=\"{{TemplateBinding Content}}\"/></ControlTemplate>");

        var template = (ControlTemplate)result.Root;
        var border = (Border)template.Build(new Button { Content = "Run" }).RootComponent;
        Assert.That(ToolTipService.GetToolTip(border), Is.EqualTo("Run"), string.Join(" | ", result.Diagnostics));
    }

    [Test]
    public void AGenericCollectionProperty_IsFilled_NotAssigned()
    {
        var result = AumlLoader.Load(
            $"<Ribbon {Namespaces}><Ribbon.ContextualGroups><RibbonContextualGroup/></Ribbon.ContextualGroups></Ribbon>");

        Assert.That(((Ribbon)result.Root).ContextualGroups.Count, Is.EqualTo(1), string.Join(" | ", result.Diagnostics));
    }

    // new PropertyPath("Name") calls (string, params object[]) with an empty array; the loader took (object) instead.
    [Test]
    public void AParamsArrayLeftEmpty_IsPassedEmpty_AsCSharpDoes()
    {
        var result = AumlLoader.Load(
            $"<Style {Namespaces} Selector=\"TextBlock\"><Setter Property=\"Text\" Value=\"{{Binding Name}}\"/></Style>");

        var binding = (Adamantium.UI.Core.Data.Binding)((Setter)((Style)result.Root).Setters[0]).Value;
        Assert.That(binding.Path.Path, Is.EqualTo("Name"), string.Join(" | ", result.Diagnostics));
        Assert.That(binding.Path.PathParameters, Is.Not.Null.And.Empty);
    }
}
