namespace Adamantium.UI.Core.Markup.HotReload;

/// <summary>An instance built from a markup file, with the loop it was built on: one of no element is followed there.
/// </summary>
internal sealed record TrackedInstance(WeakReference<object> Instance, Dispatcher.DispatcherLoop BuiltOn);
