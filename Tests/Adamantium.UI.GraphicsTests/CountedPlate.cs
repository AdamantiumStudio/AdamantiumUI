using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI3D;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A plate that stacks and is wider while others are stacked under it, as one with a count at its end is.
/// </summary>
internal sealed class CountedPlate : UIRoot3D
{
    private const double OwnWidth = 30;
    private const double Count = 25;

    private readonly Border _body = new() { Width = OwnWidth, Height = 8, Background = Brushes.Gray };

    public CountedPlate(double rank)
    {
        StackRank = rank;
        CanStack = true;
        Content = _body;
        HorizontalAlignment = HorizontalAlignment.Right;
    }

    public override double StackRank { get; }

    public override double StackMarkWidth => StackedRoots.Count > 0 ? Count : 0;

    public void Cover() => IsCovered = true;

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == StackedRootsProperty)
        {
            _body.Width = OwnWidth + StackMarkWidth;
        }
    }
}
