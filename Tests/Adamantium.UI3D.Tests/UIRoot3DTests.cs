using Adamantium.Mathematics;
using Adamantium.UI;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Themes.GraphiteTheme;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>Ordinary 2D controls under a root of the scene, laid out in the overlay all the scene's roots share: flat, as
/// big as what they hold, and styled by the application's theme - a templated control takes its template - with no
/// window anywhere.</summary>
[TestFixture]
public class UIRoot3DTests
{
    private TextBlock _name;
    private ProgressBar _health;
    private UIRoot3D _root;
    private SceneOverlay _overlay;

    [SetUp]
    public void MakePlate()
    {
        HeadlessApplication.Start<Graphite>();
        _name = new TextBlock { Text = "Goblin" };
        _health = new ProgressBar { Width = 100, Minimum = 0, Maximum = 100, Value = 30 };
        var stack = new StackPanel();
        stack.Children.Add(_name);
        stack.Children.Add(_health);
        _root = new UIRoot3D { Content = new Border { Padding = new Thickness(4), Child = stack } };
        // Of the application's instance, as the control processor makes it.
        _overlay = new SceneOverlay { Dispatcher = UIAppContext.Current.Dispatcher };
        _overlay.Children.Add(_root);
    }

    [Test]
    public void ThePlate_IsAsBigAsWhatItHolds()
    {
        _overlay.UpdateLayout(800, 600);

        Assert.Multiple(() =>
        {
            Assert.That(_root.DesiredSize.Width, Is.EqualTo(108).Within(0.5), "the bar's width and the padding");
            Assert.That(_root.DesiredSize.Height, Is.GreaterThan(_name.DesiredSize.Height + 8), "the name, the bar, the padding");
            Assert.That(_name.DesiredSize.Width, Is.GreaterThan(0), "the name is measured");
        });
    }

    [Test]
    public void TheBar_TakesItsTemplateFromTheTheme_AndFillsToItsValue()
    {
        _overlay.UpdateLayout(800, 600);

        var indicator = _health.GetTemplateChild("PART_Indicator") as IMeasurableComponent;
        Assert.That(indicator, Is.Not.Null, "the theme's template is built");
        Assert.That(indicator!.RenderSize.Width, Is.EqualTo(30).Within(0.5), "30 of 100 of a bar 100 wide");
    }

    [Test]
    public void ALongerName_WidensThePlate_OnTheNextLayout()
    {
        _overlay.UpdateLayout(800, 600);
        var before = _root.DesiredSize.Width;

        _name.Text = "Goblin chieftain of the northern hills, the one with the hat";
        _overlay.UpdateLayout(800, 600);

        Assert.That(_root.DesiredSize.Width, Is.GreaterThan(before));
    }

    [Test]
    public void AViewModel_IsShownByItsTemplate_AndFollowedAsItChanges()
    {
        var model = new PlateModel { Name = "Goblin" };
        var shown = new TextBlock();
        shown.SetBinding(nameof(TextBlock.Text), new Binding(nameof(PlateModel.Name)));
        _root.ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = shown });
        _root.Content = model;
        _overlay.UpdateLayout(800, 600);
        var first = shown.Text;

        model.Name = "Goblin chieftain";
        _overlay.UpdateLayout(800, 600);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo("Goblin"), "the template's controls bind to the view model");
            Assert.That(shown.Text, Is.EqualTo("Goblin chieftain"), "and follow it");
            Assert.That(_root.GetVisualDescendants(), Does.Contain(shown), "drawn under the plate");
        });
    }

    [Test]
    public void APlateWrittenTurned_StandsTurnedAsItsMarkupSays_AndOneByDefaultFacesTheCamera()
    {
        var sign = new SignPlate();

        Assert.Multiple(() =>
        {
            Assert.That(sign.FacesCamera, Is.False);
            Assert.That(sign.Rotation, Is.EqualTo(new Vector3F(0, 45, 0)));
            Assert.That(new UIRoot3D().FacesCamera, Is.True);
        });
    }
}

