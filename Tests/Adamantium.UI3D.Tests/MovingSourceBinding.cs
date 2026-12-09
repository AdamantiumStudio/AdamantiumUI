using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI3D.Tests;

/// <summary>A binding to a source of another kind that moves just as it is read: the first read gives
/// <see cref="Before"/> and is told, right after, that the source is <see cref="After"/> now - a change told by another
/// thread while the binding resolves.</summary>
public sealed class MovingSourceBinding : Binding
{
    public MovingSourceBinding(string path) : base(path)
    {
    }

    public object Before { get; init; }

    public object After { get; init; }

    public override BindingExpressionBase CreateExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty) =>
        new MovingSourceExpression(target, targetProperty, this);
}
