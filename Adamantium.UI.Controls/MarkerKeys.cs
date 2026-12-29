using Adamantium.Mathematics;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Controls;

/// <summary>The arrows that move a marker over a surface - a picture's point, a color's place: a hundredth of the surface
/// a press, a tenth with Shift.</summary>
internal static class MarkerKeys
{
    private const double Step = 0.01;
    private const double FarStep = 0.1;
    private const InputModifiers Shift = InputModifiers.LeftShift | InputModifiers.RightShift;

    /// <summary>How far the key moves the marker, in shares of the surface; null for a key that is no arrow.</summary>
    public static Vector2<double>? StepOf(KeyEventArgs e)
    {
        Vector2<double>? direction = e.Key switch
        {
            Key.LeftArrow => new Vector2<double>(-1, 0),
            Key.RightArrow => new Vector2<double>(1, 0),
            Key.UpArrow => new Vector2<double>(0, -1),
            Key.DownArrow => new Vector2<double>(0, 1),
            _ => null
        };
        return direction * ((e.Modifiers & Shift) != 0 ? FarStep : Step);
    }
}
