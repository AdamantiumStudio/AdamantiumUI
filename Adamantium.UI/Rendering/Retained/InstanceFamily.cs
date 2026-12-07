namespace Adamantium.UI.Rendering.Retained;

/// <summary>Which pass of a flush draws an instanced fill. Listed in the order a flush draws them: a family later in the
/// list lies over every earlier one of the same group.</summary>
internal enum InstanceFamily
{
    Solid,
    Gradient,
    Pattern,
    Textured,
    Material
}
