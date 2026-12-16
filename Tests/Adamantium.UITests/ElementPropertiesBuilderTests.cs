using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// ElementPropertiesBuilder shows an element as a live visual tree explorer does: its registered properties by the type
// that declares them, then what its data context holds.
[TestFixture]
public class ElementPropertiesBuilderTests
{
    private static string PathOf(PropertyDefinition definition) => (definition?.Binding as Binding)?.Path?.Path;

    private static PropertySection SectionOf(object target) => new ElementPropertiesBuilder().BuildSections([target])[0];

    private static CompositeProperty GroupOf(PropertySection section, string header) =>
        section.Properties.OfType<CompositeProperty>().FirstOrDefault(group => Equals(group.Header, header));

    [Test]
    public void AnElement_IsShownByThePropertiesGivenAValue_GroupedByTheTypeDeclaringThem_ItsOwnFirst()
    {
        var section = SectionOf(new Border { Width = 100, Background = Brushes.Red });
        var groups = section.Properties.OfType<CompositeProperty>().Select(group => group.Header)
            .Where(header => !Equals(header, "Default")).ToList();
        var chain = new System.Collections.Generic.List<object>();
        for (var type = typeof(Border); type != null; type = type.BaseType)
        {
            chain.Add(type.Name);
        }

        var background = GroupOf(section, nameof(Border))?.Children.FirstOrDefault(line => PathOf(line) == "Background");
        var widthDeclarer = typeof(Border).GetProperties().First(property => property.Name == "Width").DeclaringType?.Name;

        Assert.Multiple(() =>
        {
            Assert.That(section.Header, Is.EqualTo(nameof(Border)));
            Assert.That(groups.First(), Is.EqualTo(nameof(Border)), "its own type first");
            Assert.That(groups, Is.SubsetOf(chain), "one group for each type of its chain that declares any");
            Assert.That(groups.Select(header => chain.IndexOf(header)), Is.Ordered, "the more derived first");
            Assert.That(GroupOf(section, nameof(Border)).IsExpanded, Is.True, "its own opened");
            Assert.That(background, Is.Not.Null, "bound by the name of the property");
            Assert.That(background?.Header, Is.EqualTo("Background"), "named as declared");
            Assert.That(background, Is.Not.InstanceOf<CompositeProperty>(), "an object value is one line, never opened");
            Assert.That(GroupOf(section, widthDeclarer)?.Children.Any(line => PathOf(line) == "Width"), Is.True,
                "under the type declaring it");
        });
    }

    [Test]
    public void ThePropertiesAtTheirDefault_StandInOneClosedGroup_AfterTheTypes()
    {
        var section = SectionOf(new Border { Background = Brushes.Red });
        var defaults = GroupOf(section, "Default");

        Assert.Multiple(() =>
        {
            Assert.That(defaults, Is.Not.Null);
            Assert.That(defaults?.IsExpanded, Is.False, "closed");
            Assert.That(defaults?.Children.Any(line => PathOf(line) == "BorderThickness"), Is.True, "one left as it was");
            Assert.That(defaults?.Children.Any(line => PathOf(line) == "Background"), Is.False, "one given a value is not");
            Assert.That(section.Properties.Last(), Is.SameAs(defaults), "after the types, with no data");
        });
    }

    [Test]
    public void TheDataContext_IsShownByWhatItHolds_EachLineReadThroughTheElement()
    {
        var section = SectionOf(new Border { DataContext = new InspectedShip() });
        var held = section.Properties.Last() as CompositeProperty;

        Assert.Multiple(() =>
        {
            Assert.That(held?.Header, Is.EqualTo("DataContext"));
            Assert.That(held?.Summary, Is.EqualTo(nameof(InspectedShip)), "named by the type it holds");
            Assert.That(held?.Children.Select(PathOf), Is.EquivalentTo(new[] { "DataContext.Speed", "DataContext.Callsign" }));
        });
    }

    [Test]
    public void AnElementWithoutData_HasNoDataGroup()
    {
        var section = SectionOf(new Border());

        Assert.That(GroupOf(section, "DataContext"), Is.Null);
    }

    [Test]
    public void AnObjectThatIsNoElement_IsBuiltByItsPublicProperties()
    {
        var section = SectionOf(new InspectedShip());

        Assert.That(section.Properties.Select(PathOf), Is.EquivalentTo(new[] { "Speed", "Callsign" }));
    }

    [Test]
    public void AGridGivenTheBuilder_BuildsItsSectionsWithIt()
    {
        var border = new Border { Background = Brushes.Red };
        var grid = new PropertyGrid { SectionsSource = new object[] { border } };
        var before = GroupOf(grid.Displayed.Single(), nameof(Border));
        grid.DefinitionBuilder = new ElementPropertiesBuilder();
        var after = grid.Displayed.Single();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null, "read by reflection without it");
            Assert.That((after.Properties.First() as CompositeProperty)?.Header, Is.EqualTo(nameof(Border)));
        });
    }
}
