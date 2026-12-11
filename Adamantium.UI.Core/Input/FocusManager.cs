using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Input;

/// <summary>The focus events and attached properties, and the focus of an element's UI context moved through that
/// element: each context keeps its own focus (<see cref="IUIContext.Focus"/>), and what has no element to say whose it is
/// goes there.</summary>
public static class FocusManager
{
   public static readonly RoutedEvent GotFocusEvent = EventManager.RegisterRoutedEvent("GotFocus",
      RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(FocusManager));

   /// <summary>Raised on the focused element when <see cref="KeyboardFocus.Reveal"/> shows where the focus is; bubbles up the chain
   /// that holds it.</summary>
   public static readonly RoutedEvent FocusRevealedEvent = EventManager.RegisterRoutedEvent("FocusRevealed",
      RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(FocusManager));

   public static readonly RoutedEvent LostFocusEvent = EventManager.RegisterRoutedEvent("LostFocus",
      RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(FocusManager));

   /// <summary>Marks an element - a menu, a ribbon, a popup - that keeps a focus of its own: a command from inside it
   /// that nothing inside takes goes to the element with the focus around it, the field being edited.</summary>
   public static readonly AdamantiumProperty IsFocusScopeProperty = AdamantiumProperty.RegisterAttached("IsFocusScope",
      typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false));

   /// <summary>Marks a focus scope whose commands give the focus back, as a ribbon's do: once a button, a drop-down or
   /// a gallery inside it has run its command, the focus goes back to the element that has it in the scope
   /// around - the field being edited.</summary>
   public static readonly AdamantiumProperty ReturnsFocusProperty = AdamantiumProperty.RegisterAttached("ReturnsFocus",
      typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false));

   static FocusManager()
   {
      PointerEvents.PreviewPointerPressedEvent.RegisterClassHandler<IInputComponent>(new PointerPressedEventHandler(OnPreviewPointerPressed));
   }

   private static void OnPreviewPointerPressed(object sender, PointerPressedEventArgs e)
   {
      if (e.OriginalSource == e.Source)
      {
         var element = e.OriginalSource as IInputComponent;
         if (element is IFocusableInParts parts && !parts.TakesFocusAt(e))
         {
            element = element.GetSelfAndVisualAncestors().OfType<IInputComponent>().Skip(1).FirstOrDefault(CanFocus);
         }
         else if (element != null && !CanFocus(element))
         {
            // Walk up to the first FOCUSABLE self-or-ancestor, skipping non-focusable input parts like a TextBox's inner
            // TextPresenter.
            element = element.GetSelfAndVisualAncestors().OfType<IInputComponent>().FirstOrDefault(CanFocus);
         }

         // A CLICK, so the move is announced by Focus itself - including that this one must not light a focus ring.
         if (element != null) Focus(element, NavigationMethod.Mouse);
      }
   }

   // The focus of the context the element is of; none for an element that never joined one.
   private static KeyboardFocus FocusOf(IUIComponent element) => element?.UIContext?.Focus;

   public static Boolean CanFocus(IInputComponent inputComponent)
   {
      return inputComponent != null && inputComponent.IsEnabled && inputComponent.Visibility == Visibility.Visible &&
             inputComponent.Focusable;
   }

   /// <summary>Moves the focus of <paramref name="component"/>'s context to it - see <see cref="KeyboardFocus.Focus"/>.
   /// </summary>
   public static bool Focus(IInputComponent component, NavigationMethod navigationMethod = NavigationMethod.Unspecified,
      InputModifiers modifiers = InputModifiers.None) =>
      FocusOf(component)?.Focus(component, navigationMethod, modifiers) == true;

   /// <summary>Gives up the focus if it is on <paramref name="element"/> - see <see cref="KeyboardFocus.Release"/>.</summary>
   public static void Release(IInputComponent element) => FocusOf(element)?.Release(element);

   /// <summary>Moves the focus out of <paramref name="element"/>, just hidden or disabled - see
   /// <see cref="KeyboardFocus.LeaveUnusable"/>.</summary>
   public static void LeaveUnusable(IUIComponent element) => FocusOf(element)?.LeaveUnusable(element);

   /// <summary>Puts the focus back on <paramref name="component"/> - see <see cref="KeyboardFocus.Return"/>.</summary>
   public static bool Return(IInputComponent component, bool ringVisible) =>
      FocusOf(component)?.Return(component, ringVisible) == true;

   /// <summary>The modifiers held as the focus came, as <paramref name="gotFocus"/> - a <see cref="GotFocusEvent"/> -
   /// carries them, and as the keyboard of the element it reached holds them: focus given by a control in answer to a key
   /// it handled is read off the keyboard.</summary>
   public static InputModifiers ModifiersOf(RoutedEventArgs gotFocus) =>
      (gotFocus is KeyboardGotFocusEventArgs focus ? focus.Modifiers : InputModifiers.None)
      | ((gotFocus.Source as IUIComponent)?.UIContext?.Keyboard.Modifiers ?? InputModifiers.None);

   public static bool GetIsFocusScope(IAdamantiumComponent element) => element.GetValue<bool>(IsFocusScopeProperty);

   public static void SetIsFocusScope(IAdamantiumComponent element, bool value) =>
      element.SetValue(IsFocusScopeProperty, value);

   public static bool GetReturnsFocus(IAdamantiumComponent element) => element.GetValue<bool>(ReturnsFocusProperty);

   public static void SetReturnsFocus(IAdamantiumComponent element, bool value) =>
      element.SetValue(ReturnsFocusProperty, value);

   // Where the focus goes back to once a command from source has run - see KeyboardFocus.FocusToReturnTo.
   internal static IInputComponent FocusToReturnTo(IUIComponent source) => FocusOf(source)?.FocusToReturnTo(source);

   // Whether a command from source gives the focus back at all: its scope does, or one around it - a ribbon's drop-down
   // is a scope of its own inside the ribbon's.
   internal static bool ReturnsFocusFrom(IUIComponent source)
   {
      for (var scope = GetFocusScope(source); scope != null; scope = ParentOf(scope) is { } around ? GetFocusScope(around) : null)
      {
         if (GetReturnsFocus(scope))
         {
            return true;
         }
      }

      return false;
   }

   // Back to field after a command - unless the command moved the focus from where it was before.
   internal static void ReturnFocus(IInputComponent field, IInputComponent before) =>
      FocusOf(field)?.ReturnFocus(field, before);

   /// <summary>The focus scope <paramref name="element"/> is in: the nearest element marked
   /// <see cref="IsFocusScopeProperty"/> at or above it, else the top of its tree - its window. A popup's content is in
   /// the popup, though it is shown on the window's overlay.</summary>
   public static IUIComponent GetFocusScope(IUIComponent element)
   {
      IUIComponent top = null;
      for (var node = element; node != null; node = ParentOf(node))
      {
         if (GetIsFocusScope(node))
         {
            return node;
         }

         top = node;
      }

      return top;
   }

   /// <summary>What had the focus last inside <paramref name="scope"/> - see <see cref="KeyboardFocus.GetFocusedElement"/>.
   /// </summary>
   public static IInputComponent GetFocusedElement(IUIComponent scope) => FocusOf(scope)?.GetFocusedElement(scope);

   /// <summary>The element above <paramref name="element"/>: its visual parent, or for a popup's content, which has
   /// none, the popup that shows it.</summary>
   public static IUIComponent ParentOf(IUIComponent element) =>
      element.VisualParent ?? (element as IFundamentalUIComponent)?.LogicalParent as IUIComponent;

   /// <summary>The window <paramref name="node"/> is in - through the popup that shows it, for a popup's or a dialog's
   /// content, whose visual tree ends at its overlay root. The element itself when it is in no window.</summary>
   public static IUIComponent WindowOf(IUIComponent node)
   {
      while (node != null && ParentOf(node) is { } parent) node = parent;
      return node;
   }

   /// <summary>Puts the focus back where it was in <paramref name="root"/> - see
   /// <see cref="KeyboardFocus.TryRestoreFocus"/>.</summary>
   public static bool TryRestoreFocus(IInputComponent root) => FocusOf(root)?.TryRestoreFocus(root) == true;

   /// <summary>The window is active - see <see cref="KeyboardFocus.EnterWindow"/>.</summary>
   public static void EnterWindow(IInputComponent root) => FocusOf(root)?.EnterWindow(root);

   /// <summary>The window is no longer active - see <see cref="KeyboardFocus.LeaveWindow"/>.</summary>
   public static void LeaveWindow(IUIComponent root) => FocusOf(root)?.LeaveWindow(root);

   public static void SetFocusedElement(IInputComponent component, IInputComponent scope,
      NavigationMethod navigationMethod = NavigationMethod.Unspecified,
      InputModifiers modifiers = InputModifiers.None)
   {
      ArgumentNullException.ThrowIfNull(scope);
      FocusOf(scope)?.SetFocusedElement(component, scope, navigationMethod, modifiers);
   }
}
