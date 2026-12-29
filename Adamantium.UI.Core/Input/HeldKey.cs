using Adamantium.Core.Commands;

namespace Adamantium.UI.Core.Input;

/// <summary>A key a binding with a <see cref="KeyBinding.ReleasedCommand"/> ran its command for, stored on the window the
/// binding is in - through a popup to the window that shows it - until the key is let go: the released command and
/// parameter as they were at the press, and the element a routed one runs from.</summary>
internal readonly record struct HeldKey(KeyBinding Binding, ICommand Released, object Parameter, IInputComponent Target)
{
    /// <summary>What <paramref name="binding"/> holds if it runs from <paramref name="target"/>; null for one with no
    /// released command.</summary>
    public static HeldKey? Of(KeyBinding binding, IInputComponent target) => binding.ReleasedCommand is { } released
        ? new HeldKey(binding, released, binding.CommandParameter, target)
        : null;

    public void Run()
    {
        if (Released is RoutedCommand routed)
        {
            CommandManager.Execute(routed, Parameter, Target);
        }
        else if (Released.CanExecute(Parameter))
        {
            Released.Execute(Parameter);
        }
    }
}
