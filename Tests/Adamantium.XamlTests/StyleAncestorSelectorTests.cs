using System;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.TypeParsers;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// A space in a selector is "inside": "Border Button.Link" is a Button.Link with a Border somewhere above it - not a
// Border or a Button, as it was read while the space split the selector as a comma does.
[TestFixture]
public class StyleAncestorSelectorTests
{
    [OneTimeSetUp]
    public void EnsureAppContext() => UIAppContext.Initialize(new FakeApp(new AdamantiumDependencyContainer()), null);

    private static StyleSelector Parse(string value) => new SelectorParser().Parse(value);

    [Test]
    public void TheLastPart_IsTheElement_AndTheOnesBefore_ItsAncestors()
    {
        var selector = Parse("Border StackPanel Button.Link");

        Assert.Multiple(() =>
        {
            Assert.That(selector.Types, Is.EquivalentTo(new[] { typeof(Button) }));
            Assert.That(selector.Classes, Is.EquivalentTo(new[] { "Link" }));
            Assert.That(selector.Ancestors, Has.Count.EqualTo(2));
            Assert.That(selector.Ancestors[0].Types, Is.EquivalentTo(new[] { typeof(Border) }), "outermost first");
            Assert.That(selector.Ancestors[1].Types, Is.EquivalentTo(new[] { typeof(StackPanel) }));
        });
    }

    [Test]
    public void ACommaStill_ListsAlternatives()
    {
        var selector = Parse("Border, Button");

        Assert.Multiple(() =>
        {
            Assert.That(selector.Types, Is.EquivalentTo(new[] { typeof(Border), typeof(Button) }));
            Assert.That(selector.HasAncestors, Is.False);
        });
    }

    [Test]
    public void AncestorsAmongAlternatives_AreRefused()
    {
        Assert.That(() => Parse("Border Button, StackPanel"), Throws.TypeOf<FormatException>());
    }

    [Test]
    public void AnElementUnderItsAncestors_Matches_AndTheSameElementElsewhere_DoesNot()
    {
        var selector = Parse("Border Button");
        var inside = new Button();
        var border = new Border { Child = new StackPanel { Children = { inside } } };
        var outside = new Button();
        _ = new StackPanel { Children = { outside } };

        Assert.Multiple(() =>
        {
            Assert.That(selector.Match(inside), Is.True, "a Border above it, however far");
            Assert.That(selector.Match(outside), Is.False, "no Border above it");
            Assert.That(selector.Match(border), Is.False, "the ancestor is not the element");
        });
    }

    [Test]
    public void AncestorsAreFound_InTheirOrder()
    {
        var selector = Parse("Border StackPanel Button");
        var inOrder = new Button();
        _ = new Border { Child = new StackPanel { Children = { inOrder } } };
        var reversed = new Button();
        _ = new StackPanel { Children = { new Border { Child = reversed } } };

        Assert.Multiple(() =>
        {
            Assert.That(selector.Match(inOrder), Is.True);
            Assert.That(selector.Match(reversed), Is.False, "the StackPanel stands above the Border, not below it");
        });
    }

    [Test]
    public void AStyleNamingAncestors_HoldsByWhereTheElementStands_NotByItsType()
    {
        var theme = new Theme("ancestors");
        var set = new StyleSet();
        var everywhere = new Style { Selector = Parse("Button") };
        var inBorder = new Style { Selector = Parse("Border Button") };
        set.Add(everywhere);
        set.Add(inBorder);
        theme.AddStyleSet(set);

        var outside = new Button();
        _ = new StackPanel { Children = { outside } };
        var inside = new Button();
        _ = new Border { Child = inside };

        // The one outside asked first: what it gets is cached by its type, and must not be what the inside one gets.
        var forOutside = theme.FindStylesForComponent(outside);
        var forInside = theme.FindStylesForComponent(inside);

        Assert.Multiple(() =>
        {
            Assert.That(forOutside, Is.EqualTo(new[] { everywhere }));
            Assert.That(forInside, Is.EqualTo(new[] { everywhere, inBorder }), "and after the one for every Button");
        });
    }

    [Test]
    public void ASubtreeBuiltBeforeItIsPutUnderAnAncestor_IsStyledAgain()
    {
        var theme = new Theme("ancestors");
        var set = new StyleSet();
        set.Add(new Style { Selector = Parse("Border Button") });
        theme.AddStyleSet(set);

        var button = new Button();
        var panel = new StackPanel { Children = { button } };
        var border = new Border();
        ThemeContext.SetTheme(border, theme);

        Assume.That(button.IsStyleApplied, Is.True, "styled under the panel, with no Border above it yet");
        border.Child = panel;

        Assert.That(button.IsStyleApplied, Is.False, "put under the Border, it waits to be styled again");
    }

    [Test]
    public void ASubtreeTakenFromUnderAnAncestor_IsStyledAgain()
    {
        var theme = new Theme("ancestors");
        var set = new StyleSet();
        set.Add(new Style { Selector = Parse("Border Button") });
        theme.AddStyleSet(set);

        var border = new Border();
        ThemeContext.SetTheme(border, theme);
        var elsewhere = new StackPanel();
        ThemeContext.SetTheme(elsewhere, theme);
        var button = new Button();
        var panel = new StackPanel { Children = { button } };
        border.Child = panel;
        TreeLoop.Of(button);
        button.ApplyCurrentTheme();
        Assume.That(button.IsStyleApplied, Is.True, "styled under the Border");

        border.Child = null;
        elsewhere.Children.Add(panel);

        Assert.That(button.IsStyleApplied, Is.False, "away from the Border, its Border style has to go");
    }

    [Test]
    public void TheParts_OfATemplateBuiltUnderAnAncestor_AreStyledAgain()
    {
        var theme = new Theme("ancestors");
        var set = new StyleSet();
        var inBorder = new Style { Selector = Parse("Border Button") };
        set.Add(inBorder);
        theme.AddStyleSet(set);

        var part = new Button();
        var control = new Adamantium.UI.Core.Controls.ContentControl();
        var border = new Border { Child = control };
        ThemeContext.SetTheme(border, theme);

        // The part is styled as the template is built, under its own panel, before the root joins the control.
        control.Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
            new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = new StackPanel { Children = { part } } });
        Assert.Multiple(() =>
        {
            Assert.That(part.IsStyleApplied, Is.False, "with the Border above it now, it waits to be styled again");
            Assert.That(theme.FindStylesForComponent(part), Does.Contain(inBorder),
                "and the Border above its control is found through the parts");
        });
    }

    [Test]
    public void AStyleNamingAncestors_AddsToTheElementsOwn_WithoutCuttingItsBase()
    {
        var theme = new Theme("ancestors");
        var set = new StyleSet();
        var forButtons = new Style { Selector = Parse("Button") };
        var forRibbonButtonsInBorder = new Style { Selector = Parse("Border RibbonButton") };
        set.Add(forButtons);
        set.Add(forRibbonButtonsInBorder);
        theme.AddStyleSet(set);

        var inside = new Adamantium.UI.Controls.RibbonButton();
        _ = new Border { Child = inside };

        Assert.That(theme.FindStylesForComponent(inside), Is.EqualTo(new[] { forButtons, forRibbonButtonsInBorder }),
            "the Button style it falls back to stays - its template and look - and the placed one comes after it");
    }

    [TestCase(".Link", "", ExpectedResult = false, TestName = "AClassAlone_IsNotAnElementWithNone")]
    [TestCase(".Link", "Accent", ExpectedResult = false, TestName = "AClassAlone_IsNotAnElementOfAnother")]
    [TestCase(".Link", "Link", ExpectedResult = true, TestName = "AClassAlone_IsAnElementOfIt")]
    [TestCase(".Link", "Link Accent", ExpectedResult = true, TestName = "AClassAlone_IsAnElementOfItAndMore")]
    [TestCase(".Link.Accent", "Link", ExpectedResult = false, TestName = "ClassesTogether_AreNotAnElementOfOne")]
    [TestCase(".Link.Accent", "Accent Big Link", ExpectedResult = true, TestName = "ClassesTogether_AreAnElementOfAll")]
    public bool ASelectorWithoutAType(string selector, string classes)
    {
        var button = new Button();
        foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            button.Classes.Add(name);
        }

        return Parse(selector).Match(button);
    }

    [TestCase("#Launch", ExpectedResult = true, TestName = "AnIdAlone_IsTheElementOfIt")]
    [TestCase("Button#Launch", ExpectedResult = true, TestName = "ATypeWithAnId_IsTheElementOfBoth")]
    [TestCase("Button#Dock", ExpectedResult = false, TestName = "ATypeWithAnId_IsNotAnElementOfAnotherId")]
    [TestCase("Border#Launch", ExpectedResult = false, TestName = "ATypeWithAnId_IsNotAnElementOfAnotherType")]
    [TestCase("Button#Launch.Accent", ExpectedResult = true, TestName = "AnIdBeforeAClass_IsTheElementOfAll")]
    [TestCase("Button.Accent#Launch", ExpectedResult = true, TestName = "AnIdAfterAClass_IsTheElementOfAll")]
    [TestCase("Button#Launch.Big", ExpectedResult = false, TestName = "AnIdBeforeAClass_IsNotAnElementWithoutIt")]
    [TestCase("#Launch.Accent", ExpectedResult = true, TestName = "AnIdWithAClass_IsTheElementOfBoth")]
    [TestCase("Button#Launch[IsEnabled=False]", ExpectedResult = true, TestName = "AnIdBeforeACondition_IsTheElementOfIt")]
    public bool ASelectorWithAnId(string selector)
    {
        var button = new Button { Id = "Launch" };
        button.Classes.Add("Accent");

        return Parse(selector).Match(button);
    }

    [Test]
    public void AConditionOnAnAncestor_IsRefused()
    {
        Assert.That(() => Parse("Border[IsEnabled=False] Button"), Throws.TypeOf<FormatException>());
    }

    [TestCase("Border Button")]
    [TestCase("Button[IsEnabled=False]")]
    [TestCase("#Launch")]
    [TestCase("Button#Launch")]
    public void ABasedOnNamingMoreThanTypesAndClasses_IsRefused(string basedOn)
    {
        Assert.That(() => Style.CollectBases(Parse(basedOn), [], [], []), Throws.InvalidOperationException);
    }
}
