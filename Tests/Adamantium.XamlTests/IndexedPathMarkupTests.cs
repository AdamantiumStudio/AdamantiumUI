using System;
using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Markup.Parsers;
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

    // Brackets are an index only in the path of an extension that takes one - its first unnamed argument, the second of
    // {Ancestor}, or Path= - and only outside braces nested in it.
    [TestCase("Binding", "Cells[1,2], Mode=TwoWay", 0, 0, 10)]
    [TestCase("Binding", "Path=Cells[1,2], Mode=TwoWay", 0, 0, 15)]
    [TestCase("Binding", "Total, StringFormat=x], Mode=TwoWay", 6, 1, 22)]
    [TestCase("Localize", "Menu[File, Fallback=File", 0, 0, 9)]
    [TestCase("Binding", "Name, Converter={t:Wrap Text=[}, Mode=TwoWay", 5, 1, 31)]
    [TestCase("x:Ancestor", "local:Grid, Rows[0, 1].Name, Mode=OneWay", 11, 1, 27)]
    [TestCase("Ancestor", "Rows[0, 1].Name, Mode=OneWay", 0, 0, 6)]
    [TestCase("Binding", "Names[O'Brien], Mode=TwoWay", 0, 0, 14)]
    public void AnArgument_EndsWhereTheParserSays(string extension, string body, int start, int unnamedBefore, int end)
    {
        var pathArgument = MarkupArguments.PathArgument(extension);

        Assert.That(MarkupArguments.FindArgumentEnd(body, start, unnamedBefore, pathArgument), Is.EqualTo(end));
    }

    [TestCase("Settings[a=b]", -1)]
    [TestCase("Path=Table[a=b]", 4)]
    [TestCase("{local:Inner Text=x}", -1)]
    [TestCase("'a=b'", -1)]
    [TestCase("Mode=TwoWay", 4)]
    [TestCase("Names[O'Brien]", -1)]
    public void AnArgumentsName_EndsAtItsOwnEquals(string argument, int end)
    {
        Assert.That(MarkupArguments.FindNameEnd(argument, 0, argument.Length), Is.EqualTo(end));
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
