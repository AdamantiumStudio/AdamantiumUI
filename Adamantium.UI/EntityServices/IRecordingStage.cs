using Adamantium.UI.Rendering;

namespace Adamantium.UI.EntityServices;

/// <summary>An overlay stage that records its frame where the tree is laid out, on the loop thread, and only applies it
/// on the thread that draws.</summary>
internal interface IRecordingStage
{
    void Record();

    /// <summary>A frame it recorded waits to be drawn.</summary>
    bool HasRecordedFrame { get; }

    /// <summary>The frames drawn elsewhere that it showed when last drawn; null before it drew.</summary>
    AwaitedFrames AwaitedFrames { get; }

    /// <summary>Its last frame drew something that changes with time alone, so it wants the next one.</summary>
    bool Moves { get; }
}
