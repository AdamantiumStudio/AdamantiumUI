using Adamantium.Core.Collections;

namespace Adamantium.UITests;

/// <summary>A node whose children are its crew.</summary>
internal sealed class Ship(params Sailor[] crew)
{
    public TrackingCollection<Sailor> Crew { get; } = [.. crew];
}
