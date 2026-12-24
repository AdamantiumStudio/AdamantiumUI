using System;
using System.Globalization;
using Adamantium.UI.Controls.Converters;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A button is checked while its parameter names the bound value, and checked it writes that value.</summary>
[TestFixture]
public class EnumToBooleanConverterTests
{
    private static readonly EnumToBooleanConverter Converter = new();

    [TestCase(DayOfWeek.Monday, "Monday", true)]
    [TestCase(DayOfWeek.Monday, "monday", true)]
    [TestCase(DayOfWeek.Monday, "Friday", false)]
    [TestCase(DayOfWeek.Monday, DayOfWeek.Monday, true)]
    [TestCase(DayOfWeek.Monday, DayOfWeek.Friday, false)]
    [TestCase(1.5, "1.5", true)]
    [TestCase("small", "Small", true)]
    [TestCase(null, "Monday", false)]
    [TestCase(DayOfWeek.Monday, null, false)]
    [SetCulture("ru-RU")]
    public void ItIsChecked_WhileTheParameterNamesTheValue(object value, object parameter, bool isChecked)
    {
        Assert.That(Converter.Convert(value, typeof(bool?), parameter, CultureInfo.CurrentCulture), Is.EqualTo(isChecked));
    }

    [Test]
    public void Checked_ItWritesTheValue()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Back(true, typeof(DayOfWeek), "Friday"), Is.EqualTo(DayOfWeek.Friday));
            Assert.That(Back(true, typeof(DayOfWeek?), "Friday"), Is.EqualTo(DayOfWeek.Friday));
            Assert.That(Back(true, typeof(DayOfWeek), DayOfWeek.Friday), Is.EqualTo(DayOfWeek.Friday));
            Assert.That(Back(true, typeof(double), "1.5"), Is.EqualTo(1.5));
            Assert.That(Back(true, typeof(string), "small"), Is.EqualTo("small"));
        });
    }

    [Test]
    public void Unchecked_OrNamingNothing_ItWritesNothing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Back(false, typeof(DayOfWeek), "Friday"), Is.EqualTo(AdamantiumProperty.UnsetValue));
            Assert.That(Back(null, typeof(DayOfWeek), "Friday"), Is.EqualTo(AdamantiumProperty.UnsetValue));
            Assert.That(Back(true, typeof(DayOfWeek), "Someday"), Is.EqualTo(AdamantiumProperty.UnsetValue));
            Assert.That(Back(true, typeof(int), "many"), Is.EqualTo(AdamantiumProperty.UnsetValue));
        });
    }

    private static object Back(object value, Type type, object parameter) =>
        Converter.ConvertBack(value, type, parameter, CultureInfo.InvariantCulture);
}
