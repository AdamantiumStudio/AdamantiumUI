using System;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A menu whose opening command is asynchronous opens once the command has ended, where it was last asked for.</summary>
[TestFixture]
public class ContextMenuWaitsForItsCommandTests
{
    private Window _window;
    private Grid _target;
    private ContextMenu _menu;

    [SetUp]
    public void SetUp()
    {
        _menu = new ContextMenu { Items = { new MenuItem { Header = "Copy" } } };
        _target = new Grid { Width = 200, Height = 100, ContextMenu = _menu };
        _window = new Window { Width = 400, Height = 300, Content = _target, UIContext = TreeLoop.Context };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }
    }

    [TearDown]
    public void TearDown() => _menu.IsOpen = false;

    private static ControlTemplate CardTemplate() => new(() =>
    {
        var popup = new Popup
        {
            ChildTemplate = new ControlTemplate(() =>
            {
                var presenter = new ItemsPresenter();
                var card = new TemplateResult { RootComponent = presenter };
                card.RegisterName("PART_ItemsPresenter", presenter);
                return card;
            })
        };
        var grid = new Grid { Children = { popup } };
        var result = new TemplateResult { RootComponent = grid };
        result.RegisterName("PART_Popup", popup);
        return result;
    });

    [Test]
    public void TheMenu_OpensOnceItsCommandEnded()
    {
        var ready = new TaskCompletionSource();
        _menu.OpeningCommand = new AdamantiumAsyncCommand(_ => ready.Task);

        _menu.Open(_target, new Vector2<double>(30, 20));
        var before = _menu.IsOpen;
        ready.SetResult();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False, "its rows are not there yet");
            Assert.That(_menu.IsOpen, Is.True);
            Assert.That(_menu.HorizontalOffset, Is.EqualTo(30));
        });
    }

    [Test]
    public void ACommandThatEndsAtOnce_OpensTheMenuAtOnce()
    {
        _menu.OpeningCommand = new AdamantiumAsyncCommand(_ => Task.CompletedTask);

        _menu.Open(_target);

        Assert.That(_menu.IsOpen, Is.True);
    }

    [Test]
    public void AskedForAgainMeanwhile_TheMenuOpensWhereItWasAskedForLast()
    {
        var runs = new[] { new TaskCompletionSource(), new TaskCompletionSource() };
        var run = 0;
        _menu.OpeningCommand = new AdamantiumAsyncCommand(_ => runs[run++].Task, allowsConcurrentRuns: true);

        _menu.Open(_target, new Vector2<double>(10, 10));
        _menu.Open(_target, new Vector2<double>(90, 50));
        runs[0].SetResult();
        var afterFirst = _menu.IsOpen;
        runs[1].SetResult();

        Assert.Multiple(() =>
        {
            Assert.That(afterFirst, Is.False, "the rows of a point left behind");
            Assert.That(_menu.IsOpen, Is.True);
            Assert.That(_menu.HorizontalOffset, Is.EqualTo(90));
        });
    }

    [Test]
    public void AskedForWhileItsOnlyRunLasts_TheMenuStillWaitsForIt()
    {
        var ready = new TaskCompletionSource();
        _menu.OpeningCommand = new AdamantiumAsyncCommand(_ => ready.Task);

        _menu.Open(_target, new Vector2<double>(10, 10));
        _menu.Open(_target, new Vector2<double>(90, 50));
        var before = _menu.IsOpen;
        ready.SetResult();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(_menu.IsOpen, Is.True);
        });
    }

    [Test]
    public void ItsTargetGoneMeanwhile_TheMenuStaysShut()
    {
        var ready = new TaskCompletionSource();
        _menu.OpeningCommand = new AdamantiumAsyncCommand(_ => ready.Task);

        _menu.Open(_target);
        _window.Content = null;
        WindowExtension.UpdateTree(_window);
        ready.SetResult();

        Assert.That(_menu.IsOpen, Is.False);
    }

    [Test]
    public void OpenedFromTheKeyboard_TheWaitingMenuStillTakesIt()
    {
        var ready = new TaskCompletionSource();
        _menu.Template = CardTemplate();
        _menu.OpeningCommand = new AdamantiumAsyncCommand(_ => ready.Task);

        ((IContextMenu)_menu).OpenFromKeyboard(_target, new Vector2<double>(5, 5));
        _menu.MoveKeyboardInsideWhenReady();
        ready.SetResult();
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
            _window.PopupLayer.UpdateLayout(new Size<double>(400, 300));
        }

        Assert.That(TreeLoop.Context.Keyboard.FocusedComponent, Is.SameAs(_menu.Items[0]));
    }
}
