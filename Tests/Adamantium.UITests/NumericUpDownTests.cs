using System.Globalization;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>
/// The value side of the NumericUpDown: what a step does, what the box says the value is, and where both stop. Built on
/// a hand-made template - the theme decides where the buttons SIT, which is a layout question and not one of these.
/// </summary>
[TestFixture]
public class NumericUpDownTests
{
    private static ControlTemplate Template() => new(() =>
    {
        var grid = new Grid();
        var text = new TextBox();
        var increase = new RepeatButton();
        var decrease = new RepeatButton();
        grid.Children.Add(text);
        grid.Children.Add(increase);
        grid.Children.Add(decrease);

        var result = new TemplateResult { RootComponent = grid };
        result.RegisterName("PART_TextBox", text);
        result.RegisterName("PART_Increase", increase);
        result.RegisterName("PART_Decrease", decrease);
        return result;
    });

    // Through the real layout pass, like the Slider tests: that is what applies the template and hands the control its
    // parts - there is no shortcut that also wires them.
    private static NumericUpDown NewBox(double value = 5, double min = 0, double max = 10)
    {
        var box = new NumericUpDown { Minimum = min, Maximum = max, Value = value, SmallChange = 1 };
        box.Template = Template();
        var root = new Border { Width = 200, Height = 32, Child = box };
        for (var i = 0; i < 5; i++) WindowExtension.UpdateTree(root);
        return box;
    }

    private static TextBox TextOf(NumericUpDown box) => (TextBox)box.GetTemplateChild("PART_TextBox");

    private static string Selected(TextBox text) => text.Text.Substring(text.SelectionStart, text.SelectionLength);

    // A press on a RepeatButton is what raises Click; raising it directly is the same thing minus the mouse.
    private static void Press(NumericUpDown box, string part)
    {
        var button = (RepeatButton)box.GetTemplateChild(part);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button) { RoutedEvent = ButtonBase.ClickEvent });
    }

    private sealed class Halves : ValueConverter
    {
        public override object Convert(object value, System.Type targetType, object parameter, CultureInfo culture) =>
            string.Create(culture, $"{(double)value * 2} halves");

        public override object ConvertBack(object value, System.Type targetType, object parameter,
            CultureInfo culture) =>
            double.TryParse(((string)value).Replace(" halves", ""), culture, out var halves) ? halves / 2 : null;
    }

    private sealed class Recorded : Adamantium.Core.Commands.ICommand
    {
        public readonly System.Collections.Generic.List<object> Ran = [];

        public event System.EventHandler CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object parameter = null) => true;

        public void Execute(object parameter = null) => Ran.Add(parameter);

        public void RaiseCanExecuteChanged()
        {
        }
    }

    // Every step reads as it is written, whatever its decimals.
    [Test]
    public void EverySnappedStep_ReadsAsWritten([Values("0.1", "0.01", "0.001", "0.05", "0.2", "0.3")] string written)
    {
        var step = decimal.Parse(written, CultureInfo.InvariantCulture);
        var box = NewBox(value: 0, max: 1000);
        box.IsSpeedupEnabled = false;
        box.SmallChange = double.Parse(written, CultureInfo.InvariantCulture);
        box.SnapsToSmallChange = true;
        for (var i = 1; i <= 1000; i++)
        {
            Press(box, "PART_Increase");
            var read = double.Parse((step * i).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            Assert.That(box.Value, Is.EqualTo(read));
        }
    }

    // A step with no short decimal is the product's: three thirds are a whole.
    [Test]
    public void ThreeSnappedThirds_AreAWhole()
    {
        var box = NewBox(value: 0);
        box.IsSpeedupEnabled = false;
        box.SmallChange = 1.0 / 3;
        box.SnapsToSmallChange = true;
        for (var i = 0; i < 3; i++)
            Press(box, "PART_Increase");

        Assert.That(box.Value, Is.EqualTo(1));
    }

    // A step button is the box's own part: its click steps the value and goes no further than the box.
    [Test]
    public void AStepButtonsClick_StepsTheValue_AndGoesNoFurtherThanTheBox()
    {
        var box = NewBox(value: 5);
        var reachedAbove = 0;
        ((Border)box.VisualParent).AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => reachedAbove++));

        Press(box, "PART_Increase");
        Press(box, "PART_Decrease");
        Press(box, "PART_Increase");

        Assert.Multiple(() =>
        {
            Assert.That(box.Value, Is.EqualTo(6));
            Assert.That(reachedAbove, Is.Zero);
        });
    }

    // A width of 453.5433 shows as 453.54: leaving the box without typing must not put 453.54 in.
    [Test]
    public void LeavingTheBoxWithItsTextAsShown_PutsNothingIn_AndATypedNumberRunsTheCommand()
    {
        var box = NewBox(value: 1, max: 1000);
        var command = new Recorded();
        box.Culture = CultureInfo.InvariantCulture;
        box.StringFormat = "0.##";
        box.Command = command;
        box.Value = 453.5433;
        var text = TextOf(box);

        text.RaiseEvent(new RoutedEventArgs(Adamantium.UI.Core.Input.FocusManager.LostFocusEvent));
        var left = box.Value;
        text.Text = "300";
        text.RaiseEvent(new RoutedEventArgs(Adamantium.UI.Core.Input.FocusManager.LostFocusEvent));

        Assert.Multiple(() =>
        {
            Assert.That(left, Is.EqualTo(453.5433));
            Assert.That(command.Ran, Is.EqualTo(new object[] { 300.0 }));
        });
    }

    // An arrow key held moves the value on: it is not settled until the key is let go, and is told so once then.
    [Test]
    public void AnArrowKeyHeld_IsAMoveUntilLetGo()
    {
        var box = NewBox();
        var ended = 0;
        box.InteractionEnded += (_, _) => ended++;

        Key(box, Adamantium.UI.Core.Input.Key.UpArrow, Adamantium.UI.Core.Input.Keyboard.PreviewKeyDownEvent);
        Key(box, Adamantium.UI.Core.Input.Key.UpArrow, Adamantium.UI.Core.Input.Keyboard.PreviewKeyDownEvent);

        Assert.Multiple(() =>
        {
            Assert.That(box.Value, Is.EqualTo(7));
            Assert.That(box.IsInteracting, Is.True, "moving while the key is down");
            Assert.That(ended, Is.Zero);
        });

        Key(box, Adamantium.UI.Core.Input.Key.UpArrow, Adamantium.UI.Core.Input.Keyboard.PreviewKeyUpEvent);

        Assert.Multiple(() =>
        {
            Assert.That(box.IsInteracting, Is.False);
            Assert.That(ended, Is.EqualTo(1), "told settled once");
        });
    }

    // Shift or Ctrl sizes a move's step and ends none; two step keys held are one move, ended by the last let go.
    [Test]
    public void AModifierOrAnotherStepKey_KeepsTheMove()
    {
        var box = NewBox();
        var ended = 0;
        box.InteractionEnded += (_, _) => ended++;
        var down = Adamantium.UI.Core.Input.Keyboard.PreviewKeyDownEvent;
        var up = Adamantium.UI.Core.Input.Keyboard.PreviewKeyUpEvent;

        Key(box, Adamantium.UI.Core.Input.Key.DownArrow, down);
        Key(box, Adamantium.UI.Core.Input.Key.LeftShift, down);
        Key(box, Adamantium.UI.Core.Input.Key.UpArrow, down);
        Key(box, Adamantium.UI.Core.Input.Key.UpArrow, up);

        Assert.Multiple(() =>
        {
            Assert.That(box.IsInteracting, Is.True, "Down is still held");
            Assert.That(ended, Is.Zero);
        });

        Key(box, Adamantium.UI.Core.Input.Key.DownArrow, up);
        Assert.That(ended, Is.EqualTo(1), "ended once, by the last key let go");
    }

    // A click that is not a hold - the keyboard's, or a test's - is one step, settled at once: nothing to wait for.
    [Test]
    public void AClickNotHeld_IsNoMove()
    {
        var box = NewBox();

        Press(box, "PART_Increase");

        Assert.That(box.IsInteracting, Is.False);
    }

    private static void Key(NumericUpDown box, Adamantium.UI.Core.Input.Key key, RoutedEvent routed) =>
        Pressed(box, key, routed);

    private static bool Pressed(NumericUpDown box, Adamantium.UI.Core.Input.Key key, RoutedEvent routed)
    {
        var args = new Adamantium.UI.Core.Input.KeyEventArgs(TreeLoop.Context.Keyboard, key,
            Adamantium.UI.Core.Input.InputModifiers.None, 0) { RoutedEvent = routed };
        box.RaiseEvent(args);
        return args.Handled;
    }

    // Escape abandons a typed entry, back to the value; with none it is the window's, so a dialog closes by it.
    [Test]
    public void Escape_AbandonsAnEntry_ElseIsLeftToTheWindow()
    {
        var box = NewBox();
        var text = TextOf(box);
        var escape = Adamantium.UI.Core.Input.Key.Escape;
        var down = Adamantium.UI.Core.Input.Keyboard.PreviewKeyDownEvent;

        text.Text = "8";
        var abandoned = Pressed(box, escape, down);
        var shown = text.Text;
        var leftOver = Pressed(box, escape, down);

        Assert.Multiple(() =>
        {
            Assert.That(abandoned, Is.True, "the entry abandoned");
            Assert.That(shown, Is.EqualTo("5"));
            Assert.That(box.Value, Is.EqualTo(5));
            Assert.That(leftOver, Is.False, "nothing to abandon: the window's");
        });
    }

    [Test]
    public void AStepMovesTheValueBySmallChange()
    {
        var box = NewBox();

        Press(box, "PART_Increase");
        Assert.That(box.Value, Is.EqualTo(6));

        Press(box, "PART_Decrease");
        Press(box, "PART_Decrease");
        Assert.That(box.Value, Is.EqualTo(4));
    }

    [Test]
    public void TheValueStopsAtTheLimits()
    {
        var box = NewBox(value: 9);
        var reachedMaximum = 0;
        box.MaximumReached += (_, _) => reachedMaximum++;

        Press(box, "PART_Increase");
        Press(box, "PART_Increase");
        Press(box, "PART_Increase");

        Assert.Multiple(() =>
        {
            Assert.That(box.Value, Is.EqualTo(10), "the ceiling holds");
            Assert.That(reachedMaximum, Is.GreaterThan(0), "and says so");
        });
    }

    /// <summary>A button that cannot move the value any further is disabled, so a click that would do nothing is not
    /// offered in the first place.</summary>
    [Test]
    public void AButtonAtItsLimitIsDisabled()
    {
        var box = NewBox(value: 10);

        Assert.Multiple(() =>
        {
            Assert.That(((RepeatButton)box.GetTemplateChild("PART_Increase")).IsEnabled, Is.False);
            Assert.That(((RepeatButton)box.GetTemplateChild("PART_Decrease")).IsEnabled, Is.True);
        });
    }

    [Test]
    public void TheBoxShowsTheValueInTheGivenFormat()
    {
        var box = NewBox(value: 2.5, max: 100);
        box.Culture = CultureInfo.InvariantCulture;
        box.StringFormat = "N2";

        Assert.That(TextOf(box).Text, Is.EqualTo("2.50"));

        box.Value = 7;
        Assert.That(TextOf(box).Text, Is.EqualTo("7.00"), "and follows it");
    }

    /// <summary>A composite format is the other shape MahApps accepts, so a unit can be carried along with the number.</summary>
    [Test]
    public void ACompositeFormatIsAccepted()
    {
        var box = NewBox(value: 3, max: 100);
        box.Culture = CultureInfo.InvariantCulture;
        box.StringFormat = "{0:N1} kg";

        Assert.That(TextOf(box).Text, Is.EqualTo("3.0 kg"));
    }

    // A number written and typed another way: halves here, as a clock's time is of hours.
    [Test]
    public void AConverter_WritesTheValue_AndReadsWhatIsTyped()
    {
        var box = NewBox(value: 2, max: 100);
        box.Culture = CultureInfo.InvariantCulture;
        box.StringFormat = "N2";
        box.ValueConverter = new Halves();
        var text = TextOf(box);
        var written = text.Text;
        text.Text = "7 halves";
        text.RaiseEvent(new RoutedEventArgs(Adamantium.UI.Core.Input.FocusManager.LostFocusEvent));
        var read = box.Value;
        text.Text = "nothing of the kind";
        text.RaiseEvent(new RoutedEventArgs(Adamantium.UI.Core.Input.FocusManager.LostFocusEvent));

        Assert.Multiple(() =>
        {
            Assert.That(written, Is.EqualTo("4 halves"));
            Assert.That(read, Is.EqualTo(3.5));
            Assert.That(box.Value, Is.EqualTo(3.5));
            Assert.That(text.Text, Is.EqualTo("7 halves"));
        });
    }

    // A clock's colon is no part of a number: only a box whose text a converter reads lets it in.
    [TestCase(false)]
    [TestCase(true)]
    public void ACharacterOfNoNumber_IsTyped_WhereAConverterReadsIt(bool isConverted)
    {
        var box = NewBox(value: 2, max: 100);
        box.ValueConverter = isConverted ? new Halves() : null;
        var typed = new Adamantium.UI.Core.Input.TextInputEventArgs(":")
        {
            RoutedEvent = Adamantium.UI.Core.Input.Keyboard.PreviewTextInputEvent
        };
        TextOf(box).RaiseEvent(typed);

        Assert.That(typed.Handled, Is.EqualTo(!isConverted));
    }

    [Test]
    public void SnappingRoundsToWholeSteps()
    {
        var box = NewBox(value: 0.1, max: 10);
        box.SmallChange = 0.25;
        box.SnapsToSmallChange = true;

        Press(box, "PART_Increase");

        Assert.That(box.Value, Is.EqualTo(0.25).Within(1e-9), "0.1 + 0.25 lands on the nearest quarter, not on 0.35");
    }

    [Test]
    public void AReadOnlyBoxIgnoresItsButtons()
    {
        var box = NewBox();
        box.IsReadOnly = true;

        Press(box, "PART_Increase");

        Assert.That(box.Value, Is.EqualTo(5));
    }

    // A clock run back below zero in a read-only box, then stopped: nothing changes the number after that.
    [Test]
    public void ABoxNoLongerReadOnly_HasItsButtonsBack()
    {
        var box = NewBox(value: 1, min: double.MinValue, max: double.MaxValue);
        var increase = (RepeatButton)box.GetTemplateChild("PART_Increase");
        var decrease = (RepeatButton)box.GetTemplateChild("PART_Decrease");

        box.IsReadOnly = true;
        var whileReadOnly = increase.IsEnabled || decrease.IsEnabled;
        box.Value = -3;
        box.IsReadOnly = false;

        Assert.Multiple(() =>
        {
            Assert.That(whileReadOnly, Is.False, "read-only, they are off at once");
            Assert.That(increase.IsEnabled, Is.True, "up from below zero");
            Assert.That(decrease.IsEnabled, Is.True);
        });
    }

    /// <summary>Unbounded by default: a spinner that could only count from zero to one would be useless, and every
    /// limit here is opt-in - the same as MahApps.</summary>
    [Test]
    public void ItIsUnboundedUntilToldOtherwise()
    {
        var box = new NumericUpDown();

        Assert.Multiple(() =>
        {
            Assert.That(box.Minimum, Is.EqualTo(double.MinValue));
            Assert.That(box.Maximum, Is.EqualTo(double.MaxValue));
        });
    }

    /// <summary>An empty box is EMPTY, not a box holding zero - which is why the value is nullable and why this control
    /// sits on the limits rather than on RangeBase. Zero would be a lie about a field nobody has filled in.</summary>
    [Test]
    public void NoValueIsAStateOfItsOwn()
    {
        var box = NewBox();

        box.Value = null;

        Assert.Multiple(() =>
        {
            Assert.That(box.Value, Is.Null);
            Assert.That(TextOf(box).Text, Is.Empty, "and the box shows nothing, not a zero");
        });
    }

    [Test]
    public void SteppingAnEmptyBoxStartsFromInsideTheRange()
    {
        var box = NewBox(min: 5, max: 20);
        box.Value = null;

        Press(box, "PART_Increase");

        Assert.That(box.Value, Is.EqualTo(6), "zero is below this range, so the step starts at its floor");
    }

    /// <summary>Double-click takes the word, triple takes the lot - the compensation for a box whose drag is spoken for
    /// by the value scrub. Driven through the editor's own entry points, since a mouse is not available here.</summary>
    [Test]
    public void RepeatClicksSelectWordThenEverything()
    {
        var box = NewBox(max: 100);
        var text = TextOf(box);
        text.Text = "12 34";

        text.SelectWordAt(0);
        Assert.That(Selected(text), Is.EqualTo("12"), "a double-click takes the word under it");

        text.SelectWordAt(4);
        Assert.That(Selected(text), Is.EqualTo("34"), "and the word it actually landed on, not the one before it");

        text.SelectAll();
        Assert.That(Selected(text), Is.EqualTo("12 34"), "a triple-click takes everything");
    }

    [Test]
    public void FocusingTheText_PutsTheCaretInIt_WithTheWholeNumberSelected()
    {
        var box = new NumericUpDown { Maximum = 1000, Value = 250, Template = Template() };
        var window = new Window { UIContext = TreeLoop.Context, Width = 200, Height = 60, Content = box };
        try
        {
            for (var i = 0; i < 5; i++) WindowExtension.UpdateTree(window);
            var text = TextOf(box);

            var focused = box.FocusText();

            Assert.Multiple(() =>
            {
                Assert.That(focused, Is.True);
                Assert.That(text.IsFocused, Is.True, "the caret is not in the number");
                Assert.That(Selected(text), Is.EqualTo(text.Text), "typing would not replace the number");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void FocusingTheText_BeforeTheTemplate_SaysItCouldNot()
    {
        var box = new NumericUpDown();

        Assert.That(box.FocusText(), Is.False);
    }

    [Test]
    public void BothButtonsWorkWhileTheBoxIsEmpty()
    {
        var box = NewBox();
        box.Value = null;

        Assert.Multiple(() =>
        {
            Assert.That(((RepeatButton)box.GetTemplateChild("PART_Increase")).IsEnabled, Is.True);
            Assert.That(((RepeatButton)box.GetTemplateChild("PART_Decrease")).IsEnabled, Is.True);
        });
    }
}
