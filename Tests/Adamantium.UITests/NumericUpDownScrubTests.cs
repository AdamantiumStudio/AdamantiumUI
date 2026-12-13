using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A number dragged sideways - scrubbed - and let go: it lets go of the pointer too, so the next number can be
/// dragged. Two boxes, 200 wide and 30 high, one under the other at the top of a window.</summary>
[TestFixture]
public class NumericUpDownScrubTests
{
    private Window _window;
    private NumericUpDown[] _boxes;

    [SetUp]
    public void SetUp()
    {
        _boxes = [Box(), Box()];
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        column.Children.Add(_boxes[0]);
        column.Children.Add(_boxes[1]);
        _window = new Window { Width = 300, Height = 200, Content = column };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }
    }

    [TearDown]
    public void TearDown()
    {
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        TreeLoop.Context.Cursors.OverrideCursor = null;
    }

    // A part holding the pointer as the middle button goes down - its text, being selected - gives it up to the drag,
    // told here as the control's own loss: the drag goes on, and the text is selected no more.
    [Test]
    public void TextBeingSelectedAsTheScrubBegins_GivesItThePointer()
    {
        var text = (TextBox)_boxes[0].GetTemplateChild("PART_TextBox");
        text.Text = "123456";
        Send(RawPointerEventType.Down, new Vector2<double>(2, 15), InputModifiers.LeftMouseButton, MouseButtons.Left);
        var selecting = TreeLoop.Context.Pointers.MousePointer.Captured;
        Scrub(15);
        Send(RawPointerEventType.Up, new Vector2<double>(180, 15), InputModifiers.None, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(2, 15), InputModifiers.None);

        Assert.Multiple(() =>
        {
            Assert.That(selecting, Is.InstanceOf<TextPresenter>(), "the text was being selected");
            Assert.That(_boxes[0].Value, Is.GreaterThan(10), "scrubbed the whole way, not one move");
            Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.Null, "and let go");
            Assert.That(text.SelectionLength, Is.Zero, "a hover after it selects nothing");
        });
    }

    // The left button is the text's: a drag with it selects and leaves the number alone.
    [Test]
    public void ALeftButtonDrag_SelectsTheText()
    {
        var text = (TextBox)_boxes[0].GetTemplateChild("PART_TextBox");
        _boxes[0].Value = 12;
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        Send(RawPointerEventType.Down, new Vector2<double>(1, 15), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(100, 15), InputModifiers.LeftMouseButton);
        Send(RawPointerEventType.Up, new Vector2<double>(100, 15), InputModifiers.None, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(text.SelectionLength, Is.EqualTo(2));
            Assert.That(_boxes[0].Value, Is.EqualTo(12));
        });
    }

    // A trackpad has no middle button: the left one with Option (Alt) held scrubs, and its release ends the scrub with
    // Option let go of first.
    [Test]
    public void ALeftButtonDragWithOption_Scrubs_AndItsReleaseEndsIt()
    {
        _boxes[0].Value = 5;
        Send(RawPointerEventType.Down, new Vector2<double>(100, 15), InputModifiers.LeftMouseButton | InputModifiers.LeftAlt,
            MouseButtons.Left);
        for (var x = 110; x <= 180; x += 10)
        {
            Send(RawPointerEventType.Move, new Vector2<double>(x, 15), InputModifiers.LeftMouseButton);
        }

        Send(RawPointerEventType.Up, new Vector2<double>(180, 15), InputModifiers.None, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(_boxes[0].Value, Is.GreaterThan(5), "scrubbed");
            Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.Null, "and let go");
        });
    }

    // An Option-click that does not drag is still a click: on a step button it steps.
    [Test]
    public void AnOptionClickOnAStepButton_Steps()
    {
        var increase = (RepeatButton)_boxes[0].GetTemplateChild("PART_Increase");
        increase.Visibility = Visibility.Visible;
        increase.Width = 40;
        increase.HorizontalAlignment = HorizontalAlignment.Right;
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        Send(RawPointerEventType.Down, new Vector2<double>(170, 15), InputModifiers.LeftMouseButton | InputModifiers.LeftAlt,
            MouseButtons.Left);
        Send(RawPointerEventType.Up, new Vector2<double>(170, 15), InputModifiers.LeftAlt, MouseButtons.Left);

        Assert.That(_boxes[0].Value, Is.EqualTo(6), "stepped, not taken for a scrub");
    }

    // The press is the box's alone: a canvas or a scroll area around it, which pans on the same button, never hears it.
    [Test]
    public void TheScrubsPress_ReachesNothingAround()
    {
        var heard = 0;
        _window.AddHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler((_, _) => heard++));

        Send(RawPointerEventType.Down, new Vector2<double>(100, 15), InputModifiers.MiddleMouseButton, MouseButtons.Middle);

        Assert.Multiple(() =>
        {
            Assert.That(heard, Is.Zero);
            Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.SameAs(_boxes[0]), "held from the press on");
        });
    }

    [Test]
    public void ANumberScrubbedAndLetGo_LetsGoOfThePointer_AndTheNextOneScrubs()
    {
        Scrub(15);
        var held = TreeLoop.Context.Pointers.MousePointer.Captured;
        Scrub(45);

        Assert.Multiple(() =>
        {
            Assert.That(_boxes[0].Value, Is.GreaterThan(5), "the first was scrubbed");
            Assert.That(held, Is.Null, "let go, it holds the pointer no more");
            Assert.That(_boxes[1].Value, Is.GreaterThan(5), "and the next one scrubs");
        });
    }

    // The pointer taken away mid-drag - another window, Alt+Tab - ends the drag there: moves after it change nothing.
    [Test]
    public void APointerTakenAwayMidScrub_EndsIt()
    {
        Send(RawPointerEventType.Down, new Vector2<double>(100, 15), InputModifiers.MiddleMouseButton, MouseButtons.Middle);
        Send(RawPointerEventType.Move, new Vector2<double>(120, 15), InputModifiers.MiddleMouseButton);
        var scrubbed = _boxes[0].Value;

        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        Send(RawPointerEventType.Move, new Vector2<double>(180, 15), InputModifiers.MiddleMouseButton);

        Assert.Multiple(() =>
        {
            Assert.That(scrubbed, Is.GreaterThan(5), "it was scrubbing");
            Assert.That(_boxes[0].Value, Is.EqualTo(scrubbed), "and stopped where the pointer was taken");
        });
    }

    // 0.1 is not a double: twelve of its steps made 1.2000000000000002.
    [Test]
    public void AStepThatIsNotADouble_IsSnappedToTheNumberItReads()
    {
        _boxes[0].SmallChange = 0.1;
        _boxes[0].SnapsToSmallChange = true;
        _boxes[0].Value = 1;

        Send(RawPointerEventType.Down, new Vector2<double>(100, 15), InputModifiers.MiddleMouseButton, MouseButtons.Middle);
        Send(RawPointerEventType.Move, new Vector2<double>(108, 15), InputModifiers.MiddleMouseButton);
        Send(RawPointerEventType.Up, new Vector2<double>(108, 15), InputModifiers.None, MouseButtons.Middle);

        Assert.That(_boxes[0].Value, Is.EqualTo(1.2));
    }

    // A hand drifting with a step button held: the press is the button's, not the start of a drag.
    [Test]
    public void APressOnAStepButton_StartsNoScrub()
    {
        var increase = (RepeatButton)_boxes[0].GetTemplateChild("PART_Increase");
        increase.Visibility = Visibility.Visible;
        increase.Width = 40;
        increase.HorizontalAlignment = HorizontalAlignment.Right;
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        Send(RawPointerEventType.Down, new Vector2<double>(170, 15), InputModifiers.LeftMouseButton, MouseButtons.Left);
        var stepped = _boxes[0].Value;
        Send(RawPointerEventType.Move, new Vector2<double>(195, 15), InputModifiers.LeftMouseButton);
        var drifted = _boxes[0].Value;
        Send(RawPointerEventType.Up, new Vector2<double>(195, 15), InputModifiers.None, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(stepped, Is.EqualTo(6), "the button stepped");
            Assert.That(drifted, Is.EqualTo(6), "and the drift dragged nothing");
        });
    }

    // A finger and a pen have no middle button: their touch drags the number.
    [TestCase(PointerType.Touch)]
    [TestCase(PointerType.Pen)]
    public void AFingerOrAPen_ScrubsWithItsTouch(PointerType type)
    {
        const uint id = 140;
        Contact(RawPointerEventType.Down, 100);
        for (var x = 110; x <= 180; x += 10)
        {
            Contact(RawPointerEventType.Move, x);
        }

        var held = TreeLoop.Context.Pointers.Pointers.First(p => p.Id == id).Captured;
        Contact(RawPointerEventType.Up, 180);
        var left = TreeLoop.Context.Pointers.Pointers.FirstOrDefault(p => p.Id == id)?.Captured;
        Contact(RawPointerEventType.Cancel, 180);

        Assert.Multiple(() =>
        {
            Assert.That(_boxes[0].Value, Is.GreaterThan(10));
            Assert.That(held, Is.SameAs(_boxes[0]));
            Assert.That(left, Is.Null, "let go, it holds the pointer no more");
            Assert.That(_boxes[0].IsInteracting, Is.False);
        });

        void Contact(RawPointerEventType kind, double x) =>
            TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(kind, _window, new Vector2<double>(x, 15), InputModifiers.None, 0)
            {
                PointerId = id,
                PointerType = type,
                IsPrimary = true,
                Properties = new PointerPointProperties
                {
                    Pressure = 0.5f,
                    IsLeftButtonPressed = kind is RawPointerEventType.Down or RawPointerEventType.Move
                }
            });
    }

    private void Scrub(double y)
    {
        Send(RawPointerEventType.Down, new Vector2<double>(100, y), InputModifiers.MiddleMouseButton, MouseButtons.Middle);
        for (var x = 110; x <= 180; x += 10)
        {
            Send(RawPointerEventType.Move, new Vector2<double>(x, y), InputModifiers.MiddleMouseButton);
        }

        Send(RawPointerEventType.Up, new Vector2<double>(180, y), InputModifiers.None, MouseButtons.Middle);
    }

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers modifiers,
        MouseButtons changed = MouseButtons.None) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, modifiers, 0) { ChangedButton = changed });

    private static NumericUpDown Box() => new()
    {
        Width = 200, Height = 30, Minimum = 0, Maximum = 100, Value = 5, SmallChange = 1, IsDragScrubEnabled = true,
        Template = Template()
    };

    // The text box as a theme makes it: its text on a presenter, which takes the pointer as text is selected.
    private static ControlTemplate Template() => new(() =>
    {
        var grid = new Grid();
        var text = new TextBox { Template = TextTemplate() };
        // The buttons out of the way: the press lands on the text, as on a theme's.
        var increase = new RepeatButton { Visibility = Visibility.Collapsed };
        var decrease = new RepeatButton { Visibility = Visibility.Collapsed };
        grid.Children.Add(text);
        grid.Children.Add(increase);
        grid.Children.Add(decrease);
        var result = new TemplateResult { RootComponent = grid };
        result.RegisterName("PART_TextBox", text);
        result.RegisterName("PART_Increase", increase);
        result.RegisterName("PART_Decrease", decrease);
        return result;
    });

    private static ControlTemplate TextTemplate() => new(() =>
    {
        var presenter = new TextPresenter();
        var scrolled = new ScrollContentPresenter { Content = presenter };
        var viewer = new ScrollViewer
        {
            Template = new ControlTemplate(() =>
            {
                var inner = new TemplateResult { RootComponent = scrolled };
                inner.RegisterName("PART_ScrollContentPresenter", scrolled);
                return inner;
            })
        };
        var result = new TemplateResult { RootComponent = viewer };
        result.RegisterName("PART_ContentHost", viewer);
        result.RegisterName("PART_TextPresenter", presenter);
        return result;
    });
}
