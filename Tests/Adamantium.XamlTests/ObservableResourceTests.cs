using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// {ObservableResource} is the LIVE, tree-scoped keyed-resource marker: unlike {ResourceReference} (resolved once), it
/// re-resolves when the resource set changes (a theme swap, or a dictionary loaded/unloaded), which the ResourceManager
/// signals once per layout pass via <see cref="ResourceManager.FlushResourceChanges"/>. This drives that real path.
/// </summary>
[TestFixture]
public class ObservableResourceTests
{
    private ResourceManager _rm;
    private FakeApp _app;

    private System.IDisposable _loopThread;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer());
        UIAppContext.Initialize(_app, null);
    }

    [TearDown]
    public void LeaveTheLoopThread() => _loopThread?.Dispose();

    [SetUp]
    public void FreshResources()
    {
        // A fresh ResourceManager per test: the context is process-global, so without this the Global provider would
        // accumulate each test's dictionaries and leak values across tests.
        _rm = new ResourceManager();
        _app.ResourceManager = _rm;
        // UIAppContext.Initialize is idempotent (Current ??= app), so if another XamlTests fixture initialized first, our
        // Initialize was a no-op and Current points at ITS app (ResourceManager == null). Force ours for our tests - the
        // other fixtures use only a no-op ThemeContext + resolver, which ours provides too, so this doesn't disturb them.
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        _loopThread = TreeLoop.AsLoopThread();
    }

    [Test]
    public void ObservableResource_ReResolves_WhenResourceSetChanges()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);

        // Connect the live marker to a property; it resolves immediately.
        var button = new Button();
        TreeLoop.Of(button);
        new ObservableResource("AccentColor").Apply(button, "Content");
        Assert.That(button.Content, Is.EqualTo("RED"), "initial resolve");

        // Swap the dictionary (as a theme swap would) and flush - the live marker must pick up the new value.
        _rm.RemoveSources(owner);
        _rm.AddSource(owner, typeof(ResourcesV2), ResourceScope.Global);
        _rm.FlushResourceChanges();

        Assert.That(button.Content, Is.EqualTo("BLUE"), "live: re-resolved after the resource set changed");
    }

    [Test]
    public void ObservableResource_TransientMiss_DoesNotClobberLastValue()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);

        var button = new Button();

        TreeLoop.Of(button);
        new ObservableResource("AccentColor").Apply(button, "Content");
        Assert.That(button.Content, Is.EqualTo("RED"));

        // Remove the source (nothing resolves the key now) and flush: a transient miss must NOT null out the property.
        _rm.RemoveSources(owner);
        _rm.FlushResourceChanges();
        Assert.That(button.Content, Is.EqualTo("RED"), "a resolve miss keeps the last good value, never clobbers to null");
    }

    // A visual root, so the tree attach that brings an unloaded element back actually happens.
    private sealed class Root : Adamantium.UI.Controls.Panels.Grid, IRootVisualComponent
    {
        public Adamantium.Mathematics.Vector2<double> PointToClient(PixelPoint point) => new((float)point.X, (float)point.Y);
        public PixelPoint PointToScreen(Adamantium.Mathematics.Vector2<double> point) => new(point.X, point.Y);
        public PixelPoint Position { get; set; }
        public void AttachContextAndInitialize(IUIContext context) { }
        public double Left { get; set; }
        public double Top { get; set; }
        public string Title { get; set; }
        public double ClientWidth { get; set; }
        public double ClientHeight { get; set; }
    }

    [Test]
    public void AKeyNobodyHolds_IsReported_AndOneFoundLaterIsNot()
    {
        var reports = new List<string>();
        BindingTrace.Sink = reports.Add;
        try
        {
            var root = new Root();
            var button = new Button();
            root.Children.Add(button);
            TreeLoop.Of(root);
            new ObservableResource("AccentColor").Apply(button, "Content");
            new ObservableResource("NobodysKey").Apply(button, "ToolTip");
            _rm.AddSource(root, typeof(ResourcesV1), ResourceScope.Global);
            _rm.FlushResourceChanges();

            TreeLoop.Flush(root);

            Assert.Multiple(() =>
            {
                Assert.That(button.Content, Is.EqualTo("RED"));
                Assert.That(reports, Has.Some.Contains("NobodysKey").And.Contains("Button.ToolTip"));
                Assert.That(reports, Has.None.Contains("AccentColor"));
            });
        }
        finally
        {
            BindingTrace.Sink = null;
        }
    }

    // What a template teardown raises on every element under it - including content only passing through, on its way
    // to another tree.
    private static void Unload(Button button) =>
        button.RaiseEvent(new Adamantium.UI.Core.RoutedEvents.RoutedEventArgs(
            Adamantium.UI.Core.Controls.InputUIComponent.UnloadedEvent, button));

    [Test]
    public void ObservableResource_UnloadedAndPutBackInATree_FollowsTheResourceAgain()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);

        var root = new Root();
        var button = new Button();
        TreeLoop.Of(button);
        root.Children.Add(button);
        new ObservableResource("AccentColor").Apply(button, "Content");

        // Moved: unloaded by the tree it leaves, out of any tree for a while.
        Unload(button);
        root.Children.Remove(button);
        _rm.RemoveSources(owner);
        _rm.AddSource(owner, typeof(ResourcesV2), ResourceScope.Global);
        _rm.FlushResourceChanges();
        Assert.That(button.Content, Is.EqualTo("RED"), "out of every tree it listens to nothing");

        root.Children.Add(button);
        Assert.That(button.Content, Is.EqualTo("BLUE"), "back in a tree, it reads the resource again");

        _rm.RemoveSources(owner);
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);
        _rm.FlushResourceChanges();
        Assert.That(button.Content, Is.EqualTo("RED"), "...and follows it again");
    }

    // Waiting for it to come back holds nothing but the element itself: an element thrown away for good is collected.
    // Tag rather than Content - a layout property would put the element in a layout queue, which is not what is asked.
    [Test]
    public void ObservableResource_UnloadedAndThrownAway_IsNotHeldInMemory()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);

        var gone = ThrownAway();
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(gone.IsAlive, Is.False);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference ThrownAway()
    {
        var button = new Button();
        TreeLoop.Of(button);
        new ObservableResource("AccentColor").Apply(button, "Tag");
        Unload(button);
        return new WeakReference(button);
    }

    // The resource manager outlives every element: unloaded, the element is no longer among its listeners.
    [Test]
    public void ObservableResource_Unloaded_LeavesTheResourceManager()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);
        int Listeners() => ObservableResourceExpression.ListenerCount(_rm);

        var before = Listeners();
        var button = new Button();
        TreeLoop.Of(button);
        new ObservableResource("AccentColor").Apply(button, "Tag");
        Assert.That(Listeners(), Is.EqualTo(before + 1));

        Unload(button);

        Assert.That(Listeners(), Is.EqualTo(before));
    }

    // Its bindings refreshed while it is unloaded - a data context arriving, a brush of it hung again: a connection closed
    // on unloading is not one that found no resources, and stays closed; connected again, nothing would close it.
    [Test]
    public void ObservableResource_UnloadedThenRefreshed_StaysOutOfTheResourceManager()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);
        var before = ObservableResourceExpression.ListenerCount(_rm);
        var button = new Button();
        TreeLoop.Of(button);
        new ObservableResource("AccentColor").Apply(button, "Tag");
        Unload(button);

        Adamantium.UI.Core.Data.BindingEngine.RefreshBindings(button);

        Assert.That(ObservableResourceExpression.ListenerCount(_rm), Is.EqualTo(before));
    }

    // A trigger can put an {ObservableResource} back on an element that has already been unloaded - a page leaving
    // flips the states its controls show. Nothing unloads it again, so the discard is what has to let it go.
    [Test]
    public void ObservableResource_AppliedAfterUnload_LeavesTheResourceManagerOnDiscard()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(ResourcesV1), ResourceScope.Global);
        int Listeners() => ObservableResourceExpression.ListenerCount(_rm);

        var before = Listeners();
        var button = new Button();
        TreeLoop.Of(button);
        Unload(button);
        new ObservableResource("AccentColor").Apply(button, "Tag", ValuePriority.Trigger, new object());
        Assert.That(Listeners(), Is.EqualTo(before + 1));

        DiscardedVisuals.Publish(button);
        TreeLoop.Discards.Drain(int.MaxValue);

        Assert.That(Listeners(), Is.EqualTo(before));
    }

    // An icon of the application's own dictionary is no element of any tree, and nothing re-creates it with the theme:
    // only the live marker can repaint it when the palette changes.
    [Test]
    public void ObservableResource_OnADrawingOfADictionary_FollowsThePalette()
    {
        var project = AumlCodegenHarness.Project(new Dictionary<string, string>
        {
            ["Icons.auml"] =
                "<ResourceDictionary xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\">" +
                "<DrawingImage x:Key=\"Icon\"><DrawingGroup>" +
                "<GeometryDrawing Geometry=\"M0,0 L10,10\" Stroke=\"{ObservableResource IconColor}\" StrokeThickness=\"1\"/>" +
                "</DrawingGroup></DrawingImage>" +
                "</ResourceDictionary>",
        });
        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));

        var owner = new Border();
        _rm.AddSource(owner, typeof(DarkPalette), ResourceScope.Global);
        var icons = (ResourceDictionary)Activator.CreateInstance(project.Load().GetType("Test.App.Icons"));
        icons.Initialize();
        var drawing = (GeometryDrawing)((DrawingGroup)((DrawingImage)icons["Icon"]).Drawing).Children[0];
        Assert.That(drawing.Stroke, Is.SameAs(DarkPalette.Ink), "the dark palette's color");

        _rm.RemoveSources(owner);
        _rm.AddSource(owner, typeof(LightPalette), ResourceScope.Global);
        _rm.FlushResourceChanges();

        Assert.That(drawing.Stroke, Is.SameAs(LightPalette.Ink), "repainted by the light palette");
    }

    // The data names the resource, the element finds it: a quick-access command says which icon is its, and one template
    // draws every command - no icon in the view model, and nothing to resolve before the element is in its tree.
    [Test]
    public void AKeyFromABinding_ResolvesTheResourceTheDataNames_AndFollowsIt()
    {
        _rm.AddSource(new Border(), typeof(Icons), ResourceScope.Global);
        var command = new Named { Icon = "CutIcon" };
        var button = new Button { DataContext = command };
        TreeLoop.Of(button);

        new ObservableResource { KeySource = new Adamantium.UI.Core.Data.Binding { Path = new PropertyPath(nameof(Named.Icon)) } }
            .Apply(button, "Content");
        Assert.That(button.Content, Is.EqualTo("CUT"), "the resource the data names");

        command.Icon = "CopyIcon";
        TreeLoop.Flush(button);
        Assert.That(button.Content, Is.EqualTo("COPY"), "another key named, another resource");
    }

    [TestCase(null)]
    [TestCase("NoSuchIcon")]
    public void AKeyFromABinding_NamingNothing_TakesTheOldResourceAway(string key)
    {
        _rm.AddSource(new Border(), typeof(Icons), ResourceScope.Global);
        var command = new Named { Icon = "CutIcon" };
        var button = new Button { DataContext = command };
        TreeLoop.Of(button);
        new ObservableResource { KeySource = new Adamantium.UI.Core.Data.Binding { Path = new PropertyPath(nameof(Named.Icon)) } }
            .Apply(button, "Content");
        Assume.That(button.Content, Is.EqualTo("CUT"));

        command.Icon = key;
        TreeLoop.Flush(button);

        Assert.That(button.Content, Is.Null, "the last command's icon stayed on");
    }

    [Test]
    public void AKeyFromABinding_ReadsTheDataContextAParentGivesLater()
    {
        _rm.AddSource(new Border(), typeof(Icons), ResourceScope.Global);
        var button = new Button();
        TreeLoop.Of(button);
        var parent = new Border { Child = button };
        new ObservableResource { KeySource = new Adamantium.UI.Core.Data.Binding { Path = new PropertyPath(nameof(Named.Icon)) } }
            .Apply(button, "Content");

        parent.DataContext = new Named { Icon = "CopyIcon" };
        TreeLoop.Flush(parent);

        Assert.That(button.Content, Is.EqualTo("COPY"));
    }

    [Test]
    public void AKeyFromABinding_IsWrittenInMarkup_AndBuiltByTheLoader()
    {
        _rm.AddSource(new Border(), typeof(Icons), ResourceScope.Global);

        var load = Adamantium.UI.Core.Markup.AumlLoader.Load(
            "<Button xmlns=\"http://adamantium/ui\" Content=\"{ObservableResource Key={Binding Icon}}\"/>");
        var button = (Button)load.Root;
        TreeLoop.Of(button);
        button.DataContext = new Named { Icon = "CopyIcon" };
        TreeLoop.Flush(button);

        Assert.That(load.Diagnostics, Is.Empty);
        Assert.That(button.Content, Is.EqualTo("COPY"));
    }

    // Any binding names the key: {Self} reads it off the element itself.
    [Test]
    public void AKeyFromTheElementItself_IsWrittenInMarkup_AndFollowed()
    {
        _rm.AddSource(new Border(), typeof(Icons), ResourceScope.Global);

        var load = Adamantium.UI.Core.Markup.AumlLoader.Load(
            "<Button xmlns=\"http://adamantium/ui\" Tag=\"CutIcon\" Content=\"{ObservableResource {Self Tag}}\"/>");
        var button = (Button)load.Root;
        TreeLoop.Flush(button);
        var first = button.Content;
        button.Tag = "CopyIcon";
        TreeLoop.Flush(button);

        Assert.Multiple(() =>
        {
            Assert.That(load.Diagnostics, Is.Empty);
            Assert.That(first, Is.EqualTo("CUT"));
            Assert.That(button.Content, Is.EqualTo("COPY"));
        });
    }

    // A drawing of an icon is outside the tree: no Unloaded ever closes its marker, so listening must not keep it alive -
    // the resource manager lives as long as the application.
    [Test]
    public void ADrawingListeningForResourcesIsNotHeldInMemory()
    {
        _rm.AddSource(new Border(), typeof(DarkPalette), ResourceScope.Global);
        var drawing = Listening();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.That(drawing.TryGetTarget(out _), Is.False);
    }

    [Test]
    public void ADrawingStillFollowsTheResourcesWhileItLives()
    {
        var owner = new Border();
        _rm.AddSource(owner, typeof(DarkPalette), ResourceScope.Global);
        var drawing = new GeometryDrawing();
        new ObservableResource("IconColor").Apply(drawing, nameof(GeometryDrawing.Brush));
        Assert.That(drawing.Brush, Is.SameAs(DarkPalette.Ink));

        _rm.RemoveSources(owner);
        _rm.AddSource(owner, typeof(LightPalette), ResourceScope.Global);
        _rm.FlushResourceChanges();

        Assert.That(drawing.Brush, Is.SameAs(LightPalette.Ink));
    }

    private static WeakReference<GeometryDrawing> Listening()
    {
        var drawing = new GeometryDrawing();
        new ObservableResource("IconColor").Apply(drawing, nameof(GeometryDrawing.Brush));
        Assert.That(drawing.Brush, Is.SameAs(DarkPalette.Ink), "it resolved, so it listens");
        return new WeakReference<GeometryDrawing>(drawing);
    }

    private sealed class Named : System.ComponentModel.INotifyPropertyChanged
    {
        private string _icon;

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        public string Icon
        {
            get => _icon;
            set
            {
                _icon = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Icon)));
            }
        }
    }

    private sealed class Icons : ResourceDictionary
    {
        protected override void OnInitialize()
        {
            Add("CutIcon", "CUT");
            Add("CopyIcon", "COPY");
        }
    }

    private sealed class DarkPalette : ResourceDictionary
    {
        public static readonly Brush Ink = new SolidColorBrush(Colors.White);

        protected override void OnInitialize() => Add("IconColor", Ink);
    }

    private sealed class LightPalette : ResourceDictionary
    {
        public static readonly Brush Ink = new SolidColorBrush(Colors.Black);

        protected override void OnInitialize() => Add("IconColor", Ink);
    }

    private sealed class ResourcesV1 : ResourceDictionary
    {
        protected override void OnInitialize() => Add("AccentColor", "RED");
    }

    private sealed class ResourcesV2 : ResourceDictionary
    {
        protected override void OnInitialize() => Add("AccentColor", "BLUE");
    }
}
