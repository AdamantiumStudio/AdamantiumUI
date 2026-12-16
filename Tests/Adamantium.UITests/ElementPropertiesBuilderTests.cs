using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// ElementPropertiesBuilder shows an element as a live visual tree explorer does: a section per type that declares its
// registered properties, each with the editor its type has, then a section of what its data context holds.
[TestFixture]
public class ElementPropertiesBuilderTests
{
    private static string PathOf(PropertyDefinition definition) => (definition?.Binding as Binding)?.Path?.Path;

    private static IReadOnlyList<PropertySection> SectionsOf(object target) =>
        new ElementPropertiesBuilder().BuildSections([target]);

    private static PropertySection SectionOf(IReadOnlyList<PropertySection> sections, string header) =>
        sections.FirstOrDefault(section => Equals(section.Header, header));

    private static PropertyDefinition LineOf(IReadOnlyList<PropertySection> sections, string path) =>
        sections.SelectMany(section => section.Properties).FirstOrDefault(line => PathOf(line) == path);

    [Test]
    public void AnElement_IsShownInASectionPerTypeDeclaringItsProperties_ItsOwnFirst()
    {
        var border = new Border { Width = 100, Background = Brushes.Red };
        var sections = SectionsOf(border);
        var chain = new List<object>();
        for (var type = typeof(Border); type != null; type = type.BaseType)
        {
            chain.Add(type.Name);
        }

        var headers = sections.Select(section => section.Header).ToList();
        var widthDeclarer = typeof(Border).GetProperties().First(property => property.Name == "Width").DeclaringType?.Name;

        Assert.Multiple(() =>
        {
            Assert.That(headers.First(), Is.EqualTo(nameof(Border)), "its own type first");
            Assert.That(headers, Is.SubsetOf(chain), "a section for each type of its chain that declares any");
            Assert.That(headers.Select(header => chain.IndexOf(header)), Is.Ordered, "the more derived first");
            Assert.That(sections.All(section => ReferenceEquals(section.Target, border)), Is.True, "each about the element");
            Assert.That(sections.All(section => section.IsExpanded), Is.True, "opened");
            Assert.That(sections.SelectMany(section => section.Properties).Any(line => line is CompositeDefinition
                { Header: nameof(Border) }), Is.False, "a type is a section, not a line holding others");
            Assert.That(SectionOf(sections, widthDeclarer)?.Properties.Any(line => PathOf(line) == "Width"), Is.True,
                "under the type declaring it");
        });
    }

    [Test]
    public void EachLine_HasTheEditorOfItsType()
    {
        var sections = SectionsOf(new Border { Background = Brushes.Red });

        Assert.Multiple(() =>
        {
            Assert.That(LineOf(sections, "Background"), Is.InstanceOf<BrushDefinition>(), "a brush, chosen by its kind");
            Assert.That(LineOf(sections, "BorderThickness"), Is.InstanceOf<ThicknessDefinition>(), "a thickness, typed");
            Assert.That(LineOf(sections, "CornerRadius"), Is.InstanceOf<CornerRadiusDefinition>(), "a radius, typed");
            Assert.That(LineOf(sections, "Width"), Is.InstanceOf<NumericDefinition>());
            Assert.That(LineOf(sections, "Background")?.Header, Is.EqualTo("Background"), "named as declared");
        });
    }

    [Test]
    public void ALineOfARegisteredProperty_TellsWhereItsValueComesFrom()
    {
        var border = new Border { Background = Brushes.Red };
        border.SetBinding(nameof(Border.Width), new Binding("Size") { Source = new { Size = 40.0 } });
        border.SetCurrentValue(Border.CornerRadiusProperty, new CornerRadius(3));
        var sections = SectionsOf(border);

        Assert.Multiple(() =>
        {
            Assert.That(LineOf(sections, "Background").ReadOrigin([border]), Is.EqualTo(ValuePriority.Local));
            Assert.That(LineOf(sections, "Width").ReadOrigin([border]), Is.EqualTo(ValuePriority.Binding));
            Assert.That(LineOf(sections, "BorderThickness").ReadOrigin([border]), Is.EqualTo(ValuePriority.Default));
            Assert.That(LineOf(sections, "CornerRadius").ReadOrigin([border]), Is.EqualTo(ValuePriority.Local),
                "an edit - written as the inspector writes - is no binding");
            Assert.That(LineOf(sections, "Background").ReadOrigin([border, new Border()]), Is.EqualTo(ValuePriority.Default),
                "objects that disagree");
            Assert.That(LineOf(sections, "Background").IsLeftAtDefault([border, new Border()]), Is.False, "given on one");
            Assert.That(LineOf(sections, "BorderThickness").IsLeftAtDefault([border, new Border()]), Is.True);
        });
    }

    [Test]
    public void TheDataContext_IsASectionOfWhatItHolds_EachLineReadThroughTheElement()
    {
        var border = new Border { DataContext = new InspectedShip() };
        var held = SectionsOf(border).Last();

        Assert.Multiple(() =>
        {
            Assert.That(held.Header, Is.EqualTo($"DataContext · {nameof(InspectedShip)}"), "named by the type it holds");
            Assert.That(held.Target, Is.SameAs(border));
            Assert.That(held.Properties.Select(PathOf), Is.EquivalentTo(new[] { "DataContext.Speed", "DataContext.Callsign" }));
            Assert.That(held.Properties.First().ReadOrigin([border]), Is.EqualTo(ValuePriority.Default), "no origin to tell");
            Assert.That(held.Properties.First().IsLeftAtDefault([border]), Is.False, "not left out with the defaults");
        });
    }

    [Test]
    public void AnElementWithoutData_HasNoDataSection()
    {
        var sections = SectionsOf(new Border());

        Assert.That(sections.Any(section => section.Category == "DataContext"), Is.False);
    }

    [Test]
    public void AnObjectThatIsNoElement_IsBuiltByItsPublicProperties()
    {
        var section = SectionsOf(new InspectedShip()).Single();

        Assert.That(section.Properties.Select(PathOf), Is.EquivalentTo(new[] { "Speed", "Callsign" }));
    }

    [Test]
    public void AGridGivenTheBuilder_ShowsEverySectionItBuilds()
    {
        var border = new Border { Background = Brushes.Red };
        var grid = new PropertyGrid { SectionsSource = new object[] { border } };
        var before = grid.Displayed.Count();
        grid.DefinitionBuilder = new ElementPropertiesBuilder();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(1), "one by reflection without it");
            Assert.That(grid.Displayed.Select(section => section.Header).First(), Is.EqualTo(nameof(Border)));
            Assert.That(grid.Displayed.Count(), Is.EqualTo(SectionsOf(border).Count), "one per type");
        });
    }

    [Test]
    public void AThickness_IsTypedAsMarkupWritesIt_AndReadBack()
    {
        var line = new ThicknessDefinition();

        Assert.Multiple(() =>
        {
            Assert.That(line.TextOf(new Thickness(0, 0, 6, 0)), Is.EqualTo("0, 0, 6, 0"));
            Assert.That(line.TextOf(new Thickness(2)), Is.EqualTo("2"), "even, one number");
            Assert.That(line.TryConvert("1, 2, 3, 4", typeof(Thickness), out var value), Is.True);
            Assert.That(value, Is.EqualTo(new Thickness(1, 2, 3, 4)));
            Assert.That(line.TryConvert("wide", typeof(Thickness), out _), Is.False, "text that is no thickness refused");
        });
    }

    [Test]
    public void ACornerRadius_IsTypedAsMarkupWritesIt_AndReadBack()
    {
        var line = new CornerRadiusDefinition();

        Assert.Multiple(() =>
        {
            Assert.That(line.TextOf(new CornerRadius(4)), Is.EqualTo("4"));
            Assert.That(line.TextOf(new CornerRadius(1, 2, 3, 4)), Is.EqualTo("1, 2, 3, 4"));
            Assert.That(line.TryConvert("6", typeof(CornerRadius), out var value), Is.True);
            Assert.That(value, Is.EqualTo(new CornerRadius(6)));
        });
    }
}
