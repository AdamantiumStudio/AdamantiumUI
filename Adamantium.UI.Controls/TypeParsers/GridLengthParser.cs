using System.Globalization;
using Adamantium.Core.TypeParsing;
using Adamantium.UI.Controls.Panels;

namespace Adamantium.UI.Controls.TypeParsers;

/// <summary>A length as markup writes it - <c>Auto</c>, <c>*</c>, <c>0.5*</c>, <c>120</c> - its number with a point
/// whatever the culture the application runs in.</summary>
public class GridLengthParser : ITypeParser<GridLength>
{
    public GridLength Parse(string value)
    {
        switch (value)
        {
            case "Auto":
                return GridLength.Auto;
            default:
            {
                if (value.EndsWith("*"))
                {
                    if (value == "*")
                        return GridLength.Star;
                    var star = value.Substring(0, value.Length - 1);
                    return new GridLength(Number(star), GridUnitType.Star);
                }

                return new GridLength(Number(value), GridUnitType.Pixel);
            }
        }
    }

    // No thousands separator: a comma read as one would take 0,5 for 5 without a word.
    private static double Number(string text) => Double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}