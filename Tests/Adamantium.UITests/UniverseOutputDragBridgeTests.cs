using Adamantium.Core.Events;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A window's panel a scene is shown in, as the bridge for drags between them: a drop target under whatever the
/// app gives the panel, and the place a drag leaving the scene goes on from - ending for the scene however the window
/// ends it, Esc and the panel's going away included. A 300 by 200 panel fills the top left of a 400 by 300 window.</summary>
[TestFixture]
public class UniverseOutputDragBridgeTests
{
    private Window _window;
    private RenderTargetPanel _panel;
    private RenderTargetUniverseOutput _output;
    private MovableTestWindowRoot _scene;
    private int _ended;
    private DragDropEffects _endedWith;

    [SetUp]
    public void ShowAPanel()
    {
        _panel = new RenderTargetPanel
        {
            Width = 300, Height = 200, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        _window = new Window { Width = 400, Height = 300, Content = _panel, UIContext = TreeLoop.Context };
        for (var i = 0; i < 3; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        _output = new RenderTargetUniverseOutput(new EventAggregator(), new OutputContext(_panel));
        _output.Input = new InputWormhole(_output, new GamepadHub(new NoGamepadBackend(), null));
        _scene = new MovableTestWindowRoot { Width = 300, Height = 200, ClientWidth = 300, ClientHeight = 200 };
        _ended = 0;
        _endedWith = DragDropEffects.Copy;
    }

    [TearDown]
    public void LetGo()
    {
        Send(RawPointerEventType.Up, new Vector2<double>(390, 290), InputModifiers.None, MouseButtons.Left);
        _output.Disconnect();
    }

    [Test]
    public void Connected_ThePanelTakesDrops_ForTheScene()
    {
        _output.Connect(_scene);

        Assert.That(DragDrop.GetAllowDrop(_panel), Is.True);
        Assert.That(DragDrop.GetDropCommand(_panel), Is.Not.Null);
        Assert.That(DragDrop.GetDragOverCommand(_panel), Is.Not.Null);
    }

    [Test]
    public void WhatTheAppGivesThePanel_WinsWhileConnected_AndStaysAfter()
    {
        var own = new AdamantiumCommand<object>(_ => { });
        DragDrop.SetDropCommand(_panel, own);

        _output.Connect(_scene);
        var whileConnected = DragDrop.GetDropCommand(_panel);
        _output.Disconnect();

        Assert.That(whileConnected, Is.SameAs(own));
        Assert.That(DragDrop.GetDropCommand(_panel), Is.SameAs(own));
        Assert.That(DragDrop.GetAllowDrop(_panel), Is.False, "the bridge's own allowance goes with it");
    }

    [Test]
    public void ReleasedBeforeTheHandOverCame_TheSceneHearsNothingWasDone()
    {
        _output.Connect(_scene);

        CarryOn();

        Assert.That((_ended, _endedWith), Is.EqualTo((1, DragDropEffects.None)));
        Assert.That(TreeLoop.Context.Drag.IsDragging, Is.False);
    }

    [Test]
    public void CarriedOn_TheWindowDragsIt_UntilItEnds()
    {
        _output.Connect(_scene);
        Send(RawPointerEventType.Down, new Vector2<double>(150, 100), InputModifiers.LeftMouseButton, MouseButtons.Left);

        CarryOn();

        Assert.That(TreeLoop.Context.Drag.IsDragging, Is.True);
        Assert.That(_ended, Is.Zero);
    }

    [Test]
    public void EscAfterTheHandOver_CancelsIt_AndTheSceneHearsNothingWasDone()
    {
        _output.Connect(_scene);
        Send(RawPointerEventType.Down, new Vector2<double>(150, 100), InputModifiers.LeftMouseButton, MouseButtons.Left);
        CarryOn();

        ((IInputComponent)_window).RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Escape, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        });

        Assert.That((_ended, _endedWith), Is.EqualTo((1, DragDropEffects.None)));
        Assert.That(TreeLoop.Context.Drag.IsDragging, Is.False);
    }

    [Test]
    public void ThePanelLetGoOfTheScene_MidDrag_TheSceneHearsNothingWasDone()
    {
        _output.Connect(_scene);
        Send(RawPointerEventType.Down, new Vector2<double>(150, 100), InputModifiers.LeftMouseButton, MouseButtons.Left);
        CarryOn();

        _output.Disconnect();

        Assert.That((_ended, _endedWith), Is.EqualTo((1, DragDropEffects.None)));
    }

    private void CarryOn() =>
        _output.CarryOn(new DataPackage("apple"), DragDropEffects.Move, new DragGhostPicture(new byte[16], 2, 2, 1),
            effects =>
            {
                _ended++;
                _endedWith = effects;
            });

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers modifiers, MouseButtons changed) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, modifiers, 0) { ChangedButton = changed });
}
