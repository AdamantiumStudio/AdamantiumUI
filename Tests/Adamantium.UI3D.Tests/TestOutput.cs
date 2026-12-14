using Adamantium.Core.Events;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;

namespace Adamantium.UI3D.Tests;

/// <summary>An output with no surface: the test feeds it the pointer's events and says how many pixels a point is.
/// </summary>
public class TestOutput : UniverseOutput
{
    public TestOutput(float pixelsPerPoint = 1) : base(new EventAggregator())
    {
        Input = new InputWormhole(this, new GamepadHub(new NoGamepadBackend(), EventAggregator));
        Description = new UniverseOutputDescription(PresenterType.RenderTarget) { Width = 800, Height = 600 };
        OutputContext = new OutputContext(this);
        PixelsPerPoint = pixelsPerPoint;
    }

    public override UniverseOutputDescription Description { get; protected set; }

    public override OutputCursor Cursor { get; set; }

    public override Rectangle<float> InputMethodCaret { get; set; }

    public override bool IsInputMethodEnabled { get; set; } = true;

    public override object NativeWindow => null;

    public override OutputState State => OutputState.Shown;

    public override bool IsKeyboardFocused => true;

    public override bool IsPointerOver => true;

    public override Vector2F PointerScreenPosition => default;

    public void Point(MouseInput input) => OnMouseInput(input);

    public void Press(KeyboardInput input) => OnKeyInput(input);

    public void Type(string text) => OnTextInput(text);

    /// <summary>The frame's input comes in.</summary>
    public void Frame() => Input.Update(default);

    public override Vector2F PointToSurface(Vector2F absolute) => absolute;

    public override void HoldPointer(bool hold, Vector2F origin)
    {
    }

    protected override bool CanHandle(OutputContext context) => false;

    protected internal override void SwitchContext(OutputContext context)
    {
    }

    protected override void Initialize(OutputContext context)
    {
    }

    protected override void Initialize(OutputContext context, SurfaceFormat pixelFormat,
        DepthFormat depthFormat = DepthFormat.Depth32Stencil8X24, MSAALevel msaaLevel = MSAALevel.X4)
    {
    }
}
