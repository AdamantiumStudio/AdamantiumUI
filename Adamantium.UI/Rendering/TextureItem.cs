using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.UI.Rendering;

/// <summary>
/// One textured rounded-rect instance (BatchEffect.fx, pass TexRect), matching <c>TexRectData</c>; the texture is bound
/// per segment (<see cref="TextureBatchCollector"/>).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TextureItem
{
    /// <summary>World-space bounds: x, y, w, h.</summary>
    public Vector4F Bounds;

    /// <summary>.x = corner radius (device px; NEGATIVE = draw the ellipse SDF instead); .y = transform-table slot;
    /// .z = repeat flag (1 = the tile repeats; 0 = a single copy, which must never wrap); .w = mirror flags
    /// (1 = X, 2 = Y, 3 = both).</summary>
    public Vector4F Params;

    /// <summary>The four corner radii: x = top-left, y = top-right, z = bottom-right, w = bottom-left.</summary>
    public Vector4F Radii;

    /// <summary>The tile GRID over <see cref="Bounds"/>: tiles per axis (.xy) and where the grid starts, in tiles (.zw).
    /// Fractional counts are allowed - a tiled edge rarely divides evenly, and cutting the last tile short is what a
    /// tiled surface must do.</summary>
    public Vector4F Tile;

    /// <summary>The tile grid's rotation: 2x2 that maps a fragment back into the unturned grid, row-major.
    /// The inverse, the shape's aspect and the turn's center are folded in by TileBrushLayout.</summary>
    public Vector4F Rotation;

    /// <summary>The rectangle the content occupies inside ONE tile: offset x, y and scale w, h, in 0..1 of the tile.
    /// A field of its own because the SHAPE must not shrink with the picture - baked as the bounds, a Uniform fill
    /// turned a circle into an oval.</summary>
    public Vector4F Drawn;

    /// <summary>The sub-rectangle of the source to sample, normalized: x, y, w, h. A whole image is (0,0,1,1); one
    /// slice of a nine-slice is its own ninth.</summary>
    public Vector4F UvRect;

    /// <summary>Multiplied into the sampled color, straight RGBA, opacity folded into the alpha. White = the image as
    /// it is; a color tints it, which is how one grayscale skin serves several themes. Four BYTES, read by the shader
    /// as a <c>uint8_t4</c>.</summary>
    public Color Tint;

    /// <summary>.x = the ROUNDED CLIP's slot this instance is cut by, .y = the OPACITY slot its alpha is read from
    /// (-1 for either = none); .z = the layer of an array source (<see cref="Core.Media.Imaging.ImageLayer"/>); .w spare.
    /// A field of its own because every component of every other field is spoken for - the picture, its tiling and its
    /// pen use them all.</summary>
    public Vector4F Clip;

    /// <summary>What the sampled color is changed by before the tint, zero for none: .x brightness added, .y contrast
    /// (1 + y around the middle gray), .z saturation (1 + z away from the color's own gray); .w spare.</summary>
    public Vector4F Adjust;

    /// <summary>A rect's border thickness per side - left, top, right, bottom; all zero for none. The picture leaves it
    /// free, or with <see cref="Clip"/>.w = 1 is drawn on it alone.</summary>
    public Vector4F Inset;
}
