namespace Adamantium.UI.Core.Markup.HotReload;

/// <summary>The instances of a markup file that take a save in one context - the one they are in; null for those built
/// in none.</summary>
internal sealed record InstancesOfAContext(IUIContext Context, List<object> Instances);
