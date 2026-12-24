using Adamantium.UI.Core.Controls;

namespace Adamantium.XamlTests;

/// <summary>An element a test calls drawn, to see what makes it be drawn again.</summary>
internal sealed class DrawnMark : Control
{
    public void MarkDrawn() => IsGeometryValid = true;
}
