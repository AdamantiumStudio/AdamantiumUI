using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.UI.Core.Graphics;

namespace Adamantium.UI.Rendering;

/// <summary>
/// A <see cref="ForwardWindowRenderer"/> presenting to a window-less <see cref="PresenterType.Headless"/> swapchain, for
/// off-screen rendering via <c>window.Renderer</c> (e.g. the AUML designer).
/// </summary>
public class HeadlessWindowRenderer : ForwardWindowRenderer
{
    public HeadlessWindowRenderer(IGraphicsDevice device, IRenderUnitFactory renderUnitFactory)
        : base(device, renderUnitFactory)
    {
    }

    protected override PresenterType PresenterKind =>
        GraphicsDevice.MainDevice.SupportsHeadlessPresenter ? PresenterType.Headless : PresenterType.RenderTarget;

    /// <summary>Saves the last rendered frame to disk. Reads the resolve texture (MSAA-safe; equals the render target
    /// when MSAA is off), matching what an on-screen window copies out.</summary>
    public void SaveFrame(string path, ImageFileType fileType) =>
        Presenter.RenderTarget.ResolveTexture.Save(path, fileType);
}
