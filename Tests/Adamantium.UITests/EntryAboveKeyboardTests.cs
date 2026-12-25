using Adamantium.UI.Core;
using Adamantium.UI.Platforms.IOS;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>How far a window of an iPad slides up for the entry typed into to be above the keyboard. The window is 1000
/// high, the keyboard covers 400 of it.</summary>
public class EntryAboveKeyboardTests
{
    private const double Height = 1000;
    private const double Covered = 400;

    private static Rect Entry(double top, double height) => new(20, top, 300, height);

    private static double RaiseFor(Rect shown, double raised = 0) =>
        EntryAboveKeyboard.FindRaise(raised, shown, Height, Covered);

    [Test]
    public void AnEntryTheKeyboardDoesNotCover_MovesNothing() =>
        Assert.That(RaiseFor(Entry(300, 30)), Is.Zero);

    [Test]
    public void AnEntryUnderTheKeyboard_ComesRightAboveIt()
    {
        var raise = RaiseFor(Entry(800, 30));

        Assert.That(830 - raise, Is.LessThan(Height - Covered).And.GreaterThan(Height - Covered - 20));
    }

    [Test]
    public void AnEntryAtTheVeryBottom_RaisesByNoMoreThanTheKeyboard() =>
        Assert.That(RaiseFor(Entry(970, 30)), Is.EqualTo(Covered));

    [Test]
    public void TheNextEntry_StillInSight_MovesNothing()
    {
        var raised = RaiseFor(Entry(900, 30));

        Assert.That(RaiseFor(Entry(700, 30), raised), Is.EqualTo(raised));
    }

    [Test]
    public void TheNextEntry_SlidOutAtTheTop_ComesBackIntoSight()
    {
        var raise = RaiseFor(Entry(100, 30), raised: 350);

        Assert.That(100 - raise, Is.GreaterThanOrEqualTo(0).And.LessThan(20));
    }

    [Test]
    public void WithoutAKeyboard_ItIsBackInItsPlace() =>
        Assert.That(EntryAboveKeyboard.FindRaise(350, Entry(900, 30), Height, 0), Is.Zero);

    [Test]
    public void WithNothingToShow_ItStays_ButNoHigherThanTheKeyboard()
    {
        Assert.Multiple(() =>
        {
            Assert.That(RaiseFor(Rect.Empty, raised: 200), Is.EqualTo(200));
            Assert.That(RaiseFor(Rect.Empty, raised: 500), Is.EqualTo(Covered));
        });
    }

    [Test]
    public void OfATallEntry_OnlyTheCaretIsShown()
    {
        var caret = new Rect(30, 500, 2, 18);

        Assert.Multiple(() =>
        {
            Assert.That(EntryAboveKeyboard.FindShown(Entry(100, 800), caret), Is.EqualTo(caret));
            Assert.That(EntryAboveKeyboard.FindShown(Entry(490, 40), caret), Is.EqualTo(Entry(490, 40)));
        });
    }

    [Test]
    public void ACaretScrolledOutOfItsEntry_IsNotFollowed() =>
        Assert.That(EntryAboveKeyboard.FindShown(Entry(100, 300), new Rect(30, 700, 2, 18)).IsEmpty, Is.True);
}
