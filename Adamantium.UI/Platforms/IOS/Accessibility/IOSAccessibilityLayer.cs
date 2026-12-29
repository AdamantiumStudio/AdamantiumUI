using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>A layer of a window that another opened over, and the element VoiceOver was at there: it goes back to it.
/// </summary>
internal sealed record IOSAccessibilityLayer(IUIComponent Content, IOSAccessibilityNode Focused);
