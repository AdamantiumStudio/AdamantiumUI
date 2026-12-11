using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core.Localization;

/// <summary>How a binding follows the language: the context it follows it in, and whether it waits for its
/// element to join one.</summary>
internal sealed class LanguageFollowing
{
    public IUIContext In;
    public bool WaitsToJoin;
}
