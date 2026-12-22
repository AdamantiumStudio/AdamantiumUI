using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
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

    private DropDown Lay(string name, double height, DataTemplate template)
    {
        Use(name switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        });
        var drop = new DropDown
        {
            MinHeight = 0, Height = height, ItemTemplate = template, ItemsSource = new[] { "a", "b" }, SelectedIndex = 0
        };
        TreeLoop.Of(drop);
        drop.ApplyCurrentTheme();
        TreeLoop.Of(drop);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(drop);
        TreeLoop.Flush(drop);
        drop.Measure(new Size<double>(120, height));
        drop.Arrange(new Rect(0, 0, 120, height));
        return drop;
    }

    /// <summary>What the value is cut by, and where the value stands in it.</summary>
    private static (IUIComponent Clip, double Left, double Top) ClipOf(IUIComponent value)
    {
        double left = value.Bounds.X, top = value.Bounds.Y;
        var clip = value.VisualParent as IUIComponent;
        while (clip is { ClipToBounds: false } and not DropDown)
        {
            left += clip.Bounds.X;
            top += clip.Bounds.Y;
            clip = clip.VisualParent as IUIComponent;
        }

        return (clip, left, top);
    }

    // A row gives what is in it no end of width: 300 wide in a header of 120.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ATemplateWiderThanTheHeader_IsCutBeforeTheArrow(string name)
    {
        var drop = Lay(name, 40, new DataTemplate(() =>
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 300, Height = 10 });
            return new TemplateResult { RootComponent = row };
        }));

        var (clip, left, _) = ClipOf((ContentPresenter)drop.GetTemplateChild("PART_ContentPresenter"));

        Assert.Multiple(() =>
        {
            Assert.That(clip.ClipToBounds, Is.True);
            Assert.That(clip.Bounds.Width, Is.GreaterThan(20).And.LessThan(100), "the arrow's room is left out");
            Assert.That(left, Is.Zero, "nothing is cut at the start");
        });
    }

    // At 26 the header's padding leaves the value 13 of the 17 its line takes: it is cut by width alone.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void InALowHeader_ALineIsNotCutAboveAndBelow(string name)
    {
        var value = (ContentPresenter)Lay(name, 26, null).GetTemplateChild("PART_ContentPresenter");

        var (clip, _, top) = ClipOf(value);

        Assert.Multiple(() =>
        {
            Assert.That(clip.ClipToBounds, Is.True);
            Assert.That(top, Is.GreaterThanOrEqualTo(4), "room above");
            Assert.That(clip.Bounds.Height - top - value.Bounds.Height, Is.GreaterThanOrEqualTo(4), "room below");
        });
    }
}
