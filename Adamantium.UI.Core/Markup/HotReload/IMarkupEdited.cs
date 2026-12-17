namespace Adamantium.UI.Core.Markup.HotReload;

/// <summary>A root that gives away values its markup sets on it, as a plate does its offset to its place: told around
/// an edit, so the edit finds the markup's values and the new ones are given on.</summary>
internal interface IMarkupEdited
{
    /// <summary>An edit of its markup is about to be applied to it, on its loop.</summary>
    void BeginMarkupEdit();

    /// <summary>The edit is applied, or failed half way.</summary>
    void EndMarkupEdit();
}
