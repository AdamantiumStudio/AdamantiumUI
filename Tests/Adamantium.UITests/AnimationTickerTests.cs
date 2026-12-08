using System;
using Adamantium.UI.Core.Media.Animation;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A ticker that throws is stopped there: the tick goes on to the others, and the next tick runs without it.
/// </summary>
[TestFixture]
public class AnimationTickerTests
{
    [SetUp]
    [TearDown]
    public void ResetAnimations() => TreeLoop.Animations.Reset();

    [Test]
    public void ATickerThatThrows_IsStopped_AndTheOthersTickOn()
    {
        var thrown = 0;
        var ticked = 0;
        TreeLoop.Animations.AddTicker(_ =>
        {
            thrown++;
            throw new InvalidOperationException("a ticker's own error");
        });
        TreeLoop.Animations.AddTicker(_ =>
        {
            ticked++;
            return false;
        });

        Assert.DoesNotThrow(() =>
        {
            TreeLoop.Animations.Tick(0.016);
            TreeLoop.Animations.Tick(0.016);
        });

        Assert.That((thrown, ticked, TreeLoop.Animations.ActiveCount), Is.EqualTo((1, 2, 1)));
    }
}
