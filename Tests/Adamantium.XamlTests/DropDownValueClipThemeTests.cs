using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.DataGrid;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>What a drop-down's item template draws wider than its header has room for ends before the list's arrow.</summary>
[TestFixture]
public class DropDownValueClipThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private void UseThemeNamed(string name) => Use(name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    });

    private static DropDown Lay(double height, DataTemplate template, params string[] classes)
    {
        var drop = new DropDown
        {
            Height = height, ItemTemplate = template, ItemsSource = new[] { "Ag", "b" }, SelectedIndex = 0
        };
        foreach (var each in classes) drop.Classes.Add(each);
        TreeLoop.Of(drop);
        drop.ApplyCurrentTheme();
        TreeLoop.Of(drop);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(drop);
        TreeLoop.Flush(drop);
        drop.Measure(new Size<double>(120, height));
        drop.Arrange(new Rect(0, 0, 120, height));
        return drop;
    }

    private static ContentPresenter ValueOf(DropDown drop) =>
        (ContentPresenter)drop.GetTemplateChild("PART_ContentPresenter");

    // A row gives what is in it no end of width: 300 wide in a header of 120.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ATemplateWiderThanTheHeader_IsCutBeforeTheArrow(string name)
    {
        UseThemeNamed(name);
        var value = ValueOf(Lay(40, new DataTemplate(() =>
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 300, Height = 10 });
            return new TemplateResult { RootComponent = row };
        })));

        Assert.Multiple(() =>
        {
            Assert.That(value.ClipToBounds, Is.True);
            Assert.That(value.Bounds.Width, Is.GreaterThan(20).And.LessThan(100), "the arrow's room is left out");
        });
    }

    // The value is cut by height as well. A header asked to be lower than the theme's least stays at that, which a line
    // must fit in, less at most a pixel above and below for a system font with a taller line, as Windows' is.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void InAHeaderAskedToBeLow_ALineIsWhole(string name)
    {
        UseThemeNamed(name);
        var line = ValueOf(Lay(100, null)).Bounds.Height;

        var drop = Lay(20, null);

        Assert.That(drop.Bounds.Height, Is.EqualTo(drop.MinHeight));
        Assert.That(ValueOf(drop).Bounds.Height, Is.AtLeast(line - 2).And.GreaterThan(10));
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void InATablesCell_ALineIsWhole(string name)
    {
        UseThemeNamed(name);
        var line = ValueOf(Lay(100, null)).Bounds.Height;
        var table = new TreeDataGrid();
        TreeLoop.Of(table);
        table.ApplyCurrentTheme();
        TreeLoop.Of(table);

        // The active cell is framed by a line on each side.
        var value = ValueOf(Lay(table.RowHeight - 2, null, "DataGridEditor"));

        Assert.That(value.Bounds.Height, Is.EqualTo(line).And.GreaterThan(10), $"in {table.RowHeight}");
    }
}
