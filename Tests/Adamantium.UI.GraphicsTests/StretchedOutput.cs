using Adamantium.Core.Events;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UI.GraphicsTests;

/// <summary>An output shown at twice the size it is drawn at, as a view drawn at half its resolution is; the picture
/// shown is read back.</summary>
internal sealed class StretchedOutput : UniverseOutput
{
    private const float Stretch = 2;
    private ITexture _shown;

    public StretchedOutput(uint width, uint height) : base(new EventAggregator())
    {
        Description = new UniverseOutputDescription(PresenterType.RenderTarget)
        {
            Width = width, Height = height, Format = PixelFormat.B8G8R8A8_UNORM, MsaaLevel = MSAALevel.X4
        };
        PixelsPerPoint = 1 / Stretch;
        OutputContext = new OutputContext(this);
        ClientBounds = new Rectangle<int>(0, 0, (int)width, (int)height);
        UpdateViewportAndScissor(width, height);
    }

    /// <summary>Whether what shows it has no size, as a panel just collapsed.</summary>
    public bool IsCollapsed { get; set; }

    public override OutputSize DisplaySize =>
        IsCollapsed ? new OutputSize(0, 0, 1) : new((uint)(Width * Stretch), (uint)(Height * Stretch), 1);

    public override UniverseOutputDescription Description { get; protected set; }

    public override OutputCursor Cursor { get; set; }

    public override Rectangle<float> InputMethodCaret { get; set; }

    public override bool IsInputMethodEnabled { get; set; }

    public override object NativeWindow => null;

    public override OutputState State => OutputState.Shown;

    public override bool IsKeyboardFocused => false;

    public override bool IsPointerOver => false;

    public override Vector2<float> PointerScreenPosition => Vector2<float>.Zero;

    public override void CopyOutput(IGraphicsDevice graphicsDevice) =>
        _shown = TakeDisplayedFrame(((RenderTargetGraphicsPresenter)Presenter).ResolveTexture);

    public Image ReadShown()
    {
        GraphicsDevice.WaitForFramesInFlight(ulong.MaxValue);
        return _shown.ToImage();
    }

    public override Vector2<float> PointToSurface(Vector2<float> absolute) => absolute;

    public override void HoldPointer(bool hold, Vector2<float> origin)
    {
    }

    protected override bool CanHandle(OutputContext context) => false;

    protected override void SwitchContext(OutputContext context)
    {
    }

    protected override void Initialize(OutputContext context)
    {
    }

    protected override void Initialize(OutputContext context, SurfaceFormat pixelFormat, DepthFormat depthFormat,
        MSAALevel msaaLevel)
    {
    }
}
