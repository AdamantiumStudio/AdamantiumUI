using System;
using System.Runtime.CompilerServices;

namespace Adamantium.UI.Controls.Canvases;

internal interface ISceneFollower
{
    void StopFollowing(ICanvasScene scene);
}

internal static class SceneItems
{
    private static readonly ConditionalWeakTable<ICanvasScene, SceneEntry> Scenes = new();

    public static ICanvasItem Of(ICanvasScene scene, ICanvasPlaced model) =>
        Scenes.TryGetValue(scene, out var entry) && entry.Items.TryGetValue(model, out var item) ? item : null;

    public static void Keep(ICanvasScene scene, ICanvasPlaced model, ICanvasItem item) =>
        Scenes.GetOrCreateValue(scene).Items.AddOrUpdate(model, item);

    // ONE FOLLOWER PER SCENE. The items are shared, so a canvas left but not yet torn down would go on showing - and
    // then discarding - the controls of the one that replaced it.
    public static void Follow(ICanvasScene scene, ISceneFollower follower)
    {
        var entry = Scenes.GetOrCreateValue(scene);

        if (entry.Follower != null && entry.Follower.TryGetTarget(out var before) && !ReferenceEquals(before, follower))
        {
            before.StopFollowing(scene);
        }

        entry.Follower = new WeakReference<ISceneFollower>(follower);
    }

    private sealed class SceneEntry
    {
        public readonly ConditionalWeakTable<ICanvasPlaced, ICanvasItem> Items = new();
        public WeakReference<ISceneFollower> Follower;
    }
}
