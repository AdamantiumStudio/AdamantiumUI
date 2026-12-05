using Adamantium.Core.Collections;

namespace Adamantium.UITests;

/// <summary>A node of a tree whose children are a <see cref="TrackingCollection{T}"/>, as an entity's are.</summary>
internal sealed class TrackedTreeNode
{
    public TrackingCollection<TrackedTreeNode> Children { get; } = [];
}
