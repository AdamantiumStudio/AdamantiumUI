using Adamantium.ECS;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>Controls of a plate bound to the world: to a component of the entity the plate stands over, or to the entity
/// itself, following the component coming and going and the plate moving to another entity.</summary>
[TestFixture]
public class UniverseBindingTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private UIRoot3D _root;
    private TextBlock _shown;
    private Entity _goblin;

    [SetUp]
    public void MakePlate()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _overlay = new SceneOverlay { UIContext = _ui.UIContext };
        _ui.Show(_overlay);
        _shown = new TextBlock();
        _root = new UIRoot3D { Content = _shown };
        _goblin = new Entity(null, "Goblin");
        _goblin.AddComponent(_root);
        _overlay.Children.Add(_root);
    }

    [Test]
    public void AComponentsValue_IsShown_AndFollowedAsItChanges()
    {
        var health = new Health { Current = 30 };
        _goblin.AddComponent(health);
        Bind(new UniverseBinding(nameof(Health.Current)) { Component = typeof(Health) });
        Frame();
        var first = _shown.Text;

        health.Current = 10;
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo("30"));
            Assert.That(_shown.Text, Is.EqualTo("10"));
        });
    }

    [Test]
    public void WithNoComponentNamed_ThePlatesIsTaken_AndFollowedAsItChanges()
    {
        _goblin.AddComponent(new Health { Current = 30 });
        _goblin.AddComponent(new Mana { Left = 7 });
        _root.Component = typeof(Health);
        Bind(new UniverseBinding("Current") { FallbackValue = "none" });
        Frame();
        var first = _shown.Text;

        _root.Component = typeof(Mana);
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo("30"));
            Assert.That(_shown.Text, Is.EqualTo("none"), "Mana has no Current: the path breaks on the plate's new component");
        });
    }

    [Test]
    public void WithNoComponentNamed_ThePathStartsFromTheEntity()
    {
        Bind(new UniverseBinding(nameof(Entity.Name)));
        Frame();

        Assert.That(_shown.Text, Is.EqualTo("Goblin"));
    }

    [Test]
    public void AComponentAddedLater_IsShownOnceItComes_AndLetGoOnceItGoes()
    {
        Bind(new UniverseBinding(nameof(Health.Current)) { Component = typeof(Health), FallbackValue = "none" });
        Frame();
        var before = _shown.Text;

        var health = new Health { Current = 30 };
        _goblin.AddComponent(health);
        Frame();
        var added = _shown.Text;

        _goblin.RemoveComponent(health);
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo("none"));
            Assert.That(added, Is.EqualTo("30"));
            Assert.That(_shown.Text, Is.EqualTo("none"));
        });
    }

    [Test]
    public void ThePlateMovedToAnotherEntity_ShowsThatEntitysComponent()
    {
        _goblin.AddComponent(new Health { Current = 30 });
        var orc = new Entity(null, "Orc");
        orc.AddComponent(new Health { Current = 80 });
        Bind(new UniverseBinding(nameof(Health.Current)) { Component = typeof(Health) });
        Frame();

        _goblin.RemoveComponent(_root);
        orc.AddComponent(_root);
        Frame();

        Assert.That(_shown.Text, Is.EqualTo("80"));
    }

    [Test]
    public void AChangeMadeOnAnotherThread_IsWrittenOnTheInstancesLoop()
    {
        var health = new Health { Current = 30 };
        _goblin.AddComponent(health);
        Bind(new UniverseBinding(nameof(Health.Current)) { Component = typeof(Health) });
        Frame();
        int? writtenOn = null;
        _shown.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBlock.TextProperty)
            {
                writtenOn = Environment.CurrentManagedThreadId;
            }
        };

        Task.Run(() => health.Current = 10).Wait();
        var beforeFrame = writtenOn;
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(beforeFrame, Is.Null, "not written on the thread that changed it");
            Assert.That(writtenOn, Is.EqualTo(Environment.CurrentManagedThreadId), "written in the instance's frame");
            Assert.That(_shown.Text, Is.EqualTo("10"));
        });
    }

    [Test]
    public void WrittenInMarkup_ItBindsToTheComponent()
    {
        _goblin.AddComponent(new Health { Current = 30 });
        TextBlock written = null;
        _root.ContentTemplate = new DataTemplate(() =>
        {
            var loaded = AumlLoader.Load("<TextBlock xmlns=\"http://adamantium/ui\" " +
                "xmlns:game=\"clr-namespace:Adamantium.UI3D.Tests;assembly=Adamantium.UI3D.Tests\" " +
                "Text=\"{UniverseBinding Current, Component=game:Health}\"/>");
            written = (TextBlock)loaded.Root;
            return new TemplateResult { RootComponent = written };
        });
        _root.Content = new PlateModel { Name = "Goblin" };

        Frame();

        Assert.That(written?.Text, Is.EqualTo("30"), "in the frame the plate's template is built");
    }

    [Test]
    public void ABindingOfAContext_WaitingForItsTree_WaitsOnce()
    {
        var panel = new UI.Controls.Panels.StackPanel();
        var before = AttachHandlers(panel);

        panel.SetBinding(nameof(panel.DataContext), new UniverseBinding { Component = typeof(Health) });

        Assert.That(AttachHandlers(panel) - before, Is.EqualTo(1));
    }

    [Test]
    public void WrittenWithNoPlateAboveIt_ItSaysSo()
    {
        var alone = new TextBlock();
        _overlay.Children.Add(alone);
        Frame();

        alone.SetBinding(nameof(TextBlock.Text), new UniverseBinding(nameof(Entity.Name)));
        var expression = UI.Core.Data.BindingEngine.GetBindingExpression(alone, TextBlock.TextProperty);

        Assert.Multiple(() =>
        {
            Assert.That(expression?.Status, Is.EqualTo(UI.Core.Data.BindingStatus.PathError));
            Assert.That(expression?.Failure, Does.Contain("no UIRoot3D above it"));
        });
    }

    // The designer shows a plate over no entity: its text says what is bound, a number takes its fallback.
    [Test]
    public void InTheDesigner_WithNoEntity_TextNamesWhatIsBound()
    {
        var wasDesignMode = UI.Core.Design.IsDesignMode;
        UI.Core.Design.IsDesignMode = true;
        try
        {
            var named = new TextBlock();
            var formatted = new TextBlock();
            var number = new TextBlock();
            named.SetBinding(nameof(TextBlock.Text), new UniverseBinding("Owner.Name") { FallbackValue = "none" });
            formatted.SetBinding(nameof(TextBlock.Text), new UniverseBinding("Current") { StringFormat = "HP {0}" });
            number.SetBinding(nameof(TextBlock.FontSize), new UniverseBinding("Current") { FallbackValue = 40.0 });
            var panel = new UI.Controls.Panels.StackPanel();
            panel.Children.Add(named);
            panel.Children.Add(formatted);
            panel.Children.Add(number);
            _overlay.Children.Add(new UIRoot3D { Content = panel });
            Frame();

            Assert.Multiple(() =>
            {
                Assert.That(named.Text, Is.EqualTo("{Owner.Name}"));
                Assert.That(formatted.Text, Is.EqualTo("HP {Current}"));
                Assert.That(number.FontSize, Is.EqualTo(40.0));
            });
        }
        finally
        {
            UI.Core.Design.IsDesignMode = wasDesignMode;
        }
    }

    [Test]
    public void ASourceMovedWhileTheBindingResolves_IsResolvedAgain()
    {
        _shown.SetBinding(nameof(TextBlock.Text), new MovingSourceBinding(nameof(PlateModel.Name))
        {
            Before = new PlateModel { Name = "Goblin" },
            After = new PlateModel { Name = "Orc" },
        });
        Frame();
        Frame();

        Assert.That(_shown.Text, Is.EqualTo("Orc"));
    }

    private static int AttachHandlers(UI.Core.Controls.UIComponent element)
    {
        var field = typeof(UI.Core.Controls.UIComponent).GetField(nameof(element.AttachedToVisualTreeEvent),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        return (field?.GetValue(element) as Delegate)?.GetInvocationList().Length ?? 0;
    }

    private void Bind(UniverseBinding binding) => _shown.SetBinding(nameof(TextBlock.Text), binding);

    // A frame of the universe: the instance's loop runs, then the plates are laid out.
    private void Frame()
    {
        _ui.BeginFrame();
        _overlay.UpdateLayout(800, 600);
    }
}
