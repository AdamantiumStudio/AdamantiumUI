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
        // Who hears how the drag the window carries on ends; nobody while none is.
        private Action<DragDropEffects> carriedOnCompleted = _ => { };

        // As a drop target's commands: the window's session runs them only while the surface itself is the target, so a
        // drag over the window's controls on it stays theirs. Under any value the app gives the surface, which wins.
        public void Connect(IRootVisualComponent root) => InputComponent.RunOnUIThread(() =>
        {
            Unhook();
            dragRoot = root;
            InputComponent.SetValue(DragDrop.AllowDropProperty, true, ValuePriority.TypeDefault);
            InputComponent.SetValue(DragDrop.DragOverCommandProperty, new SurfaceDragCommand(PassDragOver),
                ValuePriority.TypeDefault);
            InputComponent.SetValue(DragDrop.DragLeaveCommandProperty, new SurfaceDragCommand(PassDragLeave),
                ValuePriority.TypeDefault);
            InputComponent.SetValue(DragDrop.DropCommandProperty, new SurfaceDragCommand(PassDrop),
                ValuePriority.TypeDefault);
        });

        // The window's hit test says what is topmost under its pointer, the surface or a control drawn above it.
        public bool IsPointerOverRoot => InputComponent.IsPointerDirectlyOver;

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

        // A drag still carried on for the root ends for it with nothing done, so its scene is free to drag again.
        private void Unhook()
        {
            if (dragRoot == null) return;

            InputComponent.ClearValue(DragDrop.AllowDropProperty, ValuePriority.TypeDefault);
            InputComponent.ClearValue(DragDrop.DragOverCommandProperty, ValuePriority.TypeDefault);
            InputComponent.ClearValue(DragDrop.DragLeaveCommandProperty, ValuePriority.TypeDefault);
            InputComponent.ClearValue(DragDrop.DropCommandProperty, ValuePriority.TypeDefault);
            Complete(DragDropEffects.None);
            dragRoot = null;
        }

        // The scene answers with the effect it last settled on, as an application under an OS drag does.
        private void PassDragOver(DragDropEventArgs e) =>
            e.Effects = dragRoot.UIContext.Drag.DragOver(dragRoot, e.Data, InScene(e), e.Effects);

        private void PassDragLeave(DragDropEventArgs e) => dragRoot.UIContext.Drag.DragLeave(dragRoot);

        private void PassDrop(DragDropEventArgs e) =>
            e.Effects = dragRoot.UIContext.Drag.Drop(dragRoot, e.Data, InScene(e), e.Effects);

        private void OnCarriedOnCompleted(object sender, DragDropEventArgs e) => Complete(e.Effects);

        private void Complete(DragDropEffects effects)
        {
            InputComponent.RemoveHandler(DragDropEvents.DragCompletedEvent, (DragDropEventHandler)OnCarriedOnCompleted);
            var completed = carriedOnCompleted;
            carriedOnCompleted = _ => { };
            completed(effects);
        }

        // The drag's point on the surface, in its device pixels - the points of the scene's root.
        private PixelPoint InScene(DragDropEventArgs e) =>
            new((int)(e.Position.X * PixelsPerPoint), (int)(e.Position.Y * PixelsPerPoint));
    }
}
