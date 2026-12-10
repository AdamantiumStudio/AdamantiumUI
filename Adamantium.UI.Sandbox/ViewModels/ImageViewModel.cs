using System;
using System.Collections.ObjectModel;
using Adamantium.Core.Collections;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Sandbox.Content;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Image tab: image formats and animations with one <see cref="Opacity"/> slider, plus a playground for stretch,
/// stretch direction, alignment and box size.</summary>
[ViewModel]
public partial class ImageViewModel : TabPageViewModel
{
    public ImageViewModel() : base("Image") { }

    /// <summary>The animated sources, each with its own playback controls. A collection rather than three hand-wired
    /// blocks: adding one is adding a line here.</summary>
    public ObservableCollection<AnimatedImageViewModel> Animations { get; } =
    [
        new("PNG (APNG animated)", SandboxContentAssets.Textures.APNG_cube, 16),
        new("GIF (infinity)", SandboxContentAssets.Textures.Infinity, 25),
        new("GIF (earth)", SandboxContentAssets.Textures.RotatingEarth2, 25),
        new("PNG (elephant)", SandboxContentAssets.Textures.Elephant, 40)
    ];

    /// <summary>The JPEG 2000 pictures, each shown at the resolution and quality its own sliders choose.</summary>
    public TrackingCollection<Jpeg2000PictureViewModel> Jpeg2000Pictures { get; } =
    [
        new("JPEG 2000: 4 quality layers, 9-7", SandboxContentAssets.Textures.Photo_layers),
        new("JPEG 2000: lossless 5-3, 3 layers", SandboxContentAssets.Textures.Picture_lossless),
    ];

    [Bindable] private double _opacity = 1;

    [Bindable] private Stretch _stretch = Stretch.Uniform;
    [Bindable] private StretchDirection _stretchDirection = StretchDirection.Both;
    [Bindable] private HorizontalAlignment _horizontalAlignment = HorizontalAlignment.Stretch;
    [Bindable] private VerticalAlignment _verticalAlignment = VerticalAlignment.Stretch;
    [Bindable] private double _boxWidth = 320;
    [Bindable] private double _boxHeight = 220;

    /// <summary>The marks on the picture to point at: a double click adds one where it was.</summary>
    public TrackingCollection<PictureMarkViewModel> PictureMarks { get; } =
    [
        new(new Vector2<double>(0.2, 0.3)),
        new(new Vector2<double>(0.7, 0.6)),
    ];

    /// <summary>The point chosen on the picture to point at.</summary>
    [Bindable] private Vector2<double>? _pickedPoint = new Vector2<double>(0.5, 0.5);

    /// <summary>Where the pointer is over that picture.</summary>
    [Bindable] private Vector2<double>? _pointerOverPicture;

    /// <summary>The point chosen, in hundredths of the picture's width across and of its height down.</summary>
    public int PickedAcross => Percent(PickedPoint?.X);

    public int PickedDown => Percent(PickedPoint?.Y);

    /// <summary>Where the pointer is, the same way; nought while it is off the picture.</summary>
    public int PointerAcross => Percent(PointerOverPicture?.X);

    public int PointerDown => Percent(PointerOverPicture?.Y);

    [Bindable] private double _brightness;
    [Bindable] private double _contrast;
    [Bindable] private double _saturation = 1;

    /// <summary>An 8×8 picture enlarged smoothly - its pixels blend into each other.</summary>
    public ImageSource SmoothPixels { get; } = Pixels(ImageSampling.Smooth);

    /// <summary>The same picture enlarged in squares (<see cref="ImageSampling.Pixelated"/>).</summary>
    public ImageSource PixelatedPixels { get; } = Pixels(ImageSampling.Pixelated);

    /// <summary>A mark added where the picture was double-clicked.</summary>
    [Command] private void AddMark(Vector2<double> at) => PictureMarks.Add(new PictureMarkViewModel(at));

    partial void OnPickedPointChanged(Vector2<double>? value)
    {
        RaisePropertyChanged(nameof(PickedAcross));
        RaisePropertyChanged(nameof(PickedDown));
    }

    partial void OnPointerOverPictureChanged(Vector2<double>? value)
    {
        RaisePropertyChanged(nameof(PointerAcross));
        RaisePropertyChanged(nameof(PointerDown));
    }

    private static int Percent(double? share) => share is { } s ? (int)Math.Round(s * 100) : 0;

    // A little heart on a checkered ground, eight pixels a side.
    private static ImageSource Pixels(ImageSampling sampling)
    {
        const string heart = "..XX.XX.,.XXXXXXX,.XXXXXXX,.XXXXXXX,..XXXXX.,...XXX..,....X...,........";
        var rows = heart.Split(',');
        var rgba = new byte[8 * 8 * 4];
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var at = (y * 8 + x) * 4;
                var (r, g, b) = rows[y][x] == 'X' ? (239, 68, 68) : (x + y) % 2 == 0 ? (226, 232, 240) : (148, 163, 184);
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = ((byte)r, (byte)g, (byte)b, (byte)255);
            }
        }

        return new BitmapImage(8, 8, 1, 1, SurfaceFormat.R8G8B8A8.UNorm, rgba) { Sampling = sampling };
    }
}
