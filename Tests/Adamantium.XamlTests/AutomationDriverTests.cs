using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// The driver, headless: a test builds a window in its own process and drives it the way a person would - by id, by
/// what a control can do, and by clicks and typing simulated inside the framework, which a covered control refuses.
/// </summary>
[TestFixture]
public class AutomationDriverTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void Fresh()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;

        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static async Task<AutomationSession> Driving(UIComponent content)
    {
        var window = new Window { Width = 800, Height = 600, ClientWidth = 800, ClientHeight = 600, Content = content };
        var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        return session;
    }

    [Test]
    public async Task Invoke_FindsTheButtonByItsId_AndPressesIt()
    {
        var clicked = 0;
        var save = new Button { Name = "Save", Content = "Save" };
        save.Click += (_, _) => clicked++;
        await using var session = await Driving(save);

        await session.Find(By.Id("Save")).InvokeAsync();

        Assert.That(clicked, Is.EqualTo(1));
    }

    [Test]
    public async Task Click_GoesThroughTheFrameworksInput()
    {
        var clicked = 0;
        var save = new Button { Name = "Save", Content = "Save", Width = 120, Height = 32 };
        save.Click += (_, _) => clicked++;
        await using var session = await Driving(save);

        await session.Find(By.Id("Save")).ClickAsync();

        Assert.That(clicked, Is.EqualTo(1));
    }

    // A click at a point lands there; a double click there comes as one press counted once and one counted twice.
    [Test]
    public async Task AClickAndADoubleClick_AtAPoint_LandThere_TheSecondPressCountedTwice()
    {
        var area = new Button { Name = "Area", Width = 300, Height = 200 };
        var presses = new List<(Vector2<double> At, int Count)>();
        area.PreviewPointerPressed += (_, e) => presses.Add((e.GetPosition(area), e.ClickCount));
        await using var session = await Driving(area);
        var found = session.Find(By.Id("Area"));

        await found.ClickAsync(30, 40);
        await session.WaitForIdleAsync();
        // Away from the click before, so the two are no double click.
        await found.DoubleClickAsync(250, 150);

        Assert.That(presses, Has.Count.EqualTo(3));
        Assert.Multiple(() =>
        {
            Assert.That(presses[0].At.X, Is.EqualTo(30).Within(1), "the click, where asked");
            Assert.That(presses[0].At.Y, Is.EqualTo(40).Within(1));
            for (var index = 1; index < 3; index++)
            {
                Assert.That(presses[index].At.X, Is.EqualTo(250).Within(1), $"the double click's press {index}, where asked");
                Assert.That(presses[index].At.Y, Is.EqualTo(150).Within(1));
            }
            Assert.That(presses.Select(press => press.Count), Is.EqualTo(new[] { 1, 1, 2 }), "the click counts");
        });
    }

    // A hand's pointer stays where it was brought: code reading where the pointer is after the hover - a universe's view
    // does each frame - finds it there, not where the system cursor stands, which a hidden desktop keeps in its corner.
    [Test]
    public async Task AHover_LeavesThePointerWhereItBroughtIt()
    {
        var system = Mouse.Platform;
        Mouse.Platform = new CursorInTheCorner();
        try
        {
            var save = new Button { Name = "Save", Content = "Save", Width = 120, Height = 32 };
            await using var session = await Driving(save);

            await session.Find(By.Id("Save")).HoverAsync(10, 8);

            var expected = save.PointToScreen(new Vector2<double>(10, 8));
            var pointer = Mouse.ScreenCoordinates;
            Assert.Multiple(() =>
            {
                Assert.That(pointer.X, Is.EqualTo(expected.X).Within(1));
                Assert.That(pointer.Y, Is.EqualTo(expected.Y).Within(1));
            });
        }
        finally
        {
            Mouse.Platform = system;
        }
    }

    // A client driving a running application has gone: a hand may take over, so where the pointer is comes from the
    // system again.
    [Test]
    public async Task OnceTheClientIsGone_TheSystemsPointerAnswersAgain()
    {
        var system = Mouse.Platform;
        var corner = new CursorInTheCorner();
        Mouse.Platform = corner;
        try
        {
            var save = new Button { Name = "Save", Content = "Save", Width = 120, Height = 32 };
            var window = new Window { Width = 800, Height = 600, ClientWidth = 800, ClientHeight = 600, Content = save };
            await using (var session = AutomationSession.InProcess(window))
            {
                await session.WaitForIdleAsync();
                await session.Find(By.Id("Save")).HoverAsync(10, 8);
            }

            await new AutomationExecutor(new HeadlessHost([window])).GiveBackPointerAsync();

            Assert.That(Mouse.Platform, Is.SameAs(corner));
        }
        finally
        {
            Mouse.Platform = system;
        }
    }

    [Test]
    public async Task Click_OnACoveredButton_IsRefused()
    {
        var clicked = 0;
        var under = new Button { Name = "Under", Content = "Under", Width = 120, Height = 32 };
        var over = new Button { Name = "Over", Content = "Over", Width = 120, Height = 32 };
        under.Click += (_, _) => clicked++;
        var grid = new Grid();
        grid.Children.Add(under);
        grid.Children.Add(over);
        await using var session = await Driving(grid);

        var refusal = Assert.ThrowsAsync<AutomationException>(() => session.Find(By.Id("Under")).ClickAsync());

        Assert.Multiple(() =>
        {
            Assert.That(refusal.Message, Does.Contain("covered"));
            Assert.That(clicked, Is.Zero, "nothing was pressed");
        });
    }

    [Test]
    public async Task ATap_AndAPenTap_PressAButton()
    {
        var clicked = 0;
        var save = new Button { Name = "Save", Content = "Save", Width = 120, Height = 32 };
        save.Click += (_, _) => clicked++;
        await using var session = await Driving(save);

        await session.Find(By.Id("Save")).TapAsync();
        await session.Find(By.Id("Save")).PenTapAsync(pressure: 0.9f);

        Assert.That(clicked, Is.EqualTo(2));
    }

    // Handing a contact to the system needs the platform's own pointer input. Where there is none - a host with no
    // platform behind it - the command says so instead of pressing nothing and calling it done.
    [Test]
    public async Task ATapThroughTheSystem_WithNoPlatformInput_IsRefused()
    {
        var clicked = 0;
        var save = new Button { Name = "Save", Content = "Save", Width = 120, Height = 32 };
        save.Click += (_, _) => clicked++;
        await using var session = await Driving(save);

        var refusal = Assert.ThrowsAsync<AutomationException>(() => session.Find(By.Id("Save")).TapAsync(throughSystem: true));

        Assert.Multiple(() =>
        {
            Assert.That(refusal.Message, Does.Contain("no synthetic pointer input"));
            Assert.That(clicked, Is.Zero);
        });
    }

    // The pen's side button held as the tip touches is the right button: a press, but not a click.
    [Test]
    public async Task APenTap_WithItsSideButton_PressesTheRightButton()
    {
        var pressed = MouseButtons.None;
        var pad = new ContentControl { Name = "Pad", Width = 120, Height = 60, Background = Adamantium.UI.Core.Media.Brushes.Gray };
        pad.AddHandler(PointerEvents.PointerPressedEvent,
            new PointerPressedEventHandler((_, e) => pressed = e.ChangedButton), handledEventsToo: true);
        await using var session = await Driving(pad);

        await session.Find(By.Id("Pad")).PenTapAsync(barrel: true);

        Assert.That(pressed, Is.EqualTo(MouseButtons.Right));
    }

    private static StackPanel Pads(int count, out Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        buttons = new Button[count];
        for (var i = 0; i < count; i++)
        {
            buttons[i] = new Button { Name = $"Pad{i}", Content = $"{i}", Width = 60, Height = 60 };
            row.Children.Add(buttons[i]);
        }

        return row;
    }

    private static AutomationElement[] Found(AutomationSession session, int count) =>
        [.. Enumerable.Range(0, count).Select(i => session.Find(By.Id($"Pad{i}")))];

    // Fingers on buttons of their own, down together: every button is clicked once, by a finger of its own, all of
    // them down at once, and only the first is the primary one.
    [Test]
    public async Task FingersTappedTogether_ClickEachButton_AllDownAtOnce([Range(2, 10)] int fingers)
    {
        var row = Pads(fingers, out var buttons);
        var clicks = new int[fingers];
        for (var i = 0; i < fingers; i++)
        {
            var at = i;
            buttons[i].Click += (_, _) => clicks[at]++;
        }

        var down = 0;
        var most = 0;
        var ids = new HashSet<uint>();
        var primaries = 0;
        row.AddHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler((_, e) =>
        {
            most = Math.Max(most, ++down);
            ids.Add(e.Pointer.Id);
            if (e.Pointer.IsPrimary) primaries++;
        }), handledEventsToo: true);
        row.AddHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler((_, _) => down--),
            handledEventsToo: true);
        await using var session = await Driving(row);

        await session.TapTogetherAsync(Found(session, fingers));

        Assert.Multiple(() =>
        {
            Assert.That(clicks, Is.All.EqualTo(1));
            Assert.That(most, Is.EqualTo(fingers), "all down at once");
            Assert.That(ids, Has.Count.EqualTo(fingers), "a pointer each");
            Assert.That(primaries, Is.EqualTo(1));
            Assert.That(down, Is.Zero, "all lifted");
        });
    }

    [Test]
    public async Task FingersHeldTogether_ClickNothing([Values(2, 10)] int fingers)
    {
        var row = Pads(fingers, out var buttons);
        var clicks = 0;
        foreach (var button in buttons)
        {
            button.Click += (_, _) => clicks++;
        }

        await using var session = await Driving(row);

        await session.HoldTogetherAsync(Found(session, fingers));

        Assert.That(clicks, Is.Zero);
    }

    // Held past the holding time, the finger slides on, still down, to an element the hold opened and lifts there.
    [Test]
    public async Task AFingerHeld_SlidesToWhatTheHoldOpened_AndLiftsThere()
    {
        var row = Pads(1, out var buttons);
        var held = false;
        var opened = new Button { Name = "Opened", Content = "Opened", Width = 60, Height = 60 };
        buttons[0].AddHandler(Gestures.HoldingEvent, new HoldingEventHandler((_, e) =>
        {
            if (e.HoldingState == HoldingState.Started && !held)
            {
                held = true;
                row.Children.Add(opened);
            }
        }), handledEventsToo: true);
        Vector2<double>? liftedAt = null;
        var moves = 0;
        buttons[0].AddHandler(PointerEvents.PointerMovedEvent, new PointerEventHandler((_, _) => moves++), handledEventsToo: true);
        row.AddHandler(PointerEvents.PointerReleasedEvent,
            new PointerReleasedEventHandler((_, e) => liftedAt = e.GetPosition(opened)), handledEventsToo: true);
        await using var session = await Driving(row);

        await session.Find(By.Id("Pad0")).HoldAndSlideToAsync(session.Find(By.Id("Opened")));

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.True, "held before it slid");
            Assert.That(moves, Is.GreaterThan(1), "slid in steps, not jumped");
            Assert.That(liftedAt, Is.EqualTo(new Vector2<double>(30, 30)), "lifted in the middle of what the hold opened");
        });
    }

    // Drawn together, every finger ends its own offset away from where it went down.
    [Test]
    public async Task FingersDrawnTogether_EachEndsByTheOffset([Values(2, 10)] int fingers)
    {
        var row = Pads(fingers, out _);
        var travel = new Dictionary<uint, Vector2<double>>();
        var from = new Dictionary<uint, Vector2<double>>();
        row.AddHandler(PointerEvents.PointerPressedEvent,
            new PointerPressedEventHandler((_, e) => from[e.Pointer.Id] = e.GetPosition(row)), handledEventsToo: true);
        row.AddHandler(PointerEvents.PointerReleasedEvent,
            new PointerReleasedEventHandler((_, e) => travel[e.Pointer.Id] = e.GetPosition(row) - from[e.Pointer.Id]),
            handledEventsToo: true);
        await using var session = await Driving(row);

        await session.TouchDragTogetherAsync(Found(session, fingers), 0, 20);

        Assert.Multiple(() =>
        {
            Assert.That(travel, Has.Count.EqualTo(fingers));
            Assert.That(travel.Values, Is.All.EqualTo(new Vector2<double>(0, 20)));
        });
    }

    // Two fingers drawn apart about the middle: a pinch, about the middle, close to the scale asked for - the first few
    // pixels go to recognizing it.
    [Test]
    public async Task APinch_ScalesAboutTheMiddle([Values(0.5, 2.0)] double scale)
    {
        var pad = new ContentControl { Name = "Pad", Width = 400, Height = 300, Background = Adamantium.UI.Core.Media.Brushes.Gray };
        Gestures.SetIsManipulationEnabled(pad, true);
        var events = new List<ManipulationEventArgs>();
        pad.AddHandler(Gestures.ManipulationEvent, new ManipulationEventHandler((_, e) => events.Add(e)));
        await using var session = await Driving(pad);

        await session.Find(By.Id("Pad")).PinchAsync(scale);

        var last = events.Last(e => e.State == ManipulationState.Delta);
        Assert.Multiple(() =>
        {
            Assert.That(last.Recognized, Is.EqualTo(ManipulationKinds.Pinch));
            Assert.That(last.TotalScale, Is.EqualTo(scale).Within(scale * 0.15));
            Assert.That(last.Origin.X, Is.EqualTo(200).Within(1));
            Assert.That(last.Origin.Y, Is.EqualTo(150).Within(1));
            Assert.That(events.Count(e => e.State == ManipulationState.Completed), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ElevenFingers_AreRefused()
    {
        var row = Pads(10, out _);
        await using var session = await Driving(row);

        var refusal = Assert.ThrowsAsync<AutomationException>(() =>
            session.TapTogetherAsync([.. Found(session, 10), session.Find(By.Id("Pad0"))]));

        Assert.That(refusal.Message, Does.Contain("1 to 10"));
    }

    [Test]
    public async Task Type_PutsTheTextInTheBox()
    {
        var box = new TextBox { Name = "Search", Width = 200 };
        await using var session = await Driving(box);

        await session.Find(By.Id("Search")).TypeAsync("road");

        Assert.That(box.Text, Is.EqualTo("road"));
    }

    [Test]
    public async Task TheCaret_GoesToALineAndColumn_AndASelection_SpansTwoOfThem()
    {
        var box = new TextBox { Name = "Lines", Width = 200, AcceptsReturn = true, Text = "one\ntwo\nthree" };
        await using var session = await Driving(box);
        var element = session.Find(By.Id("Lines"));

        await element.PlaceCaretAsync(2, 3);
        var caret = (box.SelectionStart, box.SelectionLength);
        await element.SelectTextAsync(1, 2, 3, 3);

        Assert.Multiple(() =>
        {
            Assert.That(caret, Is.EqualTo((6, 0)), "line 2, column 3: before the 'o' of two");
            Assert.That((box.SelectionStart, box.SelectionLength), Is.EqualTo((1, 9)), "from the 'n' of one to before the 'r'");
        });
    }

    [Test]
    public async Task ASelectionMadeBackwards_LeavesTheCaretWhereItEnds()
    {
        var box = new TextBox { Name = "Lines", Width = 200, AcceptsReturn = true, Text = "one\ntwo\nthree" };
        await using var session = await Driving(box);

        await session.Find(By.Id("Lines")).SelectTextAsync(3, 3, 1, 2);

        Assert.That((box.SelectionStart, box.SelectionLength, box.CaretIndex), Is.EqualTo((10, -9, 1)),
            "anchored at 3:3, the caret at 1:2");
    }

    [TestCase(4, 1)]
    [TestCase(2, 5)]
    [TestCase(0, 1)]
    [TestCase(1, 0)]
    public async Task ACaretOutsideTheText_Fails(int line, int column)
    {
        var box = new TextBox { Name = "Lines", Width = 200, AcceptsReturn = true, Text = "one\ntwo\nthree" };
        await using var session = await Driving(box);

        Assert.ThrowsAsync<AutomationException>(() => session.Find(By.Id("Lines")).PlaceCaretAsync(line, column));
    }

    [Test]
    public async Task Keys_ArePressedAsTheSystemWould_ModifiersAroundTheKey_ALetterWithItsCharacter()
    {
        var box = new TextBox { Name = "Note", Width = 200 };
        var pressed = new System.Collections.Generic.List<string>();
        box.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, e) => pressed.Add($"{e.Key} {e.Modifiers}")),
            handledEventsToo: true);
        await using var session = await Driving(box);

        await session.Find(By.Id("Note")).PressKeysAsync("Shift+R o Ctrl+A");

        Assert.Multiple(() =>
        {
            Assert.That(box.Text, Is.EqualTo("Ro"), "a letter brings its character, upper with Shift; Ctrl+A none");
            Assert.That(pressed, Is.EqualTo(new[]
            {
                "Shift None", "R LeftShift", "O None", "Ctrl None", "A LeftControl"
            }));
        });
    }

    [Test]
    public async Task Keys_WithoutAFocusableTarget_EnterItsWindow()
    {
        var box = new TextBox { Name = "Only", Width = 200 };
        await using var session = await Driving(box);

        await session.Find(By.Type(AutomationControlType.Window)).PressKeysAsync("h i");

        Assert.That(box.Text, Is.EqualTo("hi"), "the window was entered at its first stop, as activating it does");
    }

    [Test]
    public async Task ADrag_PressesAtOnePoint_MovesWithTheButtonHeld_AndLetsGoAtTheOther()
    {
        var pad = new ContentControl
        {
            Name = "Pad", Width = 300, Height = 200,
            Background = Adamantium.UI.Core.Media.Brushes.Gray
        };
        var seen = new System.Collections.Generic.List<string>();
        var held = false;
        var moves = 0;
        pad.AddHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler((_, e) =>
        {
            if (e.ChangedButton != MouseButtons.Left) return;
            held = true;
            seen.Add(At("down", e.GetPosition(pad)));
        }), handledEventsToo: true);
        pad.AddHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler((_, e) =>
        {
            if (e.ChangedButton != MouseButtons.Left) return;
            held = false;
            seen.Add(At("up", e.GetPosition(pad)));
        }), handledEventsToo: true);
        pad.PointerMoved += (_, _) =>
        {
            if (held) moves++;
        };
        await using var session = await Driving(pad);

        await session.Find(By.Id("Pad")).DragAsync(20, 30, 220, 130);

        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.EqualTo(new[] { "down 20,30", "up 220,130" }));
            Assert.That(moves, Is.GreaterThan(1), "the pointer travels with the button held");
        });

        static string At(string what, Adamantium.Mathematics.Vector2<double> point) =>
            System.FormattableString.Invariant($"{what} {point.X:0},{point.Y:0}");
    }

    [Test]
    public void AKeyThatDoesNotExist_IsRefusedByName()
    {
        var failure = Assert.ThrowsAsync<AutomationException>(async () =>
        {
            await using var session = await Driving(new TextBox { Name = "Box" });
            await session.Find(By.Id("Box")).PressKeysAsync("Ctrl+Banana");
        });

        Assert.That(failure.Message, Does.Contain("'Banana' is not a key"));
    }

    [Test]
    public async Task APath_FindsATabInsideItsControl_AndSelectsIt()
    {
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "One" });
        tabs.Items.Add(new TabItem { Header = "Two" });
        await using var session = await Driving(tabs);

        await session.Find(By.Type(AutomationControlType.Tab)).Find(By.Name("Two")).SelectAsync();

        Assert.That(tabs.SelectedIndex, Is.EqualTo(1));
    }

    [Test]
    public async Task NothingFound_SaysWhatCameClosest()
    {
        await using var session = await Driving(new Button { Name = "SaveAll", Content = "Save all" });

        var failure = Assert.ThrowsAsync<AutomationException>(() => session.Find(By.Id("Save")).InvokeAsync());

        Assert.Multiple(() =>
        {
            Assert.That(failure.Message, Does.Contain("Nothing matches 'id=Save'"));
            Assert.That(failure.Message, Does.Contain("#SaveAll"));
        });
    }

    [Test]
    public void ASelector_ReadsAsItIsWritten()
    {
        var path = By.ParsePath("id=Shell/type=Button,name=\"Cut, out\"");

        Assert.Multiple(() =>
        {
            Assert.That(path, Has.Count.EqualTo(2));
            Assert.That(By.FormatPath(path), Is.EqualTo("id=Shell/type=Button,name=\"Cut, out\""));
        });
    }
}
