using Adamantium.Mathematics;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Sandbox.Controls;

/// <summary>A finger or a pen on what a <see cref="TouchTrail"/> watches, or a pen held above it.</summary>
public readonly record struct TouchContact(Vector2<double> Position, PointerType Type, float Pressure, float XTilt,
    float YTilt, bool IsDown);
