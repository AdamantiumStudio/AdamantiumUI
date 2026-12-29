// CURVE FILLS THAT ARE LETTERS - their edges blend by the curve the glyph quads' do, so text in a brush comes out as
// heavy as text in a color. Include after CurveTiles.fxh and the engine's InkCoverage.fxh.

// The coverage of a curve fill's fragment at local, as the alpha its color blends by: a shape's as it is, a letter's
// curved by its ink. Takes derivatives, so it is called where every fragment of the quad still runs.
float CurveInkCoverage(float2 local, float3 ink)
{
    float2 unitsPerPixel = max(fwidth(local), float2(1e-20, 1e-20));
    float coverage = CurveCoverage(local);
    float letterSize = CurveWord(8u);
    if (letterSize <= 0.0)
    {
        return coverage;
    }

    // A quarter of the font's size in pixels, never less than one - what the quads' field spans on the screen.
    float range = max(0.125 * letterSize * (1.0 / unitsPerPixel.x + 1.0 / unitsPerPixel.y), 1.0);
    // The coverage is a weighted mean, which rounding takes past one: raised to a power, that would be no number.
    return InkCoverage(saturate(coverage), ink, range);
}
