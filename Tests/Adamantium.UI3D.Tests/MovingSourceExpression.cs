using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI3D.Tests;

/// <summary>The live <see cref="MovingSourceBinding"/>: told the source moved after its first read, before the
/// connection is made.</summary>
internal sealed class MovingSourceExpression : BindingExpression
{
    private readonly MovingSourceBinding _binding;
    private bool _moved;

    public MovingSourceExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty, MovingSourceBinding binding)
        : base(target, targetProperty, binding)
    {
        _binding = binding;
    }

    protected override object SourceRoot()
    {
        if (_moved)
        {
            return _binding.After;
        }

        _moved = true;
        Reconnect();
        return _binding.Before;
    }
}
