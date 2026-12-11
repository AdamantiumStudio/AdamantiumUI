using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Input;

public static class Keyboard
{
   /// <summary>The platform that answers live key-state queries, registered once at startup. Null before it is - key
   /// state then comes from what our own events have tracked (see <see cref="KeyboardDevice.IsKeyDown"/>).</summary>
   public static INativeKeyboard Platform { get; set; }

   /// <summary>Whether a keyboard layout the user switches between types a right-to-left script, as Hebrew or Arabic;
   /// false with no platform to ask.</summary>
   public static bool HasRightToLeftLayout => Platform?.HasRightToLeftLayout == true;

   public static readonly RoutedEvent KeyDownEvent = EventManager.RegisterRoutedEvent("KeyDown",
      RoutingStrategy.Bubble, typeof(KeyEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent KeyUpEvent = EventManager.RegisterRoutedEvent("KeyUp",
      RoutingStrategy.Bubble, typeof(KeyEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent GotKeyboardFocusEvent = EventManager.RegisterRoutedEvent("GotKeyboardFocus",
      RoutingStrategy.Bubble, typeof(KeyboardGotFocusEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent LostKeyboardFocusEvent = EventManager.RegisterRoutedEvent("LostKeyboardFocus",
      RoutingStrategy.Bubble, typeof(KeyboardFocusChangedEventHandler), typeof(Keyboard));

   /// <summary>Raised (direct) on each element that joined the focused element's ancestor chain; the Lost counterpart on
   /// each that left it.</summary>
   public static readonly RoutedEvent GotKeyboardFocusWithinEvent = EventManager.RegisterRoutedEvent(
      "GotKeyboardFocusWithin", RoutingStrategy.Direct, typeof(RoutedEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent LostKeyboardFocusWithinEvent = EventManager.RegisterRoutedEvent(
      "LostKeyboardFocusWithin", RoutingStrategy.Direct, typeof(RoutedEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent PreviewKeyDownEvent = EventManager.RegisterRoutedEvent("PreviewKeyDown",
      RoutingStrategy.Tunnel, typeof(KeyEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent PreviewKeyUpEvent = EventManager.RegisterRoutedEvent("PreviewKeyUp",
      RoutingStrategy.Tunnel, typeof(KeyEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent PreviewLostKeyboardFocusEvent = EventManager.RegisterRoutedEvent("PreviewLostKeyboardFocus",
      RoutingStrategy.Tunnel, typeof(KeyboardFocusChangedEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent PreviewGotKeyboardFocusEvent = EventManager.RegisterRoutedEvent("PreviewGotKeyboardFocus",
      RoutingStrategy.Tunnel, typeof(KeyboardGotFocusEventHandler), typeof(Keyboard));

   // Typed-character input (from the OS WM_CHAR pipeline, raised by KeyboardDevice on the focused element). Lives in Core
   // alongside the key events so the Core input device can raise it; InputUIComponent (Controls) exposes the CLR-event
   // wrappers. Tunnel preview first, then bubble.
   public static readonly RoutedEvent TextInputEvent = EventManager.RegisterRoutedEvent("TextInput",
      RoutingStrategy.Bubble, typeof(TextInputEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent PreviewTextInputEvent = EventManager.RegisterRoutedEvent("PreviewTextInput",
      RoutingStrategy.Tunnel, typeof(TextInputEventHandler), typeof(Keyboard));

   /// <summary>An input method began composing text on the focused element. What it composes arrives with
   /// <see cref="TextCompositionChangedEvent"/>; the text it commits arrives as <see cref="TextInputEvent"/>.</summary>
   public static readonly RoutedEvent TextCompositionStartedEvent = EventManager.RegisterRoutedEvent("TextCompositionStarted",
      RoutingStrategy.Bubble, typeof(TextCompositionEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent TextCompositionChangedEvent = EventManager.RegisterRoutedEvent("TextCompositionChanged",
      RoutingStrategy.Bubble, typeof(TextCompositionEventHandler), typeof(Keyboard));

   public static readonly RoutedEvent TextCompositionEndedEvent = EventManager.RegisterRoutedEvent("TextCompositionEnded",
      RoutingStrategy.Bubble, typeof(TextCompositionEventHandler), typeof(Keyboard));

   /// <summary>Whether the key is toggled on the system's keyboard - Caps Lock, Num Lock.</summary>
   public static bool IsKeyToggled(Key key) => Platform?.IsKeyToggled(key) ?? false;
}
