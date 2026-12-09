using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core.Localization;

/// <summary>How a binding follows the language: the loop whose instance it follows it in, and whether it waits for its
/// element to join one.</summary>
internal sealed class LanguageFollowing
{
    public DispatcherLoop In;
    public bool WaitsToJoin;
}
