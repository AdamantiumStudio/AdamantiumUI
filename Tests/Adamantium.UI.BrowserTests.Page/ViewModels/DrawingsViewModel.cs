using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.BrowserTests.Page.ViewModels;

/// <summary>What the markup has no words for: a line in ink, a wave that grows as it goes, and a mesh of triangles.
/// </summary>
[ViewModel]
public partial class DrawingsViewModel
{
    private const int Points = 40;

    private static readonly Vector2<double>[] Corners = [new(14, 0), new(22, 30), new(8, 80), new(0, 24)];

    public MeshGeometry Kite { get; } = new(Corners, [0, 1, 2, 2, 3, 0], [Corners]);

    public InkBrush Ink { get; } = new()
    {
        Points = Enumerable.Range(0, Points)
            .Select(i => new Vector2<float>(6 + i * 2.7f, 24 + i + MathF.Sin(i * 0.5f) * i * 0.7f)).ToArray(),
        Count = Points, Thickness = 6, Color = Colors.LightGreen
    };
}
