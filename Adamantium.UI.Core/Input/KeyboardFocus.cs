using System.Runtime.CompilerServices;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Input;

/// <summary>Where a UI context's keys go (<see cref="IUIContext.Focus"/>): its focused element, its focus scopes, and
/// where the focus was in each of its windows. Two contexts - the application's windows and a universe's scene - each
/// have one, and neither moves the other's. The focus events and attached properties are <see cref="FocusManager"/>'s.
/// </summary>
public sealed class KeyboardFocus
{
   // The keyboard of the same context: the focus decides where its keys go.
   private readonly KeyboardDevice _keyboard;

   // What had the focus last in each focus scope, and in each window outside every scope; weak both ways.
   private readonly ConditionalWeakTable<IUIComponent, WeakReference<IInputComponent>> _focusedInScope = new();

   // Weakly keyed: a scope dropped without leaving the tree is not held by having once held the focus.
   private readonly ConditionalWeakTable<IInputComponent, IInputComponent> _focusScopes = new();

   // The last focused element per window, restored when that window is activated; weak so closed windows can go.
   private readonly ConditionalWeakTable<IUIComponent, IInputComponent> _focusByRoot = new();

   internal KeyboardFocus(KeyboardDevice keyboard)
   {
      _keyboard = keyboard;
   }

   public IInputComponent Focused { get; private set; }

   public IInputComponent Scope { get; private set; }

   /// <summary>True while the focus was last moved BY THE KEYBOARD. What a focus visual keys off: a ring that also
   /// appeared on every click is noise, since a click already says where you are.</summary>
   public bool IsFocusVisible { get; private set; }

   /// <summary>True while <see cref="Return"/> is putting the focus back: nothing is scrolled to bring it into view.</summary>
   public bool IsReturning { get; private set; }

   /// <summary>True while <see cref="LeaveWindow"/> lets the focus go: the element will get it back when the window is
   /// activated again, so what it holds for the keyboard - a selection, say - stays.</summary>
   public bool IsLeavingWindow { get; private set; }

   /// <summary>Raised once the focus has moved - the elements told, the keyboard's keys going to the new one - wherever
   /// it went in the context: an element of any of its windows, one on a popup or in a dialog, or none. For what follows
   /// the focus everywhere, as an on-screen keyboard; an element's own focus events reach only the tree it is in. While a
   /// window is left, <see cref="IsLeavingWindow"/> says the focus comes back when it is active again. Whoever listens
   /// stops when it goes.</summary>
   public event EventHandler<FocusMovedEventArgs> Moved;

   public void Reset()
   {
      Trace(Focused, null);
      Focused = null;
   }

   /// <summary>Gives up the focus if it is on <paramref name="element"/>, announcing the move so the ring goes out with
   /// it. What a control calls when it LEAVES the visual tree: the focus cannot stay on something that is no longer on
   /// screen - the keyboard would go on walking a tree nobody can see.</summary>
   public void Release(IInputComponent element)
   {
      if (element == null)
         return;

      // Clear the keyboard's element too: it would keep a removed element alive.
      if (ReferenceEquals(_keyboard.FocusedComponent, element))
      {
         _keyboard.SetFocusedElement(null);
      }

      // ...and the scope map, which is written on every focus move. Its key is weak but what a scope remembers is not,
      // so a departed element would sit there as a live scope's remembered element.
      DropFromScopes(element);
      if (!ReferenceEquals(Focused, element))
         return;

      var previous = Focused;
      Focused = null;
      AnnounceFocusMove(previous, null, NavigationMethod.Unspecified, InputModifiers.None);
      TellFocusMoved(previous, null, NavigationMethod.Unspecified, InputModifiers.None);
   }

   /// <summary>Moves the focus out of <paramref name="element"/>, which has just been hidden or disabled, onto the nearest
   /// ancestor that can hold it - so keys go on reaching something usable. With no ancestor to take it the focus is let
   /// go of.</summary>
   public void LeaveUnusable(IUIComponent element)
   {
      if (Focused == null || !IsWithin(Focused, element))
      {
         return;
      }

      for (var node = element.VisualParent; node != null; node = node.VisualParent)
      {
         if (node is IInputComponent candidate && FocusManager.CanFocus(candidate))
         {
            Return(candidate, IsFocusVisible);
            return;
         }
      }

      // Let go of, not moved by a click: the keyboard is as much in use as it was, for what takes the focus next.
      var ringVisible = IsFocusVisible;
      Release(Focused);
      IsFocusVisible = ringVisible;
   }

   public bool Focus(IInputComponent component, NavigationMethod navigationMethod = NavigationMethod.Unspecified,
      InputModifiers modifiers = InputModifiers.None)
   {
      if (component != null)
      {
         // Focusable=false is honored on every path, not just mouse clicks.
         if (!FocusManager.CanFocus(component)) return false;

         if (ReferenceEquals(Focused, component)) return true;

         var scope = GetFocusScopeAncestors(component).FirstOrDefault();
         var previous = Focused;
         Trace(previous, component);
         Focused = component;
         Remember(component);   // per WINDOW, so switching away and back comes back HERE - see _focusByRoot

         // Announced here, not only on the mouse path: focus set programmatically - every keyboard move, every control
         // that focuses itself - must change what is shown as well.
         AnnounceFocusMove(previous, component, navigationMethod, modifiers);

         if (scope != null)
         {
            Scope = scope;
            SetFocusedElement(component, scope, navigationMethod, modifiers);
            TellFocusMoved(previous, component, navigationMethod, modifiers);
            return true;
         }

         TellFocusMoved(previous, component, navigationMethod, modifiers);
      }
      else if (Focused != null)
      {
         // If control is null, set focus to the topmost focus scope.
         foreach (var scope in GetFocusScopeAncestors(Focused).Reverse().ToList())
         {
            if (_focusScopes.TryGetValue(scope, out var remembered))
            {
               Focus(remembered, navigationMethod, modifiers);
            }
         }
      }
      return false;
   }

   /// <summary>Shows where the focus is without moving it, and marks the keyboard as in use until the focus next moves,
   /// for whoever asks <see cref="IsFocusVisible"/> before moving it - a menu opening. False when there is nothing to
   /// show.</summary>
   public bool Reveal()
   {
      if (IsFocusVisible)
      {
         return false;
      }

      IsFocusVisible = true;
      if (Focused == null)
      {
         return false;
      }

      Focused.RaiseEvent(new RoutedEventArgs(FocusManager.FocusRevealedEvent));
      return true;
   }

   /// <summary>Puts the focus back on <paramref name="component"/> - a row a list shows again - with the ring only if it
   /// had one. A return is not a move: nothing is scrolled to it.</summary>
   public bool Return(IInputComponent component, bool ringVisible)
   {
      IsReturning = true;
      try
      {
         return Focus(component, ringVisible ? NavigationMethod.Directional : NavigationMethod.Unspecified);
      }
      finally
      {
         IsReturning = false;
      }
   }

   /// <summary>What had the focus last inside <paramref name="scope"/> (a focus scope or a window), while it is still
   /// there, shown, and can have it.</summary>
   public IInputComponent GetFocusedElement(IUIComponent scope)
   {
      if (scope == null || !_focusedInScope.TryGetValue(scope, out var reference) ||
          !reference.TryGetTarget(out var focused) || !FocusManager.CanFocus(focused) || focused is not IUIComponent element ||
          !IsShown(element) || !ReferenceEquals(FocusManager.GetFocusScope(element), scope))
      {
         return null;
      }

      return focused;
   }

   /// <summary>Puts the focus back where it was in <paramref name="root"/> - what a window does when it is activated.
   /// False when this window has no place to go back to, which is how the caller knows to enter it at its first stop.
   /// </summary>
   public bool TryRestoreFocus(IInputComponent root)
   {
      if (root == null || !_focusByRoot.TryGetValue(root, out var remembered) || !FocusManager.CanFocus(remembered)
          || !IsShown(remembered))
      {
         return false;
      }

      // It has to still be IN this window: the remembered element may have been removed with a closed tab, or moved to
      // another window entirely by a tear-off.
      if (!ReferenceEquals(FocusManager.WindowOf(remembered), root))
         return false;

      return Focus(remembered);
   }

   /// <summary>The window is active: the focus goes back where it was in it, and a window seen for the first time starts
   /// at its first stop. Unspecified, not Tab: activation is not a keyboard move, so no ring lights up.</summary>
   public void EnterWindow(IInputComponent root)
   {
      if (!TryRestoreFocus(root))
      {
         KeyboardNavigation.MoveInto(root, NavigationMethod.Unspecified);
      }
   }

   /// <summary>The window is no longer active: remember where the focus was in it and let it go, so the ring goes out
   /// and the focused element does not point into a window that no longer receives keys. The keys held in it are let go.
   /// </summary>
   public void LeaveWindow(IUIComponent root)
   {
      CommandManager.LetGoHeldKeys(root);
      if (Focused == null || !ReferenceEquals(FocusManager.WindowOf(Focused), root))
         return;

      Remember(Focused);
      IsLeavingWindow = true;
      try
      {
         Release(Focused);
      }
      finally
      {
         IsLeavingWindow = false;
      }
   }

   public void SetFocusedElement(IInputComponent component, IInputComponent scope,
      NavigationMethod navigationMethod = NavigationMethod.Unspecified,
      InputModifiers modifiers = InputModifiers.None)
   {
      ArgumentNullException.ThrowIfNull(scope);
      _focusScopes.AddOrUpdate(scope, component);

      if (Scope == scope)
      {
         _keyboard.SetFocusedElement(component, navigationMethod, modifiers);
      }
   }

   // Back to field after a command - unless the command moved the focus from where it was before (a search box, a
   // dialog); gone with a source taken out of the tree counts as not moved.
   internal void ReturnFocus(IInputComponent field, IInputComponent before)
   {
      var focused = Focused;
      if (field != null && !ReferenceEquals(field, focused) && (focused == null || ReferenceEquals(focused, before)))
      {
         field.Focus();
      }
   }

   // Where the focus goes back to once a command from source has run: the element that has it in the first scope
   // around that does not give it back itself (a quick-access bar sits inside a ribbon); null when source's scope keeps it.
   internal IInputComponent FocusToReturnTo(IUIComponent source)
   {
      var scope = FocusManager.GetFocusScope(source);
      if (scope == null || !FocusManager.GetReturnsFocus(scope))
      {
         return null;
      }

      while (FocusManager.GetReturnsFocus(scope))
      {
         if (FocusManager.ParentOf(scope) is not { } around)
         {
            return null;
         }

         scope = FocusManager.GetFocusScope(around);
      }

      return GetFocusedElement(scope);
   }

   // The entry being edited: around the focus, or while its context menu has the focus, the one the menu is of.
   internal ITextEntry FindEditedEntry()
   {
      var focused = Focused as IUIComponent;
      if (CommandManager.EntryAround(focused) is { } entry)
      {
         return entry;
      }

      for (var node = focused; node != null; node = FocusManager.ParentOf(node))
      {
         if (node is IContextMenu && FocusManager.ParentOf(node) is { } owner)
         {
            return CommandManager.EntryAround(GetFocusedElement(FocusManager.GetFocusScope(owner)) as IUIComponent);
         }
      }

      return null;
   }

   private static IEnumerable<IInputComponent> GetFocusScopeAncestors(IInputComponent scope)
   {
      var inputList = scope.GetSelfAndVisualAncestors().OfType<IInputComponent>();
      foreach (var inputElement in inputList)
      {
         if (FocusManager.CanFocus(inputElement))
         {
            yield return inputElement;
         }
      }
   }

   private void Remember(IInputComponent element)
   {
      if (FocusManager.WindowOf(element) is not { } root) return;
      _focusByRoot.Remove(root);
      _focusByRoot.Add(root, element);
   }

   private void DropFromScopes(IInputComponent element)
   {
      List<IInputComponent> stale = null;
      foreach (var pair in (IEnumerable<KeyValuePair<IInputComponent, IInputComponent>>)_focusScopes)
      {
         if (ReferenceEquals(pair.Key, element) || ReferenceEquals(pair.Value, element))
            (stale ??= new List<IInputComponent>()).Add(pair.Key);
      }

      if (stale == null) return;
      foreach (var scope in stale) _focusScopes.Remove(scope);
   }

   // One place that tells everyone the focus moved: the two elements themselves, and every element that gained or lost
   // "the focus is somewhere inside me" - a composite control has to know the focus is in its editor.
   private void AnnounceFocusMove(IInputComponent previous, IInputComponent current, NavigationMethod method,
      InputModifiers modifiers)
   {
      IsFocusVisible = method is NavigationMethod.Tab or NavigationMethod.Directional;

      // A fresh args per raise: RaiseEvent only fills Source/OriginalSource when they are null, so one shared object
      // would carry the LOST element into the GOT event. The GOT one says how the focus came, and with which modifiers.
      previous?.RaiseEvent(new RoutedEventArgs(FocusManager.LostFocusEvent));
      current?.RaiseEvent(new KeyboardGotFocusEventArgs(previous, current, method, modifiers)
         { RoutedEvent = FocusManager.GotFocusEvent });

      AncestorState.Transition(previous, current,
         Keyboard.GotKeyboardFocusWithinEvent, Keyboard.LostKeyboardFocusWithinEvent,
         evt => new RoutedEventArgs(evt));

      if (current != null && AutomationEvents.IsListening)
      {
         AutomationEvents.Raise(current, AutomationEvent.FocusChanged);
      }

      if (current is IUIComponent element && FocusManager.GetFocusScope(element) is { } scope)
      {
         _focusedInScope.AddOrUpdate(scope, new WeakReference<IInputComponent>(current));
      }

      CommandManager.InvalidateRequerySuggested((current ?? previous) as IFundamentalUIComponent);
   }

   // Last, once a move is over. Moved on again meanwhile by an element told of it, it is not told: the move that took
   // the focus further was.
   private void TellFocusMoved(IInputComponent previous, IInputComponent current, NavigationMethod method,
      InputModifiers modifiers)
   {
      if (Moved is { } moved && ReferenceEquals(Focused, current))
         moved(this, new FocusMovedEventArgs(previous, current, method, modifiers));
   }

   private static bool IsShown(IUIComponent element)
   {
      for (var node = element.VisualParent; node != null; node = node.VisualParent)
      {
         if (node.Visibility != Visibility.Visible)
         {
            return false;
         }
      }

      return true;
   }

   private static bool IsWithin(IUIComponent element, IUIComponent container)
   {
      for (var node = element; node != null; node = node.VisualParent)
      {
         if (ReferenceEquals(node, container))
         {
            return true;
         }
      }

      return false;
   }

   // WHO TOOK THE FOCUS. ADAM_FOCUS_TRACE=<path> writes every move of it with the stack that made it - a probe for
   // focus going somewhere nobody asked for, and off unless asked for.
   private static void Trace(IInputComponent from, IInputComponent to)
   {
      if (Environment.GetEnvironmentVariable("ADAM_FOCUS_TRACE") is not { Length: > 0 } path) return;

      try
      {
         System.IO.File.AppendAllText(path,
            $"{DateTime.Now:HH:mm:ss.fff} {Name(from)} -> {Name(to)}{Environment.NewLine}" +
            Environment.StackTrace + Environment.NewLine + Environment.NewLine);
      }
      catch (System.IO.IOException)
      {
      }
   }

   private static string Name(IInputComponent component) =>
      component == null ? "nothing" : $"{component.GetType().Name}({(component as IUIComponent)?.Name})";
}
