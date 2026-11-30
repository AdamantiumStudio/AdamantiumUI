using System;
using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Markup;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A comma inside an index's brackets parts its keys, not the binding's arguments: <c>{Binding Cells[1,2],
/// Mode=TwoWay}</c> is the path <c>Cells[1,2]</c> and a mode.</summary>
[TestFixture]
public class IndexedPathMarkupTests
{
    private const string Namespaces =
        "xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\"";

    [TestCase("{Binding Cells[1,2], Mode=TwoWay}", "Cells[1,2]")]
    [TestCase("{Binding Path=Table[0, 1], Mode=TwoWay}", "Table[0, 1]")]
    [TestCase("{Binding Names[Smith, John], Mode=TwoWay}", "Names[Smith, John]")]
    public void AnIndexWithACommaInMarkup_KeepsItsWholePath(string binding, string path)
    {
        var result = AumlLoader.Load($"<Border {Namespaces} Width=\"{binding}\"/>");
        var border = (MeasurableUIComponent)result.Root;
        var written = (Binding)BindingEngine.GetBindingExpression(border, MeasurableUIComponent.WidthProperty).BindingBase;

        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics.Where(d => !d.StartsWith("warning:", StringComparison.Ordinal)), Is.Empty);
            Assert.That(written.Path.Path, Is.EqualTo(path));
            Assert.That(written.Mode, Is.EqualTo(BindingMode.TwoWay), "the part after the bracket was lost");
        });
    }

    // Outside a path a bracket is only text: one left open in a format does not swallow the arguments after it.
    [TestCase("{Binding Total, StringFormat=x], Mode=TwoWay}", "Total")]
    [TestCase("{Binding Total, ConverterParameter=[, Mode=TwoWay}", "Total")]
    [TestCase("{Binding Settings[a=b], Mode=TwoWay}", "Settings[a=b]")]
    public void ABracketOutsideAPath_IsOnlyText(string binding, string path)
    {
        AnIndexWithACommaInMarkup_KeepsItsWholePath(binding, path);
    }

    [Test]
    public void AnIndexWithACommaInMarkup_Compiles()
    {
        var markup = AumlCodegenHarness.WindowHeader + "><Border Width=\"{Binding Cells[1,2], Mode=TwoWay}\"/></Window>";

        var code = AumlCodegenHarness.Generate(markup, out var errors);
        var compiled = AumlCodegenHarness.Compile(markup);

        Assert.Multiple(() =>
        {
            Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
            Assert.That(code, Does.Contain("\"Cells[1,2]\""));
            Assert.That(compiled, Is.Empty, string.Join(" | ", compiled.Select(d => d.ToString())));
        });
    }
}
