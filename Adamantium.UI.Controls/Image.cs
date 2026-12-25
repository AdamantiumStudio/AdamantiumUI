using Adamantium.Imaging;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

public class Image : InputUIComponent, IDesignTimeAnimatedMedia
{
   private bool _runtimePlaying;
   private uint _layerIndex;      // frame being shown when drawing from the frame array (no BitmapFrame involved)
   private uint _frameCursor;     // THIS control's playback position - the source may be shared with other images
   private BitmapImage _bitmap;
   private BitmapFrame _frame;
   private ImageBrush _tiling;
   private DrawingGroupOptions _drawingCut;
   private BitmapFrame _oldFrame;
   private UInt64 _currentReplayIteration;
   private BitmapSource _shrunk;
   private WeakReference<byte[]> _shrunkFrom;
   private uint _shrunkLimit;
   
   public static readonly AdamantiumProperty StretchProperty = AdamantiumProperty.Register(nameof(Stretch),
      typeof(Stretch), typeof(Image), new PropertyMetadata(Stretch.Uniform, PropertyMetadataOptions.AffectsMeasure));
   
   public static readonly AdamantiumProperty StretchDirectionProperty = AdamantiumProperty.Register(nameof(StretchDirection),
      typeof(StretchDirection), typeof(Image), new PropertyMetadata(StretchDirection.Both, PropertyMetadataOptions.AffectsMeasure));

   public static readonly AdamantiumProperty SourceProperty = AdamantiumProperty.Register(nameof(Source),
      typeof(ImageSource), typeof(Image),
      // AffectsMeasure too: a NON-BitmapImage source (a RenderTargetImage / a VisualRenderer bitmap) has its size known
      // immediately but ProcessImageSource only re-measures for the async BitmapImage path - without this the Image keeps
      // the size it had while Source was null (0x0) and draws nothing. Source drives the desired size, so it must measure.
      new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsRender, OnSourceChanged));

   public static readonly AdamantiumProperty FilterBrushProperty = AdamantiumProperty.Register(nameof(FilterBrush),
      typeof(Brush), typeof(Image), new PropertyMetadata(Brushes.White, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty BrightnessProperty = AdamantiumProperty.Register(nameof(Brightness),
      typeof(double), typeof(Image), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty ContrastProperty = AdamantiumProperty.Register(nameof(Contrast),
      typeof(double), typeof(Image), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty SaturationProperty = AdamantiumProperty.Register(nameof(Saturation),
      typeof(double), typeof(Image), new PropertyMetadata(1.0, PropertyMetadataOptions.AffectsRender));

   /// <summary>The ground under the picture, rounded by <see cref="CornerRadius"/>; gives a sourceless image something
   /// visible. <see cref="BackgroundState"/> decides when it is drawn.</summary>
   public static readonly AdamantiumProperty BackgroundProperty = AdamantiumProperty.Register(nameof(Background),
      typeof(Brush), typeof(Image), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

   /// <summary>When that ground is painted: while there is no picture (the default), under the picture as well, or
   /// never. A switch rather than a rule decided here, because both answers are wanted - a placeholder gets out of the
   /// way when the picture arrives, a letterbox color must not.</summary>
   public static readonly AdamantiumProperty BackgroundStateProperty = AdamantiumProperty.Register(
      nameof(BackgroundState), typeof(ImageBackgroundState), typeof(Image),
      new PropertyMetadata(ImageBackgroundState.WhenEmpty, PropertyMetadataOptions.AffectsRender));

   /// <summary>Whether the picture is painted; off keeps <see cref="Source"/> and layout but shows only the
   /// <see cref="Background"/>, and counts as no picture for <see cref="BackgroundState"/>.</summary>
   public static readonly AdamantiumProperty ShowsForegroundProperty = AdamantiumProperty.Register(
      nameof(ShowsForeground), typeof(bool), typeof(Image),
      new PropertyMetadata(true, PropertyMetadataOptions.AffectsRender));

   /// <summary>Whether the picture is drawn once or tiled (optionally mirrored) across the element; None by default.
   /// Tiling is done by <see cref="ImageBrush"/>.</summary>
   public static readonly AdamantiumProperty TileModeProperty = AdamantiumProperty.Register(nameof(TileMode),
      typeof(TileMode), typeof(Image),
      new PropertyMetadata(TileMode.None, PropertyMetadataOptions.AffectsRender));

   /// <summary>ONE TILE's rectangle in the element, as a fraction of it by default: a quarter across and a quarter
   /// down is sixteen copies. The whole element (0,0,1,1) is one copy, which is why a picture told to repeat and left
   /// at this shows exactly one.</summary>
   public static readonly AdamantiumProperty ViewportProperty = AdamantiumProperty.Register(nameof(Viewport),
      typeof(Rect), typeof(Image),
      new PropertyMetadata(new Rect(0, 0, 1, 1), PropertyMetadataOptions.AffectsRender));

   /// <summary>Whether <see cref="Viewport"/> is a fraction of the element or logical pixels. Pixels are what a
   /// texture of a known size wants - "lay this 64-pixel tile" - and a fraction is what a pattern wants.</summary>
   public static readonly AdamantiumProperty ViewportUnitsProperty = AdamantiumProperty.Register(
      nameof(ViewportUnits), typeof(BrushMappingMode), typeof(Image),
      new PropertyMetadata(BrushMappingMode.RelativeToBoundingBox, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty CornerRadiusProperty = AdamantiumProperty.Register(nameof(CornerRadius),
      typeof(CornerRadius), typeof(Image),
      new PropertyMetadata(new CornerRadius(0), PropertyMetadataOptions.AffectsRender,
         (d, _) => NotifyOwnCornersChanged(d)));
   
   public static readonly AdamantiumProperty DelayProperty = AdamantiumProperty.Register(nameof(Delay),
      typeof(UInt32), typeof(Image),
      new PropertyMetadata(16U, OnDelayChanged));
   
   public static readonly AdamantiumProperty NumberOfReplaysProperty = AdamantiumProperty.Register(nameof(NumberOfReplays),
      typeof(UInt64), typeof(Image),
      new PropertyMetadata(UInt64.MaxValue, OnNumberOfReplaysChanged));
   
   public static readonly AdamantiumProperty StartFrameProperty = AdamantiumProperty.Register(nameof(StartFrame),
      typeof(UInt32), typeof(Image),
      new PropertyMetadata(0U, OnFrameRangeChanged));
   
   public static readonly AdamantiumProperty EndFrameProperty = AdamantiumProperty.Register(nameof(EndFrame),
      typeof(UInt32), typeof(Image),
      new PropertyMetadata(UInt32.MaxValue, OnFrameRangeChanged));
   
   public static readonly AdamantiumProperty ReplayDirectionProperty = AdamantiumProperty.Register(nameof(ReplayDirection),
      typeof(ReplayDirection), typeof(Image),
      new PropertyMetadata(ReplayDirection.Forward, OnReplayDirectionChanged));
   
   public static readonly AdamantiumProperty MipLevelProperty = AdamantiumProperty.Register(nameof(MipLevel),
      typeof(UInt32), typeof(Image),
      new PropertyMetadata(0U, OnLevelChangedCallback));

   public static readonly AdamantiumProperty QualityLevelProperty = AdamantiumProperty.Register(nameof(QualityLevel),
      typeof(UInt32), typeof(Image),
      new PropertyMetadata(0U, OnLevelChangedCallback));

   public static readonly AdamantiumProperty MipLevelCountProperty = AdamantiumProperty.RegisterReadOnly(
      nameof(MipLevelCount), typeof(UInt32), typeof(Image), new PropertyMetadata(0U));

   public static readonly AdamantiumProperty QualityLevelCountProperty = AdamantiumProperty.RegisterReadOnly(
      nameof(QualityLevelCount), typeof(UInt32), typeof(Image), new PropertyMetadata(0U));

   public static readonly AdamantiumProperty ContentPixelLimitProperty = AdamantiumProperty.Register(
      nameof(ContentPixelLimit), typeof(uint), typeof(Image),
      new PropertyMetadata(0U, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty IsPlayingProperty = AdamantiumProperty.Register(nameof(IsPlaying),
      typeof(bool), typeof(Image), new PropertyMetadata(true, OnIsPlayingChanged));

   // Read-only: how many frames the SOURCE turned out to have. Nobody can know it before the decode finishes, and a UI
   // that lets you pick a frame range needs it to bound the choice.
   public static readonly AdamantiumProperty FrameCountProperty = AdamantiumProperty.RegisterReadOnly(
      nameof(FrameCount), typeof(UInt32), typeof(Image), new PropertyMetadata(0U));

   private static void OnIsPlayingChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      // Resuming has to be able to WAKE the ticker: it removes itself while paused only if the animation also ended,
      // and either way starting it again is harmless (StartRuntimePlayback returns if it is already running).
      if (a is Image img && (bool)e.NewValue) img.StartRuntimePlayback();
   }

   private static void OnLevelChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is Image img)
      {
         img.ProcessImageSource();
      }
   }

   private static void OnReplayDirectionChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is Image img)
      {
         if (img.ReplayDirection == ReplayDirection.ForwardLooped)
         {
            img._replayDirection = ReplayDirection.Forward;
         }
         else if (img.ReplayDirection == ReplayDirection.BackwardLooped)
         {
            img._replayDirection = ReplayDirection.Backward;
         }
      }
   }

   // The range is not just a hint for the next load: it drives playback LIVE, so moving it re-aims the loop at once and
   // pulls the current frame inside the new bounds (otherwise the cursor could sit outside and the animation would jump
   // to the start on the next step).
   private static void OnFrameRangeChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is not Image img) return;

      img.ApplyFrameRange();
      img.InvalidateRender(false);
   }

   private void ApplyFrameRange()
   {
      if (_bitmap is not { FrameCount: > 1 }) return;

      var (start, end) = FrameRange();
      if (_frameCursor < start) _frameCursor = start;
      else if (_frameCursor > end) _frameCursor = end;
      _layerIndex = _frameCursor;
   }

   private static void OnNumberOfReplaysChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is Image img)
      {
         img._currentReplayIteration = 0;
      }
   }

   private static void OnDelayChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is Image img)
      {
         img.InvalidateRender(false);
      }
   }
   
   private static void OnSourceChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is not Image img) return;

      img.WatchSource(img.IsAttachedToVisualTree ? e.NewValue as ImageSource : null);
      if (e.OldValue is DrawingImage previous)
      {
         previous.Detach(img);
      }

      img.ProcessImageSource();
   }

   // A DRAWING is MUTABLE and nobody else is watching it: the property system re-renders when a BRUSH-valued property
   // changes, but Source is an ImageSource, so recoloring a shape three levels down inside the drawing would otherwise
   // never reach this element. A BITMAP is read again when its file or ApplyColorProfile changes.
   private void WatchSource(ImageSource source)
   {
      switch (source)
      {
         case DrawingImage drawing:
            drawing.Changed += OnDrawingChanged;
            Follow(SourceProperty, () =>
            {
               drawing.Changed -= OnDrawingChanged;
               drawing.Detach(this);
            });
            break;
         case BitmapImage bitmap:
            bitmap.Reloaded += OnBitmapReloaded;
            Follow(SourceProperty, () => bitmap.Reloaded -= OnBitmapReloaded);
            break;
         default:
            Follow(SourceProperty, null);
            break;
      }
   }

   private void OnBitmapReloaded(object sender, EventArgs e)
   {
      if (!ReferenceEquals(sender, Source))
      {
         return;
      }

      _bitmap = null;
      ProcessImageSource();
      InvalidateRender(false);
   }

   // A drawing changing is a SHAPE change, not a recolor of the same commands - the replay emits different geometry -
   // so this re-records rather than re-baking the paint.
   private void OnDrawingChanged(object sender, EventArgs e) => InvalidateRender(false);

   // A drawing lives in a RESOURCE, outside the tree, so its bindings have nothing to resolve against until it is hung
   // on an element that does. Done at the point of use rather than on attach: when this element attaches, the ancestor
   // chain above it is not finished yet, and an inherited DataContext arriving later notifies nobody. Cheap - it is a
   // no-op once the owner and its data stop changing.
   private void EnsureDrawingAttached()
   {
      if (Source is DrawingImage drawing) drawing.Attach(this);
   }
   
   public UInt32 MipLevel
   {
      get => GetValue<UInt32>(MipLevelProperty);
      set => SetValue(MipLevelProperty, value);
   }

   /// <summary>The quality the picture is drawn at: 0 the full one, each next one coarser - a JPEG 2000's quality
   /// layers. A level the source does not have draws the full picture.</summary>
   public UInt32 QualityLevel
   {
      get => GetValue<UInt32>(QualityLevelProperty);
      set => SetValue(QualityLevelProperty, value);
   }

   /// <summary>The mip levels of the current source, the full size counted; 0 until it has loaded or for a source
   /// without them.</summary>
   public UInt32 MipLevelCount
   {
      get => GetValue<UInt32>(MipLevelCountProperty);
      private set => SetReadOnlyValue(MipLevelCountProperty, value);
   }

   /// <summary>The quality levels of the current source: 1 for a picture of one quality, 0 until it has loaded.
   /// </summary>
   public UInt32 QualityLevelCount
   {
      get => GetValue<UInt32>(QualityLevelCountProperty);
      private set => SetReadOnlyValue(QualityLevelCountProperty, value);
   }

   /// <summary>The longest side, in pixels, of the picture this image draws; 0 for no limit. A larger still bitmap,
   /// stretched to fit, is drawn from a copy shrunk to fit, made once and let go with the source or off the tree - its
   /// size in the layout and its own pixels stay as they are. A picture drawn at its own size
   /// (<see cref="Stretch.None"/>, absolute <see cref="ViewportUnits"/>) or an animation is drawn as it is.</summary>
   public uint ContentPixelLimit
   {
      get => GetValue<uint>(ContentPixelLimitProperty);
      set => SetValue(ContentPixelLimitProperty, value);
   }

   /// <summary>Whether an animated source is running. Setting it false STOPS on the current frame and setting it true
   /// carries on from there - the cursor is untouched either way.</summary>
   public bool IsPlaying
   {
      get => GetValue<bool>(IsPlayingProperty);
      set => SetValue(IsPlayingProperty, value);
   }

   /// <summary>Frames in the current source (1 for a still image, 0 until it has loaded).</summary>
   public UInt32 FrameCount
   {
      get => GetValue<UInt32>(FrameCountProperty);
      private set => SetReadOnlyValue(FrameCountProperty, value);
   }
   
   public UInt32 StartFrame
   {
      get => GetValue<UInt32>(StartFrameProperty);
      set => SetValue(StartFrameProperty, value);
   }
   
   public UInt32 EndFrame
   {
      get => GetValue<UInt32>(EndFrameProperty);
      set => SetValue(EndFrameProperty, value);
   }

   public ReplayDirection ReplayDirection
   {
      get => GetValue<ReplayDirection>(ReplayDirectionProperty);
      set => SetValue(ReplayDirectionProperty, value);
   }
   
   public UInt64 NumberOfReplays
   {
      get => GetValue<UInt64>(NumberOfReplaysProperty);
      set => SetValue(NumberOfReplaysProperty, value);
   }

   public UInt32 Delay
   {
      get => GetValue<UInt32>(DelayProperty);
      set => SetValue(DelayProperty, value);
   }

   public CornerRadius CornerRadius
   {
      get => GetValue<CornerRadius>(CornerRadiusProperty);
      set => SetValue(CornerRadiusProperty, value);
   }

   public Brush Background
   {
      get => GetValue<Brush>(BackgroundProperty);
      set => SetValue(BackgroundProperty, value);
   }

   public ImageBackgroundState BackgroundState
   {
      get => GetValue<ImageBackgroundState>(BackgroundStateProperty);
      set => SetValue(BackgroundStateProperty, value);
   }

   public bool ShowsForeground
   {
      get => GetValue<bool>(ShowsForegroundProperty);
      set => SetValue(ShowsForegroundProperty, value);
   }

   public TileMode TileMode
   {
      get => GetValue<TileMode>(TileModeProperty);
      set => SetValue(TileModeProperty, value);
   }

   public Rect Viewport
   {
      get => GetValue<Rect>(ViewportProperty);
      set => SetValue(ViewportProperty, value);
   }

   public BrushMappingMode ViewportUnits
   {
      get => GetValue<BrushMappingMode>(ViewportUnitsProperty);
      set => SetValue(ViewportUnitsProperty, value);
   }

   public Brush FilterBrush
   {
      get => GetValue<Brush>(FilterBrushProperty);
      set => SetValue(FilterBrushProperty, value);
   }

   /// <summary>Added to every color of the picture, from -1 (black) through 0 (as it is) to 1 (white).</summary>
   public double Brightness
   {
      get => GetValue<double>(BrightnessProperty);
      set => SetValue(BrightnessProperty, value);
   }

   /// <summary>How far the picture's colors are pushed from the middle gray, from -1 (all gray) through 0 (as it is);
   /// 1 doubles it.</summary>
   public double Contrast
   {
      get => GetValue<double>(ContrastProperty);
      set => SetValue(ContrastProperty, value);
   }

   /// <summary>How colorful the picture is: 0 is its grays alone, 1 as it is, 2 twice as colorful. With
   /// <see cref="FilterBrush"/> a color, 0 recolors the picture in that color's shades. Applies to a plain picture;
   /// an animation, a drawing and a live surface are drawn as they are.</summary>
   public double Saturation
   {
      get => GetValue<double>(SaturationProperty);
      set => SetValue(SaturationProperty, value);
   }

   public Stretch Stretch
   {
      get => GetValue<Stretch>(StretchProperty);
      set => SetValue(StretchProperty, value);
   }

   public StretchDirection StretchDirection
   {
      get => GetValue<StretchDirection>(StretchDirectionProperty);
      set => SetValue(StretchDirectionProperty, value);
   }

   public ImageSource Source
   {
      // ImageSource, not BitmapSource: every source used to be a bitmap, so the narrower read never showed -
      // DrawingImage is the first that is not one, and reading it as a BitmapSource yields nothing at all.
      get => GetValue<ImageSource>(SourceProperty);
      set => SetValue(SourceProperty, value);
   }

   static Image()
   {
      ForegroundProperty.OverrideMetadata(typeof(Image),
         new PropertyMetadata(null, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsRender));
   }

   public Image()
   {
   }

   // ASYNC VOID, so anything thrown in here reaches nobody and takes the process down instead. Everything it does is
   // on behalf of a picture that may have come from a person typing a path, so the failures are ordinary: the file is
   // gone, the bytes are not a picture, the frame cannot be decoded. None of them is worth an application.
   private async void ProcessImageSource()
   {
      try
      {
         await Process();
      }
      catch
      {
         // Nothing to do about it here, and nothing to be gained by taking the process with it: the picture stays
         // unloaded, draws nothing, and the element falls back to its ground - the same state it is in before a file
         // is chosen at all. BitmapImage.LoadError keeps what went wrong for anything that wants to say so.
         InvalidateRender(false);
      }
   }

   private async Task Process()
   {
      if (Source is not BitmapImage)
      {
         _bitmap = null;
         _frame = null;
         MipLevelCount = 0;
         QualityLevelCount = 0;
      }

      if (Source is BitmapImage bitmap)
      {
         if (!ReferenceEquals(_bitmap, bitmap))
         {
            _frame = null;
            MipLevelCount = 0;
            QualityLevelCount = 0;
         }

         _bitmap = bitmap;

         // Wait for the URI's background load (BitmapImage loads off the UI thread) so decoding never freezes the UI.
         await bitmap.EnsureLoadedAsync();
         if (!ReferenceEquals(_bitmap, bitmap)) return;   // Source changed mid-load -> this result is stale

         // Frames decode on demand in GetFrameFromCache; decoding them all here ran synchronously on the loop thread and
         // froze the UI for a large GIF.
         FrameCount = _bitmap.FrameCount;
         MipLevelCount = _bitmap.MipLevelsCount;
         QualityLevelCount = _bitmap.QualityLevelsCount;
         _frameCursor = FrameRange().Start;
         _layerIndex = _frameCursor;

         if (_bitmap.FrameCount > 1)
         {
            // In the headless designer there is no real clock, so register with the design-time clock the live previewer
            // ticks (a static shot leaves it un-ticked -> frame 0). At runtime, register the frame ticker with the
            // loop-thread heartbeat (AnimationManager) - marshaled via Dispatcher.Post because this async continuation
            // may resume on a thread-pool thread and AnimationManager, like the render loop, is single-threaded.
            if (Design.IsDesignMode)
               DesignTimeMediaClock.Register(this);
            else
               PostToLoop(StartRuntimePlayback);
         }
         else
         {
            var (askedMip, askedQuality) = (MipLevel, QualityLevel);
            var mip = bitmap.HasMipLevels ? askedMip : 0;
            var quality = askedQuality < bitmap.QualityLevelsCount ? askedQuality : 0;
            BitmapFrame level = null;
            if (mip > 0 || quality > 0)
            {
               level = bitmap.FindLevel(mip, quality);
               if (level == null && !bitmap.DecodesLevelsOnDemand)
               {
                  level = bitmap.GetLevel(mip, quality);
               }
               else if (level == null)
               {
                  await Task.Yield();
                  if (!ReferenceEquals(_bitmap, bitmap) || askedMip != MipLevel || askedQuality != QualityLevel)
                     return;
                  level = await Task.Run(() => bitmap.GetLevel(mip, quality));
               }
            }

            if (!ReferenceEquals(_bitmap, bitmap) || askedMip != MipLevel || askedQuality != QualityLevel) return;
            _frame = level;
         }

         // The async load can finish AFTER the Source-change layout/render already ran (measuring/painting nothing);
         // re-measure (auto-sized images pick up the real size) and repaint now that the frame exists.
         InvalidateMeasure();
         InvalidateRender(false);
      }
   }

   protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
   {
      base.OnAttachedToVisualTree(e);
      // Resume playback after a re-attach; the ticker removed itself on detach. Off-screen bakes and the designer host
      // attach in no instance, so there may be no dispatcher.
      Dispatcher?.Invoke(StartRuntimePlayback);
      WatchSource(Source);
   }

   /// <summary>Stops watching the source - and gives up owning a drawing - while out of the tree: a DrawingImage theme
   /// resource or a shared BitmapImage outlives this element, and an element taken out of a panel is not announced as
   /// discarded.</summary>
   protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
   {
      base.OnDetachedFromVisualTree(e);
      WatchSource(null);
      ReleaseShrunk();
   }

   // Playback rides the loop heartbeat (AnimationManager), so frames advance on the thread that renders them. The ticker
   // removes itself when the source stops animating or the image detaches.
   private void StartRuntimePlayback()
   {
      if (_runtimePlaying || Design.IsDesignMode || _bitmap is not { FrameCount: > 1 }) return;
      _runtimePlaying = true;
      _playbackElapsedMs = 0;
      AddEndlessTicker(RuntimeTick);
   }

   private ReplayDirection _replayDirection;

   // One heartbeat tick of runtime playback. Returns true (done -> the heartbeat drops this ticker) when the source is no
   // longer animated or the image has left the tree; a hidden-but-attached image keeps the ticker but does not advance.
   private bool _playbackFailed;

   private bool RuntimeTick(double deltaSeconds)
   {
      if (_playbackFailed || !IsAttachedToVisualTree || _bitmap is not { FrameCount: > 1 })
      {
         _runtimePlaying = false;
         return true;
      }
      if (Visibility != Visibility.Visible) return false;
      // Paused: hold the ticker but let no time accumulate, so resuming continues from this frame instead of jumping
      // ahead by however long the pause lasted.
      if (!IsPlaying) return false;
      var keepPlaying = AdvancePlayback(deltaSeconds);
      if (!keepPlaying) _runtimePlaying = false;
      return !keepPlaying;
   }

   // The frame range this control plays, clamped to what the source has. Read per step rather than stored, so moving a
   // slider takes effect on the very next frame.
   private (uint Start, uint End) FrameRange()
   {
      var last = _bitmap.FrameCount > 0 ? _bitmap.FrameCount - 1 : 0;
      var start = Math.Min(StartFrame, last);
      var end = Math.Min(EndFrame, last);
      return end < start ? (start, start) : (start, end);
   }

   // Advances the CONTROL's own cursor by one step in the current ReplayDirection. The cursor lives here, not in the
   // BitmapImage, because one decoded source can be shown by several images at once - each with its own range, speed and
   // position. Sharing the source is what stops the same file being decoded (and uploaded) once per image.
   private void AdvanceFrame()
   {
      var (start, end) = FrameRange();
      if (_frameCursor < start || _frameCursor > end) _frameCursor = start;

      var backwards = ReplayDirection is ReplayDirection.Backward
                      || (ReplayDirection is ReplayDirection.ForwardLooped or ReplayDirection.BackwardLooped
                          && _replayDirection == ReplayDirection.Backward);

      if (backwards)
      {
         if (_frameCursor <= start)
         {
            // Bounce for a ping-pong direction, wrap for a plain backward one.
            if (ReplayDirection is ReplayDirection.ForwardLooped or ReplayDirection.BackwardLooped)
            {
               _replayDirection = ReplayDirection.Forward;
               if (_frameCursor < end) _frameCursor++;
            }
            else
            {
               _frameCursor = end;
               _currentReplayIteration++;
            }
         }
         else
         {
            _frameCursor--;
         }
      }
      else
      {
         if (_frameCursor >= end)
         {
            if (ReplayDirection is ReplayDirection.ForwardLooped or ReplayDirection.BackwardLooped)
            {
               _replayDirection = ReplayDirection.Backward;
               if (_frameCursor > start) _frameCursor--;
            }
            else
            {
               _frameCursor = start;
               _currentReplayIteration++;
            }
         }
         else
         {
            _frameCursor++;
         }
      }

      _layerIndex = _frameCursor;

      // Drawing from the frame array? Then the step IS the number - asking the decoder for pixels would rebuild data the
      // GPU already holds, which is exactly what the array was built to stop paying for.
      if (_bitmap.FrameArrayTexture != null) return;

      _oldFrame = _frame;
      try
      {
         _frame = _bitmap.GetCachedFrame(_frameCursor);
      }
      catch (Exception)
      {
         // A frame that cannot be produced will not start producing itself on the next tick, so STOP instead of failing
         // sixty times a second - swallowing silently is what let a null frame cache freeze every animation unnoticed.
         // Letting it escape is not an option either: the heartbeat has no guard, so one bad image would kill every
         // running animation.
         _playbackFailed = true;
      }
   }

   private double _playbackElapsedMs;

   // Advance whole frames by elapsed time and invalidate directly on the calling (loop) thread - shared by the runtime
   // heartbeat ticker (RuntimeTick) and the design-time clock (AdvanceDesignTime). Accumulate the delta, advance whole
   // frames at the configured Delay, then repaint. Keeps playing while replays remain (loops forever by default); the
   // previewer caps total captured frames.
   private bool AdvancePlayback(double deltaSeconds)
   {
      if (_bitmap is not { FrameCount: > 1 }) return false;

      _playbackElapsedMs += deltaSeconds * 1000.0;
      var delay = Math.Max(1u, Delay);
      var advanced = false;
      while (_playbackElapsedMs >= delay)
      {
         _playbackElapsedMs -= delay;
         AdvanceFrame();
         advanced = true;
      }

      if (advanced) InvalidateRender(false);
      return NumberOfReplays == UInt64.MaxValue || _currentReplayIteration <= NumberOfReplays;
   }

   // Design-time playback: the live previewer ticks this with virtual time instead of the runtime heartbeat (see
   // IDesignTimeAnimatedMedia / DesignTimeMediaClock). Same advance logic as runtime.
   public bool AdvanceDesignTime(double deltaSeconds) => AdvancePlayback(deltaSeconds);

   protected override Size<double> MeasureOverride(Size<double> availableSize)
   {
      // Before the size is read: a drawing source's extent can itself come from bindings inside the drawing.
      EnsureDrawingAttached();

      return TakenWithin(availableSize);
   }

   protected override Size<double> ArrangeOverride(Size<double> finalSize)
   {
      // Stretch alignment takes the whole slot and OnRender centers the picture in it; other alignments shrink to the
      // fitted picture. No source still takes its slot, so an unfilled image remains selectable.
      var taken = TakenWithin(finalSize);

      return new Size<double>(
         HorizontalAlignment == HorizontalAlignment.Stretch ? finalSize.Width : taken.Width,
         VerticalAlignment == VerticalAlignment.Stretch ? finalSize.Height : taken.Height);
   }

   private Size<double> TakenWithin(Size<double> room)
   {
      if (Source == null) return Size<double>.Zero;

      // What reaches past the room - UniformToFill, None - is cut off by it, not grown into.
      var fitted = CalculateScaling(Stretch, room, new Size<double>(Source.Width, Source.Height));
      return new Size<double>(Math.Min(fitted.Width, room.Width), Math.Min(fitted.Height, room.Height));
   }

   protected override AutomationPeer OnCreateAutomationPeer() =>
      TemplatedParent == null ? new ImageAutomationPeer(this) : null;

   protected override Vector4F OwnCornerRadii()
   {
      var r = CornerRadius;
      return new Vector4F((float)r.TopLeft, (float)r.TopRight, (float)r.BottomRight, (float)r.BottomLeft);
   }

   private ImageSource FitWithinContentLimit(ImageSource image)
   {
      var limit = ContentPixelLimit;
      if (limit == 0 || Stretch == Stretch.None || ViewportUnits == BrushMappingMode.Absolute
          || _bitmap is { FrameCount: > 1 }
          || image is not BitmapSource { PixelBytes: { } pixels } bitmap
          || (bitmap.PixelWidth <= limit && bitmap.PixelHeight <= limit)
          || !ImageDownscaler.Supports(bitmap.SurfaceLayout))
      {
         ReleaseShrunk();
         return image;
      }

      if (_shrunk == null || _shrunkLimit != limit || _shrunkFrom == null
          || !_shrunkFrom.TryGetTarget(out var from) || !ReferenceEquals(from, pixels))
      {
         var shrunk = ImageDownscaler.FitWithin(pixels, bitmap.PixelWidth, bitmap.PixelHeight, bitmap.SurfaceLayout,
            limit, limit, out var width, out var height);
         ReleaseShrunk();
         _shrunk = new BitmapSource(width, height, bitmap.Width / width, bitmap.Height / height, bitmap.SurfaceLayout,
            shrunk);
         _shrunkFrom = new WeakReference<byte[]>(pixels);
         _shrunkLimit = limit;
      }

      return _shrunk;
   }

   private void ReleaseShrunk()
   {
      _shrunk?.Dispose();
      _shrunk = null;
      _shrunkFrom = null;
   }

   protected override void OnRender(IDrawingContext context)
   {
      base.OnRender(context);

      // THE GROUND FIRST, where it is asked for: an Image with no source draws nothing at all, and nothing is
      // indistinguishable from a broken layout while a picture is being chosen or is still loading.
      if (Background is { } ground && Shows())
      {
         context.ForControl(this)
            .DrawRectangle(ground, new Rect(0, 0, Bounds.Width, Bounds.Height), CornerRadius);
      }

      // THE GROUND ALONE, where the picture is switched off. Everything about the picture is kept - the file, the fit,
      // the tiling - and none of it is painted.
      if (Source == null || !ShowsForeground) return;

      // Draw the current animation frame, not the static source: each frame is its own BitmapSource (texture cached
      // per frame index), so advancing _frame makes animated images play. _frame is null for non-bitmap sources
      // (RenderTargetImage / SharedSurfaceImage) and before the first tick, where we draw the source directly.
      ImageSource image = _frame ?? Source;

      // A URI-sourced bitmap now loads asynchronously (off the UI thread). Until it finishes it has no pixel data, so
      // rendering it would build a texture from null and crash. Skip until it is ready - ProcessImageSource sets _frame
      // and re-invalidates once loaded. A decoded _frame (BitmapFrame) or a non-BitmapImage source is always ready.
      if (image is BitmapImage { IsLoaded: false }) return;

      image = FitWithinContentLimit(image);

      // An ordinary picture is a rounded rect painted with an image brush, so corners stay smooth at any zoom. The mesh
      // path below is only for drawings, animations and live surfaces, which a brush cannot carry.
      if (Brushed(image))
      {
         context.ForControl(this).DrawRectangle(Tiling(image), new Rect(0, 0, Bounds.Width, Bounds.Height),
            CornerRadius);
         return;
      }

      // Scale per Stretch and center: a smaller fit gets equal margins, a larger one is cropped equally on both sides,
      // which is what keeps None, UniformToFill and Fill distinct.
      var fitted = CalculateScaling(Stretch, Bounds.Size, new Size<double>(Source.Width, Source.Height));
      var visibleU = fitted.Width > 0 ? Math.Min(1.0, Bounds.Width / fitted.Width) : 1.0;
      var visibleV = fitted.Height > 0 ? Math.Min(1.0, Bounds.Height / fitted.Height) : 1.0;
      var width = Math.Min(fitted.Width, Bounds.Width);
      var height = Math.Min(fitted.Height, Bounds.Height);
      var destination = new Rect((Bounds.Width - width) / 2, (Bounds.Height - height) / 2, width, height);

      var session = context.ForControl(this);

      // A DRAWING source draws itself: its shapes are replayed into this session through the viewbox-to-destination
      // mapping, so it stays sharp at any size and nothing is rasterized. Fitted larger than the image, it is drawn
      // whole in a group cut at the image's edge.
      if (image is DrawingImage drawing)
      {
         EnsureDrawingAttached();
         var isCut = fitted.Width > Bounds.Width || fitted.Height > Bounds.Height;
         if (isCut) session.PushGroup(CutAt(new Rect(0, 0, Bounds.Width, Bounds.Height)));

         drawing.Render(session, new Rect((Bounds.Width - fitted.Width) / 2, (Bounds.Height - fitted.Height) / 2,
            fitted.Width, fitted.Height), Foreground);
         if (isCut) session.PopGroup();
         return;
      }

      // An animation draws from ONE texture whose layers are its frames: the frame is a number handed to the shader, so
      // advancing it costs no upload and no allocation. (Before this, every frame became its own texture - a 200-frame
      // GIF meant 200 of them, ~400 MB, built one blocking upload at a time.) The layer is the frame's OWN index, not
      // the bitmap's cursor: the cursor has already moved on to the next frame by the time this one is drawn.
      if (BitmapImage.UseFrameArrayTextures && _bitmap is { FrameCount: > 1, IsLoaded: true } animated)
      {
         // Which frame: once the array exists, the layer the cursor last landed on (no BitmapFrame is decoded at all).
         // Until then the fallback path is decoding frames, so follow ITS frame; before the first tick, the range start.
         var layer = animated.FrameArrayTexture != null ? _layerIndex : _frame?.Index ?? animated.StartFrame;
         if (ShownPart(new Size<double>(Source.Width, Source.Height)) is var (shown, uv))
         {
            session.DrawImageFrame(animated, FilterBrush, shown, CornerRadius, (int)layer, uv);
         }

         return;
      }

      if (visibleU >= 1 && visibleV >= 1)
      {
         session.DrawImage(image, FilterBrush, destination, CornerRadius);
         return;
      }

      session.DrawImage(image, FilterBrush, destination, CornerRadius,
         new Rect((1 - visibleU) / 2, (1 - visibleV) / 2, visibleU, visibleV));
   }

   private DrawingGroupOptions CutAt(Rect edge)
   {
      if (_drawingCut?.Clip is not RectangleGeometry { Rect: var cut } || cut != edge)
      {
         _drawingCut = new DrawingGroupOptions { Clip = new RectangleGeometry(edge) };
      }

      return _drawingCut;
   }

   private (Rect Shown, Rect SourceUv)? ShownPart(Size<double> picture)
   {
      var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
      var viewport = Viewport;
      var tile = ViewportUnits == BrushMappingMode.Absolute
         ? viewport
         : new Rect(viewport.X * bounds.Width, viewport.Y * bounds.Height, viewport.Width * bounds.Width,
            viewport.Height * bounds.Height);
      var fitted = CalculateScaling(Stretch, new Size<double>(tile.Width, tile.Height), picture);
      if (fitted.Width <= 0 || fitted.Height <= 0) return null;

      var placed = new Rect(tile.X + (tile.Width - fitted.Width) / 2, tile.Y + (tile.Height - fitted.Height) / 2,
         fitted.Width, fitted.Height);
      var shown = placed.Intersect(tile).Intersect(bounds);
      if (shown.Width <= 0 || shown.Height <= 0) return null;

      return (shown, new Rect((shown.X - placed.X) / placed.Width, (shown.Y - placed.Y) / placed.Height,
         shown.Width / placed.Width, shown.Height / placed.Height));
   }

   // Whether this picture can be painted AS A BRUSH - which is how it gets an analytic edge. A plain bitmap can; the
   // three that cannot are the ones whose drawing is not "sample this texture over this rectangle".
   private bool Brushed(ImageSource image)
   {
      if (image is DrawingImage or SharedSurfaceImage or RenderTargetImage) return false;

      // An animation picks a LAYER of a frame-array texture per frame, and a brush has no layer to pick.
      return !(BitmapImage.UseFrameArrayTextures && _bitmap is { FrameCount: > 1, IsLoaded: true });
   }

   // The brush that paints the picture, kept and re-pointed rather than made per frame: a new brush every render is a
   // new object on a property every render, which is a change, which is another render.
   private ImageBrush Tiling(ImageSource image)
   {
      _tiling ??= new ImageBrush();

      var placed = WholePicture();
      _tiling.Source = image;
      _tiling.Stretch = placed == null ? Stretch : Stretch.Fill;
      _tiling.TileMode = TileMode;
      _tiling.Viewport = placed ?? Viewport;
      _tiling.ViewportUnits = placed == null ? ViewportUnits : BrushMappingMode.Absolute;

      // The FILTER is what this control has always called its tint - a color multiplied into every sampled pixel -
      // and the brush says the same thing in its own words. White is "leave it alone", which is both defaults.
      _tiling.Tint = FilterBrush is SolidColorBrush color ? color.Color : Colors.White;
      _tiling.ColorAdjustment = new Vector4F((float)Finite(Brightness, 0), (float)Finite(Contrast, 0),
         (float)Finite(Saturation, 1) - 1f, 0f);

      return _tiling;
   }

   private Rect? WholePicture()
   {
      if (TileMode != TileMode.None || ViewportUnits == BrushMappingMode.Absolute || Viewport != new Rect(0, 0, 1, 1))
      {
         return null;
      }

      var room = Bounds.Size;
      var fitted = CalculateScaling(Stretch, room, new Size<double>(Source.Width, Source.Height));
      var (across, down) = (room.Width - fitted.Width, room.Height - fitted.Height);

      // Larger than the room, it is the brush's to cut, but for one that is only ever enlarged: the brush would shrink it.
      var isCut = Math.Min(across, down) < -1e-6;
      if (Math.Max(Math.Abs(across), Math.Abs(down)) < 1e-6 || isCut && StretchDirection == StretchDirection.Both)
      {
         return null;
      }

      // On whole pixels: an edge through the middles of pixels took them on one side of the image's diagonal and left
      // them on the other, a step in a straight edge.
      var placed = new Rect(across / 2, down / 2, fitted.Width, fitted.Height);
      this.Snap(ref placed);
      return placed;
   }

   private static double Finite(double value, double otherwise) => double.IsFinite(value) ? value : otherwise;

   // "Empty" is NOT ONLY "no source named": a picture that has been named but has not finished loading shows nothing
   // either, and the ground is wanted most exactly then - that is the moment a hole would be mistaken for a fault.
   private bool Shows() => BackgroundState switch
   {
      ImageBackgroundState.Always => true,
      ImageBackgroundState.Never => false,
      _ => !ShowsForeground || Source == null || (_frame ?? Source) is BitmapImage { IsLoaded: false }
   };

   private Size<double> CalculateScaling(Stretch stretch, Size<double> destinationSize, Size<double> sourceSize)
   {
      double sizeX = sourceSize.Width;
      double sizeY = sourceSize.Height;
      
      var scaleX = 1.0;
      var scaleY = 1.0;
      
      bool isConstrainedWidth = !double.IsPositiveInfinity(destinationSize.Width);
      bool isConstrainedHeight = !double.IsPositiveInfinity(destinationSize.Height);

      if (stretch != Stretch.None && (isConstrainedWidth || isConstrainedHeight))
      {
         scaleX = sizeX == 0 ? 0.0 : destinationSize.Width / sourceSize.Width;
         scaleY = sizeX == 0 ? 0.0 : destinationSize.Height / sourceSize.Height;

         if (!isConstrainedWidth)
         {
            scaleX = scaleY;
         }
         else if (!isConstrainedHeight)
         {
            scaleY = scaleX;
         }
         else
         {
            // If not preserving aspect ratio, then just apply transform to fit
            switch (stretch)
            {
               case Stretch.Uniform:
                  // Find minimum scale that we use for both axes
                  double minscale = scaleX < scaleY ? scaleX : scaleY;
                  scaleX = scaleY = minscale;
                  break;

               case Stretch.UniformToFill:
                  // Find maximum scale that we use for both axes
                  double maxscale = scaleX > scaleY ? scaleX : scaleY;
                  scaleX = scaleY = maxscale;
                  break;

               case Stretch.Fill:
                  // We already computed the fill scale factors above, so just use them
                  break;
            }
         }

         // Apply stretch direction by bounding scales.
         // In the uniform case, scaleX=scaleY, so this sort of clamping will maintain aspect ratio
         // In the uniform fill case, we have the same result too.
         // In the fill case, note that we change aspect ratio, but that is okay
         switch (StretchDirection)
         {
            case StretchDirection.UpOnly:
               if (scaleX < 1.0)
                  scaleX = 1.0;
               if (scaleY < 1.0)
                  scaleY = 1.0;
               break;

            case StretchDirection.DownOnly:
               if (scaleX > 1.0)
                  scaleX = 1.0;
               if (scaleY > 1.0)
                  scaleY = 1.0;
               break;

            case StretchDirection.Both:
               break;

            case StretchDirection.None:
               scaleX = scaleY = 1;
               break;
         }
      }

      return new Size<double>( sizeX * scaleX,  sizeY * scaleY);
   }
}