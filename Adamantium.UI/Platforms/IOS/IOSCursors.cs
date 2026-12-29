using System;
using System.Collections.Generic;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The cursors as looks of the pointer of a mouse or a trackpad. UIKit is not told of one: it asks the view
/// under the pointer. Main thread.</summary>
internal sealed class IOSCursors : INativeCursors
{
    // One of each window's view.
    private readonly List<IntPtr> _interactions = [];
    private CursorType _shown = CursorType.Arrow;

    public void Apply(Cursor cursor)
    {
        if (cursor == null || cursor.Type == _shown)
        {
            return;
        }

        _shown = cursor.Type;
        foreach (var interaction in _interactions)
        {
            UIPointerInteraction.Invalidate(interaction);
        }
    }

    /// <summary>Has UIKit ask <paramref name="view"/>, which answers with <see cref="CreateStyle"/>, how the pointer
    /// looks over it; gives what to call <see cref="Forget"/> with once the view goes.</summary>
    internal IntPtr Follow(IntPtr view)
    {
        var interaction = UIPointerInteraction.Create(view);
        UIView.AddInteraction(view, interaction);
        _interactions.Add(interaction);
        return interaction;
    }

    internal void Forget(IntPtr interaction)
    {
        _interactions.Remove(interaction);
        NSObject.Release(interaction);
    }

    /// <summary>How the pointer looks now (<see cref="UIPointerStyle"/>), autoreleased.</summary>
    internal IntPtr CreateStyle() => IOSPointerStyles.Create(_shown);
}
