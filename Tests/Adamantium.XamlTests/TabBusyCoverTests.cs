using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.Navigation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Docking;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A busy tab's page lies under a shade that takes the pointer and is disabled, while the strip stays usable -
/// in a plain tab control and in both kinds of docking group, in every theme.</summary>
[TestFixture]
public class TabBusyCoverTests
{
    private FakeApp _app;

    private static readonly Func<Theme>[] Themes = [() => new Fluent(), () => new Graphite(), () => new MacOs()];

    private static readonly object[] Cases =
        Themes.SelectMany(theme => new object[] { new object[] { theme, PaneKind.Document }, new object[] { theme, PaneKind.Tool } })
            .ToArray();

    private static readonly Size<double> Room = new(400, 300);

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static PaneGroup Group(PaneKind kind, PaneGroupState state = PaneGroupState.Docked)
    {
        var group = new PaneGroup { Kind = kind, State = state, Edge = DockZone.Left };
        group.Items.Add(new Pane { Header = "Scene", Content = new Button { Content = "in the scene" } });
        group.Items.Add(new Pane { Header = "Code", Content = new Button { Content = "in the code" } });
        group.SelectedIndex = 0;
        TreeLoop.Of(group);
        group.ApplyCurrentTheme();
        Settle(group);
        return group;
    }

    private static void Settle(TabControl tabs)
    {
        TreeLoop.Of(tabs);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(tabs);
        TreeLoop.Flush(tabs);
        for (var pass = 0; pass < 3; pass++)
        {
            tabs.Measure(Room);
            tabs.Arrange(new Rect(0, 0, Room.Width, Room.Height));
        }
    }

    private static UIComponent Part(TabControl tabs, string name) => (UIComponent)tabs.GetTemplateChild(name);

    // What a press in the middle of a component reaches.
    private static IUIComponent PressOn(TabControl tabs, IUIComponent target)
    {
        var middle = target.TranslatePoint(new Vector2<double>(target.RenderSize.Width / 2, target.RenderSize.Height / 2),
            tabs);
        return tabs.HitTest(middle) as IUIComponent;
    }

    private static bool IsIn(IUIComponent hit, IUIComponent container) =>
        hit != null && (ReferenceEquals(hit, container) || hit.GetVisualAncestors().Contains(container));

    [TestCaseSource(nameof(Cases))]
    public void ABusySelectedPane_HasItsContentCovered_ItsTabsStillReached(Func<Theme> theme, PaneKind kind)
    {
        Use(theme());
        var group = Group(kind);
        var scene = (Pane)group.Items[0];
        var code = (Pane)group.Items[1];

        scene.IsBusy = true;
        Settle(group);

        var cover = Part(group, "BusyCover");
        var name = $"{theme().Name}, {kind}";
        Assert.Multiple(() =>
        {
            Assert.That(group.IsSelectedTabBusy, Is.True, name);
            Assert.That(cover.Visibility, Is.EqualTo(Visibility.Visible), $"{name}: the cover");
            Assert.That(Part(group, "PART_SelectedContentHost").IsEnabled, Is.False, $"{name}: the content");
            Assert.That(((BusyIndicator)Part(group, "PageBusyIndicator")).IsActive, Is.True, $"{name}: the indicator");
            Assert.That(IsIn(PressOn(group, (IUIComponent)scene.Content), cover), Is.True, $"{name}: a press on the content");
            Assert.That(IsIn(PressOn(group, code), code), Is.True, $"{name}: a press on the other tab");
            Assert.That(code.IsEnabled, Is.True, $"{name}: the other tab");
        });
    }

    [TestCaseSource(nameof(Cases))]
    public void AnotherTabChosen_TheCoverGoes_AndComesBackWithTheBusyOne(Func<Theme> theme, PaneKind kind)
    {
        Use(theme());
        var group = Group(kind);
        ((Pane)group.Items[0]).IsBusy = true;
        Settle(group);

        group.SelectedIndex = 1;
        Settle(group);
        var away = Part(group, "BusyCover").Visibility;
        var awayEnabled = Part(group, "PART_SelectedContentHost").IsEnabled;
        var indicatorAway = ((BusyIndicator)Part(group, "PageBusyIndicator")).IsActive;
        group.SelectedIndex = 0;
        Settle(group);

        var name = $"{theme().Name}, {kind}";
        Assert.Multiple(() =>
        {
            Assert.That(away, Is.EqualTo(Visibility.Collapsed), $"{name}: the free tab's content");
            Assert.That(awayEnabled, Is.True, $"{name}: the free tab's content");
            Assert.That(indicatorAway, Is.False, $"{name}: no indicator runs for nothing");
            Assert.That(Part(group, "BusyCover").Visibility, Is.EqualTo(Visibility.Visible), $"{name}: back on the busy one");
        });
    }

    [TestCaseSource(nameof(Cases))]
    public void NoLongerBusy_TheContentIsUsableAgain(Func<Theme> theme, PaneKind kind)
    {
        Use(theme());
        var group = Group(kind);
        var scene = (Pane)group.Items[0];
        scene.IsBusy = true;
        Settle(group);

        scene.IsBusy = false;
        Settle(group);

        var name = $"{theme().Name}, {kind}";
        Assert.Multiple(() =>
        {
            Assert.That(group.IsSelectedTabBusy, Is.False, name);
            Assert.That(Part(group, "BusyCover").Visibility, Is.EqualTo(Visibility.Collapsed), name);
            Assert.That(Part(group, "PART_SelectedContentHost").IsEnabled, Is.True, name);
            Assert.That(IsIn(PressOn(group, (IUIComponent)scene.Content), (IUIComponent)scene.Content), Is.True,
                $"{name}: a press on the content");
        });
    }

    // A folded tool shown over its neighbours carries its content in the flyout; that is what is covered then.
    [TestCaseSource(nameof(Themes))]
    public void ARevealedBusyTool_HasItsFlyoutCovered(Func<Theme> theme)
    {
        Use(theme());
        var group = Group(PaneKind.Tool, PaneGroupState.Revealed);

        ((Pane)group.Items[0]).IsBusy = true;
        Settle(group);

        Assert.Multiple(() =>
        {
            Assert.That(Part(group, "FlyoutBusyCover").Visibility, Is.EqualTo(Visibility.Visible), theme().Name);
            Assert.That(Part(group, "PART_FlyoutContentHost").IsEnabled, Is.False, theme().Name);
        });
    }

    // Only the indicator over what is shown runs: the docked body's while docked, the flyout's while revealed, none put
    // away - an indicator active where nothing shows it animates for nothing.
    [TestCaseSource(nameof(Themes))]
    public void OnlyTheShownIndicatorRuns_InEachStateOfATool(Func<Theme> theme)
    {
        Use(theme());
        var name = theme().Name;
        var results = new System.Collections.Generic.List<string>();
        foreach (var state in new[] { PaneGroupState.Docked, PaneGroupState.Revealed, PaneGroupState.Collapsed })
        {
            var group = Group(PaneKind.Tool, state);
            ((Pane)group.Items[0]).IsBusy = true;
            Settle(group);
            var docked = ((BusyIndicator)Part(group, "PageBusyIndicator")).IsActive;
            var flyout = ((BusyIndicator)Part(group, "FlyoutBusyIndicator")).IsActive;
            results.Add($"{state}: docked {docked}, flyout {flyout}");
        }

        Assert.That(results, Is.EqualTo(new[]
        {
            "Docked: docked True, flyout False", "Revealed: docked False, flyout True",
            "Collapsed: docked False, flyout False"
        }), name);
    }

    // Automation sees what the user sees: the running indicator while the tab is busy, none once it is not.
    [TestCaseSource(nameof(Cases))]
    public void TheIndicator_IsInTheAutomationTree_OnlyWhileTheTabIsBusy(Func<Theme> theme, PaneKind kind)
    {
        Use(theme());
        var group = Group(kind);
        var scene = (Pane)group.Items[0];
        var name = $"{theme().Name}, {kind}";

        scene.IsBusy = true;
        Settle(group);
        var whileBusy = Shown(group, "PageBusyIndicator");
        scene.IsBusy = false;
        Settle(group);
        var afterwards = Shown(group, "PageBusyIndicator");

        Assert.Multiple(() =>
        {
            Assert.That(whileBusy, Is.EqualTo(1), $"{name}: while busy");
            Assert.That(afterwards, Is.Zero, $"{name}: afterwards");
        });
    }

    // How many peers with the id the automation tree under a tab control holds.
    private static int Shown(TabControl tabs, string id)
    {
        var count = 0;
        var pending = new System.Collections.Generic.Stack<Adamantium.UI.Core.Automation.AutomationPeer>();
        pending.Push(tabs.GetAutomationPeer());
        while (pending.Count > 0)
        {
            var peer = pending.Pop();
            if (peer.AutomationId == id)
            {
                count++;
            }

            foreach (var child in peer.GetChildren())
            {
                pending.Push(child);
            }
        }

        return count;
    }

    [TestCaseSource(nameof(Themes))]
    public void APlainTabControl_CoversABusyTabsPage(Func<Theme> theme)
    {
        Use(theme());
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "One", Content = new Button { Content = "one" }, IsBusy = true });
        tabs.Items.Add(new TabItem { Header = "Two", Content = new Button { Content = "two" } });
        tabs.SelectedIndex = 0;
        TreeLoop.Of(tabs);
        tabs.ApplyCurrentTheme();
        Settle(tabs);

        Assert.Multiple(() =>
        {
            Assert.That(tabs.IsSelectedTabBusy, Is.True, theme().Name);
            Assert.That(Part(tabs, "BusyCover").Visibility, Is.EqualTo(Visibility.Visible), theme().Name);
            Assert.That(Part(tabs, "PART_SelectedContentHost").IsEnabled, Is.False, theme().Name);
        });
    }
}
