using Adamantium.Mathematics;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Rendering;

namespace Adamantium.UI.Core;

public interface IRootVisualComponent : IUIComponent
{
   /// <summary>This surface is drawn ONCE - a bitmap bake, a designer preview, an off-screen test - so nothing inside it
   /// may leave work for "the next frame": there is none. A window says false, and its content is free to arrive over the
   /// frames that follow (see ContentPresenter.DeferContent).</summary>
   bool RendersOnce => false;

   /// <summary>A desktop point (physical pixels) in this surface's own LOGICAL coordinates. The one place the two
   /// units meet, and it needs this surface's scale to do it - see <see cref="PixelPoint"/>.</summary>
   Vector2<double> PointToClient(PixelPoint point);

   /// <summary>A point of this surface's own LOGICAL coordinates as a desktop point (physical pixels).</summary>
   PixelPoint PointToScreen(Vector2<double> point);

   void AttachContextAndInitialize(IUIContext context);

   /// <summary>The window of the operating system this root is shown in: a window is its own; an overlay window is shown
   /// in the window that holds it. What needs the real window - its scale, its input method - asks here.</summary>
   IWindow Window => this as IWindow;

   /// <summary>Shows <paramref name="cursor"/>, asked for by <paramref name="askedBy"/>, over this root: a window has the
   /// platform show it; a root drawn elsewhere - the scene's overlay - hands it to what shows it.</summary>
   void ShowCursor(Cursor cursor, IUIComponent askedBy) => Cursor.Platform?.Apply(cursor);

   /// <summary>Puts the input method's windows at <paramref name="bounds"/>, a caret in <paramref name="askedBy"/>'s own
   /// coordinates: a window gives it to the platform; the scene's overlay hands it to what shows the scene.</summary>
   void ShowInputMethodCaret(Rect bounds, IUIComponent askedBy)
   {
      if (Window is not { } window)
      {
         return;
      }

      window.InputMethodCaret = new Rect(askedBy.TranslatePoint(new Vector2<double>(bounds.X, bounds.Y), window),
         askedBy.TranslatePoint(new Vector2<double>(bounds.Right, bounds.Bottom), window));
   }

   /// <summary>Turns the input method off while text that must not pass through it is typed here - a password - and back
   /// on after: a window turns off its own; the scene's overlay asks what shows the scene.</summary>
   void EnableInputMethod(bool enabled) => Window?.SetInputMethodEnabled(enabled);

   /// <summary>A drag started here stays here: the scene's overlay, whose plates are not on the desktop, finds the targets
   /// of its drags in itself. A window's drag goes to whichever of the application's windows the desktop shows under the
   /// pointer.</summary>
   bool KeepsDrags => false;

   /// <summary>The bridge to the window this root is shown in, which a drag leaving it goes on through; a window has none.
   /// </summary>
   bool TryGetDragBridge(out IDragBridge bridge)
   {
      bridge = null;
      return false;
   }

   /// <summary>What shows the dragged element under the pointer of a drag started here: a window's is the platform's
   /// ghost window on the desktop; the scene's overlay shows it on a plate of its own.</summary>
   IDragGhost DragGhost => UIContext?.Resolve<IDragGhost>();

   /// <summary>What takes pictures of this root's elements - a drag's ghost: a window's is the application's, drawn by
   /// its loop; the scene's overlay has its own, drawn in the scene's frames.</summary>
   IVisualRenderer Snapshots => UIContext?.Resolve<IVisualRenderer>();

   /// <summary>Device pixels to a point of this root: a window's scale; the scene's overlay's, its camera's.</summary>
   double RenderScale => Window?.Renderer?.RenderScale ?? 1;

   /// <summary>Where this root sits in what holds it: a window on the DESKTOP, in physical pixels; an overlay window in
   /// the window it is shown in. <see cref="Left"/>/<see cref="Top"/> are the same place as bindable numbers - a
   /// position is authored and serialized as two numbers - so anything that COMPUTES a position works with this, and
   /// only the property boundary is loose. A point on the desktop goes through <see cref="PointToClient"/>.</summary>
   PixelPoint Position { get; set; }

   /// <summary>The position as the OS last reported it, readable from any thread without the lag of
   /// <see cref="Position"/>; used for drawing, e.g. Mica.</summary>
   PixelPoint LivePosition => Position;

   double Left { get; set; }

   double Top { get; set; }
        
   string Title { get; set; }
   
   Double ClientWidth { get; set; }

   Double ClientHeight { get; set; }

   /// <summary>The laid-out children of the open popups shown over this root's content, back to front: drawn over it and
   /// found under the pointer before it. A window's are those of its popup layer; the scene's overlay gives those of its
   /// plates. Empty by default.</summary>
   IReadOnlyList<IUIComponent> PopupRoots => [];
}