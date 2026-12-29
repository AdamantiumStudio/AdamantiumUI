using System.Globalization;
using Adamantium.UI.Controls;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>An exact decimal reads, adds, rounds to a step and writes every digit back.</summary>
[TestFixture]
public class ExactDecimalTests
{
    private static ExactDecimal Read(string text) =>
        ExactDecimal.TryParse(text, NumberFormatInfo.InvariantInfo, out var value)
            ? value : throw new AssertionException(text);

    [TestCase("1000000000000000000000.000000003", "1000000000000000000000.000000003")]
    [TestCase("-0.50", "-0.5")]
    [TestCase("+12", "12")]
    [TestCase("1E+21", "1000000000000000000000")]
    [TestCase("1.5e-5", "0.000015")]
    [TestCase("1,000.25", "1000.25")]
    [TestCase("000", "0")]
    public void ItReads_AndWritesEveryDigit_WithNoTrailingZeros(string text, string written) =>
        Assert.That(Read(text).ToString(), Is.EqualTo(written));

    [TestCase("")]
    [TestCase("-")]
    [TestCase("1.2.3")]
    [TestCase("12x")]
    [TestCase(",5")]
    [TestCase("1e")]
    public void WhatIsNotANumber_IsNotRead(string text) =>
        Assert.That(ExactDecimal.TryParse(text, NumberFormatInfo.InvariantInfo, out _), Is.False);

    [Test]
    public void ItAddsAndCompares_Exactly()
    {
        var far = Read("1000000000000000000000");
        var nanometer = Read("0.000000001");

        Assert.Multiple(() =>
        {
            Assert.That((far + nanometer).ToString(), Is.EqualTo("1000000000000000000000.000000001"));
            Assert.That((nanometer - far).ToString(), Is.EqualTo("-999999999999999999999.999999999"));
            Assert.That(far + nanometer > far, Is.True);
            Assert.That(Read("0.1").CompareTo(Read("0.10")), Is.Zero);
        });
    }

    [TestCase("3.13", "0.25", "3.25")]
    [TestCase("3.125", "0.25", "3.25")]
    [TestCase("-3.125", "0.25", "-3.25")]
    [TestCase("0.1", "0.25", "0")]
    [TestCase("7", "0", "7")]
    public void ItRoundsToAStep_HalvesAwayFromNought(string value, string step, string rounded) =>
        Assert.That(Read(value).RoundToMultipleOf(Read(step)).ToString(), Is.EqualTo(rounded));

    [Test]
    public void ADouble_IsItsShortestDigits_AndBackAgain()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ExactDecimal.FromDouble(0.1).ToString(), Is.EqualTo("0.1"));
            Assert.That(ExactDecimal.FromDouble(-1e21).ToString(), Is.EqualTo("-1000000000000000000000"));
            Assert.That(ExactDecimal.FromDouble(0.1).ToDouble(), Is.EqualTo(0.1));
            Assert.That(Read("0.5").ToString(CultureInfo.GetCultureInfo("ru-RU").NumberFormat), Is.EqualTo("0,5"));
        });
    }
}
