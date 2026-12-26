using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// An element inspected stays as it was: a row never takes an element it shows - a border's child - out of its tree.
[TestFixture]
public class InspectedElementTreeTests
{
    private FakeApp _app;
    private Window _window;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void UseFluent()
    {
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [TearDown]
    public void LetGo()
    {
        (_window as HostWindow)?.Close();
        TreeLoop.Context.Focus.Reset();
    }

    [TestCase(0, TestName = "ABorderInspected_KeepsItsChild")]
    [TestCase(1, TestName = "APanelInspected_KeepsItsChildren")]
    [TestCase(2, TestName = "ATextInspected_KeepsItsText")]
    public void AnElementInspected_StaysAsItWas(int which)
    {
        var record = new DateTimeGridEditorTests.Record();
        var name = new TextBlock { Classes = { "Name" } };
        name.SetBinding(TextBlock.TextProperty, new Binding("Length"));
        var distance = new TextBlock { Text = "12 km" };
        var stack = new StackPanel { Children = { name, distance } };
        var plate = new Border { DataContext = record, Child = stack, Padding = new Thickness(4) };
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        var root = new StackPanel { Children = { plate, grid } };
        Shown(root);
        var before = (name.Text, distance.Text, name.DesiredSize, stack.DesiredSize, plate.DesiredSize, record.Length);
        IUIComponent[] targets = [plate, stack, name];
        grid.SectionsSource = new object[] { targets[which] };
        Settle();
        var after = (name.Text, distance.Text, name.DesiredSize, stack.DesiredSize, plate.DesiredSize, record.Length);

        Assert.Multiple(() =>
        {
            Assert.That(Within<PropertyRow>(grid), Is.Not.Empty, "the rows are shown");
            Assert.That(after, Is.EqualTo(before), "texts, sizes and data as they were");
            Assert.That(stack.VisualParent, Is.SameAs(plate), "the child still in its border");
        });
    }

    [Test]
    public void AnInspectorTellingOrigins_TagsEachRow_AndAskedForTheSetOnes_LeavesTheDefaultsOut()
    {
        var plate = new Border { Padding = new Thickness(4) };
        plate.SetBinding(nameof(Border.Width), new Binding("Size") { Source = new { Size = 80.0 } });
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder(), ShowValueOrigins = true };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();
        var all = Within<PropertyRow>(grid).Count();
        // Read now: the rows are re-aimed, not replaced, when the filter changes what is shown.
        var padding = RowOf(grid, "Padding")?.Origin;
        var width = RowOf(grid, "Width")?.Origin;
        var badge = Within<Border>(RowOf(grid, "Padding")).FirstOrDefault(mark => mark.Name == "OriginBadge");
        var shown = badge?.Visibility;
        var tag = badge == null ? null : ToolTipService.GetToolTip(badge) as string;
        var letter = badge == null ? null : Within<TextBlock>(badge).FirstOrDefault()?.Text;
        var quiet = Within<Border>(RowOf(grid, "BorderThickness")).FirstOrDefault(mark => mark.Name == "OriginBadge")?.Visibility;
        var name = Within<TextBlock>(RowOf(grid, "Padding")).First(text => text.Text == "Padding");
        var gap = badge == null ? 0 : name.TranslatePoint(new Vector2<double>(0, 0), badge).X - badge.RenderSize.Width;

        grid.HideDefaultValues = true;
        Settle();
        var rows = Within<PropertyRow>(grid).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(padding, Is.EqualTo(ValuePriority.Local));
            Assert.That(width, Is.EqualTo(ValuePriority.Binding));
            Assert.That(shown, Is.EqualTo(Visibility.Visible), "a letter marks a value set");
            Assert.That(letter, Is.EqualTo("L"), "local");
            Assert.That(tag, Is.Not.Empty, "its tip says where from");
            Assert.That(quiet, Is.EqualTo(Visibility.Collapsed), "none on a value at its default");
            Assert.That(gap, Is.GreaterThanOrEqualTo(5), "the letter stands clear of the name");
            Assert.That(rows.Count, Is.LessThan(all), "fewer rows");
            Assert.That(rows.Select(row => row.Definition.Header), Does.Not.Contain("BorderThickness"), "none at its default");
            Assert.That(rows.Select(row => row.Definition.Header), Does.Contain("Padding").And.Contain("Width"));
            Assert.That(rows.Select(row => row.Definition.Header), Does.Contain("ActualWidth"), "a read-only value stays");
        });
    }

    [Test]
    public void AnObjectNotThere_IsMadeByItsKind_AndOpensIntoItsLines()
    {
        var plate = new Border();
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();
        var shadow = RowOf(grid, "Shadow");
        var choices = (shadow?.Editor as DropDown)?.ItemsSource?.Cast<ObjectKind>().Select(kind => kind.Name).ToList();

        Choose(shadow, nameof(Shadow));
        Settle();
        var lines = Within<PropertyRow>(grid).Select(row => (row.Definition.Binding as Binding)?.Path?.Path).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(choices, Is.EqualTo(new[] { grid.NoneText, nameof(Shadow) }), "nothing, or the one kind there is");
            Assert.That(plate.Shadow, Is.Not.Null, "made");
            Assert.That(lines, Does.Contain("Shadow.BlurRadius").And.Contain("Shadow.Color"), "opened into its lines");
        });
    }

    [Test]
    public void ABrush_IsChosenAmongEveryKind_AndASolidOneTurnedGradientKeepsItsColor()
    {
        var plate = new Border { Background = new SolidColorBrush(Colors.Red) };
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();
        var background = RowOf(grid, "Background");
        var kinds = (background?.Editor as DropDown)?.ItemsSource?.Cast<ObjectKind>().Select(kind => kind.Name).ToList();

        Choose(background, nameof(LinearGradientBrush));
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(kinds, Is.SupersetOf(new[] { nameof(SolidColorBrush), nameof(LinearGradientBrush),
                nameof(RadialGradientBrush), nameof(ConicGradientBrush), nameof(ImageBrush), nameof(NoiseBrush),
                nameof(MeshGradientBrush), nameof(VisualBrush) }), "every kind of brush");
            Assert.That(plate.Background, Is.InstanceOf<LinearGradientBrush>());
            Assert.That((plate.Background as LinearGradientBrush)?.GradientStops.First().Color, Is.EqualTo(Colors.Red),
                "from the color it had");
        });
    }

    [Test]
    public void ABrushesLineEdited_PutsANewBrushInTheProperty_AndLeavesTheOneHeldAlone()
    {
        var held = new SolidColorBrush(Colors.Red);
        var plate = new Border { Background = held, BorderBrush = Brushes.Transparent };
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();
        var row = RowAt(grid, "Background.Color");
        object written = null;
        grid.ValueChanging += (_, about) => written ??= about.Property.ReadValue(plate);

        var same = grid.Write(row, Colors.Red);
        grid.Write(row, Colors.Blue);
        grid.Write(RowAt(grid, "BorderBrush.Color"), Colors.Green);
        Settle();
        var lines = Within<PropertyRow>(grid).Select(line => (line.Definition.Binding as Binding)?.Path?.Path).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(same, Is.False, "the color it has already: nothing to write");
            Assert.That(written, Is.SameAs(held), "an undo puts the brush itself back");
            Assert.That(held.Color, Is.EqualTo(Colors.Red), "the brush itself untouched");
            Assert.That((plate.Background as SolidColorBrush)?.Color, Is.EqualTo(Colors.Blue));
            Assert.That(RowAt(grid, "Background.Color"), Is.SameAs(row), "the line edited stays, its editor open");
            Assert.That(row.Value, Is.EqualTo(Colors.Blue));
            Assert.That((plate.BorderBrush as SolidColorBrush)?.Color, Is.EqualTo(Colors.Green), "a frozen one as any");
            Assert.That(plate.BorderBrush.Opacity, Is.EqualTo(1), "and seen");
            Assert.That(lines, Does.Not.Contain("Background.InheritanceParent"), "only what the brush registers");
        });
    }

    [Test]
    public void AGradientsStopEditedOrTakenOut_LeavesTheGradientHeldAlone()
    {
        var held = new LinearGradientBrush { GradientStops = { new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1) } };
        var plate = new Border { Background = held };
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();
        var row = RowAt(grid, "Background.GradientStops[1].Color");

        grid.Write(row, Colors.Green);
        Settle();
        var edited = (plate.Background as GradientBrush)?.GradientStops[1].Color;
        var sameRow = ReferenceEquals(RowAt(grid, "Background.GradientStops[1].Color"), row);
        Choose(RowAt(grid, "Background.GradientStops[0]"), grid.RemoveText);
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(edited, Is.EqualTo(Colors.Green));
            Assert.That(sameRow, Is.True, "the line edited stays");
            Assert.That((plate.Background as GradientBrush)?.GradientStops.Select(stop => stop.Color),
                Is.EqualTo(new[] { Colors.Green }));
            Assert.That(RowAt(grid, "Background.GradientStops[1]"), Is.Null, "its line gone");
            Assert.That(held.GradientStops.Select(stop => stop.Color), Is.EqualTo(new[] { Colors.Red, Colors.Blue }));
        });
    }

    [Test]
    public void AList_TakesAnItemOfAKind_AndGivesOneBackFromItsOwnLine()
    {
        var plate = new Border();
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();

        Choose(RowOf(grid, "Transitions"), $"+ {nameof(Adamantium.UI.Core.Media.Animation.DoubleTransition)}");
        Settle();
        var made = plate.Transitions?.Count;
        Choose(RowOf(grid, "Transitions"), $"+ {nameof(Adamantium.UI.Core.Media.Animation.DoubleTransition)}");
        Settle();
        var added = plate.Transitions?.Count;
        var item = RowAt(grid, "Transitions[1]");
        var duration = RowAt(grid, "Transitions[1].Duration") != null;

        Choose(item, grid.RemoveText);
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(made, Is.EqualTo(1), "no list yet: one made with the item");
            Assert.That(added, Is.EqualTo(2), "added into the list there");
            Assert.That(duration, Is.True, "an item opens into its lines");
            Assert.That(plate.Transitions?.Count, Is.EqualTo(1), "taken out from its own line");
            Assert.That(RowAt(grid, "Transitions[1]"), Is.Null, "its line gone");
        });
    }

    [Test]
    public void AGradientsStops_AreAListOfItsLines()
    {
        var plate = new Border
        {
            Background = new LinearGradientBrush { GradientStops = { new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1) } }
        };
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();

        Choose(RowAt(grid, "Background.GradientStops"), $"+ {nameof(GradientStop)}");
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That((plate.Background as GradientBrush)?.GradientStops.Count, Is.EqualTo(3));
            Assert.That(RowAt(grid, "Background.GradientStops[2].Color"), Is.Not.Null, "the new stop's color, to pick");
        });
    }

    // Chooses the kind named in the row's list, as a pick from the drop-down does.
    [Test]
    public void EveryKindOfEveryObjectLine_IsChosenWithoutTheGridFalling()
    {
        var plate = new Border();
        var grid = new PropertyGrid { DefinitionBuilder = new ElementPropertiesBuilder() };
        Shown(new StackPanel { Children = { plate, grid } });
        grid.SectionsSource = new object[] { plate };
        Settle();

        foreach (var line in new[] { "Background", "BorderBrush", "Aura", "Shadow" })
        {
            var names = ((DropDown)RowOf(grid, line).Editor).ItemsSource.Cast<ObjectKind>().Select(kind => kind.Name).ToList();
            foreach (var name in names)
            {
                Assert.DoesNotThrow(() => Choose(RowOf(grid, line), name), $"{line}: {name}");
                Settle();
            }
        }
    }

    private static void Choose(PropertyRow row, string name)
    {
        var drop = (DropDown)row.Editor;
        drop.SelectedItem = drop.ItemsSource.Cast<ObjectKind>().First(kind => kind.Name == name);
    }

    private static PropertyRow RowAt(PropertyGrid grid, string path) =>
        Within<PropertyRow>(grid).FirstOrDefault(row => (row.Definition?.Binding as Binding)?.Path?.Path == path);

    private static PropertyRow RowOf(PropertyGrid grid, string header) =>
        Within<PropertyRow>(grid).FirstOrDefault(row => Equals(row.Definition?.Header, header));

    private void Shown(UIComponent content)
    {
        _window = new Window { Width = 900, Height = 600, ClientWidth = 900, ClientHeight = 600, Content = content };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        Settle();
    }

    private void Settle()
    {
        for (var i = 0; i < 6; i++)
        {
            TreeLoop.Of(_window);
            WindowExtension.UpdateTree(_window);
            TreeLoop.Flush(_window);
            ((IMeasurableComponent)_window.Content).Measure(new Size<double>(900, 600));
            ((IMeasurableComponent)_window.Content).Arrange(new Rect(0, 0, 900, 600));
        }
    }

    private static System.Collections.Generic.IEnumerable<T> Within<T>(IUIComponent root)
    {
        foreach (var child in root.VisualChildren)
        {
            if (child is T found) yield return found;
            foreach (var deep in Within<T>(child)) yield return deep;
        }
    }
}
