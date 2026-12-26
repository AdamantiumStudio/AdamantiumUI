using System;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// A line with a rail shows its number at the handle from the first, and writes what the handle is moved to.
[TestFixture]
public class PropertyGridSliderTests
{
    private const double Near = 1;

    private FakeApp _app;

    private sealed class Compass
    {
        public double Side { get; set; } = 170;
    }

    [SetUp]
    public void UseFluent()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);

        var themes = new ThemeManager(_app.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;

        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [Test]
    public void TheHandleStandsWhereTheValueIs()
    {
        var slider = Staged(new Compass());

        Assert.That(Share(slider), Is.EqualTo(170 / 360.0).Within(0.01));
    }

    [Test]
    public void WhatTheHandleIsMovedToIsWritten()
    {
        var compass = new Compass();
        var slider = Staged(compass);

        slider.SetCurrentValue(RangeBase.ValueProperty, 90.0);

        Assert.That(compass.Side, Is.EqualTo(90).Within(Near));
    }

    // How far along its way the handle stands.
    private static double Share(Slider slider)
    {
        var track = Find<Track>(slider);
        var thumb = track.Thumb;
        return thumb.Bounds.X / (track.Bounds.Width - thumb.Bounds.Width);
    }

    private static Slider Staged(Compass compass)
    {
        var section = new PropertySection { Header = "Sun", Target = compass, IsExpanded = true };
        section.Properties.Add(new SliderDefinition
        {
            Header = "Turn",
            Binding = new Binding(nameof(Compass.Side)),
            Maximum = 360,
            Step = 5
        });

        var grid = new PropertyGrid();
        grid.Sections.Add(section);
        var window = new Window { Width = 400, Height = 300, Content = grid };
        for (var i = 0; i < 4; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        return Find<Slider>(grid);
    }

    private static T Find<T>(IUIComponent within) where T : class
    {
        foreach (var child in within.VisualChildren)
        {
            if (child is T found)
                return found;

            if (child is IUIComponent visual && Find<T>(visual) is { } deeper)
                return deeper;
        }

        return null;
    }
}
