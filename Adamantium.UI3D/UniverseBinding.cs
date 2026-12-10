using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI3D;

/// <summary>A binding to the world, written in the scene's controls: its path starts from the entity's component of the
/// type <see cref="Component"/> names - else of the type its plate names (<see cref="UIRoot3D.Component"/>), as a
/// DataContext comes from above -, or, with neither, from the entity the plate stands over (<see cref="UIRoot3D.Owner"/>).
/// It follows the plate moving to another entity and the component being added or removed. All else as a
/// <see cref="Binding"/>: mode, conversion, fallback, format.</summary>
public class UniverseBinding : Binding
{
    public UniverseBinding()
    {
    }

    public UniverseBinding(string path) : base(path)
    {
    }

    /// <summary>The type of the entity's component the path starts from, in place of the plate's; none, and the plate's
    /// is taken.</summary>
    public Type Component { get; set; }

    public override object Clone() => CopiedBindingInto(new UniverseBinding { Component = Component });

    public override BindingExpressionBase CreateExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty) =>
        new UniverseBindingExpression(target, targetProperty, this);
}
