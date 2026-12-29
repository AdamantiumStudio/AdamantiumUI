using System.IO;
using System.Text.RegularExpressions;
using Adamantium.EffectsCompiler;
using NUnit.Framework;

namespace Adamantium.UI.GraphicsTests;

// Every UI effect compiles to WGSL for the web as well as to SPIR-V, through the macros of the engine's TargetModel.fxh.
// Slang does not validate what it writes, so the two mistakes it lets through are looked for in the text: a pointer
// written as T* instead of POINTER(T), and a pixel input struct passed to a function not marked TAKES_PIXEL_INPUT.
[TestFixture]
public class UiShaderWgslTests
{
    [TestCase("ArrowEffect.fx")]
    [TestCase("BatchEffect.fx")]
    [TestCase("BrushEffect.fx")]
    [TestCase("CaptureBlurEffect.fx")]
    [TestCase("FillFringeEffect.fx")]
    [TestCase("GridEffect.fx")]
    [TestCase("GroupCompositeEffect.fx")]
    [TestCase("InkEffect.fx")]
    [TestCase("LayerCompositeEffect.fx")]
    [TestCase("LayerSoftEdgeEffect.fx")]
    [TestCase("MaterialEffect.fx")]
    [TestCase("StrokeEffect.fx")]
    [TestCase("UIBasicEffect.fx")]
    [TestCase("WindowOpacityEffect.fx")]
    public void TheEffectCompilesToWgslThatWebGpuTakes(string file)
    {
        var compiled = EffectCompiler.CompileFromFile(Path.Combine("EffectsData", "UIFX", file),
            targets: EffectTargets.Spirv | EffectTargets.Wgsl);

        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));

        foreach (var shader in compiled.EffectData.Shaders)
        {
            Assert.That(shader.Wgsl, Is.Not.Null.And.Not.Empty, shader.Name);
            // A buffer device address survives only as a pointer type WebGPU has no address space for.
            Assert.That(Regex.IsMatch(shader.Wgsl, @"ptr<(?!function,)"), Is.False, shader.Name + ": a T* pointer");
            // A copy of the input struct keeps @interpolate on members that lost their @location.
            Assert.That(Regex.IsMatch(shader.Wgsl, @"@interpolate\([a-z, ]+\)\s+(?!@location)\w+\s*:"), Is.False,
                shader.Name + ": a pixel input struct passed whole");
            Assert.That(Regex.IsMatch(shader.Wgsl, @"@location\((1[6-9]|[2-9]\d)\)"), Is.False,
                shader.Name + ": WebGPU promises 16 values between the stages");
        }
    }
}
