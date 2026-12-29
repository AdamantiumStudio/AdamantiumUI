using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Adamantium.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.UI.ApplicationModel;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A project's application blueprint becomes a class, the attribute that names it to the assembly - where the
/// application finds it while it initializes - and the entry point that runs the application. A project holds one
/// blueprint and one application class, and writes no entry point of its own.</summary>
[TestFixture]
public class ApplicationBlueprintTests
{
    private const string Namespaces = "xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\"";

    private const string Application = """
        namespace Test.App;

        public class App : Adamantium.UI.Universes.MultiverseApplication { }
        """;

    private const string Blueprint =
        "<ApplicationBlueprint " + Namespaces +
        " StartupWindow=\"MainWindow\" StartupTheme=\"Graphite\" StartupThemeVariant=\"Light\" StartupLanguage=\"en\"" +
        " ShutDownMode=\"OnLastWindowClosed\" DefaultScreen=\"DISPLAY2\" PresentPolicy=\"VSync\">" +
        "<ApplicationBlueprint.Resources><ResourceLink Source=\"Icons\"/></ApplicationBlueprint.Resources>" +
        "<ApplicationBlueprint.StyleIncludes><StyleInclude Source=\"Buttons\"/></ApplicationBlueprint.StyleIncludes>" +
        "<ApplicationBlueprint.TrayIcons><TrayIcon ToolTip=\"Keyboard\"/></ApplicationBlueprint.TrayIcons>" +
        "</ApplicationBlueprint>";

    private static Dictionary<string, string> Files(params (string Name, string Markup)[] extra)
    {
        var files = new Dictionary<string, string>
        {
            ["MainWindow.auml"] = $"<Window {Namespaces}><Grid/></Window>",
            ["Icons.auml"] = $"<ResourceDictionary {Namespaces}/>",
            ["Buttons.auml"] = $"<StyleSet {Namespaces}/>",
        };
        foreach (var (name, markup) in extra)
        {
            files[name] = markup;
        }

        return files;
    }

    [Test]
    public void TheBlueprint_IsNamedToTheAssembly_AndRunsTheApplication()
    {
        var project = AumlCodegenHarness.Project(Files(("AppBlueprint.auml", Blueprint)), sources: [Application]);
        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));

        var assembly = project.Load();
        Assert.That(assembly.GetCustomAttribute<ApplicationBlueprintAttribute>()?.BlueprintType,
            Is.EqualTo(assembly.GetType("Test.App.AppBlueprint")));
        Assert.That(project.Source, Does.Contain("new global::Test.App.App().Run();"));
        Assert.That(project.Source, Does.Contain("[global::System.STAThread]"));
    }

    [Test]
    public void ForABrowser_TheApplicationIsWaitedFor_WithoutHoldingItsOneThread()
    {
        var project = AumlCodegenHarness.Project(Files(("AppBlueprint.auml", Blueprint)),
            new Dictionary<string, string> { ["TargetFramework"] = "net11.0-browser" }, sources: [Application]);

        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));
        Assert.That(project.Source, Does.Contain("System.Threading.Tasks.Task Main()"));
        Assert.That(project.Source, Does.Contain("new global::Test.App.App().RunAsync();"));
    }

    // Read before the blueprint is made: its resources are not wanted that early, and making it costs the start.
    [Test]
    public void TheSplashWindow_IsNamedToTheAssemblyWithTheBlueprint()
    {
        var project = AumlCodegenHarness.Project(Files(
            ("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} StartupWindow=\"MainWindow\" SplashWindow=\"Splash\"/>"),
            ("Splash.auml", $"<SplashWindow {Namespaces}><Grid/></SplashWindow>")), sources: [Application]);
        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));

        var assembly = project.Load();
        var blueprint = (IApplicationBlueprint)Activator.CreateInstance(assembly.GetType("Test.App.AppBlueprint"));
        Assert.Multiple(() =>
        {
            Assert.That(assembly.GetCustomAttribute<ApplicationBlueprintAttribute>()?.SplashWindow,
                Is.EqualTo(assembly.GetType("Test.App.Splash")));
            Assert.That(((ApplicationBlueprint)blueprint).SplashWindow, Is.EqualTo(assembly.GetType("Test.App.Splash")),
                "and the blueprint holds it too");
            Assert.That(assembly.GetCustomAttribute<ApplicationBlueprintAttribute>()?.StartupWindow,
                Is.EqualTo(assembly.GetType("Test.App.MainWindow")), "with the startup window, which it appears over");
        });
    }

    // Read before the blueprint is made, for the splash window.
    [TestCase(" StartupTheme=\"Graphite\"", typeof(Adamantium.UI.Themes.GraphiteTheme.Graphite))]
    [TestCase("", null)]
    public void TheStartupTheme_IsNamedToTheAssemblyWithTheBlueprint(string attribute, Type theme)
    {
        var project = AumlCodegenHarness.Project(Files(
            ("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} StartupWindow=\"MainWindow\"{attribute}/>")),
            sources: [Application]);
        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));

        Assert.That(project.Load().GetCustomAttribute<ApplicationBlueprintAttribute>()?.StartupTheme, Is.EqualTo(theme));
    }

    [Test]
    public void ABlueprintWithNoSplashWindow_NamesNone() =>
        Assert.That(AumlCodegenHarness.Project(Files(("AppBlueprint.auml", Blueprint)), sources: [Application]).Load()
            .GetCustomAttribute<ApplicationBlueprintAttribute>()?.SplashWindow, Is.Null);

    // Read before anything is made: a copy past the limit ends at once.
    [Test]
    public void TheLimitOnCopies_IsNamedToTheAssemblyWithTheBlueprint()
    {
        var project = AumlCodegenHarness.Project(Files(
            ("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} StartupWindow=\"MainWindow\" MaxInstances=\"1\"/>")),
            sources: [Application]);
        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));

        var assembly = project.Load();
        var blueprint = (ApplicationBlueprint)Activator.CreateInstance(assembly.GetType("Test.App.AppBlueprint"));
        Assert.Multiple(() =>
        {
            Assert.That(assembly.GetCustomAttribute<ApplicationBlueprintAttribute>()?.MaxInstances, Is.EqualTo(1));
            Assert.That(blueprint.MaxInstances, Is.EqualTo(1), "and the blueprint holds it too");
        });
    }

    [Test]
    public void ABlueprintWithNoLimitOnCopies_StatesNone() =>
        Assert.That(AumlCodegenHarness.Project(Files(("AppBlueprint.auml", Blueprint)), sources: [Application]).Load()
            .GetCustomAttribute<ApplicationBlueprintAttribute>()?.MaxInstances, Is.Zero);

    // Read before the graphics device is made, which is before the blueprint.
    [Test]
    public void TheGraphicsDebugLayer_IsNamedToTheAssemblyWithTheBlueprint()
    {
        var project = AumlCodegenHarness.Project(Files(
            ("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} StartupWindow=\"MainWindow\" EnableGraphicsDebug=\"True\"/>")),
            sources: [Application]);
        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));

        var assembly = project.Load();
        var blueprint = (ApplicationBlueprint)Activator.CreateInstance(assembly.GetType("Test.App.AppBlueprint"));
        Assert.Multiple(() =>
        {
            Assert.That(assembly.GetCustomAttribute<ApplicationBlueprintAttribute>()?.EnableGraphicsDebug, Is.True);
            Assert.That(blueprint.EnableGraphicsDebug, Is.True, "and the blueprint holds it too");
        });
    }

    [Test]
    public void ABlueprintThatAsksNoGraphicsDebugLayer_NamesNone() =>
        Assert.That(AumlCodegenHarness.Project(Files(("AppBlueprint.auml", Blueprint)), sources: [Application]).Load()
            .GetCustomAttribute<ApplicationBlueprintAttribute>()?.EnableGraphicsDebug, Is.False);

    [Test]
    public void ASplashWindowThatIsNoSplashWindow_FailsTheBuild() =>
        Assert.That(Errors(Files(("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} SplashWindow=\"MainWindow\"/>")), [Application]),
            Has.Some.Contains("MainWindow is not a SplashWindow: ApplicationBlueprint.SplashWindow"));

    [Test]
    public void TheBlueprint_HoldsWhatItsMarkupSays()
    {
        var assembly = AumlCodegenHarness.Project(Files(("AppBlueprint.auml", Blueprint)), sources: [Application]).Load();

        var blueprint = (IApplicationBlueprint)Activator.CreateInstance(assembly.GetType("Test.App.AppBlueprint"));

        Assert.Multiple(() =>
        {
            Assert.That(blueprint.StartupWindow, Is.EqualTo(assembly.GetType("Test.App.MainWindow")));
            Assert.That(blueprint.StartupTheme, Is.EqualTo(typeof(Adamantium.UI.Themes.GraphiteTheme.Graphite)));
            Assert.That(blueprint.StartupThemeVariant, Is.EqualTo(ThemeVariant.Light));
            Assert.That(blueprint.StartupLanguage, Is.EqualTo("en"));
            Assert.That(blueprint.ShutDownMode, Is.EqualTo(ShutDownMode.OnLastWindowClosed));
            Assert.That(blueprint.DefaultScreen, Is.EqualTo("DISPLAY2"));
            Assert.That(blueprint.Resources.Includes.Single().Source, Is.EqualTo(assembly.GetType("Test.App.Icons")));
            Assert.That(blueprint.StyleIncludes.Single().Source, Is.EqualTo(assembly.GetType("Test.App.Buttons")));
            Assert.That(((ApplicationBlueprint)blueprint).PresentPolicy, Is.EqualTo(PresentPolicy.VSync));
            Assert.That(assembly.GetCustomAttribute<ApplicationBlueprintAttribute>()?.PresentPolicy, Is.EqualTo(PresentPolicy.VSync),
                "named to the assembly too: the splash window presents before the blueprint is made");
            Assert.That(blueprint.TrayIcons.Single().ToolTip, Is.EqualTo("Keyboard"));
        });
    }

    [Test]
    public void ATrayIconsMenu_IsTheIconsOwn()
    {
        var blueprintWithMenu = $"<ApplicationBlueprint {Namespaces}><ApplicationBlueprint.TrayIcons>" +
                                "<TrayIcon ToolTip=\"Keyboard\"><TrayIcon.ContextMenu><ContextMenu>" +
                                "<MenuItem Header=\"Show\"/><MenuItem Header=\"Exit\"/>" +
                                "</ContextMenu></TrayIcon.ContextMenu></TrayIcon>" +
                                "</ApplicationBlueprint.TrayIcons></ApplicationBlueprint>";
        var project = AumlCodegenHarness.Project(Files(("AppBlueprint.auml", blueprintWithMenu)), sources: [Application]);
        Assert.That(project.Errors, Is.Empty, string.Join(" | ", project.Errors.Select(e => e.GetMessage())));

        var blueprint = (IApplicationBlueprint)Activator.CreateInstance(project.Load().GetType("Test.App.AppBlueprint"));

        var menu = blueprint.TrayIcons.Single().ContextMenu;
        Assert.That(menu, Is.Not.Null);
        Assert.That(menu.Items.Cast<Adamantium.UI.Controls.Primitives.MenuItem>().Select(item => item.Header),
            Is.EqualTo(new[] { "Show", "Exit" }));
    }

    [Test]
    public void ABlueprintThatSaysNothing_SetsNothing()
    {
        var assembly = AumlCodegenHarness.Project(Files(("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces}/>")),
            sources: [Application]).Load();

        var blueprint = (IApplicationBlueprint)Activator.CreateInstance(assembly.GetType("Test.App.AppBlueprint"));

        Assert.Multiple(() =>
        {
            Assert.That(blueprint.ShutDownMode, Is.Null, "an unset value must not reach the application as if the markup had said it");
            Assert.That(blueprint.StartupWindow, Is.Null);
            Assert.That(blueprint.StartupTheme, Is.Null);
            Assert.That(blueprint.StartupThemeVariant, Is.Null);
            Assert.That(blueprint.StartupLanguage, Is.Null);
            Assert.That(blueprint.DefaultScreen, Is.Null);
            Assert.That(assembly.GetCustomAttribute<ApplicationBlueprintAttribute>()?.PresentPolicy, Is.EqualTo(PresentPolicy.Inherit));
            Assert.That(blueprint.TrayIcons, Is.Empty);
        });
    }

    [Test]
    public void ASecondBlueprint_FailsTheBuild_WhateverItsName() =>
        Assert.That(Errors(Files(("AppBlueprint.auml", Blueprint), ("Other/Startup.auml", Blueprint)), [Application]),
            Has.Some.Contains("An application has one blueprint, and this project holds 2: ").And.Some.Contains("Other/Startup.auml"));

    [Test]
    public void AProjectWithNoApplicationClass_FailsTheBuild() =>
        Assert.That(Errors(Files(("AppBlueprint.auml", Blueprint)), []),
            Has.Some.Contains("the project declares none: add a class deriving from MultiverseApplication"));

    [Test]
    public void AProjectWithTwoApplicationClasses_FailsTheBuild() =>
        Assert.That(Errors(Files(("AppBlueprint.auml", Blueprint)),
                [Application, "namespace Test.App; public class Other : Adamantium.UI.Universes.MultiverseApplication { }"]),
            Has.Some.Contains("starts one application, and the project declares 2"));

    [Test]
    public void AnEntryPointWrittenByHand_FailsTheBuild() =>
        Assert.That(Errors(Files(("AppBlueprint.auml", Blueprint)),
                [Application, "namespace Test.App; public static class Program { public static void Main() { } }"]),
            Has.Some.Contains("remove Test.App.Program.Main"));

    [Test]
    public void AStartupWindowThatIsNoWindow_FailsTheBuild() =>
        Assert.That(Errors(Files(("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} StartupWindow=\"Icons\"/>")), [Application]),
            Has.Some.Contains("Icons is not a Window: ApplicationBlueprint.StartupWindow"));

    [Test]
    public void AStartupThemeThatIsNoTheme_FailsTheBuild() =>
        Assert.That(Errors(Files(("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} StartupTheme=\"Icons\"/>")), [Application]),
            Has.Some.Contains("Icons is not a Theme: ApplicationBlueprint.StartupTheme"));

    [Test]
    public void ABlueprintWithAMistake_StillGetsItsEntryPoint_SoOnlyTheMistakeIsReported()
    {
        var project = AumlCodegenHarness.Project(
            Files(("AppBlueprint.auml", $"<ApplicationBlueprint {Namespaces} StartupWindow=\"NoSuchWindow\"/>")), sources: [Application]);
        var messages = project.Errors.Select(e => $"{e.Id}: {e.GetMessage()}").ToList();

        Assert.That(messages, Has.Some.Contains("NoSuchWindow"), string.Join(" | ", messages));
        Assert.That(project.Source, Does.Contain("new global::Test.App.App().Run();"),
            "without the entry point the build adds \"no Main\" to the mistake actually made");
    }

    [Test]
    public void AProjectWithNoBlueprint_GetsNoEntryPoint() =>
        Assert.That(AumlCodegenHarness.Project(Files(), sources: [Application]).Source, Does.Not.Contain("ApplicationBlueprintAttribute"));

    private static List<string> Errors(Dictionary<string, string> files, string[] sources) =>
        AumlCodegenHarness.Project(files, sources: sources).GeneratorDiagnostics
            .Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .Select(d => d.GetMessage())
            .ToList();
}
