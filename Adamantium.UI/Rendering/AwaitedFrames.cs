using System.Collections.Generic;
using Adamantium.Graphics;

namespace Adamantium.UI.Rendering;

/// <summary>The surfaces drawn elsewhere - a hosted scene, a web page - that a frame showed, asked between frames
/// whether the card has done a newer picture. Render thread only.</summary>
internal sealed class AwaitedFrames
{
    private readonly List<SharedSurface> _surfaces = [];

    /// <summary>A newer frame has been sent to the card for one of them.</summary>
    public bool Any
    {
        get
        {
            foreach (var surface in _surfaces)
            {
                if (surface.AwaitsFrame)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The card has done a newer frame of one of them.</summary>
    public bool AnyDone
    {
        get
        {
            foreach (var surface in _surfaces)
            {
                if (surface.HasFrameDone)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public void Add(SharedSurface surface)
    {
        if (surface != null)
        {
            _surfaces.Add(surface);
        }
    }

    public void Clear() => _surfaces.Clear();

    /// <summary>Asks those awaited for their next frames, as a frame of the window does: they are prepared while the
    /// card draws the ones before.</summary>
    public void AskForNext()
    {
        foreach (var surface in _surfaces)
        {
            if (surface.AwaitsFrame)
            {
                surface.AskFrame();
            }
        }
    }
}
