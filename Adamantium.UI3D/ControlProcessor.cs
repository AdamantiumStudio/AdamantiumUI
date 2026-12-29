using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Fonts;
using Adamantium.Multiverse;
using Adamantium.UI3D;

// A game that uses the scene's controls has them drawn: its universe attaches this processor to its rendering.
[assembly: SceneRenderingProcessor(typeof(ControlProcessor))]

namespace Adamantium.UI3D;

/// <summary>Shows the scene's <see cref="UIRoot3D"/> trees over their entities, after the scene and before the editor's
/// tools drawn on top: each root - a component of its entity - stood against its entity's point by its alignment - over it
/// by the middle of its bottom edge unless it says otherwise - and drawn at its entity's depth, so what the scene drew in
/// front of it hides it.</summary>
public sealed partial class ControlProcessor : RenderingProcessor
{
    // What asks the universe for frames.
    private IUniverseWatcher _frames;

    /// <summary>After the scene (0) and the editor's tools in it (100): the scene's controls cover icons and handles.
    /// Only what the tools draw on top (the orientation cube) goes over them.</summary>
    public override int Order => 200;

    protected override void CreateDeviceResources()
    {
        DisposeRootResources();
        TakeUniverseUI();
        EntityWorld?.Satellites.TryGet(out _frames);
        CreateRootResources();
        base.CreateDeviceResources();
    }

    protected override void ReleaseDeviceResources()
    {
        DisposeRootResources();
        base.ReleaseDeviceResources();
    }

    protected override void OnDetached()
    {
        DisposeRootResources();
        ForgetRoots();
        base.OnDetached();
    }

    public override void Draw(AppTime appTime)
    {
        ActiveCamera = Window.Camera;
        if (ActiveCamera == null || Scene == null)
        {
            return;
        }

        FontAtlasStore.PumpReadyGlyphs();
        RenderRoots();
        AskForTheLettersStillMade();
    }

    // Letters still being made were left out of this frame's text: a universe drawing on demand draws this output again
    // as they land, as the application's loop does for its windows - else they show only when something else asks.
    private void AskForTheLettersStillMade()
    {
        if (_drawsRoots && FontAtlasStore.HasPendingGlyphs)
        {
            _frames?.Invalidate(Window);
        }
    }

    // The scene draws its own output; this one adds to it.
    public override void EndDraw()
    {
    }

    // Whether the entity and every entity above it is visible, as the scene draws only those.
    private static bool IsShown(Entity entity)
    {
        for (var at = entity; at != null; at = at.Owner)
        {
            if (!at.Visible)
            {
                return false;
            }
        }

        return true;
    }
}
