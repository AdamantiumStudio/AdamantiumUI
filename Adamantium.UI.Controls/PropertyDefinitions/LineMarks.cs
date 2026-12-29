using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Controls;

/// <summary>Words under what a line of a property grid shows over its whole width, as far apart as each other: the
/// first at its start, the last at its end.</summary>
internal sealed class LineMarks : Grid
{
    private const double MarksSize = 10;

    private string shown;

    /// <summary>Shows <paramref name="words"/>, with spaces between; null for none.</summary>
    public void Show(string words)
    {
        if (words == shown)
            return;

        // Two columns for every space between words: each word but the first and the last stands over a pair's border.
        shown = words;
        Children.Clear();
        ColumnDefinitions.Clear();
        var parts = words?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var last = parts.Length - 1;
        for (var i = 0; i < last * 2; i++)
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (var i = 0; i <= last; i++)
        {
            var isInside = i > 0 && i < last;
            var mark = new TextBlock
            {
                Text = parts[i],
                FontSize = MarksSize,
                HorizontalAlignment = isInside ? HorizontalAlignment.Center
                    : i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right
            };
            new ObservableResource("TextFillColorSecondary").Apply(mark, nameof(TextBlock.Foreground));
            SetColumn(mark, i == 0 ? 0 : i * 2 - 1);
            SetColumnSpan(mark, isInside ? 2 : 1);
            Children.Add(mark);
        }
    }
}
