using System;
using System.Collections.Generic;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

// TreeLoop.Context.Focus.Moved: every move of the focus told once it is over, wherever it went.
[TestFixture]
public class FocusMovedTests
{
    private readonly List<string> _told = [];
    private Border _from;
    private Border _to;
    private Border _further;
    private EventHandler<FocusMovedEventArgs> _onMoved;

    [SetUp]
    public void Listen()
    {
        FocusManager.Release(TreeLoop.Context.Focus.Focused);
        _from = new Border { Focusable = true, UIContext = TreeLoop.Context };
        _to = new Border { Focusable = true, UIContext = TreeLoop.Context };
        _further = new Border { Focusable = true, UIContext = TreeLoop.Context };
        _onMoved = (_, e) => _told.Add($"moved {Name(e.OldFocus)}>{Name(e.NewFocus)} {e.NavigationMethod}");
        TreeLoop.Context.Focus.Moved += _onMoved;
    }

    [TearDown]
    public void StopListening()
    {
        TreeLoop.Context.Focus.Moved -= _onMoved;
        FocusManager.Release(TreeLoop.Context.Focus.Focused);
        _told.Clear();
    }

    [Test]
    public void AMove_IsToldAfterTheElements_WithTheKeysGoingToTheNewOne()
    {
        IInputComponent keysGoTo = null;
        EventHandler<FocusMovedEventArgs> onKeys = (_, _) => keysGoTo = TreeLoop.Context.Keyboard.FocusedComponent;
        _from.LostFocus += (_, _) => _told.Add("lost");
        _to.GotFocus += (_, _) => _told.Add("got");

        FocusManager.Focus(_from, NavigationMethod.Mouse);
        TreeLoop.Context.Focus.Moved += onKeys;
        try
        {
            FocusManager.Focus(_to, NavigationMethod.Tab);
            FocusManager.Focus(_to, NavigationMethod.Tab);
        }
        finally
        {
            TreeLoop.Context.Focus.Moved -= onKeys;
        }

        Assert.That(_told, Is.EqualTo(new[] { "moved none>from Mouse", "lost", "got", "moved from>to Tab" }));
        Assert.That(keysGoTo, Is.SameAs(_to));
    }

    [Test]
    public void TheFocusLetGo_IsToldAsGoingToNone_OnceItIsGone()
    {
        IInputComponent focusedWhenTold = _from;
        EventHandler<FocusMovedEventArgs> onFocused = (_, _) => focusedWhenTold = TreeLoop.Context.Focus.Focused;
        FocusManager.Focus(_from);
        TreeLoop.Context.Focus.Moved += onFocused;
        try
        {
            FocusManager.Release(_from);
        }
        finally
        {
            TreeLoop.Context.Focus.Moved -= onFocused;
        }

        Assert.That(_told[^1], Is.EqualTo("moved from>none Unspecified"));
        Assert.That(focusedWhenTold, Is.Null);
    }

    [Test]
    public void TheWindowLeft_IsToldWhileItIsBeingLeft()
    {
        var leaving = false;
        EventHandler<FocusMovedEventArgs> onLeaving = (_, e) => leaving = e.NewFocus == null && TreeLoop.Context.Focus.IsLeavingWindow;
        FocusManager.Focus(_from);
        TreeLoop.Context.Focus.Moved += onLeaving;
        try
        {
            FocusManager.LeaveWindow(_from);
        }
        finally
        {
            TreeLoop.Context.Focus.Moved -= onLeaving;
        }

        Assert.That(leaving, Is.True, "The focus comes back when the window is active again.");
    }

    [Test]
    public void AMoveAnElementMakesOnAgain_IsToldOnce()
    {
        _to.GotFocus += (_, _) => FocusManager.Focus(_further);

        FocusManager.Focus(_to);

        Assert.That(_told, Is.EqualTo(new[] { "moved to>further Unspecified" }),
            "The move to the element that passed the focus on is over before it is told.");
    }

    [Test]
    public void ThePopupsContent_IsInTheWindowThatShowsIt()
    {
        // Where a control's template puts it: in the window's tree, its content shown on the window's layer.
        var field = new Border { Focusable = true, UIContext = TreeLoop.Context };
        var popup = new Adamantium.UI.Controls.Popup { Child = new Border { Child = field } };
        var window = new Adamantium.UI.Controls.Window { Content = new Border { Child = popup } };
        popup.PlacementTarget = window;
        popup.IsOpen = true;
        try
        {
            Assert.That(FocusManager.WindowOf(field), Is.SameAs(window));
            Assert.That(FocusManager.WindowOf(_from), Is.SameAs(_from), "In no window, itself.");
        }
        finally
        {
            popup.IsOpen = false;
            window.Close();
        }
    }

    private string Name(IInputComponent element) =>
        element == null ? "none"
        : ReferenceEquals(element, _from) ? "from"
        : ReferenceEquals(element, _to) ? "to"
        : ReferenceEquals(element, _further) ? "further"
        : "other";
}
