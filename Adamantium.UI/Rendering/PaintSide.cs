namespace Adamantium.UI.Rendering;

/// <summary>Where a recorded draw lies to a control that starts drawing, as their paint ranks and boxes say.</summary>
internal enum PaintSide
{
    /// <summary>They do not meet: either may be drawn first.</summary>
    Apart,

    /// <summary>The control covers it.</summary>
    Under,

    /// <summary>It covers the control.</summary>
    Over,

    /// <summary>A batch with draws on both sides of the control.</summary>
    Both
}
