namespace Adamantium.UI.Core.Markup.HotReload;

/// <summary>The instances of a markup file that take a save on one loop - the loop of the UI instance they are in; null
/// for those built on none.</summary>
internal sealed record InstancesOfALoop(Dispatcher.DispatcherLoop Loop, List<object> Instances);
