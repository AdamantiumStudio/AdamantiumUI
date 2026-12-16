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

        grid.HideDefaultValues = true;
        Settle();
        var rows = Within<PropertyRow>(grid).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(padding, Is.EqualTo(ValueOrigin.Local));
            Assert.That(width, Is.EqualTo(ValueOrigin.Binding));
            Assert.That(shown, Is.EqualTo(Visibility.Visible), "a letter marks a value set");
            Assert.That(letter, Is.EqualTo("L"), "local");
            Assert.That(tag, Is.Not.Empty, "its tip says where from");
            Assert.That(quiet, Is.EqualTo(Visibility.Collapsed), "none on a value at its default");
            Assert.That(rows.Count, Is.LessThan(all), "fewer rows");
            Assert.That(rows.Any(row => row.Origin == ValueOrigin.Default), Is.False, "none at its default");
            Assert.That(rows.Select(row => row.Definition.Header), Does.Contain("Padding").And.Contain("Width"));
        });
    }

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
