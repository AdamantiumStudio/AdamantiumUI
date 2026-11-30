namespace Adamantium.UITests;

/// <summary>A type indexed by two numbers, as a path names it: <c>Cells[1,2]</c>.</summary>
internal sealed class CellGrid
{
    private readonly double[,] _cells = { { 1, 2, 3 }, { 4, 5, 6 } };

    public double this[int row, int column]
    {
        get => _cells[row, column];
        set => _cells[row, column] = value;
    }
}
