namespace Adamantium.UI.Controls;

/// <summary>Gives a <see cref="PropertyGrid"/> default values that differ from object to object, where the constant of
/// <see cref="PropertyDefinition.DefaultValue"/> does not do. Each line asks it once: when its answers change, the grid
/// is given another.</summary>
public interface IDefaultValueSource
{
    /// <summary>The default of the line <paramref name="definition"/> describes for <paramref name="target"/>, as the
    /// property holds it; false to leave the line its own.</summary>
    bool TryGetDefaultValue(object target, PropertyDefinition definition, out object value);
}
