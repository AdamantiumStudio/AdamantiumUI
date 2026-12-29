using System;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The drags out of one window and over it, as the view it is drawn into is told of them
/// (<see cref="IOSDragMethods"/>). Main thread.</summary>
internal sealed class IOSWindowDrags(IWindow window, IOSDragDrop dragDrop)
{
    internal bool AllowsMove => dragDrop.AllowsMove;

    internal IntPtr CreateItems(IntPtr session) => dragDrop.CreateItems(window, session);

    internal IntPtr CreatePreview(IntPtr view) => dragDrop.CreatePreview(view);

    internal void LetGo(IntPtr session) => dragDrop.LetGo(session);

    internal void Begin(IntPtr session) => dragDrop.Begin(session);

    internal void End(IntPtr session, UIDropOperation operation) => dragDrop.End(session, operation);

    internal UIDropOperation Over(IntPtr session, IntPtr view) => dragDrop.Over(window, session, Locate(session, view));

    internal void Leave(IntPtr session) => dragDrop.Leave(window, session);

    internal void Drop(IntPtr session, IntPtr view) =>
        _ = dragDrop.DropAsync(window, session, Locate(session, view));

    private PixelPoint Locate(IntPtr session, IntPtr view)
    {
        var location = UIDragDropSession.LocationIn(session, view);
        return window.PointToScreen(new Vector2<double>(location.X, location.Y));
    }
}
