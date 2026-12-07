namespace Adamantium.UI.Core.Graphics;

/// <summary>How the 2D renderer tests depth: in a window by the order it paints, or in a 3D scene against what the scene
/// drew.</summary>
public enum UIDepthTest
{
    /// <summary>Each draw goes over what was drawn before it and writes its depth: the order of painting decides.</summary>
    PaintOrder,

    /// <summary>Drawn into a 3D scene at the one depth its viewport is given: a draw shows where nothing nearer stands, in
    /// the scene's reversed depth, and writes none, so the scene's depth stays the scene's. Overlapping pieces of one
    /// translucent stroke blend twice: settling them by depth would clear the scene's.</summary>
    Scene,
}
