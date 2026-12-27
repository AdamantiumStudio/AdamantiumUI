using System.Linq;
using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// A resource named on a component's property used to go through the property system by name - and a plain CLR property,
/// or an attached one named without its owner, is not found there, so the value was dropped without a word. A one-shot
/// {ResourceReference} on a plain property is now resolved and assigned at once; an attached property is named with its
/// owner; a LIVE resource on a plain property has nothing to keep live, and the build says so. A setter's value is not
/// such a property: it keeps the live resource for the style to apply, in a style written in a view as in a style set.
/// </summary>
[TestFixture]
public class ResourceOnPlainPropertyTests
{
    private const string LiveInAStyleOfAView =
        AumlCodegenHarness.WindowHeader + "><ListBox><ListBox.ItemContainerStyle><Style Selector=\"ListBoxItem\">" +
        "<Setter Property=\"Foreground\" Value=\"{ObservableResource Ink}\"/>" +
        "<PropertyTrigger Property=\"IsSelected\" Value=\"true\">" +
        "<Setter Property=\"BorderBrush\" Value=\"{ThemeResource AccentFillColorDefault}\"/>" +
        "</PropertyTrigger></Style></ListBox.ItemContainerStyle></ListBox></Window>";

    private const string OneShotOnPlainProperty =
        AumlCodegenHarness.WindowHeader + "><ContextMenu HorizontalOffset=\"{ResourceReference Gap}\"/></Window>";

    private const string OnAttachedProperty =
        AumlCodegenHarness.WindowHeader + "><Grid><Border Grid.Row=\"{ResourceReference Row}\"/></Grid></Window>";

    private const string LiveOnPlainProperty =
        AumlCodegenHarness.WindowHeader + "><ContextMenu HorizontalOffset=\"{ThemeResource Gap}\"/></Window>";

    [Test]
    public void AOneShotResource_OnAPlainProperty_IsAssignedAtOnce()
    {
        var code = AumlCodegenHarness.Generate(OneShotOnPlainProperty, out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.Multiple(() =>
        {
            Assert.That(code, Does.Contain("ResolveOnPlainObject("));
            Assert.That(code, Does.Contain("\"HorizontalOffset\", \"Gap\")"));
            Assert.That(code, Does.Not.Contain("SetDeferred"), "nothing to defer into");
        });
    }

    [Test]
    public void AResource_OnAnAttachedProperty_NamesItsOwner()
    {
        var code = AumlCodegenHarness.Generate(OnAttachedProperty, out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.That(code, Does.Contain("SetDeferred(").And.Contain("\"Grid.Row\""));
    }

    [Test]
    public void ALiveResource_OnAPlainProperty_FailsTheBuild()
    {
        AumlCodegenHarness.Generate(LiveOnPlainProperty, out var errors);

        Assert.That(errors.Select(e => e.GetMessage()), Has.Some.Contains("ContextMenu.HorizontalOffset"));
    }

    [TestCase("<ContextMenu HorizontalOffset=\"{Binding Gap}\"/>")]
    [TestCase("<ContextMenu><ContextMenu.HorizontalOffset><Binding Path=\"Gap\"/></ContextMenu.HorizontalOffset></ContextMenu>")]
    public void ABinding_OnAPlainProperty_FailsTheBuild(string menu)
    {
        AumlCodegenHarness.Generate(AumlCodegenHarness.WindowHeader + $">{menu}</Window>", out var errors);

        Assert.That(errors.Select(e => e.GetMessage()),
            Has.Some.Contains("ContextMenu.HorizontalOffset").And.Some.Contains("AdamantiumProperty"));
    }

    [Test]
    public void ALiveResource_InAStyleWrittenInAView_IsTheSettersValue()
    {
        var code = AumlCodegenHarness.Generate(LiveInAStyleOfAView, out var errors);

        Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
        Assert.Multiple(() =>
        {
            Assert.That(code, Does.Contain("ThemeResource(\"AccentFillColorDefault\")"));
            Assert.That(code, Does.Contain("ObservableResource(\"Ink\")"));
            Assert.That(code, Does.Not.Contain(".Apply("), "the setter keeps the resource; the style applies it");
        });
    }

    [TestCase(OneShotOnPlainProperty)]
    [TestCase(OnAttachedProperty)]
    [TestCase(LiveInAStyleOfAView)]
    public void AndTheGeneratedCodeCompiles(string auml)
    {
        var errors = AumlCodegenHarness.Compile(auml);

        Assert.That(errors, Is.Empty,
            "generated code did not compile: " + string.Join(" | ", errors.Select(d => d.ToString())));
    }

    // A window built before the application's loop runs - on a thread no loop works on - has no instance to answer a plain
    // object's resource from yet: it is answered once the element it is written under joins its tree. The editor's
    // quick-access bar lost its templates so.
    [Test]
    public async Task AResourceOnAPlainObject_BuiltWhereNoLoopRuns_IsAnsweredOnceItsElementJoins()
    {
        HeadlessApplication.Start<Adamantium.UI.Themes.FluentTheme.Fluent>();
        var template = new DataTemplate();
        var owner = new StackPanel();
        var dictionary = new ResourceDictionary();
        dictionary.Add("PlainObjectTemplate", template);
        UIAppContext.Current.ResourceManager.AddSource(owner, dictionary, ResourceScope.Global);
        try
        {
            var loaded = await Task.Run(() => AumlLoader.Load(
                "<RibbonQuickAccess xmlns=\"http://adamantium/ui\"><RibbonQuickAccess.ItemTemplateSelector>" +
                "<RibbonQuickAccessTemplateSelector Default=\"{ResourceReference PlainObjectTemplate}\"/>" +
                "</RibbonQuickAccess.ItemTemplateSelector></RibbonQuickAccess>"));
            var bar = (RibbonQuickAccess)loaded.Root;
            Assert.That(bar, Is.Not.Null, string.Join(" | ", loaded.Diagnostics));
            var selector = (RibbonQuickAccessTemplateSelector)bar.ItemTemplateSelector;
            var before = selector.Default;

            await Shown(bar);

            Assert.Multiple(() =>
            {
                Assert.That(before, Is.Null, "no instance to answer from while it was built");
                Assert.That(selector.Default, Is.SameAs(template), "answered in its window's instance");
            });
        }
        finally
        {
            UIAppContext.Current.ResourceManager.RemoveSources(owner);
        }
    }

    // Built on the loop, before its view joins the instance: the resources the view declares are given as it joins, and
    // the plain object is answered from them then, not looked for at once where they are not yet.
    [Test]
    public async Task AResourceOnAPlainObject_DeclaredByItsView_IsAnsweredFromTheView()
    {
        HeadlessApplication.Start<Adamantium.UI.Themes.FluentTheme.Fluent>();
        var before = System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(
            UIAppContext.Current.UIContext.SynchronizationContext);
        AumlLoadResult loaded;
        try
        {
            loaded = AumlLoader.Load(
                "<View x:Namespace=\"Test.App\" xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\">" +
                "<ResourceContext.Resources><DataTemplate x:Key=\"ViewsTemplate\"><Border/></DataTemplate></ResourceContext.Resources>" +
                "<RibbonQuickAccess><RibbonQuickAccess.ItemTemplateSelector>" +
                "<RibbonQuickAccessTemplateSelector Default=\"{ResourceReference ViewsTemplate}\"/>" +
                "</RibbonQuickAccess.ItemTemplateSelector></RibbonQuickAccess></View>");
        }
        finally
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(before);
        }

        var view = (UIComponent)loaded.Root;
        Assert.That(view, Is.Not.Null, string.Join(" | ", loaded.Diagnostics));
        var bar = (RibbonQuickAccess)((ContentControl)view).Content;
        await Shown(view);

        Assert.That(((RibbonQuickAccessTemplateSelector)bar.ItemTemplateSelector).Default,
            Is.SameAs(ResourceContext.GetResources(view)["ViewsTemplate"]));
    }

    // The window itself the element above the object - a selector among the window's own resources -: a root is never
    // attached to a tree, but it joins its instance as it is shown, and is answered then.
    [Test]
    public async Task AResourceOnAPlainObject_UnderTheWindowItself_IsAnsweredAsTheWindowIsShown()
    {
        HeadlessApplication.Start<Adamantium.UI.Themes.FluentTheme.Fluent>();
        var loaded = await Task.Run(() => AumlLoader.Load(
            "<Window xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\" Width=\"300\" Height=\"200\"" +
            " ClientWidth=\"300\" ClientHeight=\"200\"><ResourceContext.Resources>" +
            "<DataTemplate x:Key=\"WindowsTemplate\"><Border/></DataTemplate>" +
            "<RibbonQuickAccessTemplateSelector x:Key=\"WindowsSelector\" Default=\"{ResourceReference WindowsTemplate}\"/>" +
            "</ResourceContext.Resources></Window>"));
        var window = (Window)loaded.Root;
        Assert.That(window, Is.Not.Null, string.Join(" | ", loaded.Diagnostics));
        var resources = ResourceContext.GetResources(window);
        var selector = (RibbonQuickAccessTemplateSelector)resources["WindowsSelector"];

        await using (var session = AutomationSession.InProcess(window))
        {
            await session.WaitForIdleAsync();
        }

        window.Close();
        Assert.That(selector.Default, Is.SameAs(resources["WindowsTemplate"]));
    }

    // Shown in a window of the application, and closed once the test is done with it.
    private static async Task Shown(UIComponent content)
    {
        var window = new Window { Width = 400, Height = 200, ClientWidth = 400, ClientHeight = 200, Content = content };
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        window.Close();
    }
}
