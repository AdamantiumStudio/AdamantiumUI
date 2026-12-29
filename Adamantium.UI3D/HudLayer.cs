using Serilog;

namespace Adamantium.UI3D;

/// <summary>One of the HUDs an output shows over another: made as its type is named, let go of once it is named no
/// more. </summary>
internal sealed class HudLayer
{
    // The type that could not be made: not tried again until another is named.
    private Type _failed;

    /// <summary>The HUD shown; null while none is.</summary>
    public Hud Shown { get; private set; }

    /// <summary>Whether <see cref="Shown"/> is not yet, or no longer, of <paramref name="hud"/>.</summary>
    public bool Differs(Type hud) => Shown?.GetType() != hud && (hud == null || hud != _failed);

    /// <summary>Shows a HUD of <paramref name="hud"/> in <paramref name="overlay"/> in place of the one shown, under
    /// those there when <paramref name="isUnder"/>; null for none.</summary>
    public void Show(Type hud, SceneOverlay overlay, bool isUnder)
    {
        if (Shown != null)
        {
            overlay.Children.Remove(Shown);
            Release();
        }

        _failed = null;
        if (hud == null)
        {
            return;
        }

        try
        {
            Shown = (Hud)Activator.CreateInstance(hud);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "The HUD {Hud} could not be made", hud.FullName);
            _failed = hud;
            return;
        }

        // Under the overlay its view model is taken, as a view's is once it joins a tree.
        overlay.Children.Insert(isUnder ? 0 : overlay.Children.Count, Shown);
    }

    /// <summary>Lets go of the HUD shown and its view model with it: made for its showing alone, as an overlay's is.
    /// </summary>
    public void Release()
    {
        (Shown?.DataContext as IDisposable)?.Dispose();
        Shown = null;
        _failed = null;
    }
}
