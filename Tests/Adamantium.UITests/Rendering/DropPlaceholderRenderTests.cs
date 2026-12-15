using System;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Input;
using Adamantium.UI.Rendering;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;
using Rectangle = Adamantium.UI.Controls.Shapes.Rectangle;

namespace Adamantium.UITests.Rendering;

/// <summary>The gap a drag opens in a themed list shows the theme's dashed outline in its accent colour: a 64 by 64
/// list of three 20-high black rows on black, in an instance of its own as an application's.</summary>
[TestFixture]
[Category("Gpu")]
public class DropPlaceholderRenderTests
{
    private const int Dim = 64;
    private const int Row = 20;

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("macOS")]
    public void AThemedListBoxsGap_ShowsTheThemesOutline(string name)
    {
        var resources = new ResourceManager();
        var themes = new ThemeManager(resources, null);
        foreach (var theme in new Theme[] { new Fluent(), new Graphite(), new MacOs() }) themes.AddTheme(theme.Name, theme);
        themes.SetTheme(themes[name]);
        var context = IUIContext.Create(new UIDispatcher(), themes, resources, new DragSession());
        context.Dispatcher.Claim();
        var list = new ListBox
        {
            UIContext = context, Width = Dim, Height = Dim, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        for (var i = 0; i < 3; i++) list.Items.Add(new Border { Height = Row, Background = Brushes.Black });
        var root = new VisualRoot(list, Dim, Dim);
        list.ApplyCurrentTheme();
        list.Background = Brushes.Black;
        list.BorderThickness = new Thickness(0);
        Lay(root);
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new DeviceResourceFactory(device));
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };
        TreeLoop.MarksOf(root).MarkStructural();
        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
        TreeLoop.MarksOf(root).Clear();

        ((VirtualizingPanel)list.ItemsHostPanel).DropGapIndex = 1;
        Lay(root);
        context.Dispatcher.Drain();
        Lay(root);
        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
        TreeLoop.MarksOf(root).Clear();

        var card = list.ItemsHostPanel.VisualChildren.OfType<Rectangle>().Single();
        var top = (int)card.TranslatePoint(new Vector2<double>(), list).Y;
        Assert.That(ColouredIn(Pixels(renderer), top, top + Row), Is.GreaterThan(20),
            $"the outline round the gap's slot: {card.Stroke} x{card.StrokeThickness}");
    }

    private static void Lay(VisualRoot root)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            TreeLoop.Of(root);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(root);
            TreeLoop.Flush(root);
            ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
            ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Dim, Dim));
        }
    }

    private static byte[] Pixels(OffscreenTestRenderer renderer)
    {
        using var image = renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)image.TotalSizeInBytes];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels;
    }

    // Pixels away from grey - the accent outline, not the black ground - between two rows of the target.
    private static int ColouredIn(byte[] pixels, int top, int bottom)
    {
        var count = 0;
        for (var y = Math.Max(top, 0); y < Math.Min(bottom, Dim); y++)
        {
            for (var x = 0; x < Dim; x++)
            {
                var i = (y * Dim + x) * 4;
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 60) count++;
            }
        }

        return count;
    }
}
