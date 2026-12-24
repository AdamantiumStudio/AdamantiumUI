using System;
using System.Threading;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Space held on a repeat button repeats as a mouse button held on it does, and stops with the key or the focus.</summary>
[TestFixture]
public class RepeatButtonKeyTests
{
    private RepeatButton _button;
    private RepeatButton _other;
    private int _clicks;

    [SetUp]
    public void Show()
    {
        _button = new RepeatButton { Delay = 20, Interval = 10 };
        _other = new RepeatButton();
        _clicks = 0;
        _button.Click += (_, _) => _clicks++;
        var stack = new StackPanel { Children = { _button, _other } };
        var window = new Window { UIContext = TreeLoop.Context, Width = 300, Height = 200, Content = stack };
        WindowExtension.UpdateTree(window);
        _button.Focus();
    }

    [Test]
    public void HeldSpace_Repeats_UntilItIsLetGo()
    {
        Send(Keyboard.KeyDownEvent);
        var atOnce = _clicks;
        Wait(() => _clicks >= 4);
        var held = _clicks;
        Send(Keyboard.KeyUpEvent);
        var letGo = _clicks;
        Wait(() => false, 100);

        Assert.Multiple(() =>
        {
            Assert.That(atOnce, Is.EqualTo(1), "the press itself");
            Assert.That(held, Is.GreaterThanOrEqualTo(4));
            Assert.That(_clicks, Is.EqualTo(letGo), "nothing after the key is up");
        });
    }

    [Test]
    public void TheFocusGone_EndsThePress()
    {
        Send(Keyboard.KeyDownEvent);
        _other.Focus();
        var gone = _clicks;
        Wait(() => false, 100);

        Assert.Multiple(() =>
        {
            Assert.That(_button.IsPressed, Is.False);
            Assert.That(_clicks, Is.EqualTo(gone));
        });
    }

    private void Send(RoutedEvent happened) => _button.RaiseEvent(
        new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Space, InputModifiers.None, 0) { RoutedEvent = happened });

    private static void Wait(Func<bool> done, int milliseconds = 2000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (!done() && DateTime.UtcNow < end)
        {
            TreeLoop.Context.Dispatcher.Drain();
            Thread.Sleep(5);
        }
    }
}
