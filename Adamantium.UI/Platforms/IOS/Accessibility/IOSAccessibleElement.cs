namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>What an element of UIKit stands for: a node of a window's tree, and the view that answers for it - UIKit's
/// questions come with the element alone.</summary>
internal sealed record IOSAccessibleElement(IOSAccessibleView View, IOSAccessibilityNode Node);
