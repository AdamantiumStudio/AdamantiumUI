// ---- ROUNDED CLIPPING -------------------------------------------------------------------------------------------
// The clip lives in a transform-table slot (row 0 rect in device px, row 1 radii), read in the vertex stage via the
// includer's Transforms and applied as antialiased coverage. A clip whose owner is turned in depth (Params.y = 1) is
// cut on the owner's own plane: rows 0 and 1 are in its units, and rows 2, 3 and Params.z hold the matrix that takes a
// device pixel there. Its box handed on from the vertex stage is (slot, 0, -1, 0): the fragment stage reads the slot itself.

// The radius of the corner this point belongs to (x TL, y TR, z BR, w BL, as CornerRadius; y is down). Every rounded-rect
// helper uses it, keeping the corners independent.
float CornerRadiusAt(float2 p, float4 radii)
{
    return p.x < 0.0 ? (p.y < 0.0 ? radii.x : radii.w)
                     : (p.y < 0.0 ? radii.y : radii.z);
}

// The width of the coverage ramp of distance d measured at p: d's gradient on screen. A field changing by at most `rate`
// per unit of p cannot change faster than `rate` times p's largest stretch across a pixel, so the gradient is held to
// that: across the crease of a sharp corner the two derivatives come from its two sides and overstate it. A rate of 0
// holds nothing, for a field that may change faster, as an ellipse's approximation.
float EdgeRamp(float d, float2 p, float rate)
{
    float ramp = length(float2(ddx(d), ddy(d)));
    float2 u = ddx(p);
    float2 v = ddy(p);
    float trace = dot(u, u) + dot(v, v);
    float area = u.x * v.y - u.y * v.x;
    float stretch = sqrt(max(0.5 * trace + sqrt(max(0.25 * trace * trace - area * area, 0.0)), 0.0));
    return max(rate > 0.0 ? min(ramp, rate * stretch) : ramp, 1e-5);
}

// How fast SdRoundRectJoin changes per unit of its point: 1, but 1.41 along a bevel's chamfer.
float RectDistanceRate(int joinType)
{
    return joinType == 1 ? 1.41422 : 1.0;
}

// Signed distance (device px) to a rounded rect with a selectable outer-corner JOIN: 0 = miter (sharp, Chebyshev outer
// corner), 1 = bevel (45-deg chamfer), 2 = round (Euclidean, the natural offset). Straight edges are identical across all
// three; only the corner (both q>0) differs. This is what gives stroke-join parity with the pen (PenLineJoin).
float SdRoundRectJoin(float2 p, float2 b, float4 radii, int joinType)
{
    float r = CornerRadiusAt(p, radii);
    float2 q = abs(p) - b + r;
    float inside = min(max(q.x, q.y), 0.0);
    float2 qp = max(q, float2(0.0, 0.0));
    // A ROUNDED geometry (r>0) already curves the corner - the join is moot and applying miter/bevel would (wrongly)
    // reshape the FILL, so only a (near-)sharp corner honors the join. Round join is always the plain Euclidean offset.
    float outside = (r > 0.5 || joinType == 2) ? length(qp)
                  : (joinType == 1) ? (qp.x + qp.y)                   // bevel: L1 - a 45-deg chamfer at the corner, but a
                                                                     // straight edge (one component 0) stays exact
                  : max(qp.x, qp.y);                                  // miter (sharp)
    return inside + outside - r;
}

// Box: xy = the clip rect's origin in DEVICE pixels, zw = its size. zw = 0 means THERE IS NO CLIP; z = -1, a clip on
// its owner's plane in slot x.
float4 ClipShapeBox(float slotIndex)
{
    if (slotIndex < 0.0) return float4(0.0, 0.0, 0.0, 0.0);

    POINTER(NodeSlot) nodes = Transforms;
    NodeSlot clip = nodes[(uint)slotIndex];
    if (clip.Params.x < 0.5) return float4(0.0, 0.0, 0.0, 0.0);
    if (clip.Params.y > 0.5) return float4(slotIndex, 0.0, -1.0, 0.0);

    return clip.World[0];
}

/// The four corner radii of that same clip, in device pixels.
float4 ClipShapeRadii(float slotIndex)
{
    if (slotIndex < 0.0) return float4(0.0, 0.0, 0.0, 0.0);

    POINTER(NodeSlot) nodes = Transforms;
    NodeSlot clip = nodes[(uint)slotIndex];
    if (clip.Params.x < 0.5) return float4(0.0, 0.0, 0.0, 0.0);

    return clip.World[1];
}

// Both halves of the clip shape in ONE table read, for a vertex stage that hands them to its pixel shader.
void ClipShapeBoxAndRadii(float slotIndex, out float4 box, out float4 radii)
{
    box = float4(0.0, 0.0, 0.0, 0.0);
    radii = float4(0.0, 0.0, 0.0, 0.0);
    if (slotIndex < 0.0) return;

    POINTER(NodeSlot) nodes = Transforms;
    NodeSlot clip = nodes[(uint)slotIndex];
    if (clip.Params.x < 0.5) return;

    box = clip.Params.y > 0.5 ? float4(slotIndex, 0.0, -1.0, 0.0) : clip.World[0];
    radii = clip.World[1];
}

// Coverage under a clip cut on its owner's plane: the fragment taken there by the slot's matrix, and measured against the
// clip's rounded rectangle in the owner's units - a pixel's stretch there is in the ramp. Behind the eye, nothing.
float PlaneClipCoverage(float2 fragment, NodeSlot clip)
{
    float3 p = float3(SurfacePixel(fragment), 1.0);
    float3 q = float3(dot(float3(clip.World[2].x, clip.World[2].y, clip.World[2].z), p),
                      dot(float3(clip.World[2].w, clip.World[3].x, clip.World[3].y), p),
                      dot(float3(clip.World[3].z, clip.World[3].w, clip.Params.z), p));
    if (q.z <= 0.0) return 0.0;

    float2 halfSize = max(clip.World[0].zw * 0.5, float2(1e-3, 1e-3));
    float2 local = q.xy / q.z - (clip.World[0].xy + halfSize);
    float lim = min(halfSize.x, halfSize.y);
    float4 r4 = min(clip.World[1], float4(lim, lim, lim, lim));

    float d = SdRoundRectJoin(local, halfSize, r4, 2);
    return saturate(0.5 - d / EdgeRamp(d, local, 1.0));
}

// Clip coverage from a single table read in the fragment stage, for passes that do not fetch the clip in their vertex
// stage (text).
float ClipCoverageBySlot(float2 fragment, float slotIndex)
{
    if (slotIndex < 0.0) return 1.0;

    POINTER(NodeSlot) nodes = Transforms;
    NodeSlot clip = nodes[(uint)slotIndex];
    if (clip.Params.x < 0.5) return 1.0;
    if (clip.Params.y > 0.5) return PlaneClipCoverage(fragment, clip);

    float2 halfSize = max(clip.World[0].zw * 0.5, float2(1.0, 1.0));
    float2 local = SurfacePixel(fragment) - (clip.World[0].xy + halfSize);
    float lim = min(halfSize.x, halfSize.y);
    float4 r4 = min(clip.World[1], float4(lim, lim, lim, lim));

    float d = SdRoundRectJoin(local, halfSize, r4, 2);
    // A pixel wide, as a fill's edge (CompositeFillBorder): wider, it faded the first row inside a straight side.
    return saturate(0.5 - d / EdgeRamp(d, local, 1.0));
}

// The fragment's coverage under that shape - no buffer access but for a clip on its owner's plane, read by its slot.
float ClipCoverage(float2 fragment, float4 box, float4 radii)
{
    if (box.z < 0.0)
    {
        POINTER(NodeSlot) nodes = Transforms;
        return PlaneClipCoverage(fragment, nodes[(uint)box.x]);
    }

    if (box.z <= 0.0) return 1.0;   // no clip

    float2 halfSize = max(box.zw * 0.5, float2(1.0, 1.0));
    float2 local = SurfacePixel(fragment) - (box.xy + halfSize);
    float lim = min(halfSize.x, halfSize.y);
    float4 r4 = min(radii, float4(lim, lim, lim, lim));

    float d = SdRoundRectJoin(local, halfSize, r4, 2);
    // A pixel wide, as a fill's edge (CompositeFillBorder): wider, it faded the first row inside a straight side.
    return saturate(0.5 - d / EdgeRamp(d, local, 1.0));
}
