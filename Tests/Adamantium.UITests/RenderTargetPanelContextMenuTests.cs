using System;
using System.Collections.Generic;
using Adamantium.Core.Commands;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Extensions;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>The right button on a picture that turns its camera while held: a click opens the panel's context menu, a
/// drag that turned the camera does not - and the universe hears the release either way.</summary>
[TestFixture]
public class RenderTargetPanelContextMenuTests
{
    private Window _window;
    private RenderTargetPanel _panel;
    private ContextMenu _menu;

    [SetUp]
    public void SetUp()
    {
        _menu = new ContextMenu { Items = { new MenuItem { Header = "Go to Here" } } };
        _panel = new RenderTargetPanel { Width = 200, Height = 100, MouseLookMode = MouseLookMode.Drag, ContextMenu = _menu };
        _window = new Window { Width = 400, Height = 300, Content = _panel, UIContext = TreeLoop.Context };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }
    }

    [TearDown]
    public void TearDown()
    {
        _menu.IsOpen = false;
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
    }

    [Test]
    public void ARightClick_OpensTheMenu()
    {
        RightDown(50, 50);
        RightUp(50, 50);

        Assert.That(_menu.IsOpen, Is.True);
    }

    [Test]
    public void ARightDragThatTurnedTheCamera_OpensNoMenu()
    {
        RightDown(50, 50);
        Drag(80, 50);
        Look(30, 0);
        RightUp(80, 50);

        Assert.That(_menu.IsOpen, Is.False);
    }

    [Test]
    public void AHandShakingUnderTheDragThreshold_StillClicks()
    {
        RightDown(50, 50);
        Drag(52, 49);
        RightUp(52, 49);

        Assert.That(_menu.IsOpen, Is.True);
    }

    [Test]
    public void ATurnBackToWhereItStarted_IsStillATurn()
    {
        RightDown(50, 50);
        Drag(70, 50);
        Look(-20, 0);
        RightUp(50, 50);

        Assert.That(_menu.IsOpen, Is.False);
    }

    [TestCase(2, true)]
    [TestCase(20, false)]
    public void WhereThePanelAlwaysLooks_ARightClickIsToldByHowFarTheMouseWent(double moved, bool opens)
    {
        _panel.MouseLookMode = MouseLookMode.Continuous;

        RightDown(50, 50);
        Look(moved, 0);
        RightUp(50, 50);

        Assert.That(_menu.IsOpen, Is.EqualTo(opens));
    }

    [Test]
    public void ARightDragWithNoMouseLook_OpensNoMenu()
    {
        _panel.MouseLookMode = MouseLookMode.None;

        RightDown(50, 50);
        Drag(90, 50);
        RightUp(90, 50);

        Assert.That(_menu.IsOpen, Is.False);
    }

    [Test]
    public void TheUniverse_HearsTheReleaseOfATurn()
    {
        var universe = new HeardInput();
        using var listener = new UniverseInputListener(_panel, universe);

        RightDown(50, 50);
        Drag(80, 50);
        Look(30, 0);
        RightUp(80, 50);

        Assert.That(universe.Mouse, Has.Some.Matches<MouseInput>(input =>
            input.InputType == InputType.Up && input.Button == Adamantium.Multiverse.Input.MouseButton.Right));
    }

    [Test]
    public void TheUniverse_HearsTheReleaseOfAClickThatOpenedTheMenu()
    {
        var universe = new HeardInput();
        using var listener = new UniverseInputListener(_panel, universe);

        RightDown(50, 50);
        RightUp(50, 50);

        Assert.Multiple(() =>
        {
            Assert.That(_menu.IsOpen, Is.True);
            Assert.That(universe.Mouse, Has.Some.Matches<MouseInput>(input =>
                input.InputType == InputType.Up && input.Button == Adamantium.Multiverse.Input.MouseButton.Right));
        });
    }

    [Test]
    public void AClickOnAButtonLaidOnThePicture_IsNotTheUniverses()
    {
        var button = new Button
        {
            Width = 40, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        _panel.Children.Add(button);
        for (var i = 0; i < 3; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        var universe = new HeardInput();
        using var listener = new UniverseInputListener(_panel, universe);
        var at = button.TranslatePoint(new Vector2<double>(10, 10), _window);

        Send(RawPointerEventType.Down, at.X, at.Y, InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Up, at.X, at.Y, InputModifiers.None, MouseButtons.Left);

        Assert.That(universe.Mouse, Has.None.Matches<MouseInput>(input => input.InputType is InputType.Down or InputType.Up));
    }

    [Test]
    public void TheMenusOpeningCommand_IsToldWhereItOpens()
    {
        ContextMenuOpeningEventArgs told = null;
        _menu.OpeningCommand = new Told(e => told = e as ContextMenuOpeningEventArgs);

        RightDown(60, 40);
        RightUp(60, 40);

        Assert.Multiple(() =>
        {
            Assert.That(told?.Target, Is.SameAs(_panel));
            Assert.That(told?.Point, Is.EqualTo(_window.TranslatePoint(new Vector2<double>(60, 40), _panel)));
        });
    }

    private void RightDown(double x, double y) =>
        Send(RawPointerEventType.Down, x, y, InputModifiers.RightMouseButton, MouseButtons.Right);

    private void RightUp(double x, double y) =>
        Send(RawPointerEventType.Up, x, y, InputModifiers.None, MouseButtons.Right);

    private void Drag(double x, double y) =>
        Send(RawPointerEventType.Move, x, y, InputModifiers.RightMouseButton);

    private void Look(double x, double y) =>
        TreeLoop.Context.Pointers.ProcessDelta(new RawMouseDeltaEventArgs(new Vector2<double>(x, y), _window,
            InputModifiers.RightMouseButton, 0));

    private void Send(RawPointerEventType type, double x, double y, InputModifiers modifiers,
        MouseButtons changed = MouseButtons.None) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, new Vector2<double>(x, y), modifiers, 0)
        {
            ChangedButton = changed
        });

    private sealed class Told(Action<object> run) : ICommand
    {
        public bool CanExecute(object parameter = null) => true;
        public void Execute(object parameter = null) => run(parameter);
        public event EventHandler CanExecuteChanged;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class HeardInput : IUniverseInputTarget
    {
        public List<MouseInput> Mouse { get; } = [];
        public float PixelsPerPoint => 1;
        public bool TakesKeyboard => false;
        public bool IsKeyboardTakenInside => false;
        public bool IsKeyDown(Keys key) => false;
        public bool IsUniverseInput(RoutedEventArgs e) => true;
        public bool SpendsKey(KeyEventArgs e) => false;
        public void TakeKeyboardInput(KeyboardInput input) { }
        public void TakeMouseInput(MouseInput input) => Mouse.Add(input);
        public void TakeGestureInput(GestureInput input) { }
        public void TakeText(string text) { }
    }
}
