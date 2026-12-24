using System.Globalization;
using Adamantium.UI.Controls;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What is typed into a number box is read by the format its number is written in.</summary>
[TestFixture]
public class NumberInFormatTests
{
    [TestCase("35 %", "P0", 0.35)]
    [TestCase("35%", "P0", 0.35)]
    [TestCase("35", "P0", 0.35)]
    [TestCase("12.5 %", "P1", 0.125)]
    [TestCase("-5 %", "P0", -0.05)]
    [TestCase("35 %", "0 %", 0.35)]
    [TestCase("7 kg", "{0} kg", 7)]
    [TestCase("7", "{0} kg", 7)]
    [TestCase("7 k", "{0} kg", 7)]
    [TestCase("1,250.5 kg", "{0:N1} kg", 1250.5)]
    [TestCase("9 m2", "{0} m2", 9)]
    [TestCase("about 9 m2", "about {0:0} m2", 9)]
    [TestCase("40 %", "{0:P0}", 0.4)]
    [TestCase("12 {t}", "{0} {{t}}", 12)]
    [TestCase("384,400", "N0", 384400)]
    [TestCase("1.5", null, 1.5)]
    [TestCase("1.5E+003", "E1", 1500)]
    [TestCase("12", "0,", 12000)]
    public void ANumber_IsReadByItsFormat(string text, string format, double expected)
    {
        var isRead = NumberInFormat.TryRead(text, format, NumberStyles.Any, CultureInfo.InvariantCulture, out var value);

        Assert.Multiple(() =>
        {
            Assert.That(isRead, Is.True);
            Assert.That(value, Is.EqualTo(expected).Within(1e-9));
        });
    }

    [TestCase("", "P0")]
    [TestCase("kg", "{0} kg")]
    [TestCase("many", "N0")]
    public void ATextWithNoNumber_IsNotRead(string text, string format) =>
        Assert.That(NumberInFormat.TryRead(text, format, NumberStyles.Any, CultureInfo.InvariantCulture, out _), Is.False);

    [Test]
    public void AnotherLanguagesMarks_AreRead()
    {
        var russian = CultureInfo.GetCultureInfo("ru-RU");
        var written = NumberInFormat.Write(0.255, "P1", russian);

        NumberInFormat.TryRead(written, "P1", NumberStyles.Any, russian, out var value);

        Assert.That(value, Is.EqualTo(0.255).Within(1e-9), written);
    }
}
