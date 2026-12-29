using System;
using System.Collections.Generic;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// A line with a curve shows its values from the first, writes them as a point moves, and settles them once.
[TestFixture]
public class PropertyGridCurveTests
{
    private FakeApp _app;
    private int _settled;

    private sealed class Crown
    {
        public IReadOnlyList<double> Reach { get; set; } = [0.2, 1, 0.4];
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
    public void TheCurveIsWhatTheObjectHolds()
    {
        var curve = Staged(new Crown());

        Assert.Multiple(() =>
        {
            Assert.That(curve.Values, Is.EqualTo(new[] { 0.2, 1, 0.4 }));
            Assert.That(curve.Bounds.Height, Is.GreaterThan(60), "not cut to a line's height");
        });
    }

    [Test]
    public void AValueSetIsWritten_AndSettled()
    {
        var crown = new Crown();
        var curve = Staged(crown);

        curve.SetValueAt(2, 0.65);

        Assert.Multiple(() =>
        {
            Assert.That(crown.Reach, Is.EqualTo(new[] { 0.2, 1, 0.65 }));
            Assert.That(_settled, Is.EqualTo(1));
        });
    }

    private void OnSettled(object sender, PropertyValuesChangedEventArgs e) => _settled++;

    private CurveEditor Staged(Crown crown)
    {
        var section = new PropertySection { Header = "Crown", Target = crown, IsExpanded = true };
        section.Properties.Add(new CurveDefinition
        {
            Header = "Shape",
            Binding = new Binding(nameof(Crown.Reach)),
            Step = 0.05,
            Marks = "foot top"
        });

        _settled = 0;
        var grid = new PropertyGrid();
        grid.ValueCommitted += OnSettled;
        grid.Sections.Add(section);
        var window = new Window { Width = 400, Height = 300, Content = grid };
        for (var i = 0; i < 4; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        return Find<CurveEditor>(grid);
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
