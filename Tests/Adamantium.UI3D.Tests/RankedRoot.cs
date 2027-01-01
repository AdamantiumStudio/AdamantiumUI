namespace Adamantium.UI3D.Tests;

/// <summary>A root that stacks, of a rank and at a distance from the camera.</summary>
internal sealed class RankedRoot : UIRoot3D
{
    public RankedRoot(double rank, double distance)
    {
        StackRank = rank;
        CameraDistance = distance;
        CanStack = true;
    }

    public override double StackRank { get; }
}
