using System;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Universes
{
    // The surface as a bridge for drags between the window and the scene shown on it (in this process only): a drag of
    // the window over the surface goes on in the scene's root; one leaving the scene goes on in the window from here.
    public abstract partial class UIUniverseOutput
    {
        // The scene's root drags over the surface go on in; touched on the surface's thread only.
        private IRootVisualComponent dragRoot;
        private Action<DragDropEffects> carriedOnCompleted;

        public void Connect(IRootVisualComponent root) => InputComponent.RunOnUIThread(() =>
        {
            Unhook();
            dragRoot = root;
            InputComponent.SetValue(DragDrop.AllowDropProperty, true);
            InputComponent.AddHandler(DragDropEvents.DragEnterEvent, (DragDropEventHandler)OnDragOverSurface, true);
            InputComponent.AddHandler(DragDropEvents.DragOverEvent, (DragDropEventHandler)OnDragOverSurface, true);
            InputComponent.AddHandler(DragDropEvents.DragLeaveEvent, (DragDropEventHandler)OnDragLeftSurface, true);
            InputComponent.AddHandler(DragDropEvents.DropEvent, (DragDropEventHandler)OnDroppedOnSurface, true);
        });

        public void Disconnect() => InputComponent.RunOnUIThread(Unhook);

        public void CarryOn(IDataPackage data, DragDropEffects allowedEffects, DragGhostPicture picture,
            Action<DragDropEffects> completed) => InputComponent.RunOnUIThread(() =>
        {
            InputComponent.AddHandler(DragDropEvents.DragCompletedEvent, (DragDropEventHandler)OnCarriedOnCompleted, true);
            carriedOnCompleted = completed;
            if (!InputComponent.UIContext.Drag.CarryOn(InputComponent, data, allowedEffects, picture))
            {
                Complete(DragDropEffects.None);
            }
        });

        private void Unhook()
        {
            if (dragRoot == null) return;

            InputComponent.RemoveHandler(DragDropEvents.DragEnterEvent, (DragDropEventHandler)OnDragOverSurface);
            InputComponent.RemoveHandler(DragDropEvents.DragOverEvent, (DragDropEventHandler)OnDragOverSurface);
            InputComponent.RemoveHandler(DragDropEvents.DragLeaveEvent, (DragDropEventHandler)OnDragLeftSurface);
            InputComponent.RemoveHandler(DragDropEvents.DropEvent, (DragDropEventHandler)OnDroppedOnSurface);
            InputComponent.ClearValue(DragDrop.AllowDropProperty);
            dragRoot = null;
        }

        // The scene answers with the effect it last settled on, as an application under an OS drag does.
        private void OnDragOverSurface(object sender, DragDropEventArgs e)
        {
            e.Effects = dragRoot.UIContext.Drag.DragOver(dragRoot, e.Data, InScene(e), e.Effects);
            e.Handled = true;
        }

        private void OnDragLeftSurface(object sender, DragDropEventArgs e) => dragRoot.UIContext.Drag.DragLeave(dragRoot);

        private void OnDroppedOnSurface(object sender, DragDropEventArgs e)
        {
            e.Effects = dragRoot.UIContext.Drag.Drop(dragRoot, e.Data, InScene(e), e.Effects);
            e.Handled = true;
        }

        private void OnCarriedOnCompleted(object sender, DragDropEventArgs e) => Complete(e.Effects);

        private void Complete(DragDropEffects effects)
        {
            InputComponent.RemoveHandler(DragDropEvents.DragCompletedEvent, (DragDropEventHandler)OnCarriedOnCompleted);
            var completed = carriedOnCompleted;
            carriedOnCompleted = null;
            completed(effects);
        }

        // The drag's point on the surface, in its device pixels - the points of the scene's root.
        private PixelPoint InScene(DragDropEventArgs e) =>
            new((int)(e.Position.X * PixelsPerPoint), (int)(e.Position.Y * PixelsPerPoint));
    }
}
