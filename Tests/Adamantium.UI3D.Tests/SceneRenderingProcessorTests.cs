using Adamantium.Engine.EntityServices;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A game's code that uses the scene's controls brings their processors - the controls' and the HUD's over them:
/// the library names them on its assembly, and the game's universe finds them through the code that refers to the library.</summary>
[TestFixture]
public class SceneRenderingProcessorTests
{
    [Test]
    public void CodeReferringToTheLibrary_BringsTheControlAndHudProcessors()
    {
        // This assembly stands for a game's code: it refers to the library, and names no processor itself.
        var found = SceneRenderingProcessorAttribute.FindProcessors([typeof(SceneRenderingProcessorTests).Assembly]);

        Assert.That(found, Is.EqualTo(new[] { typeof(ControlProcessor), typeof(HUDProcessor) }));
    }
}
