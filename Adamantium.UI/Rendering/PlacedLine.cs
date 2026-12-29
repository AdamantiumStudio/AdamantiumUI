namespace Adamantium.UI.Rendering;

// Where a line of a brush's letters stands: the pen of its first letter.
internal readonly record struct PlacedLine(LineShape Shape, double X, double Y);
