using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.MarkupExtensions;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Resources.Triggers;
using Adamantium.UI.Core.TypeParsers;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A STYLE WITHOUT A KEY AMONG AN ELEMENT'S RESOURCES styles the elements of its logical subtree its selector
/// matches. The nearest scope wins whole - specificity decides only within one scope; the theme's styles stand below
/// every scope, an element's own above them all. The application's resources are the outermost scope, but for the parts
/// of templates that do not let them (CanOverride); a theme's are the theme's; resources for every element written into a view are refused.</summary>
[TestFixture]
public class ScopedStyleTests
{
    private const string Namespaces =
        "xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\"";

    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void Use()
    {
        _app.ResourceManager = new ResourceManager();
        _app.Windows = [];
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        UseTheme(new Adamantium.UI.Themes.FluentTheme.Fluent());
    }

    private void UseTheme(Theme theme)
    {
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static ResourceDictionary GetOrCreateResources(Theme theme)
    {
        if (ResourceContext.GetResources(theme) is { } resources)
        {
            return resources;
        }

        resources = new ResourceDictionary();
        ResourceContext.SetResources(theme, resources);
        return resources;
    }

    private Style CreateStyleBasedOnAThemeLook()
    {
        ((Theme)_app.ThemeManager.CurrentTheme).MergedStyles.Add(TestStyles.Create(typeof(PlateLook), "Height", 17.0));
        var style = TestStyles.Create(typeof(Border), "Width", 42.0, className: "Plate");
        style.BasedOn = new StyleSelector { Types = { typeof(PlateLook) } };
        return style;
    }

    private static Window Show(IUIComponent content)
    {
        var window = new Window { Width = 400, Height = 300, Content = content };
        TreeLoop.Of(window);
        window.ApplyCurrentTheme();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 4; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }
    }

    private static ResourceDictionary CreateDictionary(params Style[] styles)
    {
        var resources = new ResourceDictionary();
        resources.Styles.AddRange(styles);
        return resources;
    }

    private static StackPanel CreateScope(params Style[] styles)
    {
        var panel = new StackPanel();
        ResourceContext.SetResources(panel, CreateDictionary(styles));
        return panel;
    }

    [Test]
    public void AStyleWithoutAKey_InAViewsResources_IsTakenAsAScopeStyle()
    {
        var result = AumlLoader.Load(
            $"<View x:Namespace=\"Test.App\" {Namespaces}><ResourceContext.Resources>" +
            "<Style Selector=\"TextBlock\"><Setter Property=\"Width\" Value=\"42\"/></Style>" +
            "<SolidColorBrush x:Key=\"Accent\" Color=\"Red\"/>" +
            "</ResourceContext.Resources></View>");

        var resources = ResourceContext.GetResources((AdamantiumComponent)result.Root);
        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty, "a style needs no key");
            Assert.That(resources.Styles, Has.Count.EqualTo(1));
            Assert.That(resources.ContainsKey("Accent"), "the keyed entries stay entries");
        });
    }

    [Test]
    public void AStyleWithoutAKey_InADictionaryFile_IsTakenAsAScopeStyle()
    {
        var result = AumlLoader.Load(
            $"<ResourceDictionary {Namespaces}>" +
            "<Style Selector=\"TextBlock\"><Setter Property=\"Width\" Value=\"42\"/></Style>" +
            "</ResourceDictionary>");

        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty, "a style needs no key");
            Assert.That(((ResourceDictionary)result.Root).Styles, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void AScopeStyle_StylesTheElementsOfTheSubtree_AndNothingOutside()
    {
        var inside = new TextBlock { Text = "in" };
        var deeper = new TextBlock { Text = "deeper" };
        var scope = CreateScope(TestStyles.Create(typeof(TextBlock), "Width", 42.0));
        scope.Children.Add(inside);
        scope.Children.Add(new Border { Child = deeper });
        var outside = new TextBlock { Text = "out" };
        Show(new StackPanel { Children = { scope, outside } });

        Assert.Multiple(() =>
        {
            Assert.That(inside.Width, Is.EqualTo(42));
            Assert.That(deeper.Width, Is.EqualTo(42), "the whole logical subtree, not only the children");
            Assert.That(outside.Width, Is.NaN);
        });
    }

    [Test]
    public void TheScopeItself_IsNotStyledByItsOwnStyles()
    {
        var inner = new StackPanel();
        var scope = CreateScope(TestStyles.Create(typeof(StackPanel), "Width", 42.0));
        scope.Children.Add(inner);
        Show(scope);

        Assert.Multiple(() =>
        {
            Assert.That(scope.Width, Is.NaN);
            Assert.That(inner.Width, Is.EqualTo(42));
        });
    }

    [Test]
    public void AScopeStyle_DoesNotReachIntoATemplate()
    {
        var button = new Button { Content = "Save" };
        var logical = new Border();
        var scope = CreateScope(TestStyles.Create(typeof(Border), "Width", 42.0));
        scope.Children.Add(button);
        scope.Children.Add(logical);
        Show(scope);

        var parts = button.GetVisualDescendants().OfType<Border>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(parts, Is.Not.Empty, "the theme's button is drawn by a border");
            Assert.That(parts.Select(p => p.Width), Has.None.EqualTo(42),
                "a template's parts are its control's, not the view's");
            Assert.That(logical.Width, Is.EqualTo(42));
        });
    }

    [Test]
    public void AControlsLabel_AndAListsRows_AreStyledByTheScopeOverThem()
    {
        var button = new Button { Content = "Save" };
        string[] items = ["One", "Two"];
        var list = new ListBox { ItemsSource = items };
        var scope = CreateScope(TestStyles.Create(typeof(TextBlock), "Tag", "scoped"));
        scope.Children.Add(button);
        scope.Children.Add(list);
        Show(scope);

        var label = button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == "Save");
        var rows = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text is "One" or "Two").ToList();
        Assert.Multiple(() =>
        {
            Assert.That(label, Is.Not.Null);
            Assert.That(label.Tag, Is.EqualTo("scoped"), "a label made from the button's content is the button's");
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows.Select(r => r.Tag), Is.All.EqualTo("scoped"), "a row made from an item is the list's");
        });
    }

    [Test]
    public void TheNearestScope_Wins_HoweverSpecificTheOuterSelectorIs()
    {
        var text = new TextBlock { Text = "x", Classes = Classes.Parse("Accent") };
        var inner = CreateScope(TestStyles.Create(typeof(TextBlock), "Width", 20.0));
        inner.Children.Add(text);
        var outer = CreateScope(TestStyles.Create(typeof(TextBlock), "Width", 10.0, className: "Accent"));
        outer.Children.Add(inner);
        Show(outer);

        Assert.That(text.Width, Is.EqualTo(20));
    }

    [Test]
    public void WithinOneScope_TheMoreSpecificSelectorWins_WhicheverIsWrittenFirst()
    {
        var text = new TextBlock { Text = "x", Classes = Classes.Parse("Accent") };
        var scope = CreateScope(
            TestStyles.Create(typeof(TextBlock), "Width", 20.0, className: "Accent"),
            TestStyles.Create(typeof(TextBlock), "Width", 10.0));
        scope.Children.Add(text);
        Show(scope);

        Assert.That(text.Width, Is.EqualTo(20));
    }

    [Test]
    public void AnElementsOwnStyle_WinsOverTheScopes()
    {
        var text = new TextBlock { Text = "x" };
        text.Styles.Add(TestStyles.Create(typeof(TextBlock), "Width", 30.0));
        var scope = CreateScope(TestStyles.Create(typeof(TextBlock), "Width", 20.0, className: "Accent"));
        text.Classes = Classes.Parse("Accent");
        scope.Children.Add(text);
        Show(scope);

        Assert.That(text.Width, Is.EqualTo(30));
    }

    [Test]
    public void AScopeStyle_WinsOverTheThemes()
    {
        var button = new Button { Content = "Save" };
        var scope = CreateScope(TestStyles.Create(typeof(Button), "Padding", new Thickness(7)));
        scope.Children.Add(button);
        Show(scope);

        Assert.That(button.Padding, Is.EqualTo(new Thickness(7)));
    }

    [Test]
    public void ALiveResourceOfAScopeFurtherOut_StaysBelowTheNearer_WhenResourcesChange()
    {
        var gray = new Adamantium.UI.Core.Media.SolidColorBrush(Colors.Gray);
        var red = new Adamantium.UI.Core.Media.SolidColorBrush(Colors.Red);
        var keyed = new ResourceDictionary();
        keyed.Add("ScopeTestBrush", gray);
        _app.ResourceManager.AddSource(_app, keyed, ResourceScope.Global);
        var button = new Button { Content = "x", Classes = Classes.Parse("Accent") };
        var inner = CreateScope(TestStyles.Create(typeof(Button), "Foreground", red, className: "Accent"));
        inner.Children.Add(button);
        var live = new ObservableResource("ScopeTestBrush");
        var outer = CreateScope(TestStyles.Create(typeof(Button), "Foreground", live, className: "Accent"));
        outer.Children.Add(inner);
        var window = Show(outer);

        _app.ResourceManager.NotifyResourcesChanged();
        _app.ResourceManager.FlushResourceChanges();
        Settle(window);

        Assert.That(button.Foreground, Is.SameAs(red),
            "a live resource re-stating its value is one of the element's style values, ranked with the others");
    }

    [Test]
    public void ATriggerOfTheNearestScope_WinsOverOneFurtherOut()
    {
        Style CreateDisabledStyle(string width, string className = null)
        {
            var style = new Style();
            style.Selector.Types.Add(typeof(Button));
            if (className != null)
            {
                style.Selector.Classes.Add(className);
            }

            var trigger = new PropertyTrigger { Property = "IsEnabled", Value = false };
            trigger.Add(new Setter { Property = "Width", Value = width });
            style.Triggers.Add(trigger);
            return style;
        }

        var button = new Button { Content = "x", Classes = Classes.Parse("Accent") };
        var inner = CreateScope(CreateDisabledStyle("20"));
        inner.Children.Add(button);
        var outer = CreateScope(CreateDisabledStyle("10", className: "Accent"));
        outer.Children.Add(inner);
        var window = Show(outer);

        button.IsEnabled = false;
        Settle(window);

        Assert.That(button.Width, Is.EqualTo(20));
    }

    [Test]
    public void AClassGiven_TakesTheScopeStyleForIt_AndTakenAway_LetsItGo()
    {
        var text = new TextBlock { Text = "x" };
        var scope = CreateScope(TestStyles.Create(typeof(TextBlock), "Width", 20.0, className: "Accent"));
        scope.Children.Add(text);
        Show(scope);

        text.Classes = Classes.Parse("Accent");
        var given = text.Width;
        text.Classes = Classes.Parse("Plain");

        Assert.Multiple(() =>
        {
            Assert.That(given, Is.EqualTo(20));
            Assert.That(text.Width, Is.NaN);
        });
    }

    [Test]
    public void MovedOutOfTheScope_AnElementLetsItsStylesGo_AndMovedIntoAnother_TakesTheirs()
    {
        var text = new TextBlock { Text = "x" };
        var first = CreateScope(TestStyles.Create(typeof(TextBlock), "Width", 20.0));
        var second = CreateScope(TestStyles.Create(typeof(TextBlock), "Height", 30.0));
        var plain = new StackPanel();
        first.Children.Add(new Border { Child = text });
        var window = Show(new StackPanel { Children = { first, second, plain } });
        var holder = (Border)text.LogicalParent;

        first.Children.Remove(holder);
        plain.Children.Add(holder);
        Settle(window);
        var unstyled = (text.Width, text.Height);

        plain.Children.Remove(holder);
        second.Children.Add(holder);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(unstyled.Width, Is.NaN, "a subtree moved out lets its scope's styles go, its depths too");
            Assert.That(unstyled.Height, Is.NaN);
            Assert.That(text.Width, Is.NaN);
            Assert.That(text.Height, Is.EqualTo(30), "and moved under another scope takes its styles");
        });
    }

    [Test]
    public void ANewDictionary_RestylesTheSubtree_AndNoneLetsItsStylesGo()
    {
        var text = new TextBlock { Text = "x" };
        var scope = new StackPanel { Children = { text } };
        Show(scope);

        ResourceContext.SetResources(scope, CreateDictionary(TestStyles.Create(typeof(TextBlock), "Width", 20.0)));
        var first = text.Width;
        ResourceContext.SetResources(scope, CreateDictionary(TestStyles.Create(typeof(TextBlock), "Height", 30.0)));
        var second = (text.Width, text.Height);
        ResourceContext.SetResources(scope, null);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(20));
            Assert.That(second.Width, Is.NaN, "the old dictionary's styles go with it");
            Assert.That(second.Height, Is.EqualTo(30));
            Assert.That(text.Height, Is.NaN);
        });
    }

    [Test]
    public void ALinkedDictionaryFile_IsAScopeToo()
    {
        var text = new TextBlock { Text = "x" };
        var scope = new StackPanel { Children = { text } };
        var resources = new ResourceDictionary();
        resources.Includes.Add(new ResourceLink { Source = typeof(WideTexts) });
        ResourceContext.SetResources(scope, resources);
        Show(scope);

        Assert.That(text.Width, Is.EqualTo(42));
    }

    [Test]
    public void TheApplicationsStyles_AreTheOutermostScope()
    {
        _app.ResourceManager.AddSource(_app, CreateDictionary(
            TestStyles.Create(typeof(TextBlock), "Width", 10.0, className: "Accent"),
            TestStyles.Create(typeof(TextBlock), "Height", 10.0)), ResourceScope.Global);
        var anywhere = new TextBlock { Text = "x" };
        var scoped = new TextBlock { Text = "y", Classes = Classes.Parse("Accent") };
        var scope = CreateScope(TestStyles.Create(typeof(TextBlock), "Width", 20.0));
        scope.Children.Add(scoped);
        Show(new StackPanel { Children = { anywhere, scope } });

        Assert.Multiple(() =>
        {
            Assert.That(anywhere.Height, Is.EqualTo(10), "every element");
            Assert.That(scoped.Width, Is.EqualTo(20), "and any nearer scope wins over them");
        });
    }

    [Test]
    public void TheApplicationsStyles_DoNotReachIntoATemplate()
    {
        var wide = CreateDictionary(TestStyles.Create(typeof(Border), "Width", 42.0));
        _app.ResourceManager.AddSource(_app, wide, ResourceScope.Global);
        var button = new Button { Content = "Save" };
        var logical = new Border();
        Show(new StackPanel { Children = { button, logical } });

        var parts = button.GetVisualDescendants().OfType<Border>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(logical.Width, Is.EqualTo(42));
            Assert.That(parts, Is.Not.Empty);
            Assert.That(parts.Select(p => p.Width), Has.None.EqualTo(42), "a control's look is its theme's");
        });
    }

    // A template that lets them (CanOverride) has what it builds styled by the application's styles: a class one of its
    // elements is given takes the style for it. One that does not keeps what it builds its own, as before.
    [Test]
    public void TheApplicationsStyles_ReachWhatADataTemplateBuilds_OnlyWhenItCanOverride()
    {
        _app.ResourceManager.AddSource(_app, CreateDictionary(
            TestStyles.Create(typeof(TextBlock), "Height", 10.0, className: "Hint")), ResourceScope.Global);
        var allowed = new TextBlock { Text = "allowed", Classes = Classes.Parse("Hint") };
        var guarded = new TextBlock { Text = "guarded", Classes = Classes.Parse("Hint") };
        Show(new StackPanel
        {
            Children =
            {
                Shown(allowed, canOverride: true),
                Shown(guarded, canOverride: false),
            },
        });

        Assert.Multiple(() =>
        {
            Assert.That(allowed.Height, Is.EqualTo(10), "a template that can be overridden");
            Assert.That(guarded.Height, Is.Not.EqualTo(10), "one that cannot keeps what it builds its own");
        });
    }

    [Test]
    public void TheApplicationsStyles_ReachAControlTemplatesParts_WhenItCanOverride()
    {
        _app.ResourceManager.AddSource(_app, CreateDictionary(TestStyles.Create(typeof(Border), "Width", 42.0)),
            ResourceScope.Global);
        var part = new Border();
        var control = new Adamantium.UI.Core.Controls.ContentControl
        {
            Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
                new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = part }) { CanOverride = true },
        };
        Show(control);

        Assert.That(part.Width, Is.EqualTo(42));
    }

    [Test]
    public void CanOverride_WrittenOnATemplate_ReachesIt()
    {
        var result = AumlLoader.Load(
            $"<ContentControl {Namespaces}><ContentControl.ContentTemplate>" +
            "<DataTemplate CanOverride=\"True\"><TextBlock/></DataTemplate>" +
            "</ContentControl.ContentTemplate></ContentControl>");

        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(((Adamantium.UI.Core.Controls.ContentControl)result.Root).ContentTemplate.CanOverride, Is.True);
        });
    }

    [Test]
    public void CanOverride_WrittenOnATemplate_IsCompiledOntoIt()
    {
        var source = AumlCodegenHarness.Generate(AumlCodegenHarness.WindowHeader + "><ContentControl>" +
            "<ContentControl.ContentTemplate><DataTemplate CanOverride=\"True\"><TextBlock/></DataTemplate>" +
            "</ContentControl.ContentTemplate></ContentControl></Window>", out var errors);

        Assert.Multiple(() =>
        {
            Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
            Assert.That(source, Does.Contain(".CanOverride = true"));
        });
    }

    // Built by a template that would not let them, then told the template does: the global styles take it at once, its
    // templated parent unchanged.
    [Test]
    public void APartToldItsTemplateCanOverride_TakesTheApplicationsStyles_WithoutANewTemplatedParent()
    {
        _app.ResourceManager.AddSource(_app, CreateDictionary(
            TestStyles.Create(typeof(TextBlock), "Height", 10.0, className: "Hint")), ResourceScope.Global);
        var drawn = new TextBlock { Text = "drawn", Classes = Classes.Parse("Hint") };
        Show(Shown(drawn, canOverride: false));
        var before = drawn.Height;

        drawn.TemplateCanOverride = true;

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Not.EqualTo(10), "its own height first");
            Assert.That(drawn.Height, Is.EqualTo(10), "the application's style, once the template lets it");
        });
    }

    [Test]
    public void ATemplatesTextHint_ForAPropertyOnlyABindingSets_IsStillSkipped()
    {
        var source = AumlCodegenHarness.Generate(AumlCodegenHarness.WindowHeader + "><TreeView><TreeView.ItemTemplate>" +
            "<HierarchicalDataTemplate ItemsSource=\"Children\"><TextBlock/></HierarchicalDataTemplate>" +
            "</TreeView.ItemTemplate></TreeView></Window>", out var errors);

        Assert.Multiple(() =>
        {
            Assert.That(errors, Is.Empty, AumlCodegenHarness.Errors(errors));
            Assert.That(source, Does.Not.Contain(".ItemsSource = global::Adamantium.Core.TypeParsing"), "not parsed from text");
        });
    }

    private static Adamantium.UI.Core.Controls.ContentControl Shown(TextBlock drawn, bool canOverride) => new()
    {
        Content = new object(),
        ContentTemplate = new Adamantium.UI.Core.Templates.DataTemplate(() =>
            new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = drawn }) { CanOverride = canOverride },
    };

    [Test]
    public void AThemesStyles_InADictionaryFileItsResourcesLink_AreTheThemes()
    {
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        GetOrCreateResources(theme).Includes.Add(new ResourceLink { Source = typeof(ThemedTexts) });
        UseTheme(theme);
        var themed = new TextBlock { Text = "x" };
        Show(themed);

        Assert.That(themed.Tag, Is.EqualTo("linked"));
    }

    [Test]
    public void AThemesStyles_AmongItsResources_AreTheThemes()
    {
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        GetOrCreateResources(theme).Styles.Add(TestStyles.Create(typeof(TextBlock), "Tag", "themed"));
        UseTheme(theme);
        var themed = new TextBlock { Text = "x" };
        var own = new TextBlock { Text = "y" };
        own.Styles.Add(TestStyles.Create(typeof(TextBlock), "Tag", "own"));
        Show(new StackPanel { Children = { themed, own } });

        Assert.Multiple(() =>
        {
            Assert.That(themed.Tag, Is.EqualTo("themed"));
            Assert.That(own.Tag, Is.EqualTo("own"), "the theme's, below what an element is given");
        });
    }

    [TestCase(ResourceScope.Global, true)]
    [TestCase(ResourceScope.Theme, true)]
    [TestCase(ResourceScope.Global, false)]
    [TestCase(ResourceScope.Theme, false)]
    public void ResourcesForEveryElement_WrittenIntoAView_AreRefused(ResourceScope scope, bool withStyles)
    {
        var view = new StackPanel();
        ResourceContext.SetScope(view, scope);
        var resources = withStyles
            ? CreateDictionary(TestStyles.Create(typeof(TextBlock), "Width", 20.0))
            : new ResourceDictionary();
        resources.Add("Accent", new Adamantium.UI.Core.Media.SolidColorBrush(Colors.Red));

        Assert.Throws<InvalidOperationException>(() => ResourceContext.SetResources(view, resources),
            "opened again and again, a view would add them again each time and nothing would take them away");
    }

    // A link stands in the logical tree alone, inside its text.
    [Test]
    public void AScopeStyle_ReachesALinkInsideAText()
    {
        var link = new Hyperlink { Inlines = { new Run { Text = "docs" } } };
        var scope = CreateScope(TestStyles.Create(typeof(Hyperlink), "FontSize", 21.0));
        scope.Children.Add(new TextBlock { Inlines = { new Run { Text = "see " }, link } });
        Show(scope);

        Assert.That(link.FontSize, Is.EqualTo(21));
    }

    [Test]
    public void AScopeStyleBasedOnAType_TakesTheThemesStyleForIt()
    {
        var plate = new Border { Classes = Classes.Parse("Plate") };
        var scope = CreateScope(CreateStyleBasedOnAThemeLook());
        scope.Children.Add(plate);
        Show(scope);

        Assert.Multiple(() =>
        {
            Assert.That(plate.Height, Is.EqualTo(17), "the theme's style for the type it is based on");
            Assert.That(plate.Width, Is.EqualTo(42), "and its own setters over it");
        });
    }

    [Test]
    public void AStyleBasedOnAClass_TakesTheClassStyleBesideIt()
    {
        var hatch = TestStyles.Create(typeof(Border), "Height", 17.0, className: "Hatch");
        hatch.Setters.Add(new Setter("Width", 10.0));
        var outer = TestStyles.Create(typeof(Border), "Width", 42.0, className: "Outer");
        outer.BasedOn = new SelectorParser().Parse("Border.Hatch");
        var plate = new Border { Classes = Classes.Parse("Outer") };
        var scope = CreateScope(outer, hatch, TestStyles.Create(typeof(Border), "Height", 5.0));
        scope.Children.Add(plate);
        Show(scope);

        Assert.Multiple(() =>
        {
            Assert.That(plate.Height, Is.EqualTo(17), "the class it is based on, over the plain type");
            Assert.That(plate.Width, Is.EqualTo(42), "and its own setters over it");
        });
    }

    [Test]
    public void AStyleBasedOnAClass_TakesTheThemesStyleForIt_AndNoOtherClass()
    {
        var styles = ((Theme)_app.ThemeManager.CurrentTheme).MergedStyles;
        styles.Add(TestStyles.Create(typeof(PlateLook), "Height", 17.0, className: "Hatch"));
        styles.Add(TestStyles.Create(typeof(PlateLook), "Width", 5.0, className: "Other"));
        var style = TestStyles.Create(typeof(Border), "Opacity", 0.5, className: "Plate");
        style.BasedOn = new StyleSelector { Types = { typeof(PlateLook) }, Classes = { "Hatch" } };
        var plate = new Border { Classes = Classes.Parse("Plate") };
        var scope = CreateScope(style);
        scope.Children.Add(plate);
        Show(scope);

        Assert.Multiple(() =>
        {
            Assert.That(plate.Height, Is.EqualTo(17));
            Assert.That(plate.Width, Is.NaN);
        });
    }

    [Test]
    public void AStyleBasedOnAClass_FollowsTheScopeThatHasIt()
    {
        var outer = TestStyles.Create(typeof(Border), "Width", 42.0, className: "Outer");
        outer.BasedOn = new SelectorParser().Parse("Border.Hatch");
        var plate = new Border { Classes = Classes.Parse("Outer") };
        var inner = CreateScope(TestStyles.Create(typeof(Border), "Height", 17.0, className: "Hatch"));
        inner.Children.Add(plate);
        var scope = CreateScope(outer);
        scope.Children.Add(inner);
        var window = Show(scope);
        Assert.That(plate.Height, Is.EqualTo(17));

        ResourceContext.SetResources(inner, CreateDictionary(TestStyles.Create(typeof(Border), "Height", 30.0, className: "Hatch")));
        Settle(window);

        Assert.That(plate.Height, Is.EqualTo(30));
    }

    [Test]
    public void AnOwnStyleBasedOnAType_TakesTheThemesStyleForIt()
    {
        var plate = new Border { Classes = Classes.Parse("Plate") };
        plate.Styles.Add(CreateStyleBasedOnAThemeLook());
        Show(plate);

        Assert.That(plate.Height, Is.EqualTo(17));
    }
}
