using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Rendering;

namespace Adamantium.UI.Rendering;

// Bakes a DrawingImage to a texture for consumers that sample one (ImageBrush, NineSliceBrush). Asked on the render
// thread, so a miss queues the bake on the loop thread and repaints when it lands, like TexturedBrushSource.
internal static class DrawingImageRaster
{
    // Keyed by the drawing AND the size it was baked at: the same icon used as a small tiled fill and as a large one
    // needs two bakes, and handing the small one to the large fill is precisely the blur the vector path exists to avoid.
    // TWO THREADS touch these: Get/Request are asked on the RENDER thread while batches are filled, Bake runs on the
    // LOOP thread. Plain collections lost and duplicated entries at random, silently.
    private static readonly ConcurrentDictionary<(DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette), BitmapSource> _baked = new();
    private static readonly ConcurrentDictionary<(DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette), byte> _pending = new();

    /// <summary>"All of it" - the slice a caller that says nothing about a viewbox means.</summary>
    private static readonly Vector4F WholePicture = new(0, 0, 1, 1);

    private static readonly HashSet<DrawingImage> _watched = [];

    // Who asked for a bake - the elements to re-record when the palette is repainted, or when a bake is thrown away.
    // Concurrent: Get runs on the render thread. Weak: an element thrown away with its page must not be held for the sake
    // of a repaint.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IUIComponent, object> _owners = new();

    // The palette each instance's bakes were drawn under, by its theme manager: a bake is of one instance's palette.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Core.Resources.IThemeManager,
        System.Runtime.CompilerServices.StrongBox<int>> _bakedPalettes = new();

    // The palette a bake for <paramref name="owner"/> is drawn under: its instance's; 0 in none.
    private static int PaletteOf(IUIComponent owner) =>
        (owner as Core.FundamentalUIComponent)?.ThemeManager?.PaletteVersion ?? 0;

    // Each owner's bakes on their way. A page of a map asks for a hundred and more patterns at once: re-recorded for each
    // as it landed, it was recorded and drawn a hundred times over - and re-recorded every fifth of a second while they
    // came, a heavy page froze the window that often for seconds. It is re-recorded once, when the last lands.
    private sealed class Waiting
    {
        public int Count;
    }

    private static readonly ConcurrentDictionary<IUIComponent, Waiting> _waiting = new();

    private static void Wait(IUIComponent owner)
    {
        if (owner == null)
        {
            return;
        }

        var waiting = _waiting.GetOrAdd(owner, static _ => new Waiting());
        System.Threading.Interlocked.Increment(ref waiting.Count);
    }

    // One of the owner's bakes is done, landed or not: whether to re-record it now - the last of them.
    private static bool Landed(IUIComponent owner)
    {
        if (owner == null || !_waiting.TryGetValue(owner, out var waiting))
        {
            return owner != null;
        }

        if (System.Threading.Interlocked.Decrement(ref waiting.Count) > 0)
        {
            return false;
        }

        _waiting.TryRemove(owner, out _);
        return true;
    }

    private static IVisualRenderer _renderer;

    private static IVisualRenderer Renderer => _renderer ??= UIApplication.Current?.Container.Resolve<IVisualRenderer>();

    /// <summary>Throw the bakes away when the PALETTE has been repainted. A drawing is baked to pixels, and the key is
    /// the drawing and the size - not the colors, which live in brushes the palette owns and rewrites in place. So an
    /// icon baked under one variant still had its pixels under the next, and the chevrons stayed in the color they were
    /// first drawn in while every vector around them followed.</summary>
    private static void DropStaleBakes(IUIComponent owner)
    {
        if ((owner as Core.FundamentalUIComponent)?.ThemeManager is not { } themes) return;

        var baked = _bakedPalettes.GetValue(themes, static _ => new System.Runtime.CompilerServices.StrongBox<int>(-1));
        var palette = themes.PaletteVersion;
        var left = System.Threading.Interlocked.Exchange(ref baked.Value, palette);
        if (left == palette || left < 0) return;

        foreach (var key in _baked.Keys)
        {
            if (key.Palette == left && _baked.TryRemove(key, out var stale)) stale?.Dispose();
        }

        foreach (var key in _pending.Keys)
        {
            if (key.Palette == left) _pending.TryRemove(key, out _);
        }

        // Dropping the pixels is not enough: whoever DREW them holds the texture, and its Source is the same drawing
        // object it always was - no property changed, so nothing would ask again. Those of this instance.
        RedrawOwners(themes);
    }

    // The exact bake, else a stand-in, else null; a missing exact bake is always queued here, even when a stand-in is
    // returned. Render-thread safe.
    public static BitmapSource Get(DrawingImage image, Size<double> size, IUIComponent owner, Vector4F slice = default)
    {
        DropStaleBakes(owner);
        if (owner != null) _owners.AddOrUpdate(owner, null);

        if (slice == default) slice = WholePicture;
        var key = KeyOf(image, size, DeviceScaleOf(owner), slice, PaletteOf(owner));
        if (key.Width <= 0 || key.Height <= 0)
        {
            return null;
        }

        if (_baked.TryGetValue(key, out var baked))
        {
            return baked;
        }

        // MISS, but this drawing may already be baked at another size or another slice. Drawing nothing until the new
        // one lands is what made a fill flicker - and vanish - while a slider moved: every frame asks for something that
        // is not there yet. So something in hand stands in meanwhile, and is replaced when the exact one arrives.
        var standIn = StandInFor(image, key);
        Request(image, size, owner, slice);
        return standIn;
    }

    /// <summary>How good a bake already in hand is as a stand-in for the one being asked for - lower is better, -1 for
    /// unusable. Only a mismatched ASPECT disqualifies: the fill samples the whole texture, so a picture of another
    /// shape would arrive distorted, while another size or another part of the drawing merely looks wrong for a frame.
    /// </summary>
    private static int StandInRank((int Width, int Height, int Slice) candidate, (int Width, int Height, int Slice) wanted)
    {
        if (candidate.Height <= 0 || wanted.Height <= 0)
        {
            return -1;
        }

        var aspect = (double)candidate.Width / candidate.Height;
        return System.Math.Abs(aspect - (double)wanted.Width / wanted.Height) > 0.01
            ? -1
            : candidate.Slice == wanted.Slice ? 0 : 1;
    }

    // The stand-in to show while the exact bake is queued, or -1: the same slice at another size first, another slice only
    // when this one has no bake at all (better than blank while a viewbox changes).
    internal static int PickStandIn(IReadOnlyList<(int Width, int Height, int Slice)> candidates, (int Width, int Height, int Slice) wanted)
    {
        var best = -1;
        var bestRank = int.MaxValue;
        var bestDistance = int.MaxValue;

        for (var i = 0; i < candidates.Count; i++)
        {
            var rank = StandInRank(candidates[i], wanted);
            if (rank < 0)
            {
                continue;
            }

            var distance = System.Math.Abs(candidates[i].Width - wanted.Width);
            if (rank > bestRank || (rank == bestRank && distance >= bestDistance))
            {
                continue;
            }

            best = i;
            bestRank = rank;
            bestDistance = distance;
        }

        return best;
    }

    // The bake to show while the asked-for one is queued - PickStandIn decides which of this drawing's is it.
    private static BitmapSource StandInFor(DrawingImage image, (DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette) key)
    {
        List<(DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette)> mine = [];
        List<(int Width, int Height, int Slice)> shapes = [];

        foreach (var pair in _baked)
        {
            // Of this drawing in the same palette: another instance's colors never stand in.
            if (!ReferenceEquals(pair.Key.Image, image) || pair.Key.Palette != key.Palette)
            {
                continue;
            }

            mine.Add(pair.Key);
            shapes.Add((pair.Key.Width, pair.Key.Height, pair.Key.Slice));
        }

        var pick = PickStandIn(shapes, (key.Width, key.Height, key.Slice));
        return pick < 0 ? null : _baked.GetValueOrDefault(mine[pick]);
    }

    /// <summary>Queue a bake for a size that has none yet, and repaint whoever asked once it exists. Called from
    /// <see cref="Get"/> on every miss, so it has to be cheap: a size already baked or already queued does nothing.
    /// </summary>
    private static void Request(DrawingImage image, Size<double> size, IUIComponent owner, Vector4F slice)
    {
        if (slice == default) slice = WholePicture;
        var key = KeyOf(image, size, DeviceScaleOf(owner), slice, PaletteOf(owner));
        if (key.Width <= 0 || key.Height <= 0 || _baked.ContainsKey(key) || !_pending.TryAdd(key, 0))
        {
            return;
        }

        // Baked on the loop of the instance the picture is shown in.
        var dispatcher = owner?.Dispatcher;
        if (dispatcher == null)
        {
            _pending.TryRemove(key, out _);
            return;
        }

        // At the KEY's size, not the asked-for one: the key is snapped, and a bitmap that does not match the key it is
        // filed under is handed to every later ask for that key.
        var asked = slice;
        Wait(owner);
        dispatcher.Invoke(() => Bake(key, new Size<double>(key.Width, key.Height), owner, key.Palette, asked));
    }

    /// <summary>Throw away everything baked from this drawing - its picture changed, so every size of it is now wrong.</summary>
    public static void Invalidate(DrawingImage image)
    {
        List<(DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette)> stale = [];
        foreach (var key in _baked.Keys)
        {
            if (ReferenceEquals(key.Image, image))
            {
                stale.Add(key);
            }
        }

        foreach (var key in stale)
        {
            if (_baked.TryRemove(key, out var baked))
            {
                baked?.Dispose();
            }
        }

        RedrawOwners();
    }

    // WHOEVER DREW a bake just thrown away re-records: its retained frame binds that bake's texture, and replayed after
    // the texture is freed it draws a freed texture - which takes the process down, not just the icon. All of them, as
    // for a repainted palette: an element can draw several drawings, and they are the few that draw icons.
    private static void RedrawOwners(Core.Resources.IThemeManager of = null)
    {
        foreach (var pair in _owners)
        {
            if (of == null || ReferenceEquals((pair.Key as Core.FundamentalUIComponent)?.ThemeManager, of))
            {
                pair.Key.InvalidateRender(false);
            }
        }
    }

    // How many sizes of ONE drawing stay. A drag still walks through keys, and each is a GPU texture, so the set is
    // bounded: the ones furthest from the size in use now go first, since that is the one being asked for.
    private const int MostSizesPerDrawing = 6;

    // ...and how many in all, the palettes of every instance showing it together: what a gone instance baked is let go.
    private const int MostBakesPerDrawing = MostSizesPerDrawing * 2;

    private static void Evict((DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette) newest)
    {
        List<(DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette)> mine = [];
        foreach (var key in _baked.Keys)
        {
            if (ReferenceEquals(key.Image, newest.Image))
            {
                mine.Add(key);
            }
        }

        // The one just baked is NOT a candidate. It used to be: the list is sorted by distance in WIDTH, and every slice
        // of a drawing bakes at the same width (the tile's), so the sort could not tell them apart and threw away the
        // very bitmap that had just been stored - the exact bake never survived long enough to replace the stand-in, so
        // walking the viewbox slider left the fill showing whatever slice was baked first.
        mine.Remove(newest);
        var samePalette = 0;
        foreach (var key in mine) if (key.Palette == newest.Palette) samePalette++;
        if (mine.Count <= MostBakesPerDrawing - 1 && samePalette <= MostSizesPerDrawing - 1)
        {
            return;
        }

        // Another PALETTE goes first - an instance's whose palette moved on, or which is gone, bakes nothing more for it -
        // then another SLICE before another size: a slice nobody is showing is dead weight, while a nearby size of the
        // slice in use is the stand-in that keeps the fill on screen while the exact size bakes.
        mine.Sort((a, b) =>
        {
            var aPalette = a.Palette != newest.Palette ? 1 : 0;
            var bPalette = b.Palette != newest.Palette ? 1 : 0;
            if (aPalette != bPalette) return bPalette.CompareTo(aPalette);

            var aOther = a.Slice != newest.Slice ? 1 : 0;
            var bOther = b.Slice != newest.Slice ? 1 : 0;
            return aOther != bOther
                ? bOther.CompareTo(aOther)
                : System.Math.Abs(b.Width - newest.Width).CompareTo(System.Math.Abs(a.Width - newest.Width));
        });

        // Let go of from the front until both hold: no more than its share in this palette, nor in all.
        var left = mine.Count;
        for (var i = 0; i < mine.Count && (left > MostBakesPerDrawing - 1 || samePalette > MostSizesPerDrawing - 1); i++)
        {
            var goes = mine[i];
            if (left <= MostBakesPerDrawing - 1 && goes.Palette != newest.Palette) continue;   // only this palette is over

            if (_baked.TryRemove(goes, out var stale))
            {
                stale?.Dispose();
            }

            left--;
            if (goes.Palette == newest.Palette) samePalette--;
        }

        RedrawOwners();
    }

    // A bake per PIXEL of size is what a drag produces, and each one is a render target: the size is snapped UP to a
    // step so a slider crosses a handful of keys instead of one per frame. Both axes are scaled by the SAME factor -
    // the bake's aspect has to stay the content's, or the picture is sampled into a rect it was not drawn for.
    private const double SizeStep = 32.0;

    // The device scale is PART of the key: the same drawing at the same logical size needs a different number of pixels
    // on a 150% display than on a 100% one, and one standing in for the other is exactly the blur this was meant to
    // avoid. Quantized to a hundredth so a scale that arrives as 1.4999999 does not key a second bake.
    private static (DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette) KeyOf(DrawingImage image, Size<double> size, double deviceScale, Vector4F slice, int palette)
    {
        var longest = System.Math.Max(size.Width, size.Height);
        if (longest <= 0)
        {
            return (image, 0, 0, 0, 0, palette);
        }

        var scale = System.Math.Ceiling(longest / SizeStep) * SizeStep / longest;
        return (image,
            (int)System.Math.Round(size.Width * scale),
            (int)System.Math.Round(size.Height * scale),
            (int)System.Math.Round(System.Math.Max(0.01, deviceScale) * 100),
            SliceKey(slice),
            palette);
    }

    /// <summary>The slice, folded into one number so it can join the cache key. It HAS to be in there: two brushes
    /// showing different parts of one drawing at the same bake size are different pictures, and without this the second
    /// would be handed the first one's pixels. Quantized to 1/1000 of the source - finer than any viewbox a person
    /// states, coarse enough that a slider dragged through it does not mint a bake per frame.</summary>
    private static int SliceKey(Vector4F slice)
    {
        if (slice.X == 0 && slice.Y == 0 && slice.Z == 1 && slice.W == 1) return 0;   // the whole picture

        static int Q(float v) => (int)System.Math.Round(System.Math.Clamp(v, -1f, 2f) * 1000);
        return HashCode.Combine(Q(slice.X), Q(slice.Y), Q(slice.Z), Q(slice.W));
    }

    /// <summary>Device pixels per logical unit for whatever window shows <paramref name="owner"/> - the scale the bake has
    /// to be drawn at to be as sharp as everything around it. 1.0 when there is no window to ask (a detached host, a
    /// headless render).</summary>
    private static double DeviceScaleOf(IUIComponent owner)
    {
        for (var node = owner; node != null; node = node.VisualParent)
        {
            if (node is IWindow { Renderer: { } renderer })
            {
                return renderer.RenderScale <= 0 ? 1.0 : renderer.RenderScale;
            }
        }

        return 1.0;
    }

    // LOOP thread. Baked THROUGH the vector path - an Image showing the drawing draws exactly what the on-screen one
    // does - and QUEUED, never rendered here: the GPU half shares one device with the render thread, so submitting it
    // from this thread interleaved with a live frame and the bake came back with one shape wearing another's color.
    private static void Bake((DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette) key, Size<double> size, IUIComponent owner, int palette, Vector4F slice)
    {
        var renderer = Renderer;
        if (renderer == null)
        {
            _pending.TryRemove(key, out _);
            if (Landed(owner))
            {
                owner?.InvalidateRender(false);
            }

            return;
        }

        var picture = new Image
        {
            Source = key.Image,
            Stretch = Stretch.Fill,
            Width = size.Width,
            Height = size.Height,
            // A drawing resource binds against whoever shows it; a host shown by nobody has no DataContext, so an icon
            // whose brushes bind to a view model bakes out blank.
            DataContext = owner?.DataContext
        };

        IUIComponent host = picture;

        // A VIEWBOX asks for part of the picture, and that part is what gets the pixels: the drawing is blown up so the
        // slice fills the bake, then clipped to it. Baking the whole thing and sampling a slice of the result spends the
        // resolution on what nobody sees - a 0.3 viewbox drew its edges over 2 px where a full one took 1.
        if (slice.Z > 0 && slice.W > 0 && (slice.X != 0 || slice.Y != 0 || slice.Z != 1 || slice.W != 1))
        {
            picture.Width = size.Width / slice.Z;
            picture.Height = size.Height / slice.W;
            picture.HorizontalAlignment = HorizontalAlignment.Left;
            picture.VerticalAlignment = VerticalAlignment.Top;

            var canvas = new Controls.Panels.Canvas
            {
                Width = size.Width,
                Height = size.Height,
                ClipToBounds = true,
                DataContext = owner?.DataContext
            };
            Controls.Panels.Canvas.SetLeft(picture, -slice.X * picture.Width);
            Controls.Panels.Canvas.SetTop(picture, -slice.Y * picture.Height);
            canvas.Children.Add(picture);
            host = canvas;
        }

        // The LOGICAL size lays the host out; the device scale decides how many PIXELS come back. Baking at 1.0 on a
        // 150% display handed the fill a texture two thirds of the resolution it is drawn at - the whole reason a vector
        // source exists is that it does not have to blur.
        renderer.RequestRender(host, size, key.Scale / 100.0, Colors.Transparent, image =>
        {
            // It listens to the drawing, which would hold it for good.
            DiscardedVisuals.PublishSubtree(host);
            Store(key, image, owner, palette);
        });
    }

    // UI thread, once the render thread has drawn and read the bake back.
    private static void Store((DrawingImage Image, int Width, int Height, int Scale, int Slice, int Palette) key, ImageSource rendered, IUIComponent owner, int palette)
    {
        _pending.TryRemove(key, out _);
        var show = Landed(owner);

        // Drawn BEFORE the palette was repainted: these are last variant's pixels, and filing them would pin the icon
        // to the color it had when the bake was asked for. Ask again instead.
        if (palette != PaletteOf(owner))
        {
            if (show)
            {
                owner?.InvalidateRender(false);
            }

            return;
        }

        if (rendered is not BitmapSource baked)
        {
            if (show)
            {
                owner?.InvalidateRender(false);
            }

            return;
        }

        // Hook the drawing ONCE, here rather than at the ask: a bake goes stale the moment the picture changes, and a
        // brush - unlike an element - has nobody watching the drawing on its behalf.
        if (_watched.Add(key.Image))
        {
            key.Image.Changed += (sender, _) => Invalidate((DrawingImage)sender);
        }

        _baked[key] = baked;
        Evict(key);
        // RE-RECORD, not a paint re-bake: the texture is asked for while the unit is being routed into a batch, and a
        // paint invalidation only re-bakes what was already recorded - it never asks again, so the bake would sit in the
        // cache unused and the fill stay empty for ever.
        if (show)
        {
            owner?.InvalidateRender(false);
        }
    }
}
