using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.UITests;

// ValuePriority.TypeDefault through real styles: a type-only selector like "TextBlock" lands below inheritance, so it no
// longer masks controls' state colors.
[TestFixture]
public class TypeDefaultSlotTests
{
    private static Style TypeStyle<T>(string property, object value)
    {
        var style = new Style();
        style.Selector.Types.Add(typeof(T));
        style.Setters.Add(new Setter(property, value));
        return style;
    }

    private static Style ClassStyle<T>(string className, string property, object value)
    {
        var style = new Style();
        style.Selector.Types.Add(typeof(T));
        style.Selector.Classes.Add(className);
        style.Setters.Add(new Setter(property, value));
        return style;
    }

    /// <summary>A bare-type style still dresses loose text: with nothing above saying otherwise, the type default is
    /// what stands. This is the half that must NOT be lost - a weaker slot is only useful if it still applies.</summary>
    [Test]
    public void ABareTypeStyle_StillDressesLooseText()
    {
        var text = new TextBlock { Text = "loose" };
        TypeStyle<TextBlock>("Foreground", Brushes.Blue).Attach(text);

        TestContext.WriteLine($"loose TextBlock under a bare-type style={text.Foreground}");
        Assert.That(text.Foreground, Is.SameAs(Brushes.Blue));
    }

    // ...and it loses to an ancestor's value; paired with the test above, which shows the same style does apply.
    [Test]
    public void ABareTypeStyle_LosesToWhatAnAncestorSays()
    {
        var text = new TextBlock { Text = "row" };
        var presenter = new Border { Width = 200, Height = 40, Foreground = Brushes.Red, Child = text };
        TypeStyle<TextBlock>("Foreground", Brushes.Blue).Attach(text);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(presenter);

        TestContext.WriteLine($"ancestor says Red, blanket style says Blue, text={text.Foreground}");
        Assert.That(text.Foreground, Is.SameAs(Brushes.Red),
            "the row's color reaches its own text - a blanket type rule no longer masks it");
    }

    /// <summary>A bare-type style in the element's OWN Styles is about that element, not a blanket rule: it outranks
    /// what an ancestor says - a value of its own or one a trigger of it sets, as a table cell's read-only look does.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void ABareTypeStyle_WrittenOnTheElement_OutranksWhatAnAncestorSays(bool byTrigger)
    {
        var text = new TextBlock { Text = "location" };
        var presenter = new Border { Width = 200, Height = 40, Child = text };
        text.Styles.Add(TypeStyle<TextBlock>("Foreground", Brushes.Blue));
        if (byTrigger)
            presenter.SetTriggerValue(presenter.GetProperty(nameof(Border.Foreground)), Brushes.Red, new object());
        else
            presenter.Foreground = Brushes.Red;
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(presenter);

        Assert.That(text.Foreground, Is.SameAs(Brushes.Blue));
    }

    /// <summary>A style put in place of another in the element's own Styles takes over from it.</summary>
    [Test]
    public void AStyleReplacedInTheElementsStyles_TakesOverFromTheOldOne()
    {
        var text = new TextBlock { Text = "location" };
        var presenter = new Border { Width = 200, Height = 40, Foreground = Brushes.Red, Child = text };
        text.Styles.Add(TypeStyle<TextBlock>("Foreground", Brushes.Blue));
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(presenter);

        text.Styles[0] = TypeStyle<TextBlock>("Foreground", Brushes.Green);

        Assert.That(text.Foreground, Is.SameAs(Brushes.Green));
    }

    /// <summary>A selector that NARROWS is not a default and keeps its full strength: someone who writes
    /// <c>TextBlock.Caption</c> is talking about particular elements and means it.</summary>
    [Test]
    public void AClassStyle_StillOutranksInheritance()
    {
        // The class is set before the style is attached: ClassNames - the collection the selector reads - holds it
        // from the start.
        var text = new TextBlock { Text = "caption", Classes = Classes.Parse("Caption") };
        var presenter = new Border { Width = 200, Height = 40, Foreground = Brushes.Red, Child = text };
        ClassStyle<TextBlock>("Caption", "Foreground", Brushes.Blue).Attach(text);
        TestContext.WriteLine($"straight after Attach, before the tree runs: {text.Foreground}");
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(presenter);

        TestContext.WriteLine($"ancestor says Red, class style says Blue, text={text.Foreground}");
        Assert.That(text.Foreground, Is.SameAs(Brushes.Blue),
            "a narrowing selector is a statement about these elements, not a default for the type");
    }

    /// <summary>A NON-inheritable property is untouched by any of this: there is no inheritance for it to lose to, so a
    /// bare-type style keeps writing at Style priority exactly as before. This is what keeps every control's own
    /// Background, CornerRadius and Padding working while the change is in.</summary>
    [Test]
    public void ANonInheritableProperty_IsUnaffected()
    {
        var border = new Border { Width = 40, Height = 40 };
        TypeStyle<Border>("Background", Brushes.Blue).Attach(border);

        TestContext.WriteLine($"Border.Background under a bare-type style={border.Background}");
        Assert.That(border.Background, Is.SameAs(Brushes.Blue));
    }

    /// <summary>Two ancestors, and the NEAREST one wins - unchanged by the new slot, and worth pinning because the slot
    /// sits next door to the inheritance machinery.</summary>
    [Test]
    public void TheNearestAncestorStillWins()
    {
        var text = new TextBlock { Text = "row" };
        var inner = new Border { Foreground = Brushes.Green, Child = text };
        var outer = new Border { Width = 200, Height = 40, Foreground = Brushes.Red, Child = inner };
        TypeStyle<TextBlock>("Foreground", Brushes.Blue).Attach(text);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(outer);

        TestContext.WriteLine($"outer=Red, inner=Green, blanket=Blue, text={text.Foreground}");
        Assert.That(text.Foreground, Is.SameAs(Brushes.Green));
    }
}
