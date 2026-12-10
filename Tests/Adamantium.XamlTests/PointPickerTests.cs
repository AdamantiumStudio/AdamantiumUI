using System;
using System.Collections.ObjectModel;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A point picker is as high as its picture for the width it is given, stands its marks and the point chosen
/// centred on their places, follows its marks, and tells automation the point.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class PointPickerTests(Type themeType)
{
    private const double Width = 300;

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

    [Test]
    public void ItIsAsHighAsItsPicture_ForTheWidthGiven()
    {
        var picker = new PointPicker { Source = Picture(200, 100) };

        picker.Measure(new Size<double>(Width, double.PositiveInfinity));

        Assert.That(picker.DesiredSize.Height, Is.EqualTo(Width / 2).Within(1e-9));
    }

    [Test]
    public void ThePointChosen_StandsCentredOnItsPlace_AndNoneHidesIt()
    {
        var picker = Laid(new PointPicker { Point = new Vector2<double>(0.5, 0.25) });
        var mark = (MeasurableUIComponent)picker.GetTemplateChild("PART_Point");
        var area = (IUIComponent)picker.GetTemplateChild("PART_Area");

        Assert.Multiple(() =>
        {
            Assert.That(mark.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(Canvas.GetLeft(mark) + mark.DesiredSize.Width / 2,
                Is.EqualTo(area.Bounds.Width * 0.5).Within(1e-6), "across");
            Assert.That(Canvas.GetTop(mark) + mark.DesiredSize.Height / 2,
                Is.EqualTo(area.Bounds.Height * 0.25).Within(1e-6), "down");
        });

        picker.Point = null;

        Assert.That(mark.Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    [Test]
    public void Marks_AreFollowed_AddedRemovedAndMoved()
    {
        var first = new PointMarkSample(new Vector2<double>(0.1, 0.1));
        var marks = new ObservableCollection<PointMarkSample> { first };
        var picker = Laid(new PointPicker { Marks = marks });
        var canvas = (Panel)picker.GetTemplateChild("PART_Marks");
        var area = (IUIComponent)picker.GetTemplateChild("PART_Area");

        marks.Add(new PointMarkSample(new Vector2<double>(0.9, 0.9)));
        Assert.That(canvas.Children, Has.Count.EqualTo(2), "a mark added is shown");

        Lay(picker);
        first.Position = new Vector2<double>(0.75, 0.5);
        var shown = (ContentPresenter)canvas.Children.First(c => ((ContentPresenter)c).Content == first);
        Assert.That(Canvas.GetLeft(shown) + shown.DesiredSize.Width / 2,
            Is.EqualTo(area.Bounds.Width * 0.75).Within(1e-6), "a mark moved stands at its new place");

        marks.Remove(first);
        Assert.That(canvas.Children, Has.Count.EqualTo(1), "a mark removed is let go");
    }

    [Test]
    public void APointer_IsHeldToThePicture()
    {
        var picker = Laid(new PointPicker());
        var area = (IUIComponent)picker.GetTemplateChild("PART_Area");

        var point = picker.PointAt(new Vector2<double>(-20, area.Bounds.Height * 2)).Value;

        Assert.That(point, Is.EqualTo(new Vector2<double>(0, 1)));
    }

    [Test]
    public void Automation_ReadsAndSetsThePoint_AndInvokeActivatesIt()
    {
        Vector2<double>? activated = null;
        var picker = Laid(new PointPicker
        {
            ActivateCommand = new AdamantiumCommand<Vector2<double>>(p => activated = p)
        });
        var peer = new PointPickerAutomationPeer(picker);

        Assert.That(peer.Value, Is.Empty, "no point, no value");

        peer.SetValue("0.25, 0.5");
        Assert.Multiple(() =>
        {
            Assert.That(picker.Point, Is.EqualTo(new Vector2<double>(0.25, 0.5)));
            Assert.That(peer.Value, Is.EqualTo("0.25, 0.5"));
            Assert.That(() => peer.SetValue("2, 0"), Throws.TypeOf<FormatException>(), "off the picture");
        });

        peer.Invoke();
        Assert.That(activated, Is.EqualTo(new Vector2<double>(0.25, 0.5)));
    }

    private static BitmapSource Picture(int width, int height) =>
        new((uint)width, (uint)height, 1, 1, SurfaceFormat.R8G8B8A8.UNorm, new byte[width * height * 4]);

    private static PointPicker Laid(PointPicker picker)
    {
        picker.Source ??= Picture(200, 100);
        TreeLoop.Of(picker);
        picker.ApplyCurrentTheme();
        Lay(picker);
        return picker;
    }

    private static void Lay(PointPicker picker)
    {
        TreeLoop.Of(picker);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(picker);
        TreeLoop.Flush(picker);
        picker.Measure(new Size<double>(Width, double.PositiveInfinity));
        picker.Arrange(new Rect(0, 0, Width, picker.DesiredSize.Height));
        TreeLoop.Of(picker);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(picker);
    }
}
