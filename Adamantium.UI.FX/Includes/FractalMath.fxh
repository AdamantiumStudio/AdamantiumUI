// FRACTALS - the color of an escape-time or Newton fractal at a point of a box, for a figure's fill and for a pen along
// any line. Include after CommonData.fxh.

struct FractalFill
{
    float4 Params;       // .y type (0 Julia/1 Mandelbrot), .w max iterations
    float4 Geom;         // .x/.y complex-plane center, .z zoom, .w Multibrot exponent
    float4 Julia;        // .x/.y Julia constant C, .z animate flag
    float4 Color1;       // straight RGBA
    float4 Color2;       // straight RGBA
};

// The most steps any fractal takes; mirrors FractalRectCollector.MaxIterations.
int FractalSteps(FractalFill it)
{
    return min(int(it.Params.w), 2000);
}

// Point -> complex plane units, aspect-correct: the smaller axis spans 3/zoom around the center, so pixels stay square.
float2 FractalOffset(FractalFill it, float2 p, float2 half)
{
    return (p / max(min(half.x, half.y), 1e-4)) * (1.5 / max(it.Geom.z, 1e-4));
}

// Newton fractal for z^3 - 1: iterate z -= (z^3-1)/(3z^2) and color by which of the 3 cube roots of unity it converges to
// (a different look from escape-time: smooth color basins with a fractal border). The two brush colors take two roots,
// their blend the third; converging in more steps (near a border) darkens, so the boundary detail shows. Animate flows it.
float4 NewtonColor(float2 z, int maxIt, bool animate, float4 c1, float4 c2)
{
    float2 r0 = float2(1.0, 0.0);
    float2 r1 = float2(-0.5, 0.8660254);
    float2 r2 = float2(-0.5, -0.8660254);
    int hit = -1;
    int i = 0;
    for (i = 0; i < maxIt; i++)
    {
        float2 z2 = float2(z.x * z.x - z.y * z.y, 2.0 * z.x * z.y);              // z^2
        float2 z3 = float2(z2.x * z.x - z2.y * z.y, z2.x * z.y + z2.y * z.x);    // z^3
        float2 num = float2(z3.x - 1.0, z3.y);                                  // z^3 - 1
        float2 den = float2(3.0 * z2.x, 3.0 * z2.y);                            // 3z^2
        float dd = dot(den, den);
        if (dd < 1e-12) break;                                                  // derivative ~0: stationary
        z -= float2(num.x * den.x + num.y * den.y, num.y * den.x - num.x * den.y) / dd;   // z -= num/den (complex divide)
        if (dot(z - r0, z - r0) < 1e-4) { hit = 0; break; }
        if (dot(z - r1, z - r1) < 1e-4) { hit = 1; break; }
        if (dot(z - r2, z - r2) < 1e-4) { hit = 2; break; }
    }

    float shade = 1.0 - float(i) / float(maxIt);
    if (animate) shade = frac(shade + Time * 0.05);

    float4 baseCol;
    if (hit == 0) baseCol = c1;
    else if (hit == 1) baseCol = c2;
    else if (hit == 2) baseCol = lerp(c1, c2, 0.5);
    else baseCol = float4(0.0, 0.0, 0.0, c1.w);   // never converged
    return float4(baseCol.rgb * shade, baseCol.w);
}

// The color at p, measured from the middle of a box of this half size: 0 quadratic, 1 Burning Ship, 2 Tricorn, 3 Celtic,
// 4 Multibrot, 5 Newton. In single floats, which carry a zoom of about 1e5.
float4 FractalColor(FractalFill it, float2 p, float2 half, int formula)
{
    float2 cp = it.Geom.xy + FractalOffset(it, p, half);
    bool animate = it.Julia.z > 0.5;
    int maxIt = FractalSteps(it);
    if (formula == 5)   // Newton: convergence basins, not escape-time (C-mode does not apply, so map the raw fragment)
    {
        return NewtonColor(cp, maxIt, animate, it.Color1, it.Color2);
    }

    bool mandelbrot = int(it.Params.y) == 1;     // C-mode: c is the fragment (else c is the Julia constant)
    float zoomAmp = 1.0 / max(it.Geom.z, 1.0);   // shrink morph amplitude as we zoom past 1x, so on-screen morph speed stays constant
    float expo = it.Geom.w;                      // Multibrot exponent d
    if (formula == 4 && animate)
    {
        expo = max(1.1, it.Geom.w + 2.0 * zoomAmp * sin(Time * 0.6));   // breathe the petals open/closed instead of drifting C
    }

    // Julia: z0 = fragment, c = constant (drifting when animate). Mandelbrot: z0 = 0, c = fragment.
    float2 z;
    float2 cc;
    if (mandelbrot)
    {
        z = float2(0.0, 0.0);
        cc = cp;
    }
    else
    {
        z = cp;
        cc = it.Julia.xy;
        if (animate && formula != 4)   // drift the Julia constant; amplitude ~ 1/Zoom so the on-screen morph speed is zoom-independent
        {
            float amp = 0.18 * zoomAmp;
            cc += float2(amp * cos(Time), amp * sin(Time * 0.86));
        }
    }

    int i = 0;
    for (i = 0; i < maxIt; i++)
    {
        if (formula == 1)         // Burning Ship: (|Re z| + i|Im z|)^2 + c
        {
            float2 za = float2(abs(z.x), abs(z.y));
            z = float2(za.x * za.x - za.y * za.y, 2.0 * za.x * za.y) + cc;
        }
        else if (formula == 2)    // Tricorn / Mandelbar: conj(z)^2 + c
        {
            z = float2(z.x * z.x - z.y * z.y, -2.0 * z.x * z.y) + cc;
        }
        else if (formula == 3)    // Celtic: |Re(z^2)| + i*Im(z^2) + c
        {
            float2 z2 = float2(z.x * z.x - z.y * z.y, 2.0 * z.x * z.y);
            z = float2(abs(z2.x), z2.y) + cc;
        }
        else if (formula == 4)    // Multibrot: z^d + c (polar power, so d may be fractional / animated)
        {
            float rr = length(z);
            float th = atan2(z.y, z.x);
            z = pow(rr, expo) * float2(cos(expo * th), sin(expo * th)) + cc;
        }
        else                      // Quadratic: z^2 + c
        {
            z = float2(z.x * z.x - z.y * z.y, 2.0 * z.x * z.y) + cc;
        }
        if (dot(z, z) > 256.0) break;   // large bail radius -> smoother continuous coloring
    }

    if (i >= maxIt)
    {
        return float4(0.0, 0.0, 0.0, it.Color1.w);   // inside the set: black (its alpha stays the fill's)
    }

    float sm = float(i) + 1.0 - log2(max(0.5 * log2(dot(z, z)), 1.0));   // smooth (continuous) escape count
    float ramp = sqrt(saturate(sm / float(maxIt)));
    if (animate && mandelbrot && formula != 4)   // Mandelbrot-mode: no C to morph, so flow the color ramp instead
    {
        ramp = frac(ramp + Time * 0.06);
    }

    return lerp(it.Color1, it.Color2, ramp);
}
