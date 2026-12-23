namespace Adamantium.UI.Controls;

/// <summary>Gives the objects a <see cref="PropertyGrid"/> shows the ones they were made from - a copy its template, a
/// setting its preset - so its rows tell the values an object has of its own, and put the original's back. Asked once by
/// each row: when the originals change, the grid is given another of these.</summary>
public interface IPropertyOriginals
{
    /// <summary>The object of the same type <paramref name="target"/> was made from, read the same way; null for one
    /// that is an original itself.</summary>
    object OriginalOf(object target);
}
