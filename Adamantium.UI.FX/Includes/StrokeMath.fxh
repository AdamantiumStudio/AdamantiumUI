// STROKE MATHS - fill and stroke composited from one signed distance (stroke `abs(d - align*halfW) - halfW`), with
// dash/trim masks from arc length, so strokes stay batched. Include after ShapeMath.fxh.

// Separate fill and stroke distances (an edge-to-edge ellipse fills a segment but strokes an arc). `crisp` takes edges
// hard, so pixel-aligned rects abut without a seam.
// `p` is the point both distances are measured at and `rate` how fast they may change per unit of it (see EdgeRamp).
float4 CompositeFillStrokeSplit(float dFill, float dStroke, float2 p, float rate, float4 fill, float4 stroke,
    float width, float align, float strokeMask, float crisp)
{
    float aa = EdgeRamp(dFill, p, rate);
    float covFill = saturate(0.5 - dFill / aa);

    float aaS = EdgeRamp(dStroke, p, rate);
    float halfW = width * 0.5;
    float dRing = abs(dStroke - align * halfW) - halfW;      // signed distance to the stroke ring
    float covStroke = (width > 0.0) ? saturate(0.5 - dRing / aaS) * saturate(strokeMask) : 0.0;

    // The crisp answer OVERWRITES the two coverages rather than being folded into their expressions: the anti-aliased
    // path then compiles to exactly what it did before this option existed.
    if (crisp > 0.5)
    {
        covFill = step(dFill, 0.0);
        covStroke = (width > 0.0) ? step(dRing, 0.0) * saturate(strokeMask) : 0.0;
    }

    float fa = fill.a * covFill;                             // fill effective (straight) alpha
    float sa = stroke.a * covStroke;                         // stroke effective (straight) alpha
    float outA = sa + fa * (1.0 - sa);                       // stroke OVER fill, straight compositing
    float3 outRGB = (outA > 1e-6) ? (stroke.rgb * sa + fill.rgb * fa * (1.0 - sa)) / outA : float3(0.0, 0.0, 0.0);
    return float4(outRGB, outA);
}

// The same, where the fill and the outline are one curve - every shape but an ellipse cut by its chord.
float4 CompositeFillStroke(float d, float2 p, float rate, float4 fill, float4 stroke, float width, float align,
    float strokeMask, float crisp)
{
    return CompositeFillStrokeSplit(d, d, p, rate, fill, stroke, width, align, strokeMask, crisp);
}

// A per-side border: the ring between the outline and an inner outline inset by (left, top, right, bottom), composited
// with the fill in one call; inner corners shrink by the thicker adjacent side.
float4 CompositeFillBorder(float dOuter, float2 p, float2 half, float4 radii, float4 inset, int joinType,
    float4 fill, float4 border, float crisp)
{
    float2 shift = float2(inset.x - inset.z, inset.y - inset.w) * 0.5;
    float2 halfIn = max(half - float2(inset.x + inset.z, inset.y + inset.w) * 0.5, float2(0.0, 0.0));
    float lim = min(halfIn.x, halfIn.y);
    float4 radiiIn = clamp(radii - float4(max(inset.x, inset.y), max(inset.y, inset.z),
                                          max(inset.z, inset.w), max(inset.w, inset.x)),
                           float4(0.0, 0.0, 0.0, 0.0), float4(lim, lim, lim, lim));
    float dInner = SdRoundRectJoin(p - shift, halfIn, radiiIn, joinType);

    float aaO = EdgeRamp(dOuter, p, RectDistanceRate(joinType));
    float aaI = EdgeRamp(dInner, p, RectDistanceRate(joinType));
    float covOuter = (crisp > 0.5) ? step(dOuter, 0.0) : saturate(0.5 - dOuter / aaO);
    float covFill  = (crisp > 0.5) ? step(dInner, 0.0) : saturate(0.5 - dInner / aaI);
    // The border is what the shape covers and the fill does not. Written as a DIFFERENCE rather than as its own distance
    // field so the two coverages always add up to the shape's own - no seam to over- or under-blend where they meet.
    float covBorder = max(covOuter - covFill, 0.0);

    // The two share the pixel between them and neither lies over the other, so they add up: laid over, they would let the
    // ground through where they meet.
    float ba = border.a * covBorder;
    float fa = fill.a * min(covFill, covOuter);
    float outA = ba + fa;
    float3 outRGB = (outA > 1e-6) ? (border.rgb * ba + fill.rgb * fa) / outA : float3(0.0, 0.0, 0.0);
    return float4(outRGB, outA);
}

// A brush colors a shape and never changes it: the pass's color goes on the fill, with the pen or the border in a plain
// color beside it, or - a pen or a border in a brush of its own, an instance over the fill's - on that alone.
float4 FillInk(float4 color, float onOutline)
{
    return onOutline > 0.5 ? float4(0.0, 0.0, 0.0, 0.0) : color;
}

float4 OutlineInk(float4 color, float4 outline, float onOutline)
{
    return onOutline > 0.5 ? color : outline;
}

// A rounded rect with a border, whatever brushes color them. A fill whose border is an instance of its own has no color
// for it, and reaches half a pixel under it, so no ground shows where the two meet.
float4 CompositeFramed(float dOuter, float2 p, float2 half, float4 radii, float4 inset, float4 fill, float4 border,
    float crisp)
{
    float4 within = border.a > 0.0 ? inset : max(inset - 0.5, float4(0.0, 0.0, 0.0, 0.0));
    return CompositeFillBorder(dOuter, p, half, radii, within, 0, fill, border, crisp);
}

// How far a fragment lies from what cuts an ellipse to its swept part: the two radii of a sector (kind 1), or the chord.
float EllipseCutDistance(float2 p, float2 h, float a0, float a1, float kind)
{
    float2 p0 = float2(h.x * cos(a0), h.y * sin(a0));   // where the arc starts, in device px
    float2 p1 = float2(h.x * cos(a1), h.y * sin(a1));   // ...and where it ends

    // Is the fragment inside the swept range? Its parametric angle, wrapped into [0, 2pi) from the start.
    float t = atan2(p.y * h.x, p.x * h.y);
    float from = t - a0;
    from -= 6.28318530718 * floor(from / 6.28318530718);
    bool within = from <= (a1 - a0);

    if (kind < 1.5)
    {
        // SECTOR: the boundary is the two radii. Distance to a SEGMENT (not to the infinite line): past the rim the
        // nearest point of the boundary is the endpoint itself, which is what keeps the corner where the arc meets the
        // radius from bleeding outward.
        float d0 = length(p - p0 * saturate(dot(p, p0) / max(dot(p0, p0), 1e-6)));
        float d1 = length(p - p1 * saturate(dot(p, p1) / max(dot(p1, p1), 1e-6)));
        float edge = min(d0, d1);
        return within ? -edge : edge;
    }

    // EDGE-TO-EDGE: the boundary is the chord, and the shape is the ellipse on the ARC's side of it. A half-plane, so the
    // infinite line is the honest distance - the chord's own ends sit on the rim, where the ellipse takes over.
    float2 chord = p1 - p0;
    float2 n = normalize(float2(chord.y, -chord.x));       // one of the two normals
    float2 mid = float2(h.x * cos((a0 + a1) * 0.5), h.y * sin((a0 + a1) * 0.5));   // a point on the arc, to orient it
    float side = dot(mid - p0, n) >= 0.0 ? 1.0 : -1.0;
    return -side * dot(p - p0, n);
}

// An ellipse with its cut and its hole, for every pass that draws one. arc: .xy the sweep in radians of the parametric
// angle, .z how it is closed (0 whole, 1 sector, 2 by the chord), .w the ring's thickness in device px (0 solid).
// `outline` is the distance to what a pen follows, `penMask` how much of the pen there is at p.
float EllipseFigure(float2 p, float2 half, float4 arc, out float outline, out float penMask)
{
    float d = SdEllipse(p, half);

    // Sector and segment fills intersect the ellipse with a straight boundary. A sector strokes its closed outline; an
    // edge-to-edge arc strokes only the ellipse, masked to the swept range.
    outline = d;
    penMask = 1.0;

    // A RING is the same trick turned inward: the field MINUS its own inward offset, so the shape is the band between the
    // outline and a curve `ring` px inside it. That makes a ring gauge geometry rather than a thick stroke - its thickness
    // stops living in the pen, so the pen is free to outline it - and it composes with the cut below into an annular
    // sector without either knowing about the other.
    bool ring = arc.w > 0.0;
    if (ring)
    {
        d = max(d, -(d + arc.w));
    }

    if (arc.z > 0.5)
    {
        d = max(d, EllipseCutDistance(p, half, arc.x, arc.y, arc.z));
        // A ring's contour is CLOSED whichever way the cut closes it (two arcs and two ends), so it is stroked whole. An
        // open arc is the one case where the stroke stays on the ellipse and is masked to the sweep instead.
        if (arc.z > 1.5 && !ring)
        {
            // The ends are cut by the two radii - the same wedge a sector is bounded by, used here only as a mask.
            float dWedge = EllipseCutDistance(p, half, arc.x, arc.y, 1.0);
            penMask = saturate(0.5 - dWedge / EdgeRamp(dWedge, p, 0.0));
        }
        else
        {
            outline = d;
        }
    }
    else if (ring)
    {
        outline = d;   // a whole ring: two circles, and the stroke follows both
    }

    return d;
}

// Cap "reach" along the contour, at a fragment whose PERPENDICULAR distance from the stroke centerline is dPerp: how far
// past a piece end the stroke still paints (SIGNED - negative reach cuts the end INWARD, giving the concave caps). All six
// PenLineCaps analytically, no cap geometry, matching the geometry stroker's codes (StrokeEffect.fx CapSd): 0 flat,
// 1 square, 2 convex round, 3 convex triangle, 4 concave triangle, 5 concave round. Convex/concave are mirrors (+/-).
float CapReach(int cap, float dPerp, float halfW)
{
    if (cap == 1) return halfW;                                            // square: rectangular nub
    if (cap == 2) return sqrt(max(halfW * halfW - dPerp * dPerp, 0.0));    // convex round: semicircle out
    if (cap == 3) return halfW - abs(dPerp);                              // convex triangle: tip out at the center
    if (cap == 4) return abs(dPerp) - halfW;                              // concave triangle: V notch cut in
    if (cap == 5) return -sqrt(max(halfW * halfW - dPerp * dPerp, 0.0));   // concave round: semicircular bite in
    return 0.0;                                                            // flat: hard cut
}

// Physical px to centerline arc units at `dPerp` across a stroke with curvature radius `curvRadius` (1e9 when straight).
// Only the outer side of a bend is corrected, so the ratio never exceeds 1.
float ArcCapScale(float curvRadius, float dPerp)
{
    return curvRadius / max(curvRadius + max(dPerp, 0.0), 0.5);
}

// Total length of a dash pattern of `count` alternating runs (an even count): two in Stroke0.zw, up to four more in Dash.
float DashPatternLength(float dashOn, float dashGap, float4 rest, int count)
{
    float total = dashOn + dashGap;
    if (count > 2) total += rest.x + rest.y;
    if (count > 4) total += rest.z + rest.w;
    return total;
}

// The dash run at this phase as (distance from start, distance to end): positive inside a run; in a gap, the nearer run
// edge is negative and the other "far", so a convex cap bulges one way.
float2 DashPiece(float ph, float dashOn, float dashGap, float4 rest, int count)
{
    float dS = 1e9;
    float dE = 1e9;
    float a = 0.0;
    [unroll]
    for (int i = 0; i < 6; i++)
    {
        if (i >= count) continue;
        float len = (i == 0) ? dashOn : (i == 1) ? dashGap : (i == 2) ? rest.x : (i == 3) ? rest.y : (i == 4) ? rest.z : rest.w;
        float b = a + len;
        if (ph >= a && ph < b)
        {
            bool on = (i - 2 * (i / 2)) == 0;   // even index = an ON run
            if (on)                       { dS = ph - a; dE = b - ph; }
            else if (ph - a <= b - ph)    { dE = a - ph; }   // just past the previous run's END
            else                          { dS = ph - b; }   // just before the next run's START
        }
        a = b;
    }
    return float2(dS, dE);
}

// Dash and trim coverage (0..1) at arc length `s`, one cap per piece end (caps packed base-8 in capFlags), with cap reach
// scaled by capScale at bends. The trim wraps to [-P/2, P/2] so a convex cap at the seam bulges past s=0. Used by the solid
// rect/ellipse strokes; fills use DashTrimMask.
float DashTrimMaskCapped(float sTrim, float sDash, float perimeter, float dashOn, float dashGap, float dashOffset,
    float trimStart, float trimEnd, float dPerp, float halfW, float capFlags, float4 dashRest)
{
    int dashStartCap = int(fmod(capFlags, 8.0));
    int dashEndCap   = int(fmod(floor(capFlags / 8.0), 8.0));
    int startCap     = int(fmod(floor(capFlags / 64.0), 8.0));
    int endCap       = int(fmod(floor(capFlags / 512.0), 8.0));

    float windowOpen = 1.0;
    float tS = 1e9;
    float tE = 1e9;
    if (trimStart > 0.0 || trimEnd < 1.0)
    {
        float a = trimStart * perimeter;
        float b = trimEnd * perimeter;
        windowOpen = (b > a) ? 1.0 : 0.0;
        float center = (a + b) * 0.5;
        float halfLen = (b - a) * 0.5;
        float ds = sTrim - center;
        ds -= perimeter * floor(ds / perimeter + 0.5);   // wrapped: a convex cap at the seam bulges across s=0
        tS = halfLen + ds;
        tE = halfLen - ds;
    }

    float dS = 1e9;
    float dE = 1e9;
    int dashCount = int(floor(capFlags / 32768.0));
    float period = DashPatternLength(dashOn, dashGap, dashRest, dashCount);
    if (dashOn > 0.0 && period > 0.0)
    {
        float ph = frac((sDash + dashOffset) / period) * period;
        float2 de = DashPiece(ph, dashOn, dashGap, dashRest, dashCount);
        dS = de.x;
        dE = de.y;
    }

    float sdStart = (dS < tS) ? dS + CapReach(dashStartCap, dPerp, halfW)
                              : tS + CapReach(startCap, dPerp, halfW);
    float sdEnd   = (dE < tE) ? dE + CapReach(dashEndCap, dPerp, halfW)
                              : tE + CapReach(endCap, dPerp, halfW);
    return windowOpen * saturate(min(sdStart, sdEnd) + 0.5);
}

