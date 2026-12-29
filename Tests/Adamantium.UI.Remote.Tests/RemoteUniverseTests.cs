using System.Collections.Concurrent;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Multiverse.Remote;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UI.Remote.Tests;

/// <summary>A panel showing a universe of another process, over the pipe a host serves: the launch made at the panel's
/// size, the panel's keys, buttons, pointer and size given to the host, the surfaces it shows bound to the panel.</summary>
[TestFixture]
public class RemoteUniverseTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly Guid Gpu = Guid.Parse("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");

    private Window _window;
    private RenderTargetPanel _panel;
    private RecordingHost _host;
    private UniverseViewerConnection _served;
    private RemoteUniverse _universe;
    private ChangingDeviceService _deviceService;

    [SetUp]
    public void Connect()
    {
        _panel = new RenderTargetPanel { Background = Brushes.Gray };
        _window = new Window { Width = 400, Height = 300, Content = _panel, UIContext = TreeLoop.Context };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        _host = new RecordingHost();
        var pipeName = "adamantium-remote-universe-" + Guid.NewGuid().ToString("N");
        using var connecting = new CancellationTokenSource(Patience);
        var accepting = UniverseViewerConnection.AcceptAsync(pipeName, _host, connecting.Token);
        _deviceService = new ChangingDeviceService();
        _universe = new RemoteUniverse(_deviceService, Gpu);
        _universe.ShowIn(_panel);
        _universe.Attach(UniverseHostConnection.ConnectAsync(pipeName, _universe.Viewer, connecting.Token)
            .GetAwaiter().GetResult());
        _served = accepting.GetAwaiter().GetResult();
    }

    [TearDown]
    public void Disconnect()
    {
        _universe.Dispose();
        _served.Dispose();
    }

    [Test]
    public async Task TheLaunch_IsMadeAtThePanelsSizeInPixels_OnTheViewersGpu()
    {
        await _universe.LaunchAsync(new UniverseLaunch { ScenePath = "Scene.ascene" }, CancellationToken.None);

        var launch = Take(_host.Launches, "launched");
        Assert.Multiple(() =>
        {
            Assert.That(launch.ScenePath, Is.EqualTo("Scene.ascene"));
            Assert.That(launch.Width, Is.EqualTo(Pixels(_panel.ActualWidth)));
            Assert.That(launch.Height, Is.EqualTo(Pixels(_panel.ActualHeight)));
            Assert.That(launch.ViewerDeviceUuid, Is.EqualTo(Gpu));
        });
    }

    [Test]
    public void AKeyPressedOnThePanel_ReachesTheHost()
    {
        _panel.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.W, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        });

        var key = Take(_host.Keys, "the key");
        Assert.Multiple(() =>
        {
            Assert.That(key.Key, Is.EqualTo(Keys.W));
            Assert.That(key.InputType, Is.EqualTo(InputType.Down));
        });
    }

    // Once a button went to the host it is told, for what acts on the game's pointer where the game takes none.
    [Test]
    public void AButtonSentToTheHost_IsTold()
    {
        var told = 0;
        _universe.PointerSent += (_, _) => told++;
        _panel.RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Right, InputModifiers.RightMouseButton,
            default)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent
        });

        var button = Take(_host.Mouse, "the button");
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        Assert.Multiple(() =>
        {
            Assert.That(button.InputType, Is.EqualTo(InputType.Down));
            Assert.That(told, Is.EqualTo(1));
        });
    }

    [Test]
    public void APointerMoveSentToTheHost_IsTold()
    {
        var told = 0;
        _universe.PointerSent += (_, _) => told++;
        _panel.RaiseEvent(new PointerEventArgs(TreeLoop.Context.Pointers.MousePointer, InputModifiers.None, 0)
        {
            RoutedEvent = PointerEvents.PointerMovedEvent
        });

        Take(_host.Pointer, "the move");
        Assert.That(told, Is.EqualTo(1));
    }

    // A UI shown in the game reads the pointer's events in order: a move goes as one too - told once, not twice.
    [Test]
    public void APointerMove_ReachesTheHostAsAnEvent_ToldOnce()
    {
        var told = 0;
        _universe.PointerSent += (_, _) => told++;
        _panel.RaiseEvent(new PointerEventArgs(TreeLoop.Context.Pointers.MousePointer, InputModifiers.LeftShift, 7)
        {
            RoutedEvent = PointerEvents.PointerMovedEvent
        });

        var move = Take(_host.Mouse, "the move");
        Assert.Multiple(() =>
        {
            Assert.That(move.InputType, Is.EqualTo(InputType.Move));
            Assert.That(move.Position, Is.Not.Null);
            Assert.That(move.Modifiers, Is.EqualTo(Adamantium.Multiverse.Input.ModifierKeys.Shift));
            Assert.That(move.Timestamp, Is.EqualTo(7));
            Assert.That(told, Is.EqualTo(1));
        });
    }

    // A button held as the panel goes is let go on the host: that is told too.
    [Test]
    public void AButtonLetGoAsThePanelIsLeft_IsTold()
    {
        _panel.RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Right, InputModifiers.RightMouseButton,
            default)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent
        });
        Take(_host.Mouse, "pressed");
        var told = 0;
        _universe.PointerSent += (_, _) => told++;

        _universe.ShowIn(null);
        TreeLoop.Context.Pointers.MousePointer.Capture(null);

        Take(_host.Mouse, "let go");
        Assert.That(told, Is.EqualTo(1));
    }

    // The panel gone, the game's pointer has left its UI.
    [Test]
    public void ThePanelLeft_ThePointerLeavesTheGame()
    {
        _universe.ShowIn(null);

        Assert.That(Take(_host.Mouse, "the leaving").InputType, Is.EqualTo(InputType.Leave));
    }

    // With no host to send to, nothing is told.
    [Test]
    public void AButtonWithTheHostGone_IsNotTold()
    {
        _served.Dispose();
        Assert.That(_universe.Ended.Wait(Patience), Is.True, "ended");
        var told = 0;
        _universe.PointerSent += (_, _) => told++;

        _panel.RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Right, InputModifiers.RightMouseButton,
            default)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent
        });
        TreeLoop.Context.Pointers.MousePointer.Capture(null);

        Assert.That(told, Is.EqualTo(0));
    }

    [Test]
    public void APressWithAltHeld_HoldsAltOnTheHost_BeforeTheButton()
    {
        _panel.RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Right,
            InputModifiers.LeftAlt | InputModifiers.RightMouseButton, default)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent
        });

        var alt = Take(_host.Keys, "Alt");
        var button = Take(_host.Mouse, "the button");
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        Assert.Multiple(() =>
        {
            Assert.That(alt.Key, Is.EqualTo(Keys.LeftAlt));
            Assert.That(alt.InputType, Is.EqualTo(InputType.Down));
            Assert.That(button.Button, Is.EqualTo(Adamantium.Multiverse.Input.MouseButton.Right));
            Assert.That(button.InputType, Is.EqualTo(InputType.Down));
        });
    }

    [Test]
    public async Task ThePanelResized_ResizesTheHost()
    {
        await _universe.LaunchAsync(new UniverseLaunch(), CancellationToken.None);
        Take(_host.Sizes, "the launch's size");

        _panel.Width = 250;
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        Assert.That(Take(_host.Sizes, "the new size"), Does.StartWith($"{Pixels(250)}x"));
    }

    [Test]
    public async Task APanelDrawnInFewerPixels_TellsTheHostItsOwnToo()
    {
        await _universe.LaunchAsync(new UniverseLaunch(), CancellationToken.None);
        Take(_host.Sizes, "the launch's size");

        _panel.ResolutionScale = 0.5;

        var size = Take(_host.Sizes, "the new size");
        Assert.That(size, Does.StartWith($"{Math.Round(_panel.ActualWidth * _window.MonitorPixelsPerUnit() / 2)}x"));
        Assert.That(size, Does.Contain($" shown {Pixels(_panel.ActualWidth)}x{Pixels(_panel.ActualHeight)}"));
    }

    [Test]
    public void ASurfaceTheHostShows_IsBoundToThePanel_AndLetGoOnceTheUniverseEnds()
    {
        _served.Viewer.ShowSurface(SurfaceInMemory());
        var bound = SpinWait.SpinUntil(() => _panel.Source != null, Patience);
        var source = _panel.Source;

        _served.Viewer.EndUniverse();
        var ended = _universe.Ended.Wait(Patience);

        Assert.Multiple(() =>
        {
            Assert.That(bound, Is.True, "bound");
            Assert.That(source?.MemoryPath, Is.EqualTo("frames"));
            Assert.That(ended, Is.True, "told the universe ended");
            Assert.That(_panel.Source, Is.Null, "let go of once it ended");
        });
    }

    [Test]
    public void EachFrameThePanelTakes_AsksTheHostForTheNext()
    {
        _served.Viewer.ShowSurface(SurfaceInMemory());
        Assert.That(SpinWait.SpinUntil(() => _panel.Source != null, Patience), Is.True, "bound");
        _served.Viewer.ShowFrame(7);
        Assert.That(SpinWait.SpinUntil(() => _panel.Source.Submitted == 7, Patience), Is.True, "told of frame 7");

        _panel.Source.Demand.Raise();
        var first = Take(_host.AskedFrames, "asked after the first frame taken");
        _panel.Source.Demand.Raise();
        var second = Take(_host.AskedFrames, "asked after the second");

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(8ul));
            Assert.That(second, Is.EqualTo(8ul));
        });
    }

    // Alt held in the view, then the focus taken elsewhere, where Alt is let go: the next press with Alt holds it again.
    [Test]
    public void AKeyHeldWhenThePanelLosesTheFocus_IsForgotten()
    {
        _panel.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.LeftAlt, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        });
        Take(_host.Keys, "Alt down");
        _panel.RaiseEvent(new KeyboardFocusChangedEventArgs(_panel, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });

        _panel.RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Right,
            InputModifiers.LeftAlt | InputModifiers.RightMouseButton, default)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent
        });
        TreeLoop.Context.Pointers.MousePointer.Capture(null);

        var alt = Take(_host.Keys, "Alt held again for the press");
        Assert.That(alt.Key, Is.EqualTo(Keys.LeftAlt));
    }

    // Clicked into, in the window worked in: the host hears it has the keyboard. Told as the panel HOLDS it - GotFocus
    // comes before that, and the host told then heard it had none, the game's keys going nowhere.
    [Test]
    public void ThePanelFocused_TellsTheHostItHasTheKeyboard()
    {
        _window.SetValue(WindowBase.IsActiveProperty, true);

        _panel.Focus();

        var told = false;
        while (!told && _host.Focuses.TryTake(out var hasKeyboard, Patience))
            told = hasKeyboard;

        Assert.That(told, Is.True, "the host has the keyboard");
    }

    // Whether the host went down: gone with its universe running, yes; gone after the universe ended, or let go of
    // here, no - looked at for a second, as nothing tells a "no".
    [Test]
    public void TheHostGoneWithItsUniverseRunning_WentDown()
    {
        _served.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(_universe.Ended.Wait(Patience), Is.True, "ended");
            Assert.That(_universe.HostWentDown, Is.True);
        });
    }

    [Test]
    public void TheHostGoneAfterItsUniverseEnded_DidNotGoDown()
    {
        _served.Viewer.EndUniverse();
        Assert.That(_universe.Ended.Wait(Patience), Is.True, "ended");

        _served.Dispose();

        Assert.That(SpinWait.SpinUntil(() => _universe.HostWentDown, TimeSpan.FromSeconds(1)), Is.False);
    }

    [Test]
    public void TheUniverseLetGoOf_DidNotGoDown()
    {
        _universe.Dispose();

        Assert.That(SpinWait.SpinUntil(() => _universe.HostWentDown, TimeSpan.FromSeconds(1)), Is.False);
    }

    // The host's process went away: the panel lets go of its surface, and input to the panel goes nowhere.
    [Test]
    public void TheHostGone_ThePanelLetsGoOfItsSurface_AndInputGoesNowhere()
    {
        _served.Viewer.ShowSurface(SurfaceInMemory());
        Assert.That(SpinWait.SpinUntil(() => _panel.Source != null, Patience), Is.True, "bound");

        _served.Dispose();
        var ended = _universe.Ended.Wait(Patience);
        _panel.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.W, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        });

        Assert.Multiple(() =>
        {
            Assert.That(ended, Is.True, "ended");
            Assert.That(_panel.Source, Is.Null, "let go of");
        });
    }

    // A surface the host showed before the universe was shown anywhere is bound once it is; shown nowhere again, the
    // panel lets go of it and its keys no longer reach the host.
    [Test]
    public void ShownNowhere_ThenInAPanel_ThenNowhere_ThePanelTakesTheSurfaceAndGivesItBack()
    {
        _universe.ShowIn(null);
        _served.Viewer.ShowSurface(SurfaceInMemory());
        Assert.That(SpinWait.SpinUntil(() => _universe.HasSurface, Patience), Is.True, "the surface came");
        var unshown = _panel.Source;

        _universe.ShowIn(_panel);
        var shown = _panel.Source;
        _universe.ShowIn(null);
        _panel.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.W, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        });

        Assert.Multiple(() =>
        {
            Assert.That(unshown, Is.Null, "nothing bound while shown nowhere");
            Assert.That(shown?.MemoryPath, Is.EqualTo("frames"), "bound once shown");
            Assert.That(_panel.Source, Is.Null, "let go of once shown nowhere");
            Assert.That(_universe.Panel, Is.Null);
            Assert.That(_host.Keys.TryTake(out _, TimeSpan.FromMilliseconds(300)), Is.False, "a key of a panel left");
        });
    }

    // A surface bound to one panel is not imported again by another: the host is asked for a new one, and that is bound.
    [Test]
    public void MovedToAnotherPanel_ItAsksForANewSurface_AndBindsThatOne()
    {
        _served.Viewer.ShowSurface(SurfaceInMemory("first"));
        Assert.That(SpinWait.SpinUntil(() => _panel.Source != null, Patience), Is.True, "bound to the first panel");
        var other = new RenderTargetPanel();

        _universe.ShowIn(other);
        var asked = SpinWait.SpinUntil(() => _host.NewSurfacesAsked == 1, Patience);
        var before = other.Source;
        _served.Viewer.ShowSurface(SurfaceInMemory("second"));
        var bound = SpinWait.SpinUntil(() => other.Source != null, Patience);

        Assert.Multiple(() =>
        {
            Assert.That(asked, Is.True, "a new surface asked for");
            Assert.That(before, Is.Null, "the first panel's surface not bound again");
            Assert.That(bound, Is.True, "the new one bound");
            Assert.That(other.Source?.MemoryPath, Is.EqualTo("second"));
            Assert.That(_panel.Source, Is.Null, "the first panel let go of its own");
        });
    }

    // The panel's import goes with the viewer's device, which the host's process does not hear of.
    [Test]
    public void TheViewersDeviceMadeAgain_ANewSurfaceIsAskedFor_AndBoundInThePanel()
    {
        _served.Viewer.ShowSurface(SurfaceInMemory("first"));
        Assert.That(SpinWait.SpinUntil(() => _panel.Source != null, Patience), Is.True, "bound");

        _deviceService.ChangeDevice();
        var asked = SpinWait.SpinUntil(() => _host.NewSurfacesAsked == 1, Patience);
        _served.Viewer.ShowSurface(SurfaceInMemory("second"));
        var bound = SpinWait.SpinUntil(() => _panel.Source?.MemoryPath == "second", Patience);

        Assert.Multiple(() =>
        {
            Assert.That(asked, Is.True, "a new surface asked for");
            Assert.That(bound, Is.True, "the new one bound");
        });
    }

    // Shown nowhere, it asks once it is shown.
    [Test]
    public void TheViewersDeviceMadeAgain_ShownNowhere_NothingIsAskedFor()
    {
        _served.Viewer.ShowSurface(SurfaceInMemory("frames"));
        Assert.That(SpinWait.SpinUntil(() => _panel.Source != null, Patience), Is.True, "bound");

        _universe.ShowIn(null);
        _deviceService.ChangeDevice();

        Assert.That(SpinWait.SpinUntil(() => _host.NewSurfacesAsked > 0, TimeSpan.FromMilliseconds(300)), Is.False);
    }

    [Test]
    public void LetGoOf_ItWatchesTheDeviceNoMore()
    {
        var watched = _deviceService.IsWatched;
        _universe.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(watched, Is.True, "while it lives");
            Assert.That(_deviceService.IsWatched, Is.False, "let go of");
        });
    }

    // The right button held as the universe leaves the panel: its release never reaches a listener gone, so it is sent.
    [Test]
    public void AButtonHeldAsThePanelIsLeft_IsLetGoOnTheHost()
    {
        _panel.RaiseEvent(new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Right, InputModifiers.RightMouseButton,
            default)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent
        });
        Take(_host.Mouse, "pressed");

        _universe.ShowIn(null);
        TreeLoop.Context.Pointers.MousePointer.Capture(null);

        var release = Take(_host.Mouse, "let go");
        Assert.Multiple(() =>
        {
            Assert.That(release.Button, Is.EqualTo(Adamantium.Multiverse.Input.MouseButton.Right));
            Assert.That(release.InputType, Is.EqualTo(InputType.Up));
        });
    }

    // Through the behavior in markup: bound, the universe is shown in its panel; unbound, nowhere.
    [Test]
    public void TheHostBehavior_ShowsTheUniverseItIsGiven_AndNoneOnceItIsTakenAway()
    {
        _universe.ShowIn(null);
        var other = new RenderTargetPanel();
        var behavior = new RemoteUniverseHost();
        other.Behaviors.Add(behavior);

        behavior.Universe = _universe;
        var shownIn = _universe.Panel;
        behavior.Universe = null;

        Assert.Multiple(() =>
        {
            Assert.That(shownIn, Is.SameAs(other));
            Assert.That(_universe.Panel, Is.Null);
        });
    }

    // Moved to another panel by its owner, a universe stays there when the behavior of the first lets go.
    [Test]
    public void TheHostBehavior_LeavesAUniverseMovedToAnotherPanel()
    {
        var other = new RenderTargetPanel();
        var behavior = new RemoteUniverseHost();
        other.Behaviors.Add(behavior);
        behavior.Universe = _universe;

        _universe.ShowIn(_panel);
        behavior.Universe = null;

        Assert.That(_universe.Panel, Is.SameAs(_panel));
    }

    [Test]
    public void TheCursorTheGameAsksFor_IsShownOverThePanel_AndThePanelsOwnIsBackOnceTheUniverseEnds()
    {
        _panel.Cursor = Cursors.Hand;
        _served.Viewer.ShowCursor(OutputCursor.CrossHair);
        var shown = SpinWait.SpinUntil(() => ReferenceEquals(_panel.Cursor, Cursors.Crosshair), Patience);

        _served.Viewer.EndUniverse();
        _universe.Ended.Wait(Patience);
        var putBack = SpinWait.SpinUntil(() => ReferenceEquals(_panel.Cursor, Cursors.Hand), Patience);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.True, "a crosshair over the panel");
            Assert.That(putBack, Is.True, "the panel's own cursor again");
        });
    }

    // The host tells a cursor once: a panel the universe moves to shows it too, and the one left has its own back.
    [Test]
    public void TheCursorTheGameAsksFor_GoesWithTheUniverse_ToAnotherPanel()
    {
        _served.Viewer.ShowCursor(OutputCursor.IBeam);
        SpinWait.SpinUntil(() => ReferenceEquals(_panel.Cursor, Cursors.IBeam), Patience);
        var window = PanelInRecordingWindow();
        var panel = (RenderTargetPanel)window.Content;

        _universe.ShowIn(panel);

        Assert.Multiple(() =>
        {
            Assert.That(panel.Cursor, Is.SameAs(Cursors.IBeam), "shown over the new panel");
            Assert.That(_panel.Cursor, Is.SameAs(Cursor.Default), "the one left has its own again");
        });
    }

    [Test]
    public void ACompositionOnThePanel_ReachesTheHostWithTheKeys()
    {
        _panel.RaiseEvent(new TextCompositionEventArgs("ni", 2) { RoutedEvent = Keyboard.TextCompositionChangedEvent });

        var composition = Take(_host.Keys, "the composition");
        Assert.Multiple(() =>
        {
            Assert.That(composition.InputType, Is.EqualTo(InputType.CompositionChanged));
            Assert.That(composition.Text, Is.EqualTo("ni"));
            Assert.That(composition.CursorPosition, Is.EqualTo(2));
        });
    }

    // The caret of the universe's focused text, told in the surface's pixels, is where the panel's window puts the
    // input method's windows - in its points, at the panel.
    [Test]
    public void TheCaretTheUniverseTells_ReachesThePanelsWindow_WhileThePanelHasTheKeyboard()
    {
        _window.SetValue(WindowBase.IsActiveProperty, true);
        _panel.Focus();
        var scale = (float)_window.DpiScale.X;
        var at = _panel.TranslatePoint(new Vector2<double>(0, 0), _window);

        _served.Viewer.ShowInputMethodCaret(new Rectangle<float>(20 * scale, 10 * scale, 2 * scale, 18 * scale));
        var shown = SpinWait.SpinUntil(() => _window.InputMethodCaret.Height > 0, Patience);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.True, "told the window");
            Assert.That(_window.InputMethodCaret.X, Is.EqualTo(at.X + 20).Within(0.01));
            Assert.That(_window.InputMethodCaret.Y, Is.EqualTo(at.Y + 10).Within(0.01));
            Assert.That(_window.InputMethodCaret.Height, Is.EqualTo(18).Within(0.01));
        });
    }

    [Test]
    public void ThePasswordSwitchTheUniverseTells_TurnsThePanelsWindowsInputMethodOff_AndBackOn()
    {
        var window = PanelInRecordingWindow(TreeLoop.Context);
        var panel = (RenderTargetPanel)window.Content;
        _universe.ShowIn(panel);
        window.SetValue(WindowBase.IsActiveProperty, true);
        panel.Focus();

        _served.Viewer.EnableInputMethod(false);
        var off = Take(window.InputMethodSwitches, "turned off");
        _served.Viewer.EnableInputMethod(true);
        var on = Take(window.InputMethodSwitches, "turned back on");

        Assert.Multiple(() =>
        {
            Assert.That(off, Is.False);
            Assert.That(on, Is.True);
        });
    }

    // The host gone while a password field of its universe had the focus: nothing turns it back on but the panel.
    [Test]
    public void TheHostGone_WithItsInputMethodOff_TurnsThePanelsWindowsBackOn()
    {
        var window = PanelInRecordingWindow(TreeLoop.Context);
        var panel = (RenderTargetPanel)window.Content;
        _universe.ShowIn(panel);
        window.SetValue(WindowBase.IsActiveProperty, true);
        panel.Focus();
        _served.Viewer.EnableInputMethod(false);
        Take(window.InputMethodSwitches, "turned off");

        _served.Dispose();

        Assert.That(Take(window.InputMethodSwitches, "turned back on"), Is.True);
    }

    [Test]
    public void ThePointerTheGameHolds_IsHeldByTheWindow_AndLetGoOfWhereItWasTaken()
    {
        var window = PanelInRecordingWindow();
        var panel = (RenderTargetPanel)window.Content;
        _universe.ShowIn(panel);
        var scale = window.DpiScale.X;
        var taken = panel.PointToScreen(new Vector2<double>(40, 30));

        _served.Viewer.HoldPointer(true, new Vector2<float>((float)(40 * scale), (float)(30 * scale)));
        var held = Take(window.MouseModes, "held");
        // Let go of where it was taken, wherever the host says the pointer has got to meanwhile.
        _served.Viewer.HoldPointer(false, new Vector2<float>(0, 0));
        var letGo = Take(window.MouseModes, "let go");

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.EqualTo("held"));
            Assert.That(letGo, Is.EqualTo($"let go at {taken.X},{taken.Y}"));
        });
    }

    [Test]
    public void APointerHeldAsThePanelIsLeft_IsLetGo()
    {
        var window = PanelInRecordingWindow();
        var panel = (RenderTargetPanel)window.Content;
        _universe.ShowIn(panel);
        _served.Viewer.HoldPointer(true, new Vector2<float>(10, 10));
        Take(window.MouseModes, "held");

        _universe.ShowIn(null);

        Assert.That(Take(window.MouseModes, "let go"), Does.StartWith("let go at"));
    }

    // Its tab hidden, the panel leaves the window: the window holds the pointer no more.
    [Test]
    public void APointerHeldAsThePanelLeavesTheWindow_IsLetGoByThatWindow()
    {
        var window = PanelInRecordingWindow();
        var panel = (RenderTargetPanel)window.Content;
        _universe.ShowIn(panel);
        _served.Viewer.HoldPointer(true, new Vector2<float>(10, 10));
        Take(window.MouseModes, "held");

        window.Content = null;
        WindowExtension.UpdateTree(window);

        Assert.That(Take(window.MouseModes, "let go"), Does.StartWith("let go at"));
    }

    [Test]
    public void Disposed_ItLetsGoOfTheConnection()
    {
        _universe.Dispose();

        Assert.That(_served.Completion.Wait(Patience), Is.True);
    }

    // Never imported here: nothing draws the panel.
    private static RemoteSurface SurfaceInMemory(string path = "frames") => new()
    {
        Width = 4,
        Height = 4,
        Format = PixelFormat.B8G8R8A8_UNORM,
        HandleType = SharedHandleType.HostMemory,
        Buffers = [new RemoteSurfaceBuffer(0, 64, 0, 0, 4096, 64)],
        MemoryPath = path
    };

    // A panel filling a window that writes down how it holds the mouse; in a context, its panel can take the focus.
    private static RecordingWindow PanelInRecordingWindow(IUIContext context = null)
    {
        var panel = new RenderTargetPanel { Background = Brushes.Gray };
        var window = new RecordingWindow { Width = 400, Height = 300, Content = panel };
        window.AttachContextAndInitialize(context);
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }

        return window;
    }

    private uint Pixels(double points) => (uint)Math.Round(points * _window.DpiScale.X);

    private static T Take<T>(BlockingCollection<T> collection, string what)
    {
        Assert.That(collection.TryTake(out var item, Patience), Is.True, what);
        return item;
    }
}
