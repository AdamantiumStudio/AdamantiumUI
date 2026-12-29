using Adamantium.Core.Commands;

namespace Adamantium.UI.Core.Input;

public static partial class CommandManager
{
    private static readonly AdamantiumProperty HeldKeysProperty = AdamantiumProperty.RegisterAttached(
        "HeldKeys", typeof(Dictionary<Key, HeldKey>), typeof(AdamantiumComponent), new PropertyMetadata(null));

    /// <summary>Runs the released command of every key held in <paramref name="window"/>: one let go while it is not
    /// the active window is never heard up.</summary>
    internal static void LetGoHeldKeys(IUIComponent window)
    {
        if (window?.GetValue(HeldKeysProperty) is not Dictionary<Key, HeldKey> { Count: > 0 } held)
        {
            return;
        }

        var released = held.Values.ToArray();
        held.Clear();
        foreach (var key in released)
        {
            key.Run();
        }
    }

    private static void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (sender is IRootVisualComponent root)
        {
            LetGo(FocusManager.WindowOf(root), e.Key);
        }
    }

    private static void LetGo(IUIComponent window, Key key)
    {
        if (window?.GetValue(HeldKeysProperty) is Dictionary<Key, HeldKey> held && held.Remove(key, out var released))
        {
            released.Run();
        }
    }

    private static bool HoldsKey(IUIComponent window, Key key, KeyBinding binding = null) =>
        window?.GetValue(HeldKeysProperty) is Dictionary<Key, HeldKey> held && held.TryGetValue(key, out var holder)
        && (binding == null || ReferenceEquals(holder.Binding, binding));

    private static void Hold(IUIComponent window, Key key, HeldKey? held)
    {
        if (window == null || held is not { } holding)
        {
            return;
        }

        if (window.GetValue(HeldKeysProperty) is not Dictionary<Key, HeldKey> keys)
        {
            keys = [];
            window.SetValue(HeldKeysProperty, keys);
        }

        keys[key] = holding;
    }

    private static void Forget(IUIComponent window, Key key, KeyBinding binding)
    {
        if (window?.GetValue(HeldKeysProperty) is Dictionary<Key, HeldKey> held && held.TryGetValue(key, out var holder)
            && ReferenceEquals(holder.Binding, binding))
        {
            held.Remove(key);
        }
    }
}
