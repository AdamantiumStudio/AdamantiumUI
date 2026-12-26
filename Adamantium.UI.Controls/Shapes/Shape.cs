using System.Globalization;
using System.Runtime.InteropServices;
using Adamantium.Core.Collections;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Shapes;

public abstract class Shape : InputUIComponent
{
   protected Rect Rect;

   // A shape drawn from its own coordinates (Path, Polygon, Line) under a Stretch: its geometry's bounds - null when not
   // stretched -, the fit of them with the stroke into the size measured, then arranged - scaled, then moved -; the
   // clone of the source drawn under it, as WPF draws one - which source, as of which version, and the matrix it was
   // given -; under UniformToFill, the cut at the shape's edge.
   private Rect? _stretchedBounds;
   // Measured by its geometry (Path, Polygon, Line), not as a box (Rectangle, Ellipse) that fills its slot.
   private bool _sizedByGeometry;
   private Matrix4x4<double> _fit = Matrix4x4<double>.Identity;
   private Geometry _fitted;
   private Geometry _fittedFrom;
   private int _fittedVersion;
   private Matrix4x4<double>? _fittedBy;
   private DrawingGroupOptions _stretchCut;

   // The actual painted rectangle of the stroke in the control's local space (the geometry's authored coordinates grown
   // by the pen, including miter spikes). Drives the framework adorner/selection frame so it hugs the real stroked
   // bounds, not the bare geometry box. Distinct from the layout Bounds, which spans from the origin (WPF Stretch=None).
   public Rect RenderBounds { get; protected set; }

   protected Shape()
   {
   }

   // Measures a shape defined by intrinsic geometry (Line/Polygon/Path). The painted bounds are the GPU stroke's exact
   // extent (TryComputeStrokeBounds mirrors StrokeEffect.fx, including the miter spikes at sharp corners such as star
   // tips, up to the miter limit). The geometry keeps its authored coordinates (WPF Stretch=None); the element grows to include the stroke
   // so it no longer pokes past the control. With no visible stroke the bounds collapse to the bare geometry.
   // Under a Stretch the geometry is fitted to the available size instead, as WPF fits it: its bounds scaled - the
   // stroke not -, the stroke staying inside; see DrawStretched and Stretched.
   protected Size<double> MeasureStrokedGeometry(Rect geometryBounds, Size<double> availableSize,
      IReadOnlyList<(Vector2<double>[] Points, bool IsClosed)> contours = null)
   {
      var thickness = IsVisibleBrush(Stroke) ? StrokeThickness : 0.0;
      var half = thickness / 2.0;

      _sizedByGeometry = true;
      _stretchedBounds = null;
      if (Stretch != Stretch.None && (geometryBounds.Width > 0 || geometryBounds.Height > 0))
      {
         _stretchedBounds = geometryBounds;
         var stretched = FitStretch(availableSize);
         // What fills past the room it had - UniformToFill - is cut off by it, not grown into.
         var taken = new Size<double>(Math.Min(stretched.Width, availableSize.Width),
            Math.Min(stretched.Height, availableSize.Height));
         Rect = new Rect(taken);
         RenderBounds = Rect;
         return taken;
      }

      var min = new Vector2<double>(double.MaxValue);
      var max = new Vector2<double>(double.MinValue);

      // Floor: the geometry bbox grown by half the stroke. Always valid (a non-empty geometry never collapses to 0) and
      // exact for round/bevel joins and smooth outlines. Combined/group geometries whose contours aren't exposed at
      // measure time rely on this floor instead of collapsing.
      if (geometryBounds.Width > 0 || geometryBounds.Height > 0)
      {
         min = new Vector2<double>(geometryBounds.X - half, geometryBounds.Y - half);
         max = new Vector2<double>(geometryBounds.X + geometryBounds.Width + half, geometryBounds.Y + geometryBounds.Height + half);
      }

      // Refinement: union the exact stroke extent, which reaches past the bbox floor at sharp MITER corners (star tips).
      if (TryComputeStrokeBounds(contours, thickness, StrokeLineJoin, StrokeMiterLimit, StartLineCap, EndLineCap,
             out var smin, out var smax))
      {
         min = Vector2<double>.Min(min, smin);
         max = Vector2<double>.Max(max, smax);
      }

      if (max.X < min.X || max.Y < min.Y)
      {
         RenderBounds = default;
         Rect = default;
         return new Size<double>(0, 0);
      }

      // WPF Stretch=None: the geometry keeps its authored coordinates (a Line's X1/Y1, a Path's points), so the element
      // spans from its origin to the painted stroke's bottom-right - the size includes BOTH the geometry's own offset
      // and the stroke overhang (which fixes the stroke poking past the control without moving the shape). RenderBounds
      // is the stroke's actual bbox in that same local space, used by the adorner to frame it tightly.
      RenderBounds = new Rect(min, max);
      var size = new Size<double>(Math.Max(max.X, 0), Math.Max(max.Y, 0));
      Rect = new Rect(size);
      return size;
   }

   /// <summary>Draws <paramref name="source"/> as the shape: itself, or under a <see cref="Stretch"/> fitted to the
   /// shape's size, the pen not scaled - as WPF does, a clone of the source, made again when the source changes, its
   /// transform the source's own and then the fit; the source, maybe shared, not changed. A frozen mesh, which has let
   /// go of its points and is not cloned, is placed by the fit instead, its pen scaled with it. What UniformToFill fills
   /// past the shape is cut off at its edge.</summary>
   protected void DrawStretched(IDrawingSession session, Brush fill, Geometry source, Pen pen)
   {
      if (_stretchedBounds == null || source == null)
      {
         // Nothing retained of a source no longer drawn fitted; none, nothing drawn.
         _fitted = _fittedFrom = null;
         if (source != null)
         {
            session.DrawGeometry(fill, source, pen);
         }

         return;
      }

      var cuts = PushStretchCut(session);
      if (source is Core.Media.MeshGeometry { IsFrozen: true })
      {
         _fitted = _fittedFrom = null;
         session.DrawGeometry(fill, source, pen, _fit.As<float>());
      }
      else
      {
         if (!ReferenceEquals(_fittedFrom, source) || _fittedVersion != source.Version)
         {
            _fitted = source.Clone();
            _fittedFrom = source;
            _fittedVersion = source.Version;
            _fittedBy = null;
         }

         // A transform made for each fit, as WPF makes one: set once, it never tells anything of a change.
         var matrix = FitOf(source);
         if (_fittedBy != matrix)
         {
            _fitted.Transform = new MatrixTransform(matrix);
            _fittedBy = matrix;
         }

         session.DrawGeometry(fill, _fitted, pen);
      }

      if (cuts)
      {
         session.PopGroup();
      }
   }

   /// <summary>Draws <paramref name="own"/> - a geometry the shape made and no one else holds - as the shape: itself, or
   /// under a <see cref="Stretch"/> with the fit as its transform, the pen not scaled. What UniformToFill fills past the
   /// shape is cut off at its edge.</summary>
   protected void DrawOwnStretched(IDrawingSession session, Brush fill, Geometry own, Pen pen)
   {
      Matrix4x4<double>? fit = _stretchedBounds == null ? null : _fit;
      if (own.Transform is MatrixTransform placed ? placed.Matrix != fit : fit != null)
      {
         own.Transform = fit is { } matrix ? new MatrixTransform(matrix) : null;
      }

      var cuts = PushStretchCut(session);
      session.DrawGeometry(fill, own, pen);
      if (cuts)
      {
         session.PopGroup();
      }
   }

   /// <summary>The clone <see cref="DrawStretched"/> drew last for <paramref name="source"/> under a
   /// <see cref="Stretch"/>, placed as drawn - while it is still the source as it is, under the fit as it is; else null.
   /// </summary>
   protected Geometry FittedClone(Geometry source) =>
      _stretchedBounds != null && source != null && ReferenceEquals(_fittedFrom, source) &&
      _fittedVersion == source.Version && _fittedBy == FitOf(source)
         ? _fitted
         : null;

   // The source's own transform and then the fit: what its clone is drawn under.
   private Matrix4x4<double> FitOf(Geometry source) => source.Transform is { } own ? own.Matrix * _fit : _fit;

   /// <summary>Under UniformToFill, starts a group cut at the shape's edge - what fills past it is not drawn - and
   /// returns true: the caller ends it with <see cref="IDrawingSession.PopGroup"/>. False, and nothing started, else.
   /// </summary>
   protected bool PushStretchCut(IDrawingSession session)
   {
      if (_stretchedBounds == null || Stretch != Stretch.UniformToFill)
      {
         return false;
      }

      if (_stretchCut?.Clip is not RectangleGeometry { Rect: var cut } || cut != Rect)
      {
         _stretchCut = new DrawingGroupOptions { Clip = new RectangleGeometry(Rect) };
      }

      session.PushGroup(_stretchCut);
      return true;
   }

   /// <summary>Where <paramref name="point"/> of the shape's coordinates is drawn: itself, or under a
   /// <see cref="Stretch"/> fitted to the shape's size.</summary>
   protected Vector2<double> Stretched(Vector2<double> point) => _stretchedBounds == null
      ? point
      : new Vector2<double>(point.X * _fit.M11 + _fit.M41, point.Y * _fit.M22 + _fit.M42);

   /// <summary>The point of the shape's coordinates drawn at <paramref name="point"/>: the inverse of
   /// <see cref="Stretched"/>.</summary>
   protected Vector2<double> Unstretched(Vector2<double> point) =>
      _stretchedBounds == null || _fit.M11 == 0 || _fit.M22 == 0
         ? point
         : new Vector2<double>((point.X - _fit.M41) / _fit.M11, (point.Y - _fit.M42) / _fit.M22);

   // Extracts the outline contours (raw polyline points + closed flag) from a processed geometry mesh, mirroring the
   // stroke render path (RenderUnit.TryGetSolidContours) so the measured bounds match what is actually stroked.
   protected static List<(Vector2<double>[] Points, bool IsClosed)> GetContours(Mesh mesh)
   {
      List<(Vector2<double>[], bool)> list = [];
      if (mesh?.Contours != null)
      {
         foreach (var contour in mesh.Contours)
            if (contour.Points is { Length: >= 2 })
               list.Add((contour.Points, contour.IsGeometryClosed));
      }
      return list;
   }

   // CPU mirror of StrokeEffect.fx (OffsetPair + join/cap extents): the exact bounding box of the GPU stroke, so
   // RenderBounds/size hug it - including the miter spike that a flat half-thickness inflate misses at sharp corners, and
   // the bevel a corner past the miter limit gets instead. A closed contour has no caps (every vertex is a join); an open
   // one caps its two ends. MUST stay in sync with StrokeEffect.fx / GpuStrokeRenderComponent.
   protected static bool TryComputeStrokeBounds(
      IReadOnlyList<(Vector2<double>[] Points, bool IsClosed)> contours,
      double thickness, PenLineJoin join, double miterLimit, PenLineCap startCap, PenLineCap endCap,
      out Vector2<double> min, out Vector2<double> max)
   {
      min = new Vector2<double>(double.MaxValue);
      max = new Vector2<double>(double.MinValue);
      var any = false;
      var half = thickness / 2.0;

      foreach (var (points, isClosed) in contours ?? [])
      {
         var n = points?.Length ?? 0;
         if (n < 2) continue;

         for (var i = 0; i < n; i++)
         {
            var p = points[i];
            var isStart = !isClosed && i == 0;
            var isEnd = !isClosed && i == n - 1;

            if (isStart || isEnd)
            {
               var dir = SafeNormalize(isStart ? points[1] - points[0] : points[n - 1] - points[n - 2]);
               var cap = isStart ? startCap : endCap;
               var p0 = isStart ? p - dir * (CapShift(cap) * half) : p + dir * (CapShift(cap) * half);
               var perp = new Vector2<double>(-dir.Y, dir.X);
               Include(ref min, ref max, ref any, p0 + perp * half);
               Include(ref min, ref max, ref any, p0 - perp * half);
               if (cap != PenLineCap.Flat)   // round/triangle cap fans reach up to half beyond the endpoint
               {
                  Include(ref min, ref max, ref any, p + new Vector2<double>(half, half));
                  Include(ref min, ref max, ref any, p - new Vector2<double>(half, half));
               }
            }
            else
            {
               var d0 = SafeNormalize(p - points[(i - 1 + n) % n]);
               var d1 = SafeNormalize(points[(i + 1) % n] - p);
               if ((d0.X == 0 && d0.Y == 0) || (d1.X == 0 && d1.Y == 0))   // degenerate segment: basic half disc
               {
                  Include(ref min, ref max, ref any, p + new Vector2<double>(half, half));
                  Include(ref min, ref max, ref any, p - new Vector2<double>(half, half));
                  continue;
               }

               var n0 = new Vector2<double>(-d0.Y, d0.X);
               var n1 = new Vector2<double>(-d1.Y, d1.X);
               var sum = n0 + n1;
               var miter = SafeNormalize(sum);
               var denom = Vector2<double>.Dot(miter, n0);
               if (join == PenLineJoin.Miter && sum.X * sum.X + sum.Y * sum.Y > 1e-8 &&
                   denom * Pen.ClampMiterLimit(miterLimit) >= 1.0)
               {
                  var len = half / denom;
                  Include(ref min, ref max, ref any, p + miter * len);
                  Include(ref min, ref max, ref any, p - miter * len);
               }
               else
               {
                  Include(ref min, ref max, ref any, p + n0 * half);
                  Include(ref min, ref max, ref any, p - n0 * half);
                  Include(ref min, ref max, ref any, p + n1 * half);
                  Include(ref min, ref max, ref any, p - n1 * half);
                  if (join == PenLineJoin.Round)
                  {
                     Include(ref min, ref max, ref any, p + new Vector2<double>(half, half));
                     Include(ref min, ref max, ref any, p - new Vector2<double>(half, half));
                  }
               }
            }
         }
      }

      return any;
   }

   private static void Include(ref Vector2<double> min, ref Vector2<double> max, ref bool any, Vector2<double> p)
   {
      min = Vector2<double>.Min(min, p);
      max = Vector2<double>.Max(max, p);
      any = true;
   }

   private static Vector2<double> SafeNormalize(Vector2<double> v)
   {
      var len = Math.Sqrt(v.X * v.X + v.Y * v.Y);
      return len < 1e-9 ? default : new Vector2<double>(v.X / len, v.Y / len);
   }

   // Cap shift along the segment direction in units of half-thickness (matches StrokeEffect.fx CapShift): square
   // extends out by half, concave insets by half, others none.
   private static double CapShift(PenLineCap cap) =>
      cap == PenLineCap.Square ? 1.0 : cap is PenLineCap.ConcaveTriangle or PenLineCap.ConcaveRound ? -1.0 : 0.0;

   public static readonly AdamantiumProperty FillProperty = AdamantiumProperty.Register(nameof(Fill),
      typeof (Brush), typeof (Shape),
      new PropertyMetadata(Brushes.Transparent, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StrokeProperty = AdamantiumProperty.Register(nameof(Stroke),
      typeof (Brush), typeof (Shape),
      new PropertyMetadata(Brushes.Transparent, PropertyMetadataOptions.AffectsRender, StrokeChangedCallback));

   // The stroke's thickness, joins and caps are in what the shape takes; see MeasureStrokedGeometry.
   public static readonly AdamantiumProperty StrokeThicknessProperty =
      AdamantiumProperty.Register(nameof(StrokeThickness),
         typeof (Double), typeof (Shape),
         new PropertyMetadata((Double) 0,
            PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender, CoerceStrokeThickness ));

   public static readonly AdamantiumProperty StrokeDashArrayProperty =
      AdamantiumProperty.Register(nameof(StrokeDashArray),
         typeof (TrackingCollection<Double>), typeof(Shape), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StretchProperty = AdamantiumProperty.Register(nameof(Stretch),
      typeof (Stretch), typeof (Shape),
      new PropertyMetadata(Stretch.None,
         PropertyMetadataOptions.AffectsMeasure|PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StartLineCapProperty =
      AdamantiumProperty.Register(nameof(StartLineCap), typeof(PenLineCap), typeof(Shape),
         new PropertyMetadata(PenLineCap.Flat, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty EndLineCapProperty =
      AdamantiumProperty.Register(nameof(EndLineCap), typeof(PenLineCap), typeof(Shape),
         new PropertyMetadata(PenLineCap.Flat, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StrokeLineJoinProperty =
      AdamantiumProperty.Register(nameof(StrokeLineJoin), typeof(PenLineJoin), typeof(Shape),
         new PropertyMetadata(PenLineJoin.Miter, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StrokeMiterLimitProperty =
      AdamantiumProperty.Register(nameof(StrokeMiterLimit), typeof(Double), typeof(Shape),
         new PropertyMetadata(10d, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender));
      
   public static readonly AdamantiumProperty StrokeDashOffsetProperty =
      AdamantiumProperty.Register(nameof(StrokeDashOffset), typeof(Double), typeof(Shape),
         new PropertyMetadata(0d, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StrokeTrimStartProperty =
      AdamantiumProperty.Register(nameof(StrokeTrimStart), typeof(Double), typeof(Shape),
         new PropertyMetadata(0d, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StrokeTrimEndProperty =
      AdamantiumProperty.Register(nameof(StrokeTrimEnd), typeof(Double), typeof(Shape),
         new PropertyMetadata(1d, PropertyMetadataOptions.AffectsRender));

   // Symbolic dash pattern: a named sequence (StrokeDashSymbols, e.g. "Dash Dot Dot Dash") whose glyph widths + gap
   // come from StrokeDashGlyphs (e.g. "Dash=18, Dot=3, Gap=6", in pixels). When set it expands to the regular
   // StrokeDashArray, so you compose the pattern by name (Morse-codeable) instead of raw numbers.
   public static readonly AdamantiumProperty StrokeDashSymbolsProperty =
      AdamantiumProperty.Register(nameof(StrokeDashSymbols), typeof(String), typeof(Shape),
         new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StrokeDashGlyphsProperty =
      AdamantiumProperty.Register(nameof(StrokeDashGlyphs), typeof(String), typeof(Shape),
         new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

   // Cap on each dash/dot piece's two ends (the contour's real ends use Start/EndLineCap). Round -> round dots. The two
   // ends are separate properties, so a dash can be asymmetric - concave behind, convex tip in front = an arrowhead.
   public static readonly AdamantiumProperty StrokeDashStartCapProperty =
      AdamantiumProperty.Register(nameof(StrokeDashStartCap), typeof(PenLineCap), typeof(Shape),
         new PropertyMetadata(PenLineCap.ConvexRound, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty StrokeDashEndCapProperty =
      AdamantiumProperty.Register(nameof(StrokeDashEndCap), typeof(PenLineCap), typeof(Shape),
         new PropertyMetadata(PenLineCap.ConvexRound, PropertyMetadataOptions.AffectsRender));

   // Stretch the dash pattern so a CLOSED contour holds a whole number of periods. Off by default: a dashed border is
   // usually meant to keep the length it was given. On, the ring closes on itself at any size - what marching ants need,
   // since otherwise the leftover period shows up as one long dash at the seam.
   public static readonly AdamantiumProperty StrokeDashFitProperty =
      AdamantiumProperty.Register(nameof(StrokeDashFit), typeof(Boolean), typeof(Shape),
         new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));

   // Dash offset in PERIODS rather than pixels. Animate this 0 -> 1 and the dashes march exactly one step and land back
   // on themselves, whatever the dash array is - which is the whole point: a marching pattern should not make its author
   // add up the array by hand and then remember to redo it whenever the pattern changes.
   public static readonly AdamantiumProperty StrokeDashPhaseProperty =
      AdamantiumProperty.Register(nameof(StrokeDashPhase), typeof(Double), typeof(Shape),
         new PropertyMetadata(0d, PropertyMetadataOptions.AffectsRender));

   // How the stroke brush is laid on: over the shape's bounds (as its fill is), or along the line - a gradient from end to
   // end, a pattern or a picture following every bend.
   public static readonly AdamantiumProperty StrokeBrushMappingProperty =
      AdamantiumProperty.Register(nameof(StrokeBrushMapping), typeof(PenBrushMapping), typeof(Shape),
         new PropertyMetadata(PenBrushMapping.Bounds, PropertyMetadataOptions.AffectsRender));

   // Where the stroke crosses itself: one pass, or two that paint each pixel once. Auto lets the brush decide.
   public static readonly AdamantiumProperty StrokeOverlapProperty =
      AdamantiumProperty.Register(nameof(StrokeOverlap), typeof(PenOverlap), typeof(Shape),
         new PropertyMetadata(PenOverlap.Auto, PropertyMetadataOptions.AffectsRender));

   public Brush Fill
   {
      get => GetValue<Brush>(FillProperty);
      set => SetValue(FillProperty, value);
   }

   public Brush Stroke
   {
      get => GetValue<Brush>(StrokeProperty);
      set => SetValue(StrokeProperty, value);
   }

   public Double StrokeThickness
   {
      get => GetValue<Double>(StrokeThicknessProperty);
      set => SetValue(StrokeThicknessProperty, value);
   }

   public TrackingCollection<Double> StrokeDashArray
   {
      get => GetValue<TrackingCollection<Double>>(StrokeDashArrayProperty);
      set => SetValue(StrokeDashArrayProperty, value);
   }

   public Stretch Stretch
   {
      get => GetValue<Stretch>(StretchProperty);
      set => SetValue(StretchProperty, value);
   }

   public PenLineCap StartLineCap
   {
      get => GetValue<PenLineCap>(StartLineCapProperty);
      set => SetValue(StartLineCapProperty, value);
   }

   public PenLineCap EndLineCap
   {
      get => GetValue<PenLineCap>(EndLineCapProperty);
      set => SetValue(EndLineCapProperty, value);
   }

   public PenLineJoin StrokeLineJoin
   {
      get => GetValue<PenLineJoin>(StrokeLineJoinProperty);
      set => SetValue(StrokeLineJoinProperty, value);
   }

   /// <summary>How far a miter join's point may reach, in half thicknesses from the corner; a sharper corner is beveled
   /// (see <see cref="Pen.MiterLimit"/>).</summary>
   public Double StrokeMiterLimit
   {
      get => GetValue<Double>(StrokeMiterLimitProperty);
      set => SetValue(StrokeMiterLimitProperty, value);
   }

   public Double StrokeDashOffset
   {
      get => GetValue<Double>(StrokeDashOffsetProperty);
      set => SetValue(StrokeDashOffsetProperty, value);
   }

   public Double StrokeTrimStart
   {
      get => GetValue<Double>(StrokeTrimStartProperty);
      set => SetValue(StrokeTrimStartProperty, value);
   }

   public Double StrokeTrimEnd
   {
      get => GetValue<Double>(StrokeTrimEndProperty);
      set => SetValue(StrokeTrimEndProperty, value);
   }

   public String StrokeDashSymbols
   {
      get => GetValue<String>(StrokeDashSymbolsProperty);
      set => SetValue(StrokeDashSymbolsProperty, value);
   }

   public String StrokeDashGlyphs
   {
      get => GetValue<String>(StrokeDashGlyphsProperty);
      set => SetValue(StrokeDashGlyphsProperty, value);
   }

   public PenLineCap StrokeDashStartCap
   {
      get => GetValue<PenLineCap>(StrokeDashStartCapProperty);
      set => SetValue(StrokeDashStartCapProperty, value);
   }

   public PenLineCap StrokeDashEndCap
   {
      get => GetValue<PenLineCap>(StrokeDashEndCapProperty);
      set => SetValue(StrokeDashEndCapProperty, value);
   }

   /// <summary>See <see cref="StrokeDashFitProperty"/>.</summary>
   public Boolean StrokeDashFit
   {
      get => GetValue<Boolean>(StrokeDashFitProperty);
      set => SetValue(StrokeDashFitProperty, value);
   }

   /// <summary>See <see cref="StrokeDashPhaseProperty"/>.</summary>
   public Double StrokeDashPhase
   {
      get => GetValue<Double>(StrokeDashPhaseProperty);
      set => SetValue(StrokeDashPhaseProperty, value);
   }

   /// <summary>See <see cref="StrokeBrushMappingProperty"/>.</summary>
   public PenBrushMapping StrokeBrushMapping
   {
      get => GetValue<PenBrushMapping>(StrokeBrushMappingProperty);
      set => SetValue(StrokeBrushMappingProperty, value);
   }

   /// <summary>See <see cref="StrokeOverlapProperty"/>.</summary>
   public PenOverlap StrokeOverlap
   {
      get => GetValue<PenOverlap>(StrokeOverlapProperty);
      set => SetValue(StrokeOverlapProperty, value);
   }
      
   private static object CoerceStrokeThickness(AdamantiumComponent adamantiumAdamantiumComponent, object baseValue)
   {
      Double value = (Double) baseValue;
      if (value < 0)
      {
         return (Double) 0;
      }
      return baseValue;
   }

   public Pen GetPen()
   {
      // No visible stroke (no/transparent stroke brush, or zero thickness) => NO pen at all. A fill-only shape must not
      // carry a phantom pen: it draws nothing, yet a non-null pen would disqualify the shape from its SDF fill batch
      // (RectBatch/EllipseBatch) and force a per-frame tessellation - the ellipse-grid resize freeze was exactly this.
      if (!IsVisibleBrush(Stroke) || StrokeThickness <= 0) return null;

      // A symbolic pattern (StrokeDashSymbols) expands into the dash array; otherwise the raw StrokeDashArray is used.
      return new Pen(
         Stroke,
         StrokeThickness,
         StrokeDashOffset,
         ExpandDashSymbols() ?? (IEnumerable<double>)StrokeDashArray,
         StartLineCap,
         EndLineCap,
         StrokeLineJoin,
         StrokeTrimStart,
         StrokeTrimEnd,
         StrokeDashStartCap,
         StrokeDashEndCap,
         StrokeDashFit,
         StrokeDashPhase)
      {
         BrushMapping = StrokeBrushMapping, Overlap = StrokeOverlap, MiterLimit = StrokeMiterLimit
      };
   }

   // Expands StrokeDashSymbols ("Dash Dot Dot Dash") into a dash array using the named widths + gap from
   // StrokeDashGlyphs ("Dash=18, Dot=3, Gap=6", in pixels). Each symbol contributes [width, gap]; an unknown or
   // zero-width symbol becomes a hair-width "dot" that the round dash cap renders as a circle. Returns null when no
   // symbolic pattern is set, so GetPen falls back to the raw StrokeDashArray.
   private List<double> ExpandDashSymbols()
   {
      var symbols = StrokeDashSymbols;
      if (string.IsNullOrWhiteSpace(symbols)) return null;

      var glyphs = ParseDashGlyphs(StrokeDashGlyphs);
      var gap = glyphs.TryGetValue("Gap", out var g) ? g : Math.Max(StrokeThickness, 1.0);

      var result = new List<double>();
      foreach (var token in symbols.Split([' ', ',', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
      {
         var width = glyphs.TryGetValue(token, out var w) ? w : 0.0;
         result.Add(Math.Max(width, 0.01));   // zero width -> epsilon; the round dash cap draws it as a dot
         result.Add(gap);
      }
      return result.Count > 0 ? result : null;
   }

   // Parses "Name=px, Name=px, Gap=px" into a name->pixels map (case-insensitive, invariant numbers).
   private static Dictionary<string, double> ParseDashGlyphs(string spec)
   {
      var map = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
      if (string.IsNullOrWhiteSpace(spec)) return map;
      foreach (var pair in spec.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
      {
         var kv = pair.Split('=', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
         if (kv.Length == 2 && double.TryParse(kv[1], NumberStyles.Any, CultureInfo.InvariantCulture, out var v))
            map[kv[0]] = v;
      }
      return map;
   }

   // --- Tight hit-testing helpers (narrow phase) -----------------------------------------------------------------
   // Shapes override IUIComponent.HitTestCore with their real geometry (see Line/Ellipse/Path) so a click inside a
   // shape's bounding box but off the shape itself doesn't select it. These helpers are the shared 2D math.

   /// <summary>Shortest distance from <paramref name="p"/> to the segment a-b (both in the shape's local space).</summary>
   protected static double DistanceToSegment(Vector2<double> p, Vector2<double> a, Vector2<double> b)
   {
      var abx = b.X - a.X;
      var aby = b.Y - a.Y;
      var lenSq = abx * abx + aby * aby;
      double t = lenSq < 1e-9 ? 0.0 : Math.Clamp(((p.X - a.X) * abx + (p.Y - a.Y) * aby) / lenSq, 0.0, 1.0);
      var dx = p.X - (a.X + t * abx);
      var dy = p.Y - (a.Y + t * aby);
      return Math.Sqrt(dx * dx + dy * dy);
   }

   /// <summary>A curve sampled densely along its parameter, resampled to <paramref name="samples"/> points - two at
   /// least, a straight chord - evenly along its length.</summary>
   protected static Vector2<double>[] ResampledEvenly(List<Vector2<double>> dense, uint samples)
   {
      var points = new Vector2<double>[Math.Max(samples, 2u)];
      MathHelper.Polyline.Resample<double>(CollectionsMarshal.AsSpan(dense), points);
      return points;
   }

   /// <summary>A brush that paints something (non-null, not the transparent brush, non-zero alpha) - so an unfilled
   /// shape doesn't hit-test on its empty interior, only on its stroke.</summary>
   protected static bool IsVisibleBrush(Brush brush) =>
      brush != null && brush != Brushes.Transparent && !(brush is SolidColorBrush { Color.A: 0 });

   protected override Size<double> MeasureOverride(Size<double> availableSize)
   {
      Size<double> shapeSize = Rect.Size;

      // The shape's natural (intrinsic) size, captured before Rect is recomputed below. This is what the shape reports
      // to layout: a Stretch-aligned shape with no explicit size desires its intrinsic size (0 for a box shape like
      // Rectangle/Ellipse), NOT the available space - stretching fills the box via Rect (render), at arrange/render time,
      // not by inflating the desired size. (WPF behavior; previously a Stretch shape desired the whole available area.)
      double naturalWidth = Rect.Width + Rect.X;
      double naturalHeight = Rect.Height + Rect.Y;

      Size<double> desiredSize = new Size<double>(availableSize.Width, availableSize.Height).Deflate(new Thickness(StrokeThickness/2));

      if (double.IsInfinity(availableSize.Width))
      {
         desiredSize.Width = shapeSize.Width;
      }

      if (double.IsInfinity(availableSize.Height))
      {
         desiredSize.Height = shapeSize.Height;
      }
         
      if (double.IsNaN(Width) && HorizontalAlignment != HorizontalAlignment.Stretch)
      {
         desiredSize.Width = shapeSize.Width + Rect.X;
      }

      if (double.IsNaN(Height) && VerticalAlignment != VerticalAlignment.Stretch)
      {
         desiredSize.Height = shapeSize.Height + Rect.Y;
      }

      if (!double.IsNaN(Width))
      {
         desiredSize.Width = Width;
      }

      if (!double.IsNaN(Height))
      {
         desiredSize.Height = Height;
      }

      switch (Stretch)
      {
         case Stretch.Uniform:
            shapeSize.Width = Math.Min(desiredSize.Width, desiredSize.Height);
            shapeSize.Height = Math.Min(desiredSize.Width, desiredSize.Height);
            break;
         case Stretch.UniformToFill:
            double maxValue = Math.Max(desiredSize.Width, desiredSize.Height);
            shapeSize.Width = maxValue;
            shapeSize.Height = maxValue;
            break;
         case Stretch.Fill:
            // Fill stretches to the available box in BOTH axes INDEPENDENTLY (a non-square cell -> a non-square shape).
            // Forcing max(w,h) onto both made every Fill shape square, which then poisoned the intrinsic size reported to
            // layout on the next measure - so a Rectangle in a non-square cell stayed a fixed (square-ish) aspect.
            shapeSize = desiredSize;
            break;
         default:
            shapeSize = desiredSize;
            break;
      }
      Rect = new Rect(shapeSize);

      // Box shapes (Ellipse/Rectangle) inset their geometry by half the stroke via Deflate, so the painted bounds are
      // the box itself; geometry shapes use MeasureStrokedGeometry instead and never reach here.
      RenderBounds = new Rect(shapeSize);

      // Report the intrinsic size to layout (explicit Width/Height win); Rect above still fills for rendering.
      return new Size<double>(
         double.IsNaN(Width) ? naturalWidth : Width,
         double.IsNaN(Height) ? naturalHeight : Height);
   }

   protected override Size<double> ArrangeOverride(Size<double> finalSize)
   {
      // WPF Shape arrange: Stretch != None fills the arranged slot. Box shapes (Rectangle/Ellipse) default Stretch=Fill,
      // so a Stretch shape in a layout cell renders at the cell size even when it was measured unbounded (which reports
      // intrinsic 0). Stretch=None (a Path/Polygon/Line's default) keeps the measured geometry bounds - its authored
      // coordinates. The parent has already folded alignment + any explicit Width/Height into finalSize.
      // A geometry shape with nothing to fit - no geometry, or a point - keeps what it measured too.
      if (Stretch == Stretch.None || _sizedByGeometry && _stretchedBounds == null) return Rect.Size;

      // A geometry shape fits its geometry to the slot, from the slot's top-left, as WPF's does.
      if (_stretchedBounds != null)
      {
         // Painted: the fitted geometry with its stroke, within the slot - UniformToFill cut at its edge.
         var fitted = FitStretch(finalSize);
         Rect = new Rect(finalSize);
         RenderBounds = new Rect(new Size<double>(Math.Min(fitted.Width, finalSize.Width),
            Math.Min(fitted.Height, finalSize.Height)));
         return finalSize;
      }

      // Rect is the FULL slot. Each box shape's OnRender already insets it by StrokeThickness/2 (so the stroke straddles
      // the geometry edge and stays inside the slot). Insetting here too double-counted the stroke AND dropped the offset
      // (new Rect(size) sits at 0,0), so the shape shrank toward the top-left with a right/bottom gap instead of filling.
      Rect = new Rect(finalSize);
      RenderBounds = new Rect(finalSize);
      return finalSize;
   }

   // The geometry's bounds fitted into the size, as WPF fits them: scaled - Uniform the same both ways, the smaller
   // scale; UniformToFill the larger -, the stroke not, inside the size from its top-left. An axis with no size to fit
   // - unbounded, or flat - takes the other's scale; with neither, the geometry's own size. Returns the size it takes.
   private Size<double> FitStretch(Size<double> size)
   {
      var bounds = _stretchedBounds.GetValueOrDefault();
      var thickness = IsVisibleBrush(Stroke) ? StrokeThickness : 0.0;
      var scaleX = double.IsPositiveInfinity(size.Width) || bounds.Width <= 0
         ? double.NaN
         : Math.Max(size.Width - thickness, 0) / bounds.Width;
      var scaleY = double.IsPositiveInfinity(size.Height) || bounds.Height <= 0
         ? double.NaN
         : Math.Max(size.Height - thickness, 0) / bounds.Height;
      if (double.IsNaN(scaleX) || double.IsNaN(scaleY))
      {
         var known = double.IsNaN(scaleX) ? scaleY : scaleX;
         scaleX = scaleY = double.IsNaN(known) ? 1 : known;
      }
      else if (Stretch == Stretch.Uniform)
      {
         scaleX = scaleY = Math.Min(scaleX, scaleY);
      }
      else if (Stretch == Stretch.UniformToFill)
      {
         scaleX = scaleY = Math.Max(scaleX, scaleY);
      }

      var fit = Matrix4x4<double>.Identity;
      fit.M11 = scaleX;
      fit.M22 = scaleY;
      fit.M41 = thickness / 2 - bounds.X * scaleX;
      fit.M42 = thickness / 2 - bounds.Y * scaleY;
      if (fit != _fit)
      {
         _fit = fit;
         InvalidateRender(false);
      }

      return new Size<double>(bounds.Width * scaleX + thickness, bounds.Height * scaleY + thickness);
   }

   // A stroke shown or hidden changes what the shape takes - its bounds, or the room a stretch keeps for it -; another
   // brush of a shown one, as a color animated, only its look.
   private static void StrokeChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is Shape shape && IsVisibleBrush(e.OldValue as Brush) != IsVisibleBrush(e.NewValue as Brush))
      {
         shape.InvalidateMeasure();
      }
   }
}