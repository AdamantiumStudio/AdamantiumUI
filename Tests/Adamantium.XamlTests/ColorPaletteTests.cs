using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A palette of colors as Word's font color menu holds it, and a row of ribbon commands, in every theme.</summary>
[TestFixture]
public class ColorPaletteTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TearDown]
    public void StopEverything() => TreeLoop.Animations.Reset();

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static Theme ThemeNamed(string name) => name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    };

    private static void Lay(MeasurableUIComponent component)
    {
        TreeLoop.Of(component);
        component.ApplyCurrentTheme();
        TreeLoop.Of(component);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(component);
        TreeLoop.Flush(component);
        component.Measure(new Size<double>(600, 400));
        component.Arrange(new Rect(0, 0, 600, 400));
    }

    private static IEnumerable<IUIComponent> Below(IUIComponent root)
    {
        foreach (var child in root.VisualChildren)
        {
            yield return child;
            foreach (var deeper in Below(child)) yield return deeper;
        }
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void APick_RunsTheCommandWithTheColor_KeepsIt_AndNoColorRunsNull(string theme)
    {
        Use(ThemeNamed(theme));
        var ran = new List<object>();
        var palette = new ColorPalette { NoColorText = "Automatic", Command = new AdamantiumCommand<object>(ran.Add) };
        Lay(palette);
        var swatches = Below(palette).OfType<ColorPaletteSwatch>().Where(s => s.HasColor).ToList();
        var red = swatches.First(s => s.Color == Color.FromRgba(255, 0, 0));
        var noColor = (Button)palette.GetTemplateChild("PART_NoColor");

        red.PerformClick();
        var picked = palette.SelectedColor;
        noColor.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(swatches, Has.Count.EqualTo(ColorPalette.StandardColors.Count));
            Assert.That(ran, Is.EqualTo(new object[] { Color.FromRgba(255, 0, 0), null }));
            Assert.That(picked, Is.EqualTo(Color.FromRgba(255, 0, 0)));
            Assert.That(AutomationProperties.GetName(red), Is.EqualTo("#FF0000"));
        });
    }

    // Automation tells which color is selected - a screen reader says it, a scenario checks it - and selects one by it.
    [Test]
    public void TheSelectedSwatch_IsSelectedToAutomation_AndSelectingOnePicksIt()
    {
        Use(ThemeNamed("Fluent"));
        var palette = new ColorPalette { SelectedColor = Color.FromRgba(255, 0, 0) };
        Lay(palette);
        var swatches = Below(palette).OfType<ColorPaletteSwatch>().Where(s => s.HasColor).ToList();
        var red = swatches.First(s => s.Color == Color.FromRgba(255, 0, 0));
        var blue = swatches.First(s => s.Color == Color.FromRgba(0, 112, 192));
        var redItem = (ISelectionItemProvider)red.GetAutomationPeer().GetPattern(PatternId.SelectionItem);
        var blueItem = (ISelectionItemProvider)blue.GetAutomationPeer().GetPattern(PatternId.SelectionItem);
        var selected = new List<string>();
        void Seen(object sender, AutomationEventArgs e)
        {
            if (e.Event == AutomationEvent.ElementSelected) selected.Add(AutomationProperties.GetName(e.Element));
        }

        var before = (redItem.IsSelected, blueItem.IsSelected);
        AutomationEvents.Raised += Seen;
        try
        {
            blueItem.Select();
        }
        finally
        {
            AutomationEvents.Raised -= Seen;
        }

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo((true, false)));
            Assert.That(palette.SelectedColor, Is.EqualTo(Color.FromRgba(0, 112, 192)));
            Assert.That((redItem.IsSelected, blueItem.IsSelected), Is.EqualTo((false, true)));
            Assert.That(redItem.SelectionContainer, Is.SameAs(palette.GetAutomationPeer()));
            Assert.That(selected, Does.Contain("#0070C0"), "announced");
        });
    }

    [Test]
    public void MoreColors_ShowsThePicker_AndApplyTakesItsColor()
    {
        Use(ThemeNamed("Fluent"));
        var ran = new List<object>();
        var palette = new ColorPalette { Command = new AdamantiumCommand<object>(ran.Add) };
        Lay(palette);
        var picker = (ColorPicker)palette.GetTemplateChild("PART_Picker");
        var noColor = (UIComponent)palette.GetTemplateChild("PART_NoColor");

        ((Button)palette.GetTemplateChild("PART_MoreColors")).PerformClick();
        var open = palette.IsMoreColorsOpen;
        picker.SelectedColor = Color.FromRgba(10, 20, 30);
        ((Button)palette.GetTemplateChild("PART_Apply")).PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(open, Is.True);
            Assert.That(ran, Is.EqualTo(new object[] { Color.FromRgba(10, 20, 30) }));
            Assert.That(palette.IsMoreColorsOpen, Is.False, "the pick closes it");
            Assert.That(noColor.Visibility, Is.EqualTo(Visibility.Collapsed), "no words, no choice of no color");
        });
    }

    // Open from markup or by a binding, as by a press; the color may come after, as a binding gives it.
    [Test]
    public void ThePickerOpenedByTheProperty_ShowsTheSelectedColor()
    {
        Use(ThemeNamed("Fluent"));
        var red = Color.FromRgba(192, 0, 0);
        var blue = Color.FromRgba(0, 112, 192);
        var openFromTheStart = new ColorPalette { IsMoreColorsOpen = true, SelectedColor = red };
        var openedLater = new ColorPalette { SelectedColor = red };
        Lay(openFromTheStart);
        Lay(openedLater);
        var first = (ColorPicker)openFromTheStart.GetTemplateChild("PART_Picker");
        var second = (ColorPicker)openedLater.GetTemplateChild("PART_Picker");

        var atTheStart = first.SelectedColor;
        openFromTheStart.SelectedColor = blue;
        openedLater.IsMoreColorsOpen = true;

        Assert.Multiple(() =>
        {
            Assert.That(atTheStart, Is.EqualTo(red));
            Assert.That(first.SelectedColor, Is.EqualTo(blue), "a color given while it is open");
            Assert.That(second.SelectedColor, Is.EqualTo(red));
        });
    }

    // Word's "Recent colors": a row of places, empty until colors are applied through "More colors"; the latest first,
    // one applied there again moves to the front, a pick from the row keeps the order, and the oldest goes past the count.
    [Test]
    public void RecentColors_KeepWhatMoreColorsApplied_LatestFirst()
    {
        Use(ThemeNamed("Fluent"));
        var palette = new ColorPalette { RecentCount = 2, Command = new AdamantiumCommand<object>(_ => { }) };
        Lay(palette);
        var empty = palette.RecentPlaces.Select(place => place.Color).ToList();
        var picker = (ColorPicker)palette.GetTemplateChild("PART_Picker");
        var apply = (Button)palette.GetTemplateChild("PART_Apply");
        var a = Color.FromRgba(1, 2, 3);
        var b = Color.FromRgba(4, 5, 6);
        var c = Color.FromRgba(7, 8, 9);

        foreach (var color in new[] { a, b, a, c })
        {
            picker.SelectedColor = color;
            apply.PerformClick();
        }

        Lay(palette);   // the row shows once there are colors, and only what is shown is clicked
        var standard = Below(palette).OfType<ColorPaletteSwatch>().First(s => s.Color == Color.FromRgba(255, 0, 0));
        standard.PerformClick();
        palette.RecentPlaces[1].PerformClick();
        TreeLoop.Of(palette);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(palette);
        var shown = Below(palette).OfType<ColorPaletteSwatch>().Where(s => s.Color == c || s.Color == a).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(empty, Is.EqualTo(new Color?[] { null, null }), "a row of empty places before any");
            Assert.That(palette.RecentColors, Is.EqualTo(new[] { c, a }),
                "b was the oldest; a standard color is not stored; a pick from the row keeps the order");
            Assert.That(palette.SelectedColor, Is.EqualTo(a), "the row's pick is applied");
            Assert.That(palette.RecentPlaces.Select(place => place.Color), Is.EqualTo(new Color?[] { c, a }));
            Assert.That(shown, Has.Count.EqualTo(2), "and both are shown in the row");
        });
    }

    // Nothing applied through "More colors" yet, the row and its title are not shown at all; the color picked last is
    // marked wherever it stands - in the grid and in the row.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheRecentRow_ShowsOnceThereAreColors_AndThePickedOneIsMarked(string theme)
    {
        Use(ThemeNamed(theme));
        var palette = new ColorPalette { Command = new AdamantiumCommand<object>(_ => { }) };
        Lay(palette);
        var row = (UIComponent)palette.GetTemplateChild("RecentRow");
        var hidden = row.Visibility;
        var custom = Color.FromRgba(10, 20, 30);

        var picker = (ColorPicker)palette.GetTemplateChild("PART_Picker");
        picker.SelectedColor = custom;
        ((Button)palette.GetTemplateChild("PART_Apply")).PerformClick();
        Lay(palette);
        var markedRecent = palette.RecentPlaces[0].IsSelected;
        var red = Below(palette).OfType<ColorPaletteSwatch>().First(s => s.Color == Color.FromRgba(255, 0, 0));
        red.PerformClick();
        Lay(palette);

        Assert.Multiple(() =>
        {
            Assert.That(hidden, Is.EqualTo(Visibility.Collapsed), "empty, the row is not shown");
            Assert.That(row.Visibility, Is.EqualTo(Visibility.Visible), "a color applied, it is");
            Assert.That(markedRecent, Is.True, "the color applied is marked in the row");
            Assert.That(red.IsSelected, Is.True, "a pick from the grid is marked there");
            var orange = Below(palette).OfType<ColorPaletteSwatch>().First(s => s.Color == Color.FromRgba(255, 192, 0));
            Assert.That(((Adamantium.UI.Controls.Decorators.Border)red.GetTemplateChild("Chrome")).BorderBrush?.ToString(),
                Is.Not.EqualTo(((Adamantium.UI.Controls.Decorators.Border)orange.GetTemplateChild("Chrome")).BorderBrush?.ToString()),
                "in a ring of its own color");
            Assert.That(palette.RecentPlaces[0].IsSelected, Is.False, "and only it");
            Assert.That(Below(palette).OfType<ColorPaletteSwatch>().Count(s => s.IsSelected), Is.EqualTo(1));
        });
    }

    [Test]
    public void ARowOfRibbonCommands_DrawsThemSmall_AndStandsAsOneRow()
    {
        var bold = new RibbonToggleButton { Content = "Bold" };
        var row = new RibbonControlGroup { Children = { bold, new RibbonButton { Content = "Italic" } } };

        Assert.Multiple(() =>
        {
            Assert.That(Ribbon.GetSize(bold), Is.EqualTo(RibbonSize.Small));
            Assert.That(Ribbon.GetMaxSize(row), Is.EqualTo(RibbonSize.Medium), "a row, never a column of its own");
            Assert.That(row.GetAutomationPeer()?.ControlType, Is.EqualTo(AutomationControlType.Group));
        });
    }
}
