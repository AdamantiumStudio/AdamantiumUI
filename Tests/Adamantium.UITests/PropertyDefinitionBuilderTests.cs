using System.ComponentModel;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// PropertyDefinitionBuilder turns a type into ordinary definitions with ordinary bindings, by reflection.
[TestFixture]
public class PropertyDefinitionBuilderTests
{
    private sealed class Nested
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    private sealed class Component
    {
        [System.ComponentModel.Category("General")]
        public string Name { get; set; } = "one";

        [System.ComponentModel.Category("General")]
        [DisplayName("Is enabled")]
        public bool IsEnabled { get; set; }

        [System.ComponentModel.Category("Transform")]
        public int Order { get; set; }

        [System.ComponentModel.Category("Transform")]
        public Visibility Visibility { get; set; }

        [System.ComponentModel.Category("Transform")]
        public Nested Offset { get; set; } = new();

        public string ReadOnlyByLackOfSetter { get; } = "fixed";

        [Browsable(false)]
        public string Hidden { get; set; } = "not shown";
    }

    private static string PathOf(PropertyDefinition definition) => (definition?.Binding as Binding)?.Path?.Path;

    private static PropertyDefinition Definition(PropertyDefinitionBuilder builder, string path) =>
        builder.Build(typeof(Component)).FirstOrDefault(d => PathOf(d) == path);

    [Test]
    public void EachTypeGetsTheDefinitionThatFitsIt()
    {
        var builder = new PropertyDefinitionBuilder();

        Assert.Multiple(() =>
        {
            Assert.That(Definition(builder, "Name"), Is.InstanceOf<StringDefinition>());
            Assert.That(Definition(builder, "IsEnabled"), Is.InstanceOf<BooleanDefinition>());
            Assert.That(Definition(builder, "Order"), Is.InstanceOf<NumericDefinition>());
            Assert.That(Definition(builder, "Visibility"), Is.InstanceOf<SelectorDefinition>());
            Assert.That(Definition(builder, "Offset"), Is.InstanceOf<CompositeDefinition>(),
                "an object opens into properties of its own");
        });
    }

    // What the builder writes is a BINDING, not a member name - the same thing markup would have declared, so a
    // generated inspector can do everything a written one can.
    [Test]
    public void WhatItBuildsAreRealBindings()
    {
        var name = Definition(new PropertyDefinitionBuilder(), "Name");

        Assert.That(name.Binding, Is.InstanceOf<Binding>());
        Assert.That(((Binding)name.Binding).Path.Path, Is.EqualTo("Name"));
    }

    [Test]
    public void AnEnumPropertyKnowsItsOwnValues()
    {
        var choice = (SelectorDefinition)Definition(new PropertyDefinitionBuilder(), "Visibility");

        Assert.That(choice.EnumType, Is.EqualTo(typeof(Visibility)));
        Assert.That(choice.GetChoices(), Does.Contain(Visibility.Collapsed));
    }

    // A nested binding has to be qualified by the property that HOLDS it, or reading it off the target finds nothing:
    // "X" means nothing on the component, "Offset.X" is the value.
    [Test]
    public void NestedPropertiesCarryTheWholePath()
    {
        var composite = (CompositeDefinition)Definition(new PropertyDefinitionBuilder(), "Offset");

        Assert.That(composite.Children.Select(PathOf), Is.EquivalentTo(new[] { "Offset.X", "Offset.Y" }));
    }

    [Test]
    public void ADepthOfZeroStopsBeforeOpeningObjects()
    {
        var builder = new PropertyDefinitionBuilder { MaxDepth = 0 };
        var definition = Definition(builder, "Offset");

        Assert.Multiple(() =>
        {
            Assert.That(definition, Is.Not.InstanceOf<CompositeDefinition>(), "not opened");
            Assert.That(definition.IsReadOnly, Is.True, "and shown as text nobody can edit, rather than left out");
        });
    }

    [Test]
    public void WhatCannotBeWrittenIsReadOnly()
    {
        Assert.That(Definition(new PropertyDefinitionBuilder(), "ReadOnlyByLackOfSetter").IsReadOnly, Is.True,
            "a property with no setter must not offer an edit that cannot land");
    }

    [Test]
    public void WhatTheTypeHidesIsNotShown()
    {
        Assert.That(Definition(new PropertyDefinitionBuilder(), "Hidden"), Is.Null);
    }

    [Test]
    public void NamesAreMadeReadable()
    {
        var builder = new PropertyDefinitionBuilder();

        Assert.Multiple(() =>
        {
            Assert.That(Definition(builder, "IsEnabled").Header, Is.EqualTo("Is enabled"), "[DisplayName] wins");
            Assert.That(Definition(builder, "ReadOnlyByLackOfSetter").Header, Is.EqualTo("Read Only By Lack Of Setter"),
                "and without one the name is spaced out, as every inspector shows it");
        });
    }

    [Test]
    public void CategoriesBecomeSections()
    {
        var sections = new PropertyDefinitionBuilder().BuildSections(typeof(Component));

        Assert.That(sections.Select(s => s.Category), Does.Contain("General").And.Contain("Transform"));

        var general = sections.First(s => s.Category == "General");
        Assert.That(general.Properties.Select(PathOf), Is.EquivalentTo(new[] { "Name", "IsEnabled" }));
    }

    private sealed class Placed
    {
        public Vector2<double> Offset { get; set; } = new(3, 4);

        public Nested Corner { get; set; } = new() { X = 7 };

        public Brush Fill { get; set; }
    }

    [Test]
    public void AVectorOpensIntoItsFields_AndAnEditReachesTheObject()
    {
        var line = (CompositeDefinition)new PropertyDefinitionBuilder().Build(typeof(Placed)).First(one => PathOf(one) == "Offset");
        var target = new Placed();
        var x = line.Children.First(child => PathOf(child) == "Offset.X");

        BoundValue.WriteOnce(target, x.Binding, 12.0, null);

        Assert.Multiple(() =>
        {
            Assert.That(line.Children.Select(PathOf), Is.EqualTo(new[] { "Offset.X", "Offset.Y" }), "not IsZero");
            Assert.That(x, Is.InstanceOf<NumericDefinition>());
            Assert.That(x.Header, Is.EqualTo("X"));
            Assert.That(target.Offset, Is.EqualTo(new Vector2<double>(12, 4)));
        });
    }

    [Test]
    public void APartsDefault_IsWhatItsOwnerStartsWith_NotAFreshPart()
    {
        var lines = new PropertyDefinitionBuilder().Build(typeof(Placed)).OfType<CompositeDefinition>()
            .SelectMany(line => line.Children).ToDictionary(PathOf);

        Assert.Multiple(() =>
        {
            Assert.That(lines["Offset.X"].DefaultValue, Is.EqualTo(3.0));
            Assert.That(lines["Corner.X"].DefaultValue, Is.EqualTo(7.0));
            Assert.That(lines["Corner.Y"].DefaultValue, Is.EqualTo(0.0));
        });
    }

    [Test]
    public void ABrushLine_OffersNoBrushesOfTheControlsOwnDrawing()
    {
        var built = (BrushDefinition)new PropertyDefinitionBuilder().Build(typeof(Placed)).First(one => PathOf(one) == "Fill");
        var names = built.Kinds.Select(kind => kind.Name).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(names, Does.Contain("SolidColorBrush").And.Contain("LinearGradientBrush"));
            Assert.That(names, Does.Not.Contain("CanvasArrowBrush").And.Not.Contain("CanvasGridBrush"));
            Assert.That(names, Does.Not.Contain("InkBrush").And.Not.Contain("CurrentColorBrush"));
        });
    }

    // One section per object is the shape an entity inspector has: a component is a section, its properties are lines.
    // The builder knows nothing about entities - it is handed objects.
    [Test]
    public void OneSectionPerObject()
    {
        var sections = new PropertyDefinitionBuilder().BuildSections(new object[] { new Component(), new Nested() });

        Assert.Multiple(() =>
        {
            Assert.That(sections.Count, Is.EqualTo(2));
            Assert.That(sections[0].Header, Is.EqualTo("Component"));
            Assert.That(sections[1].Header, Is.EqualTo("Nested"));
            Assert.That(sections[1].Target, Is.InstanceOf<Nested>(), "each section inspects its own object");
        });
    }
}
