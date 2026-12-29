using System.Collections.Generic;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;

namespace Adamantium.UITests.Rendering;

/// <summary>Captures what a drawing replays, so a test can assert the CALLS a Drawing makes without a GPU.</summary>
internal sealed class RecordingDrawingSession : IDrawingSession
{
    public List<(Brush Brush, Geometry Geometry, Pen Pen, Matrix4x4F Transform)> Geometries { get; } = [];

    public List<(ImageSource Image, Rect Destination)> Images { get; } = [];

    /// <summary>The shapes, texts and placed pictures in the order they came: "shape", "text", "picture".</summary>
    public List<string> Order { get; } = [];

    public IDrawingSession DrawGeometry(Brush brush, Geometry geometry, Pen pen, Matrix4x4F transform)
    {
        Geometries.Add((brush, geometry, pen, transform));
        Order.Add("shape");
        return this;
    }

    public IDrawingSession DrawGeometry(Brush brush, Geometry geometry, Pen pen = null) =>
        DrawGeometry(brush, geometry, pen, Matrix4x4F.Identity);

    public IDrawingSession DrawImage(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners)
    {
        Images.Add((image, destinationRect));
        return this;
    }

    public IDrawingSession DrawImage(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners, Rect sourceUv) =>
        DrawImage(image, filter, destinationRect, corners);

    public List<(ColoredMesh Mesh, Matrix4x4F Transform)> Meshes { get; } = [];

    public IDrawingSession DrawColoredMesh(ColoredMesh mesh, Matrix4x4F transform)
    {
        Meshes.Add((mesh, transform));
        return this;
    }

    public List<(ImageSource Image, Rect Destination, Matrix4x4F Transform)> PlacedImages { get; } = [];

    public IDrawingSession DrawImage(ImageSource image, Brush filter, Rect destinationRect, Matrix4x4F transform)
    {
        PlacedImages.Add((image, destinationRect, transform));
        Order.Add("picture");
        return this;
    }

    public IDrawingSession DrawImageFrame(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners, int frameLayer) =>
        DrawImageFrame(image, filter, destinationRect, corners, frameLayer, new Rect(0, 0, 1, 1));

    public List<(ImageSource Image, Rect Destination, int Layer, Rect SourceUv)> Frames { get; } = [];

    public IDrawingSession DrawImageFrame(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners,
        int frameLayer, Rect sourceUv)
    {
        Frames.Add((image, destinationRect, frameLayer, sourceUv));
        return DrawImage(image, filter, destinationRect, corners);
    }

    public List<(Vector2<double> Start, Vector2<double> End, Pen Pen)> Lines { get; } = [];

    public IDrawingSession DrawLine(Vector2<double> start, Vector2<double> end, Pen pen)
    {
        Lines.Add((start, end, pen));
        return this;
    }

    public List<(Brush Brush, Rect Destination, Pen Pen)> Rectangles { get; } = [];

    public IDrawingSession DrawRectangle(Brush brush, Rect destinationRect, Pen pen = null)
    {
        Rectangles.Add((brush, destinationRect, pen));
        return this;
    }

    // RECORDED like the square-cornered one. It used to answer nothing, so a test could not tell a control that draws a
    // rounded ground from one that draws nothing at all - which is the whole question about a picture with no file.
    public IDrawingSession DrawRectangle(Brush brush, Rect destinationRect, CornerRadius corners, Pen pen = null)
    {
        Rectangles.Add((brush, destinationRect, pen));
        return this;
    }

    public IDrawingSession DrawBorder(Brush background, Rect destinationRect, CornerRadius corners, Brush borderBrush,
        Thickness borderThickness) => this;

    public IDrawingSession DrawEllipse(Rect destinationRect, Brush brush, double startAngle, double sweepAngle,
        EllipseType ellipseType, Pen pen = null, double ringThickness = 0) => this;

    public IDrawingSession DrawRegularPolygon(Brush brush, Rect destinationRect, int corners, Pen pen = null,
        double ringThickness = 0, double startAngle = 0) => this;

    public List<(TextLayout Layout, Matrix4x4F Transform, double Width)> Texts { get; } = [];

    public IDrawingSession DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout,
        Brush foreground, Brush background, Brush stroke, Matrix4x4F transform)
    {
        Texts.Add((textLayout, transform, desiredSize.Width));
        TextBackgrounds.Add(background);
        Order.Add("text");
        return this;
    }

    /// <summary>The background each text in <see cref="Texts"/> was drawn with.</summary>
    public List<Brush> TextBackgrounds { get; } = [];

    /// <summary>The size each block's text and background were drawn in, by the overloads a block draws with.</summary>
    public List<Size<double>> BlockTextSizes { get; } = [];

    public IDrawingSession DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout,
        Brush foreground, Brush background, Brush stroke)
    {
        BlockTextSizes.Add(desiredSize);
        BlockTexts.Add((textLayout, renderingParameters.TextArea.Y));
        return this;
    }

    public List<(TextLayout Layout, int Top)> BlockTexts { get; } = [];

    public IDrawingSession DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout,
        Brush foreground, Brush background, Brush stroke, Placement placement) =>
        DrawText(renderingParameters, desiredSize, textLayout, foreground, background, stroke, placement?.Matrix ?? Matrix4x4F.Identity);

    public IDrawingSession DrawGeometry(Brush brush, Geometry geometry, Pen pen, Placement placement) =>
        DrawGeometry(brush, geometry, pen, placement?.Matrix ?? Matrix4x4F.Identity);

    public IDrawingSession DrawRectangle(Brush brush, Rect destinationRect, CornerRadius corners, Pen pen,
        Placement placement) =>
        DrawRectangle(brush, destinationRect, corners, pen);

    public IDrawingSession DrawEllipse(Rect destinationRect, Brush brush, Pen pen, Placement placement) => this;

    public IDrawingSession DrawRegularPolygon(Brush brush, Rect destinationRect, int corners, double startAngle, Pen pen,
        Placement placement) => this;

    public List<IReadOnlyList<GlyphEffect>> Effects { get; } = [];

    public IDrawingSession DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout,
        Brush foreground, Brush background, Brush stroke, IReadOnlyList<GlyphEffect> effects)
    {
        Effects.Add(effects);
        BlockTextSizes.Add(desiredSize);
        return this;
    }

    public List<(TextLayout Layout, RectangleF Window)> Windows { get; } = [];

    public IDrawingSession DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout,
        Brush foreground, Brush background, Brush stroke, IReadOnlyList<GlyphEffect> effects, RectangleF window)
    {
        Windows.Add((textLayout, window));
        BlockTextSizes.Add(desiredSize);
        return this;
    }

    public List<(GlyphRun Run, Brush Fill, Pen Stroke, Matrix4x4F Transform)> GlyphRuns { get; } = [];

    public IDrawingSession DrawGlyphs(GlyphRun run, Brush fill, Pen stroke, Matrix4x4F transform)
    {
        GlyphRuns.Add((run, fill, stroke, transform));
        return this;
    }

    public List<DrawingGroupOptions> Groups { get; } = [];

    public int GroupsOpen { get; private set; }

    public IDrawingSession PushGroup(DrawingGroupOptions options)
    {
        Groups.Add(options);
        GroupsOpen++;
        return this;
    }

    public IDrawingSession PopGroup()
    {
        GroupsOpen--;
        return this;
    }

    public IDrawingSession PushImage(ImageSource image) => this;

    /// <summary>Whether it stands for a session that draws text's glyph effects itself, as the screen does.</summary>
    public bool DrawsGlyphEffects { get; init; }
}
