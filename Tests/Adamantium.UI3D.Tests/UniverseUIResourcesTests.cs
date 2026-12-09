using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>The dictionaries a world's code brings style its plates in the universe's own instance of the UI: a view
/// model shown by the template the game's markup gives it.</summary>
[TestFixture]
public class UniverseUIResourcesTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private UIRoot3D _root;

    [SetUp]
    public void MakePlate()
    {
        _ui = new UniverseUI();
        // This thread works as the instance's loop, as the universe's does.
        _ui.BeginFrame();
        _overlay = new SceneOverlay { Dispatcher = _ui.Dispatcher };
        _ui.Show(_overlay);
        _root = new UIRoot3D { Content = new PlateModel { Name = "Goblin" } };
        _overlay.Children.Add(_root);
    }

    [Test]
    public void AViewModel_IsShownByTheTemplateTheGamesCodeGives()
    {
        _ui.AttachResourcesOf(typeof(PlateTemplates).Assembly);
        _overlay.UpdateLayout(800, 600);

        Assert.That(ShownName()?.Text, Is.EqualTo("Goblin"));
    }

    [Test]
    public void APlateShownBeforeTheCodeCame_TakesItsTemplateOnceItComes()
    {
        _overlay.UpdateLayout(800, 600);
        var before = ShownName();

        _ui.AttachResourcesOf(typeof(PlateTemplates).Assembly);
        _overlay.UpdateLayout(800, 600);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null, "no template before the code");
            Assert.That(ShownName()?.Text, Is.EqualTo("Goblin"));
        });
    }

    [Test]
    public void TheCodeReplaced_ItsTemplatesGoWithIt()
    {
        _ui.AttachResourcesOf(typeof(PlateTemplates).Assembly);
        _overlay.UpdateLayout(800, 600);

        _ui.DetachResourcesOf(typeof(PlateTemplates).Assembly);
        _overlay.UpdateLayout(800, 600);

        Assert.That(ShownName(), Is.Null);
    }

    [Test]
    public void AModMissingADependency_StillGivesTheDictionariesItCan()
    {
        var mod = BrokenMod.Load();

        Assert.DoesNotThrow(() => _ui.AttachResourcesOf(mod), "a type that does not load, a dictionary that throws");
        Assert.That(_ui.ResourceManager.FindResource(BrokenMod.Key), Is.EqualTo("red"));
    }

    private TextBlock ShownName() =>
        _root.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text.Name == "PlateName");
}
