// Maths used by BrushEffect alone: per-instance shape distance, shape numbers to device pixels, the uncapped dash mask.
// Include last, after CommonData, ShapeMath and StrokeMath.

// Which shape a record's corner radius says it is: a rect's is never negative, -1 is an ellipse, -2 a regular polygon.
float ShapeOf(float radiusFlag)
{
    return radiusFlag < -1.5 ? 2.0 : (radiusFlag < -0.0001 ? 1.0 : 0.0);
}

// Shape numbers to device pixels: a rect's four radii all scale; an ellipse's field holds its cut and its ring, a
// polygon's its corner count, start angle and ring, and of those the ring alone scales.
float4 ScaleShapeNumbers(float4 radii, float iso, float shape)
{
    if (shape < 0.5) return radii * iso;
    return shape < 1.5 ? float4(radii.xyz, radii.w * iso) : float4(radii.x, radii.y, radii.z * iso, radii.w);
}

// ...and what the shape is cut with at a fragment: a rect's radii no larger than its half size, another's as they are.
float4 ShapeNumbers(float4 radii, float2 half, float shape)
{
    float lim = min(half.x, half.y);
    return shape < 0.5 ? min(radii, float4(lim, lim, lim, lim)) : radii;
}

// A border's sides from slot units to device pixels, each along its own axis: half is the bounds' half size in pixels.
float4 InsetPixels(float4 inset, float4 bounds, float2 half)
{
    float2 px = half * 2.0 / max(bounds.zw, float2(1e-6, 1e-6));
    return inset * float4(px.x, px.y, px.x, px.y);
}

// The shape a brush pass paints on, stated once for the gradient, pattern and texture passes: `shape` is 0 rect,
// 1 ellipse, 2 polygon. `outline` and `penMask` as EllipseFigure gives them: a pen follows the edge itself but on a cut
// ellipse.
float BrushShapeDistance(float2 p, float2 half, float4 radii, int joinType, float shape, out float outline,
    out float penMask)
{
    // All three distances are computed and selected with step/lerp.
    float dPoly = SdRegularPolygon(p, half, max(radii.x, 3.0), radii.y);
    dPoly = lerp(dPoly, max(dPoly, -(dPoly + radii.z)), step(0.0001, radii.z));   // a RING, exactly as in pass Polygon

    float dRect = SdRoundRectJoin(p, half, radii, joinType);
    float isEllipse = step(0.5, shape) * (1.0 - step(1.5, shape));
    float ellipseOutline;
    float ellipseMask;
    float dEllipse = EllipseFigure(p, half, radii * isEllipse, ellipseOutline, ellipseMask);
    float d = lerp(lerp(dRect, dEllipse, isEllipse), dPoly, step(1.5, shape));
    outline = lerp(d, ellipseOutline, isEllipse);
    penMask = lerp(1.0, ellipseMask, isEllipse);
    return d;
}

float BrushShapeDistance(float2 p, float2 half, float4 radii, int joinType, float shape)
{
    float outline;
    float penMask;
    return BrushShapeDistance(p, half, radii, joinType, shape, outline, penMask);
}

// How fast BrushShapeDistance changes per unit of its point, for EdgeRamp: an ellipse's approximation is not held.
float ShapeDistanceRate(float shape, int joinType)
{
    return shape > 1.5 ? 1.0 : (shape > 0.5 ? 0.0 : RectDistanceRate(joinType));
}

float DashTrimMask(float sTrim, float sDash, float perimeter, float dashOn, float dashGap, float dashOffset,
    float trimStart, float trimEnd, float dPerp, float halfW, float capFlags, float4 dashRest)
{
    int dashStartCap = int(fmod(capFlags, 8.0));
    int dashEndCap   = int(fmod(floor(capFlags / 8.0), 8.0));
    int startCap     = int(fmod(floor(capFlags / 64.0), 8.0));
    int endCap       = int(fmod(floor(capFlags / 512.0), 8.0));   // base-8 mask: else the JOIN above them leaks in

    // Distance to the trim window's two ends. Untrimmed = "nowhere near", so the dash edges are the only ends there is.
    float tS = 1e9;
    float tE = 1e9;
    if (trimStart > 0.0 || trimEnd < 1.0)
    {
        tS = sTrim - trimStart * perimeter;
        tE = trimEnd * perimeter - sTrim;
    }

    // Distance to the two ends of the dash run this fragment belongs to. Inside a run it is that run; inside a gap it is
    // whichever neighboring run is nearer, so a convex cap still bulges out into the gap it faces.
    float dS = 1e9;
    float dE = 1e9;
    int dashCount = int(floor(capFlags / 32768.0));   // how many runs the pattern has; 2 is the plain ON/GAP
    float period = DashPatternLength(dashOn, dashGap, dashRest, dashCount);
    if (dashOn > 0.0 && period > 0.0)
    {
        float ph = frac((sDash + dashOffset) / period) * period;   // 0..period
        float2 de = DashPiece(ph, dashOn, dashGap, dashRest, dashCount);
        dS = de.x;
        dE = de.y;
    }

    float sdStart = (dS < tS) ? dS + CapReach(dashStartCap, dPerp, halfW)
                              : tS + CapReach(startCap, dPerp, halfW);
    float sdEnd   = (dE < tE) ? dE + CapReach(dashEndCap, dPerp, halfW)
                              : tE + CapReach(endCap, dPerp, halfW);
    return saturate(min(sdStart, sdEnd) + 0.5);
}

