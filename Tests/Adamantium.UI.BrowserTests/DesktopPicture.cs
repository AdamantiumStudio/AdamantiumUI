using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using Adamantium.UI.Rendering;
using Adamantium.UI.Themes.FluentTheme;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UI.BrowserTests;

/// <summary>A window drawn by the desktop's renderer on Vulkan, with the theme and the font the page has.</summary>
internal sealed class DesktopPicture : IDisposable
{
    private readonly GraphicsDeviceService _devices;
    private readonly HeadlessApplication _application;

    public DesktopPicture(string font)
    {
        _devices = new GraphicsDeviceService(GraphicsDeviceFactory.Create().WithVulkanBackend().Build(), false,
            GraphicsSettings.CreateDefault());
        ((IGraphicsDeviceService)_devices).CreateMainDevice("BrowserTests");
        Environment.SetEnvironmentVariable(Theme.UIFontVariable, font);
        _application = HeadlessApplication.Start<Fluent>();
        _application.ThemeManager.SetVariant(ThemeVariant.Dark);
    }

    /// <summary>Draws a <typeparamref name="TWindow"/> of a size as the page shows it: without a frame.
    /// <paramref name="prepare"/> gets it before it is laid out, <paramref name="arrange"/> after.</summary>
    public Image Draw<TWindow>(int width, int height, Action<TWindow> prepare = null, Action<TWindow> arrange = null)
        where TWindow : Window, new()
    {
        const int frames = 6;
        FontAtlasStore.SynchronousFill = true;
        var window = new TWindow
        {
            ClientWidth = width, ClientHeight = height, Width = width, Height = height, UseCustomChrome = false,
            ShowWindowBorder = false
        };
        prepare?.Invoke(window);
        window.AttachContextAndInitialize(_application.UIContext);
        var device = _devices.CreateRenderDevice();
        using var renderer = new HeadlessWindowRenderer(device,
            new RenderUnitFactory(device, new ResourceFactory(_devices)));
        renderer.SetWindow(window);
        for (var frame = 0; frame < frames; frame++)
        {
            if (frame == frames / 2)
            {
                arrange?.Invoke(window);
            }

            window.UIContext.Dispatcher.Drain();
            window.Update(_application.ThemeManager, new AppTime());
            DrawFrame(device, renderer, window);
        }

        return renderer.Presenter.RenderTarget.ResolveTexture.ToImage();
    }

    public void Dispose() => _devices.Dispose();

    private static void DrawFrame(IGraphicsDevice device, HeadlessWindowRenderer renderer, Window window)
    {
        device.ClearColor = ((SolidColorBrush)window.Background).Color;
        device.SetRenderTargets(renderer.Presenter.RenderTarget);
        device.SetDepthBuffer(renderer.Presenter.DepthBuffer);
        device.MSAALevel = renderer.Presenter.MSAALevel;
        device.Presenter = renderer.Presenter;
        if (!device.BeginDraw(beforeRenderPass: () =>
            {
                renderer.PrepareData();
                renderer.PreRender();
            }))
        {
            throw new InvalidOperationException($"No frame: {device.LastFrameError}");
        }

        renderer.Render(new AppTime());
        device.EndDraw();
        device.Submit();
        device.DeviceWaitIdle();
        device.FrameEnded();
    }
}
