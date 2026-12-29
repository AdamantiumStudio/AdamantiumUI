using System;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Extensions;
using Adamantium.UITests.Printing;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What the OS is told when it is about to begin a drag by itself, as iPadOS does: what the press there would
/// carry, and only of a source that lets its data out of the application. A 200-square source fills a window.</summary>
[TestFixture]
public class SystemDragTests
{
    private static readonly Vector2<double> Inside = new(50, 50);

    private Window _window;
    private Border _source;

    private static IDragSession Drag => TreeLoop.Context.Drag;

    [SetUp]
    public void SetUp()
    {
        _source = new Border { Width = 200, Height = 200, Background = Brushes.Gray };
        _window = new Window { Width = 200, Height = 200, Content = _source, UIContext = TreeLoop.Context };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        DragDrop.SetDragData(_source, "Item 42");
        DragDrop.SetAllowDrag(_source, true);
        DragDrop.SetAllowExternalDrag(_source, true);
    }

    // The session is its context's, shared by the tests.
    [TearDown]
    public void TearDown()
    {
        LetGo();
        PointerInput.Release(_source);
    }

    [Test]
    public void ASourcePressed_IsOffered_WithWhatItCarries()
    {
        Press();

        Assert.That(Drag.TryOfferToSystem(_window, out var offer), Is.True);
        Assert.That(offer.Source, Is.SameAs(_source));
        Assert.That(offer.Data.Get<string>(), Is.EqualTo("Item 42"));
        Assert.That(Drag.IsDragging, Is.False, "it is only lifted: the user may let it go again");
    }

    // The system takes what is carried as it lifts it: what the source adds as the drag starts has to be there by then.
    [Test]
    public void TheSourceIsToldFirst_AndTheOfferHasWhatItAdds()
    {
        var started = new RecordingCommand();
        DragDrop.SetDragStartedCommand(_source, started);
        Press();

        Drag.TryOfferToSystem(_window, out var offer);

        Assert.That(started.Parameter, Is.InstanceOf<DragDropEventArgs>());
        Assert.That(((DragDropEventArgs)started.Parameter).Data, Is.SameAs(offer.Data));
    }

    [Test]
    public void WhatWasLiftedAndLetGoOf_EndsWithNothingDone()
    {
        var completed = new RecordingCommand();
        DragDrop.SetDragCompletedCommand(_source, completed);
        Press();
        Drag.TryOfferToSystem(_window, out var offer);
        LetGo();
        Assert.That(completed.Parameter, Is.Null, "the system may carry it yet");

        Drag.TakeBack(offer);

        Assert.That(((DragDropEventArgs)completed.Parameter).Effects, Is.EqualTo(DragDropEffects.None));
        Assert.That(Drag.HandToSystem(offer), Is.False, "it is offered no longer");
    }

    [Test]
    public void TheNextPress_TakesAnOfferBack()
    {
        var completed = new RecordingCommand();
        DragDrop.SetDragCompletedCommand(_source, completed);
        Press();
        Drag.TryOfferToSystem(_window, out _);
        LetGo();

        Press();

        Assert.That(completed.Parameter, Is.Not.Null);
    }

    // Asked again only as the drag moves: a drop right after it came over a target goes by the first answer.
    [Test]
    public void OnTheTreesOwnThread_TheFirstAnswerIsAlreadyOfThePoint()
    {
        DragDrop.SetAllowDrop(_source, true);
        DragDrop.SetDropCommand(_source, new RecordingCommand());
        TreeLoop.Context.Dispatcher.Drain();

        var answer = Drag.DragOver(_window, new DataPackage("carried"), new PixelPoint(50, 50), DragDropEffects.Copy);
        Drag.DragLeave(_window);
        TreeLoop.Context.Dispatcher.Drain();

        Assert.That(answer, Is.EqualTo(DragDropEffects.Copy));
    }

    // Asked within a call of the OS's, which no exception may leave through.
    [Test]
    public void ATargetThatFails_TakesNothing()
    {
        DragDrop.SetAllowDrop(_source, true);
        _source.AddHandler(DragDropEvents.DragEnterEvent, new DragDropEventHandler(Fail));
        TreeLoop.Context.Dispatcher.Drain();

        var answer = Drag.DragOver(_window, new DataPackage("carried"), new PixelPoint(50, 50), DragDropEffects.Copy);
        Drag.DragLeave(_window);
        TreeLoop.Context.Dispatcher.Drain();

        Assert.That(answer, Is.EqualTo(DragDropEffects.None));
    }

    // With the other hand, while a drag of the application's own goes on.
    [Test]
    public void ADragBesideOurs_IsNotTaken_AndOursKeepsItsData()
    {
        var completed = new RecordingCommand();
        DragDrop.SetDragCompletedCommand(_source, completed);
        DragDrop.SetAllowDrop(_source, true);
        DragDrop.DoDragDrop(_source, "ours");

        var answer = Drag.DragOver(_window, new DataPackage("foreign"), new PixelPoint(50, 50), DragDropEffects.Copy);
        Drag.DragLeave(_window);
        TreeLoop.Context.Dispatcher.Drain();
        PointerInput.Release(_source);

        Assert.That(answer, Is.EqualTo(DragDropEffects.None));
        Assert.That(((DragDropEventArgs)completed.Parameter).Data.Get<string>(), Is.EqualTo("ours"));
    }

    private static void Fail(object sender, DragDropEventArgs e) => throw new InvalidOperationException();

    [Test]
    public void WhatTheSystemLifted_IsNotCarriedHereToo()
    {
        Press();
        Drag.TryOfferToSystem(_window, out _);
        Send(RawPointerEventType.Move, new Vector2<double>(50, 150), InputModifiers.LeftMouseButton);

        Assert.That(Drag.IsDragging, Is.False);
    }

    [Test]
    public void APressInAnotherWindow_IsNotOffered()
    {
        Press();

        Assert.That(Drag.TryOfferToSystem(new Window { UIContext = TreeLoop.Context }, out _), Is.False);
    }

    [Test]
    public void ASourceForTheApplicationAlone_IsNotOffered()
    {
        DragDrop.SetAllowExternalDrag(_source, false);
        Press();

        Assert.That(Drag.TryOfferToSystem(_window, out _), Is.False);
    }

    [Test]
    public void WithNothingPressed_ThereIsNothingToOffer()
    {
        Press();
        LetGo();

        Assert.That(Drag.TryOfferToSystem(_window, out _), Is.False);
    }

    [Test]
    public void ADragOfTheApplicationsOwn_IsNotOfferedToo()
    {
        DragDrop.DoDragDrop(_source, "carried");

        Assert.That(Drag.TryOfferToSystem(_window, out _), Is.False);
    }

    // The system calls the press off first; with none to carry it on, the session must be free again.
    [Test]
    public void AnOfferNoSystemCarries_LeavesTheSessionFree()
    {
        Press();
        Drag.TryOfferToSystem(_window, out var offer);
        LetGo();

        Assert.That(Drag.HandToSystem(offer), Is.False);
        Assert.That(Drag.IsDragging, Is.False);
        Assert.That(DragDrop.DoDragDrop(_source, "next"), Is.True);
    }

    private void Press() => Send(RawPointerEventType.Down, Inside, InputModifiers.LeftMouseButton, MouseButtons.Left);

    private void LetGo() => Send(RawPointerEventType.Up, Inside, InputModifiers.None, MouseButtons.Left);

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers held,
        MouseButtons changed = MouseButtons.None) => TreeLoop.Context.Pointers.ProcessEvent(
        new RawPointerEventArgs(type, _window, at, held, 0) { ChangedButton = changed });
}
