using System.Collections.Generic;
using System.Globalization;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>An exact box: its number is a decimal held as text, every digit kept - a position far out to the nanometre,
/// stepped, typed, snapped and clamped without a double's rounding.</summary>
[TestFixture]
public class NumericUpDownExactTests
{
    private const string FarOut = "1000000000000000000000.000000003";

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

    private static NumericUpDown NewBox(string exact, CultureInfo culture = null)
    {
        var box = new NumericUpDown
        {
            IsExact = true, ExactValue = exact, SmallChange = 1, Culture = culture ?? CultureInfo.InvariantCulture
        };
        box.Template = Template();
        var root = new Border { Width = 200, Height = 32, Child = box };
        for (var i = 0; i < 5; i++) WindowExtension.UpdateTree(root);
        return box;
    }

    private static TextBox TextOf(NumericUpDown box) => (TextBox)box.GetTemplateChild("PART_TextBox");

    private static void Press(NumericUpDown box, string part)
    {
        var button = (RepeatButton)box.GetTemplateChild(part);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button) { RoutedEvent = ButtonBase.ClickEvent });
    }

    private static void Type(NumericUpDown box, string text)
    {
        TextOf(box).Text = text;
        TextOf(box).RaiseEvent(new RoutedEventArgs(FocusManager.LostFocusEvent));
    }

    [Test]
    public void FarOut_EveryDigitIsShown_AndAStepKeepsThemAll()
    {
        var box = NewBox(FarOut);
        var shown = TextOf(box).Text;

        Press(box, "PART_Increase");

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.EqualTo(FarOut));
            Assert.That(box.ExactValue, Is.EqualTo("1000000000000000000001.000000003"));
            Assert.That(TextOf(box).Text, Is.EqualTo("1000000000000000000001.000000003"));
            Assert.That(box.Value, Is.EqualTo(1e21), "the nearest double follows");
        });
    }

    // Typed in the box's culture, kept in the invariant one.
    [Test]
    public void ATypedNumber_IsReadExactly_TheBoxsWay()
    {
        var box = NewBox("0", CultureInfo.GetCultureInfo("ru-RU"));

        Type(box, "123456789012345678,000000001");

        Assert.Multiple(() =>
        {
            Assert.That(box.ExactValue, Is.EqualTo("123456789012345678.000000001"));
            Assert.That(TextOf(box).Text, Is.EqualTo("123456789012345678,000000001"));
        });
    }

    // Nanometres a double cannot tell apart are a change all the same: what listens is told.
    [Test]
    public void AChangeTooFineForADouble_IsToldAsAChange()
    {
        var box = NewBox(FarOut);
        var told = new List<double?>();
        box.ValueChanged += (_, e) => told.Add(e.NewValue);

        Type(box, "1000000000000000000000.000000004");

        Assert.Multiple(() =>
        {
            Assert.That(told, Has.Count.EqualTo(1));
            Assert.That(box.ExactValue, Is.EqualTo("1000000000000000000000.000000004"));
        });
    }

    [Test]
    public void TheLimitsAndTheSnap_HoldExactly()
    {
        var box = NewBox("5");
        box.Minimum = 0;
        box.Maximum = 10;

        Type(box, "12.5");
        var clamped = box.ExactValue;
        box.SmallChange = 0.25;
        box.SnapsToSmallChange = true;
        Type(box, "3.13");

        Assert.Multiple(() =>
        {
            Assert.That(clamped, Is.EqualTo("10"));
            Assert.That(box.ExactValue, Is.EqualTo("3.25"));
            Assert.That(((RepeatButton)box.GetTemplateChild("PART_Decrease")).IsEnabled, Is.True);
        });
    }

    // A double set from outside becomes the exact number; an empty box is empty, not nought; a bound text that is not a
    // number is taken as empty.
    [Test]
    public void ADoubleSet_AnEmptyBox_AndNotANumber()
    {
        var box = NewBox(FarOut);

        box.Value = 0.1;
        var fromDouble = box.ExactValue;
        Type(box, "");
        var emptied = box.ExactValue;
        box.ExactValue = "not a number";

        Assert.Multiple(() =>
        {
            Assert.That(fromDouble, Is.EqualTo("0.1"), "the double's own digits, not its binary fraction");
            Assert.That(emptied, Is.Null);
            Assert.That(box.Value, Is.Null);
            Assert.That(box.ExactValue, Is.Null);
            Assert.That(TextOf(box).Text, Is.Empty);
        });
    }

    // What is typed but not a number leaves the exact number as it was and shows it again.
    [Test]
    public void TextThatIsNotANumber_LeavesItAsItWas()
    {
        var box = NewBox(FarOut);

        Type(box, "12x");

        Assert.Multiple(() =>
        {
            Assert.That(box.ExactValue, Is.EqualTo(FarOut));
            Assert.That(TextOf(box).Text, Is.EqualTo(FarOut));
        });
    }
}
