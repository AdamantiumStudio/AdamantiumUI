using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A list told by a path which member of an item to show, with no template written for it.</summary>
[TestFixture]
public class DisplayMemberPathTests
{
    private static readonly Ship[] Fleet = [new("Meridian", new Port("Ceres")), new("Long Haul", new Port("Vesta"))];

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        var app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(app, null);
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, app);
        var themes = new ThemeManager(app.ResourceManager, () => app.Windows);
        app.ThemeManager = themes;
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static ItemsControl Make(string kind) => kind switch
    {
        "ItemsControl" => new ItemsControl(),
        "ListBox" => new ListBox(),
        "SegmentedControl" => new SegmentedControl(),
        "TreeView" => new TreeView(),
        _ => new TabControl()
    };

    private static void Lay(MeasurableUIComponent control)
    {
        TreeLoop.Of(control);
        control.ApplyCurrentTheme();
        for (var pass = 0; pass < 3; pass++)
        {
            WindowExtension.UpdateTree(control);
            TreeLoop.Flush(control);
            control.Measure(new Size<double>(400, 300));
            control.Arrange(new Rect(0, 0, 400, 300));
        }
    }

    private static string[] Shown(IUIComponent control) =>
        [.. control.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).Where(text => !string.IsNullOrEmpty(text))];

    [TestCase("ItemsControl")]
    [TestCase("ListBox")]
    [TestCase("SegmentedControl")]
    [TestCase("TreeView")]
    [TestCase("TabControl")]
    public void TheMember_IsWhatEachItemReads(string kind)
    {
        var list = Make(kind);
        list.DisplayMemberPath = "Name";
        list.ItemsSource = Fleet;
        Lay(list);

        Assert.That(Shown(list), Is.SupersetOf(new[] { "Meridian", "Long Haul" }));
    }

    [Test]
    public void APath_ReachesThroughAMember_AndCanBeNamedAfterTheItems()
    {
        var list = new ListBox { ItemsSource = Fleet };
        Lay(list);

        list.DisplayMemberPath = "Home.City";
        Lay(list);
        var cities = Shown(list);
        list.DisplayMemberPath = "Name";
        Lay(list);

        Assert.Multiple(() =>
        {
            Assert.That(cities, Is.EqualTo(new[] { "Ceres", "Vesta" }));
            Assert.That(Shown(list), Is.EqualTo(new[] { "Meridian", "Long Haul" }));
        });
    }

    [Test]
    public void AnItemTemplate_DrawsTheItemInstead_AndGoneLeavesTheMember()
    {
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new TextBlock { Text = "drawn" } });
        var list = new ListBox { DisplayMemberPath = "Name", ItemTemplate = template, ItemsSource = Fleet };
        Lay(list);
        var drawn = Shown(list);

        list.ItemTemplate = null;
        Lay(list);
        var assigned = Shown(list);
        list.ItemTemplate = template;
        list.ClearValue(ItemsControl.ItemTemplateProperty);
        Lay(list);

        Assert.Multiple(() =>
        {
            Assert.That(drawn, Is.EqualTo(new[] { "drawn", "drawn" }));
            Assert.That(assigned, Is.EqualTo(new[] { "Meridian", "Long Haul" }));
            Assert.That(Shown(list), Is.EqualTo(new[] { "Meridian", "Long Haul" }));
        });
    }

    [Test]
    public void ThePathGone_TheItemReadsAsItself()
    {
        var list = new ListBox { DisplayMemberPath = "Name", ItemsSource = new[] { "one" } };
        list.DisplayMemberPath = null;
        Lay(list);

        Assert.Multiple(() =>
        {
            Assert.That(list.ItemTemplate, Is.Null);
            Assert.That(Shown(list), Is.EqualTo(new[] { "one" }));
        });
    }

    // A row shown by its member stands where a row of plain text does.
    [Test]
    public void TheMember_StandsWherePlainTextDoes()
    {
        var plain = new ListBox { ItemsSource = new[] { "Meridian" } };
        var named = new ListBox { DisplayMemberPath = "Name", ItemsSource = new[] { Fleet[0] } };
        Lay(plain);
        Lay(named);

        var first = plain.GetVisualDescendants().OfType<TextBlock>().First();
        var second = named.GetVisualDescendants().OfType<TextBlock>().First();
        Assert.Multiple(() =>
        {
            Assert.That(second.Bounds, Is.EqualTo(first.Bounds));
            Assert.That(second.FontSize, Is.EqualTo(first.FontSize));
        });
    }

    [Test]
    public void ADropDownsHeader_ReadsTheMember()
    {
        var drop = new DropDown { DisplayMemberPath = "Name", ItemsSource = Fleet, SelectedIndex = 1, Placeholder = "Choose" };
        Lay(drop);
        var chosen = Shown(drop);
        drop.SelectedIndex = -1;
        Lay(drop);

        Assert.Multiple(() =>
        {
            Assert.That(chosen, Does.Contain("Long Haul"));
            Assert.That(Shown(drop), Does.Contain("Choose"));
        });
    }

    [Test]
    public void AnEditableDropDown_IsTypedIntoByTheMember()
    {
        var drop = new DropDown { IsEditable = true, DisplayMemberPath = "Name", ItemsSource = Fleet, SelectedIndex = 0 };
        Lay(drop);
        var value = (IValueProvider)drop.GetAutomationPeer().GetPattern(PatternId.Value);
        var before = value.Value;

        value.SetValue("long haul");

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo("Meridian"));
            Assert.That(drop.SelectedItem, Is.SameAs(Fleet[1]));
            Assert.That(value.Value, Is.EqualTo("Long Haul"));
        });
    }

    [Test]
    public void AnItemWithNoRowYet_IsNamedByTheMember()
    {
        var drop = new DropDown { DisplayMemberPath = "Name", ItemsSource = Fleet };
        var list = new ListBox { DisplayMemberPath = "Name", ItemsSource = Fleet };

        Assert.Multiple(() =>
        {
            Assert.That(Names(drop), Is.EqualTo(new[] { "Meridian", "Long Haul" }));
            Assert.That(Names(list), Is.EqualTo(new[] { "Meridian", "Long Haul" }));
        });
    }

    private static IEnumerable<string> Names(ItemsControl list) =>
        list.GetAutomationPeer().GetChildren().Select(child => child.Name);

    private sealed record Port(string City);

    private sealed record Ship(string Name, Port Home);
}
