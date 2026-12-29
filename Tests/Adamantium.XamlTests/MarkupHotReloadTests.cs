using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Input;
using Adamantium.UI.Markup;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// A saved .auml reaches the running application: generated code reports each view it builds, and a save is applied to
/// every live instance in place. A save that does not build leaves the running version, and a view made after an edit
/// takes it at once instead of showing what the build compiled.
/// </summary>
[TestFixture]
[NonParallelizable]
public class MarkupHotReloadTests
{
    private const string Namespaces =
        "xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\"";

    private string _directory;
    private string _file;
    private List<MarkupReloadReport> _failures;
    private Action<MarkupReloadReport> _failed;

    private static string Panel(string caption) =>
        $"<StackPanel {Namespaces}><TextBlock Text=\"{caption}\"/><TextBlock Text=\"Stays\"/></StackPanel>";

    [SetUp]
    public void Fresh()
    {
        var app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(app, null);
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, app);
        MarkupHotReload.Reset();
        MarkupHotReload.Dispatch = action => action();
        MarkupHotReload.Mode = MarkupReloadMode.Manual;
        Design.IsDesignMode = false;
        _directory = Path.Combine(Path.GetTempPath(), "auml-hot-reload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _file = Path.Combine(_directory, "Page.auml");
        _failures = [];
        _failed = report => _failures.Add(report);
        MarkupHotReload.Failed += _failed;
    }

    [TearDown]
    public void CleanUp()
    {
        MarkupHotReload.Failed -= _failed;
        MarkupHotReload.Reset();
        MarkupHotReload.Dispatch = UIAppContext.Current.Dispatcher.Post;
        MarkupHotReload.Mode = MarkupReloadMode.OnSave;
        Directory.Delete(_directory, true);
    }

    [Test]
    public void ADebugBuild_ReportsEachViewItBuilds()
    {
        var view = $"<View x:Namespace=\"Test.App\" {Namespaces}><TextBlock Text=\"Hi\"/></View>";

        var project = AumlCodegenHarness.Project(new Dictionary<string, string> { ["Page.auml"] = view },
            new Dictionary<string, string> { [Adamantium.UI.Generators.AumlCodeBehindGenerator.HotReloadProperty] = "true" });

        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors));
        Assert.That(project.Source,
            Does.Contain($"MarkupHotReload.Track(this, \"{AumlCodegenHarness.Literal(AumlCodegenHarness.PathOf("Page.auml"))}\", \"{MarkupHash.Of(view)}\");"));
    }

    [Test]
    public void ABuildWithoutIt_ReportsNothing()
    {
        var view = $"<View x:Namespace=\"Test.App\" {Namespaces}><TextBlock Text=\"Hi\"/></View>";

        var project = AumlCodegenHarness.Project(new Dictionary<string, string> { ["Page.auml"] = view });

        Assert.That(project.Source, Does.Not.Contain("MarkupHotReload"));
    }

    [Test]
    public async Task ASavedEdit_LandsOnTheLiveInstance_InPlace()
    {
        var panel = Built(Panel("Before"));
        var edited = (TextBlock)panel.Children[0];
        var untouched = panel.Children[1];

        File.WriteAllText(_file, Panel("After"));
        var reports = await MarkupHotReload.ApplyAsync([_file]);

        Assert.That(reports.Single().Applied, Is.True, string.Join(" | ", reports.Single().Messages));
        Assert.Multiple(() =>
        {
            Assert.That(reports.Single().Instances, Is.EqualTo(1));
            Assert.That(panel.Children[0], Is.SameAs(edited));
            Assert.That(panel.Children[1], Is.SameAs(untouched));
            Assert.That(edited.Text, Is.EqualTo("After"));
        });
    }

    [Test]
    public async Task ASaveThatDoesNotBuild_LeavesTheRunningVersion()
    {
        var panel = Built(Panel("Before"));

        File.WriteAllText(_file, "<StackPanel " + Namespaces + "><TextBlock Text=\"Broken\"</StackPanel>");
        var reports = await MarkupHotReload.ApplyAsync([_file]);

        Assert.Multiple(() =>
        {
            Assert.That(reports.Single().Applied, Is.False);
            Assert.That(_failures, Has.Count.EqualTo(1));
            Assert.That(((TextBlock)panel.Children[0]).Text, Is.EqualTo("Before"));
        });
    }

    [Test]
    public async Task AViewMadeAfterAnEdit_TakesTheEditAtOnce()
    {
        Built(Panel("Before"));
        File.WriteAllText(_file, Panel("After"));
        await MarkupHotReload.ApplyAsync([_file]);

        var later = (StackPanel)AumlLoader.Load(Panel("Before")).Root;
        MarkupHotReload.Track(later, _file, MarkupHash.Of(Panel("Before")));

        Assert.That(((TextBlock)later.Children[0]).Text, Is.EqualTo("After"));
    }

    [Test]
    public async Task AViewBuiltByCodeTheIdeAlreadyUpdated_IsNotEditedAgain()
    {
        Built(Panel("Before"));
        var edited = $"<StackPanel {Namespaces}><TextBlock Text=\"After\"/><TextBlock Text=\"Stays\"/><Button Content=\"New\"/></StackPanel>";
        File.WriteAllText(_file, edited);
        await MarkupHotReload.ApplyAsync([_file]);

        var later = (StackPanel)AumlLoader.Load(edited).Root;
        MarkupHotReload.Track(later, _file, MarkupHash.Of(edited));

        Assert.That(later.Children.Count, Is.EqualTo(3), "the added child once, not twice");
    }

    [Test]
    public async Task AFileChangedSinceTheBuild_IsNotEditedBlindly()
    {
        File.WriteAllText(_file, Panel("Edited before the run"));
        var panel = (StackPanel)AumlLoader.Load(Panel("Before")).Root;
        MarkupHotReload.Track(panel, _file, MarkupHash.Of(Panel("Before")));

        File.WriteAllText(_file, Panel("After"));
        var reports = await MarkupHotReload.ApplyAsync([_file]);

        Assert.That(reports.Single().Applied, Is.False);
        Assert.That(((TextBlock)panel.Children[0]).Text, Is.EqualTo("Before"));
    }

    [Test]
    public void InManualMode_ASaveIsGathered_NotApplied()
    {
        var panel = Built(Panel("Before"));

        File.WriteAllText(_file, Panel("After"));
        MarkupHotReload.NotifyChanged(_file);

        Assert.That(MarkupHotReload.ChangedFiles, Is.EqualTo((string[])[_file]));
        Assert.That(((TextBlock)panel.Children[0]).Text, Is.EqualTo("Before"));
    }

    [Test]
    public void AStyleSetOfADebugBuild_ReportsItself()
    {
        var styles = $"<StyleSet {Namespaces}><Style Selector=\"Border\"><Setter Property=\"Width\" Value=\"10\"/></Style></StyleSet>";

        var project = AumlCodegenHarness.Project(new Dictionary<string, string> { ["Styles.auml"] = styles },
            new Dictionary<string, string> { [Adamantium.UI.Generators.AumlCodeBehindGenerator.HotReloadProperty] = "true" });

        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors));
        Assert.That(project.Source, Does.Contain($"MarkupHotReload.Track(this, \"{AumlCodegenHarness.Literal(AumlCodegenHarness.PathOf("Styles.auml"))}\", \"{MarkupHash.Of(styles)}\");"));
    }

    [Test]
    public async Task AnEditedStyleSet_IsBuiltAgain_AndItsThemeTakesIt()
    {
        static string Styles(string width, string more) =>
            $"<StyleSet {Namespaces}><Style Selector=\"Border\"><Setter Property=\"Width\" Value=\"{width}\"/></Style>{more}</StyleSet>";
        var set = Built<StyleSet>(Styles("10", string.Empty));
        var theme = new Theme("Probe");
        theme.AddStyleSet(set);
        var before = set.Styles[0];

        File.WriteAllText(_file, Styles("20", "<Style Selector=\"TextBlock\"/>"));
        var reports = await MarkupHotReload.ApplyAsync([_file]);
        theme.RefreshFromMarkup();

        Assert.That(reports.Single().Applied, Is.True, string.Join(" | ", reports.Single().Messages));
        Assert.Multiple(() =>
        {
            Assert.That(set.Styles.Count, Is.EqualTo(2));
            Assert.That(set.Styles[0].Setters[0].Value, Is.EqualTo("20"));
            Assert.That(theme.MergedStyles.Styles, Does.Not.Contain(before), "the old styles leave the theme");
            Assert.That(theme.MergedStyles.Styles, Is.EquivalentTo(set.Styles));
        });
    }

    [Test]
    public async Task AnEditedVariant_RepaintsThePaletteBrushItself()
    {
        static string Variant(string color) =>
            $"<ThemeVariantDefinition {Namespaces} Key=\"Light\"><ThemeVariantDefinition.Colors>" +
            $"<PaletteColor Key=\"Probe\" Color=\"{color}\"/></ThemeVariantDefinition.Colors></ThemeVariantDefinition>";
        var variant = Built<ThemeVariantDefinition>(Variant("#FF0000"));
        var theme = new Theme("Probe");
        theme.Variants.Add(variant);
        theme.ApplyVariant(variant.Key);
        var brush = theme.Palette["Probe"];

        File.WriteAllText(_file, Variant("#00FF00"));
        var reports = await MarkupHotReload.ApplyAsync([_file]);
        theme.RefreshFromMarkup();

        Assert.That(reports.Single().Applied, Is.True, string.Join(" | ", reports.Single().Messages));
        Assert.Multiple(() =>
        {
            Assert.That(theme.Palette["Probe"], Is.SameAs(brush));
            Assert.That(brush.Color, Is.EqualTo(Color.FromRgba(0, 255, 0, 255)));
        });
    }

    [TestCase(MarkupReloadMode.Manual)]
    [TestCase(MarkupReloadMode.OnSave)]
    public async Task TheIdesApplyButton_AppliesASaveTheWatcherHasNotReportedYet(MarkupReloadMode mode)
    {
        var panel = Built(Panel("Before"));
        MarkupHotReload.Mode = mode;

        File.WriteAllText(_file, Panel("After"));
        await MarkupHotReload.CodeUpdatedAsync();

        Assert.That(((TextBlock)panel.Children[0]).Text, Is.EqualTo("After"));
    }

    // A save on its way when the files stop being followed is dropped: it neither reaches the instance nor reports to
    // whoever listens now - on CI, a late apply reported into the next test's handler.
    [Test]
    public async Task ASaveOnItsWay_WhenTheFilesAreForgotten_IsDropped()
    {
        var panel = Built(Panel("Before"));
        Action onLoop = null;
        MarkupHotReload.Dispatch = action => onLoop = action;
        var reloaded = 0;
        Action<MarkupReloadReport> counted = _ => reloaded++;
        MarkupHotReload.Reloaded += counted;
        try
        {
            File.WriteAllText(_file, Panel("After"));
            var applying = MarkupHotReload.ApplyAsync([_file]);
            var waited = 0;
            while (onLoop == null && waited < 5000)
            {
                await Task.Delay(10);
                waited += 10;
            }

            MarkupHotReload.Reset();
            onLoop?.Invoke();
            var reports = await applying;

            Assert.Multiple(() =>
            {
                Assert.That(onLoop, Is.Not.Null, "the save never reached the loop");
                Assert.That(((TextBlock)panel.Children[0]).Text, Is.EqualTo("Before"), "a forgotten save reached the instance");
                Assert.That(reloaded, Is.Zero, "a forgotten save reported itself");
                Assert.That(_failures, Is.Empty, "a forgotten save reported a failure");
                Assert.That(reports.Single().Applied, Is.False);
            });
        }
        finally
        {
            MarkupHotReload.Reloaded -= counted;
        }
    }

    // Two writes within one tick of the file clock share a write time, and a save told apart by it was lost - on CI.
    [Test]
    public async Task ASaveWithTheWriteTimeOfTheOneBefore_IsStillApplied()
    {
        var panel = Built(Panel("Before"));
        MarkupHotReload.Mode = MarkupReloadMode.Manual;
        var before = File.GetLastWriteTimeUtc(_file);

        File.WriteAllText(_file, Panel("After"));
        File.SetLastWriteTimeUtc(_file, before);
        MarkupHotReload.NotifyChanged(_file);
        var gathered = MarkupHotReload.ChangedFiles;
        await MarkupHotReload.CodeUpdatedAsync();

        Assert.Multiple(() =>
        {
            Assert.That(gathered, Has.Count.EqualTo(1), "the watcher's report is still there");
            Assert.That(((TextBlock)panel.Children[0]).Text, Is.EqualTo("After"), "the IDE's apply applies it");
        });
    }

    [Test]
    public void ASaveOfWhatIsAlreadyApplied_IsNotGatheredAgain()
    {
        Built(Panel("Before"));
        MarkupHotReload.Mode = MarkupReloadMode.Manual;

        File.WriteAllText(_file, Panel("Before"));
        MarkupHotReload.NotifyChanged(_file);

        Assert.That(MarkupHotReload.ChangedFiles, Is.Empty);
    }

    // A save reports itself as soon as it empties the file, and the watcher can read it then, before the text is back.
    [Test]
    public void ASaveSeenHalfWritten_IsNotLeftChangedOnceItIsWhatWasApplied()
    {
        Built(Panel("Before"));
        MarkupHotReload.Mode = MarkupReloadMode.Manual;

        File.WriteAllText(_file, string.Empty);
        MarkupHotReload.NotifyChanged(_file);
        File.WriteAllText(_file, Panel("Before"));

        Assert.That(MarkupHotReload.ChangedFiles, Is.Empty);
    }

    // The watcher's reports of a save arrive while it is being applied. One that read the hash last taken before the
    // apply took the save, and gathered it after, put an applied save back on the list.
    [Test]
    public async Task SavesAppliedRightAfterTheyAreMade_AreNotLeftAsChanged()
    {
        var panel = Built(Panel("Save 0"));

        for (var save = 1; save <= 20; save++)
        {
            File.WriteAllText(_file, Panel($"Save {save}"));
            await MarkupHotReload.ApplyAsync([_file]);
            Assert.That(((TextBlock)panel.Children[0]).Text, Is.EqualTo($"Save {save}"));
        }

        Thread.Sleep(500);
        Assert.That(MarkupHotReload.ChangedFiles, Is.Empty, "a save already applied is still listed as changed");
    }

    [Test]
    public void TheRuntimesHotReload_CallsTheHandler()
    {
        var handlers = typeof(MarkupHotReload).Assembly.GetCustomAttributes<MetadataUpdateHandlerAttribute>();

        Assert.That(handlers.Select(handler => handler.HandlerType), Does.Contain(typeof(MarkupHotReloadUpdateHandler)));
        Assert.That(typeof(MarkupHotReloadUpdateHandler).GetMethod("UpdateApplication", [typeof(Type[])]), Is.Not.Null);
    }

    [Test]
    public void TheDesigner_TracksNothing()
    {
        Design.IsDesignMode = true;
        try
        {
            File.WriteAllText(_file, Panel("Before"));
            MarkupHotReload.Track(AumlLoader.Load(Panel("Before")).Root, _file, MarkupHash.Of(Panel("Before")));
            MarkupHotReload.NotifyChanged(_file);

            Assert.That(MarkupHotReload.ChangedFiles, Is.Empty);
        }
        finally
        {
            Design.IsDesignMode = false;
        }
    }

    // An instance of another UI instance - a scene's controls, on a thread of its own - takes a save on its own loop, not
    // where the application applies its windows'.
    [Test]
    public async Task ASave_LandsOnAnInstanceOfAnotherUiInstance_OnItsOwnLoop()
    {
        var panel = Built(Panel("Before"));
        var edited = (TextBlock)panel.Children[0];
        var context = IUIContext.Create(new Adamantium.UI.Core.Dispatcher.UIDispatcher(), null, null, new DragSession());
        panel.UIContext = context;
        var dispatcher = context.Dispatcher;
        int? writtenOn = null;
        edited.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty)
                writtenOn = Environment.CurrentManagedThreadId;
        };
        var loopThread = 0;
        using var stop = new CancellationTokenSource();
        var thread = new Thread(() =>
        {
            loopThread = Environment.CurrentManagedThreadId;
            dispatcher.Claim();
            while (!stop.IsCancellationRequested)
            {
                dispatcher.Drain();
                Thread.Sleep(1);
            }
        });
        thread.Start();
        while (!dispatcher.IsClaimed) await Task.Delay(1);

        File.WriteAllText(_file, Panel("After"));
        var reports = await MarkupHotReload.ApplyAsync([_file]);
        stop.Cancel();
        thread.Join();

        Assert.Multiple(() =>
        {
            Assert.That(reports.Single().Applied, Is.True, string.Join(" | ", reports.Single().Messages));
            Assert.That(edited.Text, Is.EqualTo("After"));
            Assert.That(writtenOn, Is.EqualTo(loopThread), "on the loop of its UI instance, not where the application applies");
        });
    }

    private StackPanel Built(string markup)
    {
        return Built<StackPanel>(markup);
    }

    private T Built<T>(string markup)
    {
        File.WriteAllText(_file, markup);
        var built = (T)AumlLoader.Load(markup).Root;
        MarkupHotReload.Track(built, _file, MarkupHash.Of(markup));
        return built;
    }
}
