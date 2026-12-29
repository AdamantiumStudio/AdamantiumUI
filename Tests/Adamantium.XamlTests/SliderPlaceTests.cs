using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A slider is as long as its cell and stands in the middle of it: of the row lying down, of the column
/// upright.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class SliderPlaceTests<TTheme> where TTheme : Theme, new()
{
    private const double Side = 300;

    [TestCase(Orientation.Horizontal)]
    [TestCase(Orientation.Vertical)]
    public Task ASlider_StandsInTheMiddle(Orientation orientation) =>
        StandsInTheMiddleAsync(new Slider { Orientation = orientation }, orientation);

    [TestCase(Orientation.Horizontal)]
    [TestCase(Orientation.Vertical)]
    public Task ARangeSlider_StandsInTheMiddle(Orientation orientation) =>
        StandsInTheMiddleAsync(new RangeSlider { Orientation = orientation }, orientation);

    [Test]
    public async Task TurnedUpright_ItMovesToTheMiddleOfTheColumn()
    {
        var slider = new Slider();
        await using var session = await ShowAsync(slider);

        slider.Orientation = Orientation.Vertical;
        await session.WaitForIdleAsync();

        AssertPlace(slider, Orientation.Vertical);
    }

    private static async Task StandsInTheMiddleAsync(MeasurableUIComponent slider, Orientation orientation)
    {
        await using var session = await ShowAsync(slider);

        AssertPlace(slider, orientation);
    }

    private static async Task<AutomationSession> ShowAsync(MeasurableUIComponent slider)
    {
        HeadlessApplication.Start<TTheme>();
        var cell = new Grid { Width = Side, Height = Side };
        cell.Children.Add(slider);
        var session = AutomationSession.InProcess(new Window
        {
            Width = 400, Height = 400, ClientWidth = 400, ClientHeight = 400, UseCustomChrome = false, Content = cell
        });
        await session.WaitForIdleAsync();
        return session;
    }

    private static void AssertPlace(MeasurableUIComponent slider, Orientation orientation)
    {
        var cell = (UIComponent)slider.VisualParent;
        var left = slider.WorldTransform.M41 - cell.WorldTransform.M41;
        var top = slider.WorldTransform.M42 - cell.WorldTransform.M42;
        var (length, start, before, across) = orientation == Orientation.Horizontal
            ? (slider.RenderSize.Width, left, top, slider.RenderSize.Height)
            : (slider.RenderSize.Height, top, left, slider.RenderSize.Width);

        Assert.Multiple(() =>
        {
            Assert.That(start, Is.EqualTo(0).Within(0.5));
            Assert.That(length, Is.EqualTo(Side).Within(0.5));
            Assert.That(across, Is.GreaterThan(0).And.LessThan(Side / 2));
            Assert.That(before + across / 2, Is.EqualTo(Side / 2).Within(1));
        });
    }
}
