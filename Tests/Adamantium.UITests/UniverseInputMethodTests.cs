using System.Linq;
using Adamantium.Core.Events;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Extensions;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>The input method between a window and the universe shown in its panel: what it composes on the panel goes to
/// the universe, and the universe's caret and its password switch come back to the panel's window - only while the panel
/// holds the keyboard.</summary>
[TestFixture]
public class UniverseInputMethodTests
{
    private Window _window;
    private RenderTargetPanel _view;
    private TextBox _aside;
    private PasswordBox _password;
    private RenderTargetUniverseOutput _output;

    [SetUp]
    public void SetUp()
    {
        // A field on the left half, the view on the right: the caret comes back past the field.
        _view = new RenderTargetPanel { Background = Brushes.Gray };
        _aside = new TextBox();
        _password = new PasswordBox();
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_view, 1);
        Grid.SetColumn(_password, 2);
        grid.Children.Add(_aside);
        grid.Children.Add(_view);
        grid.Children.Add(_password);
        _window = new Window { UIContext = TreeLoop.Context, Width = 1000, Height = 600, Content = grid };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        var events = new EventAggregator();
        _output = new RenderTargetUniverseOutput(events, new OutputContext(_view));
        _output.Input = new InputWormhole(_output, new GamepadHub(new NoGamepadBackend(), events));
    }

    [TearDown]
    public void TearDown() => _output.Dispose();

    [Test]
    public void ACompositionOnThePanel_ReachesTheUniverse()
    {
        Compose(Keyboard.TextCompositionStartedEvent, string.Empty, 0);
        Compose(Keyboard.TextCompositionChangedEvent, "ni", 2);
        Compose(Keyboard.TextCompositionEndedEvent, string.Empty, 0);
        _output.Input.Update(default);

        var events = _output.Input.KeyboardEvents;
        Assert.Multiple(() =>
        {
            Assert.That(events.Select(e => e.InputType), Is.EqualTo(new[]
            {
                InputType.CompositionStarted, InputType.CompositionChanged, InputType.CompositionEnded
            }));
            Assert.That(events[1].Text, Is.EqualTo("ni"));
            Assert.That(events[1].CursorPosition, Is.EqualTo(2));
        });
    }

    [Test]
    public void TheUniversesCaret_ReachesThePanelsWindow_WhileThePanelHasTheKeyboard()
    {
        _view.Focus();
        var scale = _output.PixelsPerPoint;
        var at = _view.TranslatePoint(new Vector2<double>(0, 0), _window);

        _output.InputMethodCaret = new Rectangle<float>(20 * scale, 10 * scale, 2 * scale, 18 * scale);
        var caret = _window.InputMethodCaret;

        Assert.Multiple(() =>
        {
            Assert.That(at.X, Is.GreaterThan(0), "the panel stands past the field");
            Assert.That(caret.X, Is.EqualTo(at.X + 20).Within(0.01), "in the window's points, at the panel");
            Assert.That(caret.Y, Is.EqualTo(at.Y + 10).Within(0.01));
            Assert.That(caret.Height, Is.EqualTo(18).Within(0.01));
        });
    }

    [Test]
    public void TheUniversesCaret_LeavesTheWindowsAlone_WhileAFieldOfTheWindowHasTheKeyboard()
    {
        _aside.Focus();
        var before = _window.InputMethodCaret;

        _output.InputMethodCaret = new Rectangle<float>(20, 10, 2, 18);

        Assert.That(_window.InputMethodCaret, Is.EqualTo(before));
    }

    [Test]
    public void TheUniversesPasswordSwitch_TurnsTheWindowsInputMethodOff_OnlyWhileThePanelHasTheKeyboard()
    {
        _view.Focus();

        _output.IsInputMethodEnabled = false;
        var offOnThePanel = _window.IsInputMethodOff;
        _aside.Focus();
        var offInTheField = _window.IsInputMethodOff;
        _view.Focus();
        var offBackOnThePanel = _window.IsInputMethodOff;
        _output.IsInputMethodEnabled = true;

        Assert.Multiple(() =>
        {
            Assert.That(offOnThePanel, Is.True);
            Assert.That(offInTheField, Is.False, "a field of the window beside it composes");
            Assert.That(offBackOnThePanel, Is.True, "the panel focused again");
            Assert.That(_window.IsInputMethodOff, Is.False, "the universe turned it back on");
        });
    }

    // A password field of the plate, then one of the window: the window's own turns it off before the panel lets go.
    [Test]
    public void APasswordFieldOfTheWindow_FocusedFromThePanelsPassword_KeepsTheInputMethodOff()
    {
        _view.Focus();
        _output.IsInputMethodEnabled = false;

        _password.Focus();
        var offInThePassword = _window.IsInputMethodOff;
        _aside.Focus();

        Assert.Multiple(() =>
        {
            Assert.That(offInThePassword, Is.True);
            Assert.That(_window.IsInputMethodOff, Is.False, "on in a plain field");
        });
    }

    private void Compose(RoutedEvent routedEvent, string text, int cursorPosition) =>
        _view.RaiseEvent(new TextCompositionEventArgs(text, cursorPosition) { RoutedEvent = routedEvent });
}
