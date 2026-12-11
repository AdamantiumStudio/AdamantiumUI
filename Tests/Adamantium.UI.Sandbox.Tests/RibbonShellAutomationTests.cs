using System.Linq;
using System.Threading.Tasks;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Sandbox.ModuleLoading;
using Adamantium.UI.Sandbox.Resources;
using Adamantium.UI.Sandbox.ViewModels;
using Adamantium.UI.Sandbox.Views;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>
/// The sandbox's ribbon shell driven headless, the way an agent drives the running sandbox: a command found by its id,
/// pressed by what the button can do or clicked by input simulated inside the framework, and the status line read back.
/// </summary>
[TestFixture]
public class RibbonShellAutomationTests
{
    [SetUp]
    public void Fresh()
    {
        var app = HeadlessApplication.Start<Fluent>();
        app.ThemeManager.AddStyleSet<RibbonShellStyleSet>();
        app.ResourceManager.AddSource(new ModuleResources(), typeof(ModuleIcons), ResourceScope.Global);
        app.ResourceManager.AddSource(new ModuleResources(), typeof(RibbonShellIcons), ResourceScope.Global);
        app.ResourceManager.AddSource(new ModuleResources(), typeof(CaptionIcons), ResourceScope.Global);
    }

    private static async Task<AutomationSession> RibbonShell(double width = 1280, bool backstage = true)
    {
        var shell = new RibbonShellView { DataContext = new RibbonShellViewModel { IsBackstage = backstage } };
        var window = new Window { Width = width, Height = 720, ClientWidth = width, ClientHeight = 720, Content = shell };
        var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        return session;
    }

    [Test]
    public async Task Cut_ByItsId_SaysSoInTheStatusLine()
    {
        await using var session = await RibbonShell();
        var status = session.Find(By.Id("StatusLine"));
        var before = await status.NameAsync();

        await session.Find(By.Id("Cut")).InvokeAsync();
        var after = await status.NameAsync();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo("Ready."));
            Assert.That(after, Is.EqualTo("Cut the selection."));
        });
    }

    [Test]
    public async Task Cut_ClickedThroughTheFrameworksInput_SaysSoToo()
    {
        await using var session = await RibbonShell();

        await session.Find(By.Id("Cut")).ClickAsync();

        Assert.That(await session.Find(By.Id("StatusLine")).NameAsync(), Is.EqualTo("Cut the selection."));
    }

    [Test]
    public async Task TheRibbon_IsTabsToChooseFrom_AndATabIsSelectedByName()
    {
        await using var session = await RibbonShell();
        var band = session.Find(By.Id("Band"));

        var home = await band.Find(By.Type(AutomationControlType.TabItem)).GetAsync();
        await band.Find(By.Name("Modeling")).SelectAsync();
        var page = await band.Find(By.Type(AutomationControlType.Pane)).GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(home.Name, Is.EqualTo("Home"));
            Assert.That(home.AccessKey, Is.EqualTo("H"), "a tab's key tip is its access key");
            Assert.That(page.Name, Is.EqualTo("Modeling"), "the open tab's groups follow the selection");
        });
    }

    [Test]
    public async Task AGroupTheBandCollapsed_OpensItsCommands_AndOneIsPressed()
    {
        await using var session = await RibbonShell(width: 900);
        var groups = await session.FindAllAsync(By.Type(AutomationControlType.Group));
        var collapsed = groups.FirstOrDefault(group => group.ExpandCollapseState == "Collapsed");
        Assume.That(collapsed, Is.Not.Null, "at this width the band has to collapse a group, or this proves nothing");

        var group = session.Find(By.Id("Band")).Find(By.Name(collapsed.Name));
        var before = await group.Find(By.Type(AutomationControlType.Button)).GetAsync();
        await group.ExpandAsync();
        var after = await group.Find(By.Type(AutomationControlType.Button)).GetAsync();
        await group.CollapseAsync();

        Assert.Multiple(() =>
        {
            Assert.That(before.IsOffscreen, Is.True, "a collapsed group's commands are put away");
            Assert.That(after.IsOffscreen, Is.False, "opened, they are in its flyout");
        });
    }

    [Test]
    public async Task TheGallery_IsAListPickedFromByName()
    {
        await using var session = await RibbonShell();
        var gallery = session.Find(By.Id("Band")).Find(By.Type(AutomationControlType.List));

        await gallery.Find(By.Name("Gold")).SelectAsync();
        var gold = await gallery.Find(By.Name("Gold")).GetAsync();
        var list = await gallery.GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(gold.IsSelected, Is.True);
            Assert.That(list.Name, Is.EqualTo("Materials"), "an unnamed gallery is called by its group");
        });
    }

    [Test]
    public async Task TheTransformTools_AreOneChoice_AndTheViewModelFollows()
    {
        await using var session = await RibbonShell();
        var band = session.Find(By.Id("Band"));
        await band.Find(By.Name("Modeling")).SelectAsync();

        await band.Find(By.Id("RotateGizmo")).SelectAsync();
        var select = await band.Find(By.Id("SelectGizmo")).GetAsync();
        var rotate = await band.Find(By.Id("RotateGizmo")).GetAsync();
        var status = await session.Find(By.Id("StatusLine")).NameAsync();

        Assert.Multiple(() =>
        {
            Assert.That(rotate.ControlType, Is.EqualTo(nameof(AutomationControlType.RadioButton)));
            Assert.That(rotate.IsSelected, Is.True);
            Assert.That(select.IsSelected, Is.False, "the tool picked before stayed picked");
            Assert.That(status, Is.EqualTo("Drag to rotate the selection."), "the view model did not hear of the choice");
        });
    }

    [Test]
    public async Task File_OpensItsMenu_AndARowWithAPageShowsIt()
    {
        await using var session = await RibbonShell();
        var file = session.Find(By.Id("Band")).Find(By.Name("File"));

        await file.ExpandAsync();
        await file.Find(By.Name("Customize")).SelectAsync();
        var choices = await session.Find(By.Id("CommandChoices")).GetAsync();
        await file.CollapseAsync();

        Assert.That(choices.Name, Is.EqualTo("Choose commands from"), "named by the label beside it");
    }

    /// <summary>A second pass over the File menu: a page shown, left for others and shown again still works. Its pane
    /// let it go when the next one came, and a page let go of for good came back empty - its button there by name, and
    /// nothing behind it.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task File_APageVisitedAgain_StillWorks(bool backstage)
    {
        await using var session = await RibbonShell(backstage: backstage);
        var file = session.Find(By.Id("Band")).Find(By.Name("File"));

        await file.ExpandAsync();
        foreach (var row in new[] { "New", "Open", "Import", "New" })
        {
            await file.Find(By.Name(row)).InvokeAsync();
            await session.WaitForIdleAsync();
        }

        await session.Find(By.Name("Empty scene")).InvokeAsync();
        var status = await session.Find(By.Id("StatusLine")).NameAsync();

        Assert.That(status, Is.EqualTo("New scene."), "the page came back dead: its command did not run");
    }

    /// <summary>The menu changes its shape - backstage to a dropped panel - while New is on show: the old shape's template
    /// is torn down with what it showed, and the page and the footer are the menu's, only lent to it. They came back
    /// empty, and the footer's Exit was gone.</summary>
    [Test]
    public async Task File_AfterItsShapeChanged_StillShowsItsPagesAndFooter()
    {
        await using var session = await RibbonShell();
        var file = session.Find(By.Id("Band")).Find(By.Name("File"));

        await file.ExpandAsync();
        foreach (var row in new[] { "Open", "Import", "New" })
        {
            await file.Find(By.Name(row)).InvokeAsync();
            await session.WaitForIdleAsync();
        }

        await file.CollapseAsync();
        await session.Find(By.Name("Backstage")).ToggleAsync();
        await session.WaitForIdleAsync();

        await file.ExpandAsync();
        await file.Find(By.Name("New")).InvokeAsync();
        await session.WaitForIdleAsync();
        await session.Find(By.Name("Empty scene")).InvokeAsync();
        var afterPage = await session.Find(By.Id("StatusLine")).NameAsync();
        await file.Find(By.Name("Exit")).InvokeAsync();
        var afterFooter = await session.Find(By.Id("StatusLine")).NameAsync();

        Assert.Multiple(() =>
        {
            Assert.That(afterPage, Is.EqualTo("New scene."), "the page came back dead: its command did not run");
            Assert.That(afterFooter, Is.EqualTo("Exit requested."), "the footer came back dead");
        });
    }

    /// <summary>The File menu takes the keyboard in with it either way, and shows where it is only if the keyboard was in
    /// use when it opened - a click lit the first row as if it had been reached by Tab.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task File_TakesTheKeyboardIn_WithTheRingOnlyFromTheKeyboard(bool keyboardInUse)
    {
        await using var session = await RibbonShell(backstage: false);
        var file = session.Find(By.Id("Band")).Find(By.Name("File"));
        TreeLoop.Context.Focus.Reset();
        if (keyboardInUse) TreeLoop.Context.Focus.Reveal();

        await file.ExpandAsync();
        await session.WaitForIdleAsync();
        var focused = TreeLoop.Context.Focus.Focused;
        var ring = TreeLoop.Context.Focus.IsFocusVisible;
        await file.CollapseAsync();

        Assert.Multiple(() =>
        {
            Assert.That(focused, Is.InstanceOf<RibbonApplicationMenuItem>(), "the keyboard went in with the menu");
            Assert.That(ring, Is.EqualTo(keyboardInUse));
        });
    }

    [Test]
    public async Task ADropDownCommand_HoldsItsMenuWhileOpen()
    {
        await using var session = await RibbonShell();
        var modules = session.Find(By.Id("Band")).Find(By.Name("Modules"));

        await modules.ExpandAsync();
        var menu = await modules.Find(By.Type(AutomationControlType.Menu)).GetAsync();
        await modules.CollapseAsync();
        var closed = await modules.GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(menu.IsOffscreen, Is.False);
            Assert.That(closed.ExpandCollapseState, Is.EqualTo("Collapsed"));
        });
    }
}
