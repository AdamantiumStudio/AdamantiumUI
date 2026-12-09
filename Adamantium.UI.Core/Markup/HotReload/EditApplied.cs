namespace Adamantium.UI.Core.Markup.HotReload;

/// <summary>What one loop made of a saved edit: how many of its instances took it, what it said, and what failed.
/// </summary>
internal readonly record struct EditApplied(int Count, List<string> Diagnostics, Exception Failure);
