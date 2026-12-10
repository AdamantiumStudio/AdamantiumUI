using System.Collections.Generic;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Markup;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A binding of a type deriving from Binding - a library's binding to its own kind of source, as the scene's
/// UniverseBinding - written in markup as a Binding is: its path, mode and the rest as on any binding, its own properties
/// as on any extension; compiled and loaded alike.</summary>
[TestFixture]
public class DerivedBindingMarkupTests
{
    private const string Written = "<TextBlock Text=\"{app:KindBinding Name, Kind=app:KindBinding, Mode=OneWay}\"/>";

    [Test]
    public void ADerivedBinding_CompilesAsABinding_WithItsOwnProperties()
    {
        var compiled = AumlCodegenHarness.Project(new Dictionary<string, string>
        {
            ["MainWindow.auml"] = AumlCodegenHarness.WindowHeader +
                "xmlns:app=\"clr-namespace:Adamantium.XamlTests;assembly=Adamantium.XamlTests\">" + Written + "</Window>",
        }, references: [Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(KindBinding).Assembly.Location)]);

        Assert.Multiple(() =>
        {
            Assert.That(compiled.Errors, Is.Empty, AumlCodegenHarness.Errors(compiled.Errors));
            Assert.That(compiled.Source, Does.Contain("new global::Adamantium.XamlTests.KindBinding()"));
            Assert.That(compiled.Source, Does.Contain(".Kind = typeof(global::Adamantium.XamlTests.KindBinding)"));
            Assert.That(compiled.Source, Does.Contain("PropertyPath(\"Name\")"), "the path, written in its place");
            Assert.That(compiled.Source, Does.Contain("SetBinding(\"Text\""), "bound, not given what ProvideObject gives");
        });
    }

    [Test]
    public void ADerivedBinding_LoadsAsABinding_AndBinds()
    {
        var loaded = AumlLoader.Load(Written.Replace("<TextBlock ",
            "<TextBlock xmlns=\"http://adamantium/ui\" " +
            "xmlns:app=\"clr-namespace:Adamantium.XamlTests;assembly=Adamantium.XamlTests\" "));
        var text = (TextBlock)loaded.Root;
        Assert.That(text, Is.Not.Null, string.Join(" | ", loaded.Diagnostics));

        text.DataContext = new { Name = "Box" };
        var binding = BindingEngine.GetBindingExpression(text, TextBlock.TextProperty)?.BindingBase as KindBinding;

        Assert.Multiple(() =>
        {
            Assert.That(binding?.Kind, Is.EqualTo(typeof(KindBinding)));
            Assert.That(binding?.Mode, Is.EqualTo(BindingMode.OneWay));
            Assert.That(text.Text, Is.EqualTo("Box"));
        });
    }

    // As an element, and as an input of a MultiBinding: wherever markup takes a binding.
    [TestCase("<TextBlock><TextBlock.Text><app:KindBinding Path=\"Name\" Mode=\"OneWay\"/></TextBlock.Text></TextBlock>",
        "Box")]
    [TestCase("<TextBlock><TextBlock.Text><MultiBinding StringFormat=\"{}{0} {1}\"><app:KindBinding Path=\"Name\"/>" +
              "<Binding Path=\"Name\"/></MultiBinding></TextBlock.Text></TextBlock>", "Box Box")]
    public void ADerivedBinding_IsTakenWhereverABindingIs(string written, string shown)
    {
        const string Prefix = "xmlns:app=\"clr-namespace:Adamantium.XamlTests;assembly=Adamantium.XamlTests\"";
        var compiled = AumlCodegenHarness.Project(new Dictionary<string, string>
        {
            ["MainWindow.auml"] = AumlCodegenHarness.WindowHeader + Prefix + ">" + written + "</Window>",
        }, references: [Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(KindBinding).Assembly.Location)]);
        var loaded = AumlLoader.Load(written.Replace("<TextBlock>", "<TextBlock xmlns=\"http://adamantium/ui\" " + Prefix + ">"));
        var text = (TextBlock)loaded.Root;
        if (text != null)
        {
            text.DataContext = new { Name = "Box" };
        }

        Assert.Multiple(() =>
        {
            Assert.That(compiled.Errors, Is.Empty, AumlCodegenHarness.Errors(compiled.Errors));
            Assert.That(compiled.Source, Does.Contain("new global::Adamantium.XamlTests.KindBinding()"));
            Assert.That(text?.Text, Is.EqualTo(shown), string.Join(" | ", loaded.Diagnostics));
        });
    }
}
