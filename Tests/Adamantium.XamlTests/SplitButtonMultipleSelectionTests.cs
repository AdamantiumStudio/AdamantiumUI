using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A split button whose rows tick, in each theme: a row is ticked or unticked and the list stays open; the body
/// - or Enter - applies what is ticked as SelectedItems and runs its command; the ticks are kept between openings; the
/// list's reset unticks all and applies that.</summary>
[TestFixture]
public class SplitButtonMultipleSelectionTests
{
    private FakeApp _app;
    private Window _window;

    public static IEnumerable<TestCaseData> Themes()
    {
        yield return new TestCaseData((System.Func<Theme>)(() => new Adamantium.UI.Themes.FluentTheme.Fluent()))
            .SetArgDisplayNames("Fluent");
        yield return new TestCaseData((System.Func<Theme>)(() => new Adamantium.UI.Themes.GraphiteTheme.Graphite()))
            .SetArgDisplayNames("Graphite");
        yield return new TestCaseData((System.Func<Theme>)(() => new Adamantium.UI.Themes.MacOsTheme.MacOs()))
            .SetArgDisplayNames("MacOs");
    }

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TearDown]
    public void LetGo() => FocusManager.ResetFocus();

    private void Use(System.Func<Theme> made)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var theme = made();
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private SplitButton Formats(out TrackingCollection<object> applied, out List<int> ran)
    {
        var runs = new List<int>();
        applied = new TrackingCollection<object> { "MP3" };
        var button = new SplitButton
        {
            Content = "Format",
            ItemsSource = new[] { "MP3", "Ogg", "AAC" },
            SelectionMode = SplitButtonSelectionMode.Multiple,
            SelectedItems = applied,
            Command = new AdamantiumCommand(() => runs.Add(runs.Count)),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        ran = runs;
        _window = new Window { Width = 800, Height = 600, Content = button };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        Settle();
        FocusManager.Focus(button, NavigationMethod.Tab);
        Settle();
        return button;
    }

    private void Open(SplitButton button)
    {
        button.IsDropDownOpen = true;
        Settle();
    }

    private void Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            TreeLoop.Of(_window);
            WindowExtension.UpdateTree(_window);
            _window.PopupLayer.UpdateLayout(new Adamantium.Mathematics.Size<double>(_window.Width, _window.Height));
            TreeLoop.Flush(_window);
        }
    }

    private static bool Press(IInputComponent target, Key key)
    {
        var args = new KeyEventArgs(KeyboardDevice.CurrentDevice, key, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        };
        target.RaiseEvent(args);
        if (args.Handled) return true;

        args.RoutedEvent = Keyboard.KeyDownEvent;
        target.RaiseEvent(args);
        return args.Handled;
    }

    private static DropDownButtonItem Row(DropDownButton button, int index) =>
        (DropDownButtonItem)button.ItemContainerGenerator.ContainerFromIndex(index);

    // The list's reset, drawn by the theme in the open list.
    private static Button Reset(SplitButton button) =>
        (Button)((Popup)button.GetTemplateChild("PART_Popup")).FindContentChild("PART_Reset");

    [TestCaseSource(nameof(Themes))]
    public void ATickedRow_LeavesTheListOpen_AndTheBodyAppliesIt(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out var ran);
        Open(button);
        Assert.That(Row(button, 0).IsSelectable, Is.True);
        Assert.That(Row(button, 0).IsSelected, Is.True, "what is applied is ticked");

        Row(button, 1).PerformClick();
        Settle();

        Assert.That(button.IsDropDownOpen, Is.True);
        Assert.That(Row(button, 1).IsSelected, Is.True);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }), "ticked is not applied yet");
        Assert.That(ran, Is.Empty);

        button.PerformClick();
        Settle();

        Assert.That(button.IsDropDownOpen, Is.False);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3", "Ogg" }), "the view-model's own collection, in the list's order");
        Assert.That(button.SelectedItems, Is.SameAs(applied));
        Assert.That(ran, Has.Count.EqualTo(1));
    }

    // Closed without the body, the ticks stay ticked for the next opening, and nothing is applied.
    [TestCaseSource(nameof(Themes))]
    public void TheTicks_AreKeptBetweenOpenings(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out var ran);
        Open(button);
        Row(button, 2).PerformClick();
        Press(button, Key.Escape);
        Settle();
        Assert.That(button.IsDropDownOpen, Is.False);

        Open(button);

        Assert.That(Row(button, 2).IsSelected, Is.True);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }));
        Assert.That(ran, Is.Empty);
    }

    // Space ticks the row the arrows are on; Enter is the body.
    [TestCaseSource(nameof(Themes))]
    public void SpaceTicks_AndEnterApplies(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out var ran);
        Open(button);
        Press(button, Key.DownArrow);
        Press(button, Key.DownArrow);
        Press(button, Key.Space);
        Settle();
        Assert.That(Row(button, 1).IsSelected, Is.True);
        Assert.That(button.IsDropDownOpen, Is.True);

        Press(button, Key.Enter);
        Settle();

        Assert.That(button.IsDropDownOpen, Is.False);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3", "Ogg" }));
        Assert.That(ran, Has.Count.EqualTo(1));
    }

    // The theme's reset: every row unticked, applied, the command run.
    [TestCaseSource(nameof(Themes))]
    public void TheReset_UnticksAll_AndAppliesIt(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out var ran);
        Open(button);
        Row(button, 1).PerformClick();
        var reset = Reset(button);
        Assert.That(reset.Visibility, Is.EqualTo(Visibility.Visible));

        var children = button.GetAutomationPeer().GetChildren();
        Assert.That(children.Last(), Is.SameAs(reset.GetAutomationPeer()), "automation reaches the reset after the rows");

        reset.Command.Execute(null);
        Settle();

        Assert.That(applied, Is.Empty);
        Assert.That(button.IsDropDownOpen, Is.False);
        Assert.That(ran, Has.Count.EqualTo(1));
        Open(button);
        Assert.That(Enumerable.Range(0, 3).Select(index => Row(button, index).IsSelected), Has.All.False);
    }

    // The view-model changes what is applied: the ticks follow.
    [TestCaseSource(nameof(Themes))]
    public void AViewModelsChange_IsTicked(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out _);
        Open(button);

        applied.Add("AAC");
        Settle();

        Assert.That(Row(button, 2).IsSelected, Is.True);
    }

    // As before, where rows act: a pick closes the list, no row shows a tick, the list has no reset.
    [TestCaseSource(nameof(Themes))]
    public void RowsThatAct_AreAsBefore(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out _);
        button.SelectionMode = SplitButtonSelectionMode.None;
        Open(button);
        Assert.That(Row(button, 1).IsSelectable, Is.False);
        Assert.That(Reset(button).Visibility, Is.EqualTo(Visibility.Collapsed));

        Row(button, 1).PerformClick();
        Settle();

        Assert.That(button.IsDropDownOpen, Is.False);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }));
    }

    // A tick runs nothing - neither the item command nor the click - and a row is tickable whatever the item command says.
    [TestCaseSource(nameof(Themes))]
    public void ATick_RunsNoItemCommand(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out _, out _);
        var ran = new List<object>();
        var clicked = 0;
        button.ItemCommand = new AdamantiumCommand<object>(ran.Add, _ => false);
        button.ItemClick += (_, _) => clicked++;
        Open(button);
        Assert.That(Row(button, 1).IsAvailable, Is.True);

        Row(button, 1).PerformClick();

        Assert.That(Row(button, 1).IsSelected, Is.True);
        Assert.That(ran, Is.Empty);
        Assert.That(clicked, Is.Zero);
    }

    // The reset of a toggle split button leaves it as it stands.
    [TestCaseSource(nameof(Themes))]
    public void TheResetOfAToggleSplitButton_LeavesItsCheck(System.Func<Theme> theme)
    {
        Use(theme);
        var applied = new TrackingCollection<object> { "MP3" };
        var button = new ToggleSplitButton
        {
            Content = "Format", ItemsSource = new[] { "MP3", "Ogg" }, IsChecked = true,
            SelectionMode = SplitButtonSelectionMode.Multiple, SelectedItems = applied,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        _window = new Window { Width = 800, Height = 600, Content = button };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        Settle();

        button.ClearSelectionCommand.Execute(null);

        Assert.That(applied, Is.Empty);
        Assert.That(button.IsChecked, Is.True);
    }

    // Where rows act there is nothing to reset.
    [TestCaseSource(nameof(Themes))]
    public void TheReset_CannotRunWhereRowsAct(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out var ran);
        Assert.That(button.ClearSelectionCommand.CanExecute(null), Is.True);

        button.SelectionMode = SplitButtonSelectionMode.None;
        button.ClearSelectionCommand.Execute(null);

        Assert.That(button.ClearSelectionCommand.CanExecute(null), Is.False);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }));
        Assert.That(ran, Is.Empty);
    }

    // A collection that cannot be written is left as it is; what is ticked is not applied.
    [TestCaseSource(nameof(Themes))]
    public void ACollectionThatCannotBeWritten_IsLeft(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out _, out _);
        var fixedOnes = new object[] { "MP3" };
        button.SelectedItems = fixedOnes;
        Open(button);
        Row(button, 1).PerformClick();

        button.PerformClick();

        Assert.That(button.SelectedItems, Is.SameAs(fixedOnes));
        Assert.That(fixedOnes, Is.EqualTo(new object[] { "MP3" }));
    }

    // A view-model's collection outlives its view: a button moved keeps listening and keeps its ticks; a button discarded
    // listens no more.
    [Test]
    public void AButtonDiscarded_DoesNotListenToTheViewModelsCollection_AndOneMovedKeepsItsTicks()
    {
        Use(Themes().First().Arguments[0] as System.Func<Theme>);
        var applied = new ListenedList { "MP3" };
        var button = new SplitButton
        {
            ItemsSource = new[] { "MP3", "Ogg", "AAC" }, SelectionMode = SplitButtonSelectionMode.Multiple,
            SelectedItems = applied,
        };
        _window = new Window { Width = 400, Height = 300, Content = button };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        Settle();
        Assert.That(applied.Listeners, Is.EqualTo(1));
        Open(button);
        Row(button, 2).PerformClick();
        button.IsDropDownOpen = false;

        _window.Content = null;
        Settle();
        _window.Content = button;
        Settle();
        Open(button);
        Assert.That(Row(button, 2).IsSelected, Is.True, "a tick not applied stays through a move");
        Assert.That(applied.Listeners, Is.EqualTo(1));

        button.IsDropDownOpen = false;
        _window.Content = null;
        Settle();
        DiscardedVisuals.PublishSubtree(button);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.That(applied.Listeners, Is.Zero);
    }

    // The view-model fills the list anew: what is applied stays ticked, and what is not among the rows yet is not lost.
    [TestCaseSource(nameof(Themes))]
    public void AListFilledAnew_KeepsWhatIsApplied(System.Func<Theme> theme)
    {
        Use(theme);
        var rows = new TrackingCollection<object> { "MP3", "Ogg" };
        var button = Formats(out var applied, out _);
        button.ItemsSource = rows;
        Settle();

        rows.Clear();
        button.PerformClick();
        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }), "applied while the list is empty");

        rows.Add("MP3");
        rows.Add("Ogg");
        Settle();
        Open(button);
        Assert.That(Row(button, 0).IsSelected, Is.True);
    }

    // A typed collection that cannot take a row is left as it was, not emptied.
    [TestCaseSource(nameof(Themes))]
    public void ATypedCollectionThatCannotTakeARow_IsLeft(System.Func<Theme> theme)
    {
        Use(theme);
        var applied = new TrackingCollection<string> { "MP3" };
        var row = new DropDownButtonItem { Content = "Ogg" };
        var button = new SplitButton
        {
            SelectionMode = SplitButtonSelectionMode.Multiple, SelectedItems = applied,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        button.Items.Add(row);
        _window = new Window { Width = 800, Height = 600, Content = button };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        Settle();
        Open(button);
        row.PerformClick();

        Assert.DoesNotThrow(() => button.PerformClick());

        Assert.That(applied, Is.EqualTo(new[] { "MP3" }));
    }

    // The reset applies as the body does: where the body cannot be pressed, neither can the reset.
    [TestCaseSource(nameof(Themes))]
    public void TheReset_CannotRunWhereTheBodyCannot(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out _);
        button.Command = new AdamantiumCommand(() => { }, () => false);
        Settle();

        button.ClearSelectionCommand.Execute(null);

        Assert.That(button.ClearSelectionCommand.CanExecute(null), Is.False);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }));
    }

    // Another's change - the view-model adding to what is applied - leaves the ticks not applied yet; a row taken out of
    // the list is ticked no more.
    [TestCaseSource(nameof(Themes))]
    public void AnothersChange_KeepsTheTicksNotAppliedYet(System.Func<Theme> theme)
    {
        Use(theme);
        var rows = new TrackingCollection<object> { "MP3", "Ogg", "AAC" };
        var button = Formats(out var applied, out _);
        button.ItemsSource = rows;
        Open(button);
        Row(button, 1).PerformClick();

        applied.Add("AAC");
        Settle();

        Assert.That(Row(button, 1).IsSelected, Is.True, "Ogg, ticked and not applied");
        Assert.That(Row(button, 2).IsSelected, Is.True, "AAC, added by the view-model");

        rows.Remove("Ogg");
        button.PerformClick();
        Assert.That(applied, Is.EqualTo(new object[] { "MP3", "AAC" }));
    }

    // A collection holding an item twice holds it once after the body applies.
    [TestCaseSource(nameof(Themes))]
    public void AnItemHeldTwice_IsHeldOnceOnceApplied(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out _);
        applied.Add("MP3");

        button.PerformClick();

        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }));
    }

    // Applied again as it is, the view-model's collection is told nothing.
    [TestCaseSource(nameof(Themes))]
    public void TheSameTicksApplied_ChangeNothing(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out var applied, out _);
        var told = 0;
        applied.CollectionChanged += (_, _) => told++;

        button.PerformClick();

        Assert.That(told, Is.Zero);
        Assert.That(applied, Is.EqualTo(new object[] { "MP3" }));
    }

    // To automation a row that ticks is a toggle; one that acts is not.
    [TestCaseSource(nameof(Themes))]
    public void ARowThatTicks_IsAToggle(System.Func<Theme> theme)
    {
        Use(theme);
        var button = Formats(out _, out _);
        Open(button);
        var peer = Row(button, 1).GetAutomationPeer();
        var toggle = (IToggleProvider)peer.GetPattern(PatternId.Toggle);
        Assert.That(toggle.ToggleState, Is.EqualTo(ToggleState.Off));

        toggle.Toggle();

        Assert.That(toggle.ToggleState, Is.EqualTo(ToggleState.On));
        button.SelectionMode = SplitButtonSelectionMode.None;
        Assert.That(peer.GetPattern(PatternId.Toggle), Is.Null);
    }
}
