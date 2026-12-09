using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A slider's fill ends at the middle of its handle, and the handle stands where the track keeps room for it -
/// a bar narrower than the track's least thumb length too (Graphite's), which was laid out as if it were that long.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class SliderFillMeetsThumbTests(Type themeType)
{
    private const double Width = 120;
    private const double Height = 20;

    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void Fresh()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;

        var theme = (Theme)Activator.CreateInstance(themeType);
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [TestCase(0.3, false)]
    [TestCase(0.5, false)]
    [TestCase(0.5, true)]
    [TestCase(0.9, true)]
    public void TheFill_EndsAtTheHandlesMiddle_AndTheHandleStandsInItsRoom(double value, bool small)
    {
        var slider = new Slider { Minimum = 0, Maximum = 1, Value = value, Width = Width, Height = Height };
        if (small)
        {
            slider.Classes.Add("Small");
        }

        TreeLoop.Of(slider);

        slider.ApplyCurrentTheme();
        TreeLoop.Of(slider);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(slider);
        TreeLoop.Flush(slider);
        slider.Measure(new Size<double>(Width, Height));
        slider.Arrange(new Rect(0, 0, Width, Height));
        TreeLoop.Of(slider);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(slider);

        var fill = (IUIComponent)slider.GetTemplateChild("PART_SelectionRange");
        var track = (Track)slider.GetTemplateChild("PART_Track");
        var thumb = track.Thumb;
        var after = track.VisualChildren.OfType<IUIComponent>().Last();
        var thumbLeft = Left(thumb, slider);
        var thumbRight = thumbLeft + thumb.Bounds.Width;

        Assert.Multiple(() =>
        {
            Assert.That(Left(fill, slider) + fill.Bounds.Width, Is.EqualTo((thumbLeft + thumbRight) / 2).Within(0.5),
                "the fill ends at the handle's middle");
            Assert.That(Left(after, slider), Is.EqualTo(thumbRight).Within(0.5),
                "the track's room past the handle starts where the handle ends");
        });
    }

    private static double Left(IUIComponent node, IUIComponent root)
    {
        var x = 0.0;
        for (var n = node; n != null && n != root; n = n.VisualParent as IUIComponent) x += n.Bounds.X;
        return x;
    }
}
