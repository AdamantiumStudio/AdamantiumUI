using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A binding's StringFormat writes the value into a property of anything, a button's content, as into one of
/// text; what a trigger or a MultiBinding reads through the binding stays the value.</summary>
[TestFixture]
public class StringFormatTargetTests
{
    [Test]
    public void AButtonsContent_IsFormatted()
    {
        var button = new Button { DataContext = 0.52 };

        button.SetBinding(nameof(Button.Content), new Binding { StringFormat = "Zoom {0:0.0}" });

        Assert.That(button.Content, Is.EqualTo("Zoom 0.5").Or.EqualTo("Zoom 0,5"));
    }

    [Test]
    public void ANumber_IsLeftANumber()
    {
        var button = new Button { DataContext = 52d };

        button.SetBinding(nameof(Button.Width), new Binding { StringFormat = "{0} px" });

        Assert.That(button.Width, Is.EqualTo(52));
    }

    [Test]
    public void WhatAConditionReads_IsTheValueItself()
    {
        var button = new Button { DataContext = 52 };
        var expression = new Binding { StringFormat = "{0} %" }.CreateExpression(button, null);

        expression.EstablishConnection();

        Assert.That(expression.ProducedValue, Is.EqualTo(52));
    }
}
