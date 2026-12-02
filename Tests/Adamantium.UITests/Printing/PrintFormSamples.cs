using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.UITests.Printing;

/// <summary>One brush of each kind that says it prints as vector, set to paint something in <see cref="Area"/>; and
/// every brush kind of the framework, to tell which say so.</summary>
internal static class PrintFormSamples
{
    private static readonly Color Red = new((byte)220, (byte)50, (byte)40, (byte)255);
    private static readonly Color Blue = new((byte)40, (byte)110, (byte)220, (byte)255);

    /// <summary>Where each sample is drawn.</summary>
    public static readonly Rect Area = new(10, 10, 100, 60);

    /// <summary>A sample of every brush kind whose <see cref="Brush.PrintForm"/> is <see cref="PrintForm.Vector"/>.</summary>
    public static IReadOnlyList<Brush> Vector() =>
    [
        new SolidColorBrush(Red),
        new LinearGradientBrush([new GradientStop(Red, 0), new GradientStop(Blue, 1)]),
        new RadialGradientBrush([new GradientStop(Red, 0), new GradientStop(Blue, 1)]),
        new ImageBrush(Picture()),
        new DrawingBrush(new GeometryDrawing
        {
            Geometry = new RectangleGeometry(new Rect(0, 0, 10, 10)),
            Brush = new SolidColorBrush(Blue),
        }),
        new InkBrush
        {
            Points = [new Vector2<float>(10, 10), new Vector2<float>(60, 10), new Vector2<float>(60, 50)],
            Count = 3,
            Thickness = 6,
            Color = Blue,
        },
        new CanvasArrowBrush
        {
            From = new Vector2<double>(10, 40),
            To = new Vector2<double>(110, 40),
            Thickness = 4,
            EndHead = 2,
            HeadLength = 20,
            HeadWidth = 10,
            Color = Red,
        },
    ];

    /// <summary>Every brush kind of the framework's assemblies loaded here that can be made, each made once.</summary>
    public static IEnumerable<Brush> EveryKind() =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => assembly.GetName().Name?.StartsWith("Adamantium.UI") == true)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => typeof(Brush).IsAssignableFrom(type) && !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)
            .Select(type => (Brush)Activator.CreateInstance(type));

    /// <summary>A small red picture with its pixels on the CPU.</summary>
    public static BitmapSource Picture()
    {
        var pixels = new byte[4 * 4 * 4];
        for (var at = 0; at < pixels.Length; at += 4)
        {
            pixels[at] = Red.R;
            pixels[at + 1] = Red.G;
            pixels[at + 2] = Red.B;
            pixels[at + 3] = 255;
        }

        return new BitmapSource(4, 4, 1, 1, (SurfaceFormat)Format.R8G8B8A8_UNORM, pixels);
    }
}
