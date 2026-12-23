using System.Linq;
using System.Threading;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A group of an inspector's lines under its heading, in each theme: its width, its switch, the lines that come
/// and go with it, and a group in a group.</summary>
[TestFixture("Fluent")]
[TestFixture("Graphite")]
[TestFixture("MacOs")]
public class GroupDefinitionTests(string themeName)
{
    private const double GridWidth = 360;

    private LampModel _lamp;
    private NumericDefinition _power;
    private GroupDefinition _group;

    [SetUp]
    public void UseTheme()
    {
        var app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(app, null);
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        app.ThemeManager = themes;
        Theme theme = themeName switch
        {
            "Fluent" => new Adamantium.UI.Themes.FluentTheme.Fluent(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.MacOsTheme.MacOs()
        };
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);

        _lamp = new LampModel();
        _power = new NumericDefinition { Header = "Power", Binding = new Binding("Power") };
        _group = new GroupDefinition { Header = "Light", Binding = new Binding("IsOn"), IsExpanded = true };
        _group.Children.Add(_power);
    }

    [Test]
    public void TheHeading_TakesTheWholeWidth_AndTheLinesUnderItStandAtItsLevel()
    {
        var other = new NumericDefinition { Header = "Other", Binding = new Binding("Power") };
        var grid = Build(_group, other);
        var heading = RowOf(grid, _group);
        var layout = PartOf<Grid>(heading, "PART_Layout");

        Assert.Multiple(() =>
        {
            Assert.That(heading.IsHeading, Is.True);
            Assert.That(layout.ColumnDefinitions[0].ActualWidth, Is.GreaterThan(GridWidth / 2));
            Assert.That(RowOf(grid, _power).Indent, Is.Zero);
            Assert.That(PartOf<Grid>(RowOf(grid, other), "PART_Layout").ColumnDefinitions[0].Width.Value,
                Is.EqualTo(grid.EffectiveNameWidth).Within(0.5), "a line after it keeps the shared width");
        });
    }

    [Test]
    public void ALineOfTheWholeWidth_HasNoNameAndNoReset_AndTheOthersKeepTheirs()
    {
        var wide = new NumericDefinition { Header = "Wide", Binding = new Binding("Power"), SpansRow = true };
        var other = new NumericDefinition { Header = "Other", Binding = new Binding("Power") };
        var grid = Build(wide, other);
        var layout = PartOf<Grid>(RowOf(grid, wide), "PART_Layout");
        var beside = PartOf<Grid>(RowOf(grid, other), "PART_Layout");

        Assert.Multiple(() =>
        {
            Assert.That(layout.ColumnDefinitions[2].ActualWidth, Is.GreaterThan(GridWidth - 40));
            Assert.That(PartOf<Adamantium.UI.Controls.Buttons.Button>(RowOf(grid, wide), "PART_Reset").Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(beside.ColumnDefinitions[0].Width.Value, Is.EqualTo(grid.EffectiveNameWidth).Within(0.5));
            Assert.That(PartOf<Adamantium.UI.Controls.Buttons.Button>(RowOf(grid, other), "PART_Reset").Visibility, Is.EqualTo(Visibility.Visible));
        });
    }

    [Test]
    public void TheSwitch_IsAtTheRightEdge_AndTakesTheLinesAwayAndBack()
    {
        var grid = Build(_group);
        var heading = RowOf(grid, _group);
        var toggle = heading.Editor as ToggleSwitch;
        Assert.That(toggle, Is.Not.Null);
        Assert.That(toggle.IsChecked, Is.True);
        var right = toggle.TranslatePoint(new Vector2<double>(toggle.ActualWidth, 0), heading).X;
        Assert.That(right, Is.EqualTo(heading.ActualWidth).Within(12), "nothing after it but a margin");

        toggle.IsChecked = false;
        Lay(grid);
        Assert.Multiple(() =>
        {
            Assert.That(_lamp.IsOn, Is.False);
            Assert.That(RowOf(grid, _power), Is.Null);
            Assert.That(RowOf(grid, _group).IsExpanded, Is.False);
            Assert.That(RowOf(grid, _group).IsSwitchedOff, Is.True);
            Assert.That(_group.IsExpanded, Is.True, "open again once it is switched on");
        });

        _lamp.IsOn = true;
        Lay(grid);
        Assert.That(RowOf(grid, _power), Is.Not.Null, "switched on by the object itself");
    }

    [Test]
    public void AGroupWithNoFlag_HasNoSwitch()
    {
        _group.Binding = null;
        var grid = Build(_group);

        Assert.That(RowOf(grid, _group).Editor, Is.Null);
        Assert.That(RowOf(grid, _power), Is.Not.Null);
    }

    [Test]
    public void ItsAction_IsSaidInWords_AndOfferedWhileItIsOpen()
    {
        _group.ShowActionButton = true;
        _group.ActionCommand = new AdamantiumCommand(() => { });
        _group.ActionTip = "Add a lamp";
        var grid = Build(_group);
        var action = PartOf<ButtonBase>(RowOf(grid, _group), "PART_Action");

        Assert.That(action.Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(action.Content, Is.EqualTo("Add a lamp"));

        grid.ToggleComposite(RowOf(grid, _group));
        Lay(grid);
        Assert.That(action.Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    [Test]
    public void ItsIconButton_WithNothingToSumUp_IsTheResetButtonsSize_InTheirColumn()
    {
        _group.Binding = null;
        _group.ShowActionButton = true;
        _group.ActionCommand = new AdamantiumCommand(() => { });
        _group.ActionIcon = "AddIcon";
        _group.ActionTip = "Add a lamp";
        var grid = Build(_group);
        var action = PartOf<ButtonBase>(RowOf(grid, _group), "PART_Action");
        var reset = PartOf<ButtonBase>(RowOf(grid, _power), "PART_Reset");

        Assert.That(action.ActualWidth, Is.EqualTo(reset.ActualWidth), "an icon's button is the square the others are");
        Assert.That(action.ActualHeight, Is.EqualTo(reset.ActualHeight));
        Assert.That(action.TranslatePoint(new Vector2<double>(action.ActualWidth, 0), grid).X,
            Is.EqualTo(reset.TranslatePoint(new Vector2<double>(reset.ActualWidth, 0), grid).X).Within(1));
    }

    [Test]
    public void ASectionsAction_IsSaidByItsWord()
    {
        var grid = Build(_group);
        var section = grid.Sections[0];
        section.ShowActionButton = true;
        section.ActionText = "Catalog";
        Lay(grid);
        var action = PartOf<ButtonBase>(section, "PART_Action");
        var wide = action.ActualWidth;

        section.ActionText = null;
        Lay(grid);

        Assert.Multiple(() =>
        {
            Assert.That(wide, Is.GreaterThan(40), "as wide as the word needs");
            Assert.That(action.ActualWidth, Is.LessThan(30), "a square with no word");
            Assert.That(action.Content, Is.EqualTo("▶"));
        });
    }

    [Test]
    public void AGroupInAGroup_IsAFoldableLine_WithItsSwatchAndSummary()
    {
        var part = new GroupDefinition { Header = "Glass", Summary = "60 W", Swatch = Colors.Orange };
        var tint = new ColorDefinition { Header = "Tint", Binding = new Binding("Tint") };
        part.Children.Add(tint);
        _group.Children.Add(part);
        var grid = Build(_group);
        var row = RowOf(grid, part);
        var swatch = PartOf<Border>(row, "PART_Swatch");

        Assert.Multiple(() =>
        {
            Assert.That(row.IsNestedHeading, Is.True);
            Assert.That(swatch.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That((swatch.Background as SolidColorBrush)?.Color, Is.EqualTo(Colors.Orange));
            Assert.That(PartOf<ContentPresenter>(row, "PART_Value").Content, Is.EqualTo("60 W"));
            Assert.That(PartOf<Border>(RowOf(grid, _group), "PART_Swatch").Visibility, Is.EqualTo(Visibility.Collapsed));
        });

        grid.ToggleComposite(row);
        part.Swatch = Colors.Red;
        part.Summary = "40 W";
        Lay(grid);
        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, tint).Indent, Is.EqualTo(grid.Indent), "its lines one step in");
            Assert.That((swatch.Background as SolidColorBrush)?.Color, Is.EqualTo(Colors.Red));
            Assert.That(PartOf<ContentPresenter>(RowOf(grid, part), "PART_Value").Content, Is.EqualTo("40 W"));
        });
    }

    // The items' copies of the line, each a foldable line of the group; an item added on the thread its owner lives on
    // gets its line on the grid's.
    [Test]
    public void AListInAGroup_GivesEachItemAFoldableLine()
    {
        _lamp.Parts.Add(new LampModel { Power = 10 });
        var part = new GroupDefinition();
        part.SetBinding(PropertyDefinition.HeaderProperty, new Self { Path = "Inspected.Power" });
        part.SetBinding(GroupDefinition.SwatchProperty, new Self { Path = "Inspected.Tint" });
        part.Children.Add(new NumericDefinition { Header = "Power", Binding = new Binding("Power") });
        var parts = new ItemsDefinition { Binding = new Binding("Parts"), ShowOwnLine = false, ShowItemHeadings = false };
        parts.Children.Add(part);
        _group.Children.Add(parts);
        var grid = Build(_group);

        Assert.That(RowsOf(grid, part).Select(row => row.IsNestedHeading), Is.EqualTo(new[] { true }));
        _lamp.Parts[0].Tint = Colors.Red;
        Lay(grid);
        Assert.That((PartOf<Border>(RowOf(grid, part), "PART_Swatch").Background as SolidColorBrush)?.Color,
            Is.EqualTo(Colors.Red), "the color follows the item");

        var adding = new Thread(() => _lamp.Parts.Add(new LampModel { Power = 20 }));
        adding.Start();
        adding.Join();
        Lay(grid);

        Assert.That(RowsOf(grid, part).Select(row => row.Definition.Header), Is.EqualTo(new object[] { 10.0, 20.0 }));

        grid.ToggleComposite(RowsOf(grid, part).Last());
        Lay(grid);
        Assert.That(RowsOf(grid, part).Select(row => row.IsExpanded), Is.EqualTo(new[] { false, true }),
            "each item folds on its own");
    }

    private PropertyGrid Build(params PropertyDefinition[] lines)
    {
        var section = new PropertySection { Header = "Lamp", Target = _lamp, IsExpanded = true };
        foreach (var line in lines)
            section.Properties.Add(line);

        var grid = new PropertyGrid();
        grid.Sections.Add(section);
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        TreeLoop.Of(grid);
        Lay(grid);
        return grid;
    }

    private static void Lay(PropertyGrid grid)
    {
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(grid);
        TreeLoop.Flush(grid);
        grid.Measure(new Size<double>(GridWidth, 600), force: true);
        grid.Arrange(new Rect(0, 0, GridWidth, 600));
    }

    private static PropertyRow RowOf(PropertyGrid grid, PropertyDefinition definition) => RowsOf(grid, definition).FirstOrDefault();

    private static PropertyRow[] RowsOf(PropertyGrid grid, PropertyDefinition definition) =>
        grid.Sections.SelectMany(section => ((IUIComponent)section.Content).VisualChildren).OfType<PropertyRow>()
            .Where(row => ReferenceEquals(row.Definition?.AsWritten, definition)).ToArray();

    private static T PartOf<T>(IUIComponent root, string name) where T : class, IUIComponent
    {
        foreach (var child in root.VisualChildren)
        {
            if (child is T { Name: var own } part && own == name) return part;
            if (PartOf<T>(child, name) is { } nested) return nested;
        }

        return null;
    }
}
