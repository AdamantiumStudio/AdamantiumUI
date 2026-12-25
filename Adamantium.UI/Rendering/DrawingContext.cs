using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Rendering.Payloads;

namespace Adamantium.UI.Rendering;

public class DrawingContext : IDrawingContext, IDrawingContextInternal, IDrawingSession
{
   private IUIComponent _currentComponent;
   
   private readonly List<DrawCommand> drawCommands = new List<DrawCommand>();
   private readonly ConditionalWeakTable<TextLayout, ConditionalWeakTable<IUIComponent, PaintedText>> _painted = new();

   internal DrawingContext()
   {
   }

   // The placement the draw being recorded moves with: a placed overload records through the matrix overload and marks
   // what it records, so the two never part ways.
   private Placement _placing;

   protected void CreateCommand(object payload)
   {
      if (_placing != null && payload is IPlacedPayload placed)
      {
         placed.PlaceBy(_placing);
      }

      var command = new DrawCommand(
         _currentComponent,
         _currentComponent.RenderId,
         payload,
         GetRenderDataFromComponent());
      drawCommands.Add(command);
   }

   public void Clear()
   {
      drawCommands.Clear();
      _openGroups = 0;
   }

   // Groups the element being recorded has pushed and not yet popped.
   private int _openGroups;

   // Inside a group's masks: what is drawn there is drawn at full strength, with no bands (RenderData.DrawsMask).
   private int _drawingMask;

   private bool _drawingTextEffect;

   // Per-frame WorldTransform memo: the property recomposes the O(depth) chain on every call, and recording asks once
   // per draw command. Composed exactly as the property does.
   private readonly Dictionary<IUIComponent, Matrix4x4F> _worldMemo = new();

   public void BeginRecordFrame() => _worldMemo.Clear();

   private Matrix4x4F World(IUIComponent c)
   {
      if (_worldMemo.TryGetValue(c, out var world)) return world;

      var parent = c.RenderParent;
      world = parent != null ? c.LocalTransform * World(parent) : c.LocalTransform;
      _worldMemo[c] = world;
      return world;
   }

   public IReadOnlyList<IDrawCommand> GetDrawCommands()
   {
      // Taken once the element has drawn: a group it left open ends with its drawing.
      while (_openGroups > 0)
      {
         ((IDrawingSession)this).PopGroup();
      }

      return drawCommands;
   }

   public IDrawingSession ForControl(IUIComponent component)
   {
      _currentComponent = component;
      return this;
   }

   IDrawingSession IDrawingSession.DrawLine(Vector2<double> start, Vector2<double> end, Pen pen)
   {
      var payload = new LinePayload(start, end, pen);
      CreateCommand(payload);
      return this;
   }

   IDrawingSession IDrawingSession.DrawRectangle(Brush brush, Rect destinationRect, Pen pen)
   {
      return ((IDrawingSession)this).DrawRectangle(brush, destinationRect, CornerRadius.Empty, pen);
   }

   IDrawingSession IDrawingSession.DrawBorder(Brush background, Rect destinationRect, CornerRadius corners,
      Brush borderBrush, Thickness borderThickness)
   {
      var hasBorder = borderBrush.IsVisible()
         && (borderThickness.Left > 0 || borderThickness.Top > 0 || borderThickness.Right > 0 || borderThickness.Bottom > 0);
      // No border to draw -> this IS a plain rect, and saying so keeps one shape one payload (a frame payload with a
      // zero border would take the frame path in the shader for nothing).
      if (!hasBorder)
      {
         return ((IDrawingSession)this).DrawRectangle(background, destinationRect, corners);
      }

      var antiAlias = _currentComponent?.UseAnalyticAA ?? true;
      if (borderBrush is SolidColorBrush && TakesOutline(background))
      {
         CreateCommand(new RectanglePayload(background, destinationRect, corners, borderBrush, borderThickness)
         {
            AntiAlias = antiAlias
         });
         return this;
      }

      var hasFill = HasFill(background);
      if (hasFill)
      {
         CreateCommand(new RectanglePayload(background, destinationRect, corners, null, borderThickness)
         {
            AntiAlias = antiAlias, Part = FigurePart.Fill
         });
      }

      CreateCommand(new RectanglePayload(borderBrush, destinationRect, corners, null, borderThickness)
      {
         AntiAlias = antiAlias, Part = OutlinePart(hasFill)
      });
      return this;
   }

   private static bool TakesOutline(Brush fill)
   {
      // A picture may draw nothing yet, and its outline stands without it; the canvas's own brushes have no edge.
      return fill is null or SolidColorBrush or GradientBrush or PatternBrush or NoiseBrush or FractalBrush
         or MaterialBrush;
   }

   private static bool HasFill(Brush brush)
   {
      // Transparent now, a brush of one's own may be repainted later with nothing recorded again.
      return brush != null && !ReferenceEquals(brush, Brushes.Transparent);
   }

   private static Pen DrawnPen(Pen pen) => pen is { Thickness: > 0 } ? pen : null;

   private static bool DrawsPenApart(Pen pen, Brush fill)
   {
      // One instance carries one brush besides a color, so a pen in a brush of its own is drawn over the fill apart.
      return pen?.Brush != null && !(pen.Brush is SolidColorBrush && TakesOutline(fill));
   }

   private static FigurePart OutlinePart(bool hasFill) => hasFill ? FigurePart.OutlineOverFill : FigurePart.Outline;

   IDrawingSession IDrawingSession.DrawRectangle(Brush brush, Rect destinationRect, CornerRadius corners, Pen pen)
   {
      // No visible fill and no pen: create no render unit (transparent is the default Background; hit-testing uses
      // bounds).
      if (!brush.IsVisible() && pen == null)
         return this;

      // A fill of no area paints nothing: its smoothed edge alone would leave a line a pixel wide.
      if (pen == null && !(destinationRect.Width > 0 && destinationRect.Height > 0))
         return this;

      // The payload keeps the LIVE brush/pen and reads their immutable snapshots (Brush.Snapshot): a brush is animatable,
      // and a paint change repaints by RE-BAKING this payload rather than re-recording the element - so a payload holding a
      // snapshot taken here would pin the color forever.
      RecordRectangle(brush, destinationRect, corners, pen);
      return this;
   }

   private void RecordRectangle(Brush brush, Rect rect, CornerRadius corners, Pen pen)
   {
      // Whether this shape wants a fringe is the COMPONENT's answer, and here is the only place the component is
      // known - by record time it is gone.
      var antiAlias = _currentComponent?.UseAnalyticAA ?? true;
      pen = DrawnPen(pen);
      if (!DrawsPenApart(pen, brush))
      {
         CreateCommand(new RectanglePayload(brush, rect, corners, pen) { AntiAlias = antiAlias });
         return;
      }

      var hasFill = HasFill(brush);
      if (hasFill)
      {
         CreateCommand(new RectanglePayload(brush, rect, corners, null)
         {
            AntiAlias = antiAlias, Part = FigurePart.Fill
         });
      }

      CreateCommand(new RectanglePayload(pen.LiveBrush, rect, corners, pen)
      {
         AntiAlias = antiAlias, Part = OutlinePart(hasFill)
      });
   }

   private void RecordEllipse(Brush brush, Rect rect, double startAngle, double sweepAngle, EllipseType type, Pen pen,
      double ringThickness)
   {
      pen = DrawnPen(pen);
      if (!DrawsPenApart(pen, brush))
      {
         CreateCommand(new EllipsePayload(brush, rect, startAngle, sweepAngle, type, pen)
         {
            RingThickness = ringThickness
         });
         return;
      }

      var hasFill = HasFill(brush);
      if (hasFill)
      {
         CreateCommand(new EllipsePayload(brush, rect, startAngle, sweepAngle, type, null)
         {
            RingThickness = ringThickness, Part = FigurePart.Fill
         });
      }

      CreateCommand(new EllipsePayload(pen.LiveBrush, rect, startAngle, sweepAngle, type, pen)
      {
         RingThickness = ringThickness, Part = OutlinePart(hasFill)
      });
   }

   private void RecordPolygon(Brush brush, Rect rect, int corners, Pen pen, double ringThickness, double startAngle)
   {
      pen = DrawnPen(pen);
      if (!DrawsPenApart(pen, brush))
      {
         CreateCommand(new RegularPolygonPayload(brush, rect, corners, pen)
         {
            RingThickness = ringThickness, StartAngle = startAngle
         });
         return;
      }

      var hasFill = HasFill(brush);
      if (hasFill)
      {
         CreateCommand(new RegularPolygonPayload(brush, rect, corners, null)
         {
            RingThickness = ringThickness, StartAngle = startAngle, Part = FigurePart.Fill
         });
      }

      CreateCommand(new RegularPolygonPayload(pen.LiveBrush, rect, corners, pen)
      {
         RingThickness = ringThickness, StartAngle = startAngle, Part = OutlinePart(hasFill)
      });
   }

   IDrawingSession IDrawingSession.DrawEllipse(Rect destinationRect,
      Brush brush,
      double startAngle,
      double sweepAngle,
      EllipseType ellipseType,
      Pen pen,
      double ringThickness)
   {
      RecordEllipse(brush, destinationRect, startAngle, sweepAngle, ellipseType, pen, ringThickness);
      return this;
   }

   IDrawingSession IDrawingSession.DrawRegularPolygon(Brush brush, Rect destinationRect, int corners, Pen pen, double ringThickness, double startAngle)
   {
      // Same invisible-draw skip as DrawRectangle: nothing to fill and no stroke records nothing.
      if (!brush.IsVisible() && pen == null) return this;

      RecordPolygon(brush, destinationRect, corners, pen, ringThickness, startAngle);
      return this;
   }

   IDrawingSession IDrawingSession.DrawGeometry(Brush brush, Geometry geometry, Pen pen)
   {
      // Same invisible-draw skip as DrawRectangle: a transparent/null fill with no stroke records nothing.
      if (!brush.IsVisible() && pen == null) return this;
      var payload = new GeometryPayload(brush, geometry, pen);
      CreateCommand(payload);
      return this;
   }

   IDrawingSession IDrawingSession.DrawGeometry(Brush brush, Geometry geometry, Pen pen, Matrix4x4F transform)
   {
      if (!brush.IsVisible() && pen == null) return this;
      CreateCommand(new GeometryPayload(brush, geometry, pen, transform));
      return this;
   }

   IDrawingSession IDrawingSession.DrawGeometry(Brush brush, Geometry geometry, Pen pen, Placement placement)
   {
      if (placement == null) return ((IDrawingSession)this).DrawGeometry(brush, geometry, pen);

      BeginPlaced(placement);
      try
      {
         return ((IDrawingSession)this).DrawGeometry(brush, geometry, pen, placement.Matrix);
      }
      finally
      {
         _placing = null;
      }
   }

   IDrawingSession IDrawingSession.DrawRectangle(Brush brush, Rect destinationRect, CornerRadius corners, Pen pen,
      Placement placement)
   {
      if (placement == null) return ((IDrawingSession)this).DrawRectangle(brush, destinationRect, corners, pen);
      if (!brush.IsVisible() && pen == null) return this;

      BeginPlaced(placement);
      try
      {
         RecordRectangle(brush, destinationRect, corners, pen);
      }
      finally
      {
         _placing = null;
      }

      return this;
   }

   IDrawingSession IDrawingSession.DrawEllipse(Rect destinationRect, Brush brush, Pen pen, Placement placement)
   {
      if (placement == null)
      {
         return ((IDrawingSession)this).DrawEllipse(destinationRect, brush, 0, 360, EllipseType.Sector, pen);
      }

      if (!brush.IsVisible() && pen == null) return this;

      BeginPlaced(placement);
      try
      {
         RecordEllipse(brush, destinationRect, 0, 360, EllipseType.Sector, pen, 0);
      }
      finally
      {
         _placing = null;
      }

      return this;
   }

   IDrawingSession IDrawingSession.DrawRegularPolygon(Brush brush, Rect destinationRect, int corners, double startAngle,
      Pen pen, Placement placement)
   {
      if (placement == null)
      {
         return ((IDrawingSession)this).DrawRegularPolygon(brush, destinationRect, corners, pen, 0, startAngle);
      }

      if (!brush.IsVisible() && pen == null) return this;

      BeginPlaced(placement);
      try
      {
         RecordPolygon(brush, destinationRect, corners, pen, 0, startAngle);
      }
      finally
      {
         _placing = null;
      }

      return this;
   }

   private void BeginPlaced(Placement placement)
   {
      placement.DrawnBy(_currentComponent);
      _placing = placement;
   }

   IDrawingSession IDrawingSession.DrawImage(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners)
   {
      var payload = new ImagePayload(filter, image, destinationRect, corners);
      CreateCommand(payload);
      return this;
   }

   IDrawingSession IDrawingSession.DrawImage(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners, Rect sourceUv)
   {
      var payload = new ImagePayload(filter, image, destinationRect, corners, sourceUv);
      CreateCommand(payload);
      return this;
   }

   IDrawingSession IDrawingSession.DrawImage(ImageSource image, Brush filter, Rect destinationRect, Matrix4x4F transform)
   {
      CreateCommand(new ImagePayload(filter, image, destinationRect, CornerRadius.Empty, localTransform: transform));
      return this;
   }

   IDrawingSession IDrawingSession.DrawColoredMesh(ColoredMesh mesh, Matrix4x4F transform)
   {
      ArgumentNullException.ThrowIfNull(mesh);
      if (mesh.Vertices.Count > 0) CreateCommand(new ColoredMeshPayload(mesh, transform));
      return this;
   }

   IDrawingSession IDrawingSession.DrawParticles(ParticleMoment moment)
   {
      ArgumentNullException.ThrowIfNull(moment);
      CreateCommand(new ParticlesPayload(moment));
      return this;
   }

   IDrawingSession IDrawingSession.DrawImageFrame(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners, int frameLayer)
   {
      var payload = new ImagePayload(filter, image, destinationRect, corners, null, frameLayer);
      CreateCommand(payload);
      return this;
   }

   IDrawingSession IDrawingSession.DrawImageFrame(ImageSource image, Brush filter, Rect destinationRect, CornerRadius corners,
      int frameLayer, Rect sourceUv)
   {
      var payload = new ImagePayload(filter, image, destinationRect, corners, sourceUv, frameLayer);
      CreateCommand(payload);
      return this;
   }

   public IDrawingSession PushImage(ImageSource image)
   {
      throw new NotImplementedException();
   }

   /// <summary>The GPU draws a text's glyph effects with its glyphs.</summary>
   public bool DrawsGlyphEffects => true;

   IDrawingSession IDrawingSession.DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout, Brush foreground, Brush background, Brush stroke)
   {
      // Only emit the text's background rect when it's actually visible. Every TextBlock passed its Background here
      // (default Brushes.Transparent), so each list item's text was creating an invisible fill unit + fringe on top of
      // the (now batched) glyphs - a big slice of a long list's cost. The glyph draw itself is always recorded below.
      if (background.IsVisible())
         CreateCommand(new RectanglePayload(background, new Rect(desiredSize), CornerRadius.Empty, null));
      RecordText(renderingParameters, desiredSize, textLayout, foreground, background, stroke);
      return this;
   }

   private void RecordText(TextRenderingParameters parameters, Size<double> size, TextLayout layout, Brush foreground,
      Brush background, Brush stroke, Matrix4x4F? transform = null, IReadOnlyList<GlyphEffect> effects = null,
      RectangleF? window = null, Rect? ink = null)
   {
      if (!PaintedText.Fills(foreground, layout, effects))
      {
         CreateCommand(new TextPayload(parameters, size, layout, foreground, background, stroke, transform, effects,
            window) { Ink = ink });
         return;
      }

      // An overflow draws a part of its block's own layout, so the letters are those of who draws them.
      var painted = _painted.GetOrCreateValue(layout).GetOrCreateValue(_currentComponent);
      painted.Update(parameters, layout, foreground, effects, window);
      var place = transform ?? Matrix4x4F.Identity;

      // Drawn with the placement itself, which moves an outline and the group a brush may need alike. A mirror is a
      // matrix of its own, which a placement's would replace.
      var placement = _placing;
      if (placement == null)
      {
         _drawingTextEffect = true;
         painted.DrawReflections(this, foreground, place);
         _drawingTextEffect = false;
      }

      if (painted.HasQuads(effects))
      {
         CreateCommand(new TextPayload(parameters, size, layout, PaintedText.QuadsColor(foreground), background, stroke,
            transform, painted.QuadsEffects(effects, foreground), window) { Ink = ink });
      }

      _placing = null;
      painted.Draw(this, foreground, effects, place, placement);
      _placing = placement;
   }

   IDrawingSession IDrawingSession.DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout, Brush foreground, Brush background, Brush stroke, Matrix4x4F transform)
   {
      // The background sits where the run does, so it takes the same matrix - a rectangle of the element would stay
      // behind at its origin.
      if (background.IsVisible())
         ((IDrawingSession)this).DrawGeometry(background, new RectangleGeometry(new Rect(desiredSize)), null, transform);

      RecordText(renderingParameters, desiredSize, textLayout, foreground, background, stroke, transform);
      return this;
   }

   IDrawingSession IDrawingSession.DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout, Brush foreground, Brush background, Brush stroke, Placement placement)
   {
      if (placement == null)
      {
         return ((IDrawingSession)this).DrawText(renderingParameters, desiredSize, textLayout, foreground, background, stroke);
      }

      BeginPlaced(placement);
      try
      {
         return ((IDrawingSession)this).DrawText(renderingParameters, desiredSize, textLayout, foreground, background,
            stroke, placement.Matrix);
      }
      finally
      {
         _placing = null;
      }
   }

   IDrawingSession IDrawingSession.DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout, Brush foreground, Brush background, Brush stroke, IReadOnlyList<GlyphEffect> effects)
   {
      if (background.IsVisible())
         CreateCommand(new RectanglePayload(background, new Rect(desiredSize), CornerRadius.Empty, null));

      RecordText(renderingParameters, desiredSize, textLayout, foreground, background, stroke, effects: effects);
      return this;
   }

   IDrawingSession IDrawingSession.DrawText(TextRenderingParameters renderingParameters, Size<double> desiredSize, TextLayout textLayout, Brush foreground, Brush background, Brush stroke, IReadOnlyList<GlyphEffect> effects, RectangleF window)
   {
      if (background.IsVisible())
         CreateCommand(new RectanglePayload(background, new Rect(desiredSize), CornerRadius.Empty, null));

      RecordText(renderingParameters, desiredSize, textLayout, foreground, background, stroke, null, effects, window);
      return this;
   }

   IDrawingSession IDrawingSession.DrawGlyphs(GlyphRun run, Brush fill, Pen stroke, Matrix4x4F transform)
   {
      ArgumentNullException.ThrowIfNull(run);
      if (run.Glyphs.Count == 0) return this;

      if (fill.IsVisible())
      {
         var layout = run.Layout;
         RecordText(PlacedGlyphs, layout.CalculatedLayoutSize, layout, fill, null, null, transform, ink: run.Bounds);
      }

      if (stroke != null)
      {
         ((IDrawingSession)this).DrawGeometry(null, run.Outline, stroke, transform);
      }

      return this;
   }

   // Placed glyphs stand where their run says: no area to align them in.
   private static readonly TextRenderingParameters PlacedGlyphs = new();

   // A group is recorded as marks around ordinary draws (GroupMarkKind): its masks are drawn between their marks - the
   // path and the glyphs as coverage, the soft mask as its picture - and its content after them.
   IDrawingSession IDrawingSession.PushGroup(DrawingGroupOptions options)
   {
      ArgumentNullException.ThrowIfNull(options);
      if (options.ClipPlacement != null && !options.ClipTransform.IsIdentity)
      {
         throw new ArgumentException("A clip given in a placement's units has no transform of its own.",
            nameof(options));
      }

      CreateCommand(GroupMarkPayload.Begin(options, RectClipOf(options)));
      var session = (IDrawingSession)this;
      _drawingMask++;
      try
      {
         if (options.Clip != null)
         {
            CreateCommand(GroupMarkPayload.MaskBegin(MaskKind.Alpha, default));
            if (options.ClipPlacement != null)
            {
               session.DrawGeometry(Brushes.Black, options.Clip, null, options.ClipPlacement);
            }
            else
            {
               session.DrawGeometry(Brushes.Black, options.Clip, null, options.ClipTransform);
            }

            CreateCommand(GroupMarkPayload.MaskEnd);
         }

         if (options.TextClip is { Count: > 0 } glyphs)
         {
            CreateCommand(GroupMarkPayload.MaskBegin(MaskKind.Alpha, default));
            foreach (var clip in glyphs)
            {
               session.DrawGlyphs(clip.Run, Brushes.Black, null, clip.Transform);
            }

            CreateCommand(GroupMarkPayload.MaskEnd);
         }

         if (options.Mask != null)
         {
            CreateCommand(GroupMarkPayload.MaskBegin(options.MaskKind, options.MaskBackdrop));
            options.Mask.Render(this, options.MaskTransform, null);
            CreateCommand(GroupMarkPayload.MaskEnd);
         }
      }
      finally
      {
         _drawingMask--;
      }

      CreateCommand(GroupMarkPayload.ContentBegin);
      _openGroups++;
      return this;
   }

   IDrawingSession IDrawingSession.PopGroup()
   {
      if (_openGroups == 0)
      {
         throw new InvalidOperationException("No group to end: PopGroup without a PushGroup.");
      }

      _openGroups--;
      CreateCommand(GroupMarkPayload.End);
      return this;
   }

   // The clip as a rectangle in the element's units - or its placement's - when cutting to it is all the group does and it
   // lies along their axes: then the walk can cut by a scissor instead of a mask.
   private static Rect? RectClipOf(DrawingGroupOptions options)
   {
      if (options.Clip is not RectangleGeometry { Transform: null } rectangle || rectangle.CornerRadius != CornerRadius.Empty
          || options.TextClip is { Count: > 0 } || options.Mask != null || options.BlendMode != BlendMode.Normal
          || options.Opacity < 1)
      {
         return null;
      }

      var transform = options.ClipTransform;
      return RenderCache.AlongTheAxes(transform) ? rectangle.Rect.TransformToAABB(transform) : null;
   }

   private RenderData GetRenderDataFromComponent()
   {
      if (_drawingMask > 0)
      {
         return new RenderData(1f, World(_currentComponent), _currentComponent.ClipToBounds,
            _currentComponent.ClipRectangle) { DrawsMask = true, DrawsTextEffect = _drawingTextEffect };
      }

      var renderData = new RenderData(GetEffectiveOpacity(),
         World(_currentComponent),
         _currentComponent.ClipToBounds,
         _currentComponent.ClipRectangle) { DrawsTextEffect = _drawingTextEffect };
      // Baked HERE, on the record thread: the aura/shadow objects are edited from the loop thread, so the renderer gets
      // values, never the live objects. Read ONCE - both bakes want the aura, and a property read is not free.
      var aura = _currentComponent.Aura;
      renderData.Halo = HaloBake.From(aura, _currentComponent.Shadow);
      renderData.LivingHalo = HaloBake.Living(aura, GradientBake.PackPalette);
      //renderData.CustomEffect = _currentComponent.Effect TODO: implement custom effects for controls
      return renderData;
   }

   // Own Opacity times every ancestor's (WPF semantics); SelfOpacity applies to this element's draws only, never to
   // descendants.
   private float GetEffectiveOpacity()
   {
      var opacity = _currentComponent.Opacity * _currentComponent.SelfOpacity;
      for (var parent = _currentComponent.VisualParent; parent != null; parent = parent.VisualParent)
         opacity *= parent.Opacity;
      return (float)opacity;
   }
}