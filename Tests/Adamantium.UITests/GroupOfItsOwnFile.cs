using Adamantium.UI.Controls;
using Adamantium.UI.Core.Data;

namespace Adamantium.UITests;

/// <summary>A group as the build makes it of a markup file with a <c>GroupDefinition</c> at the root: its constructor
/// writes its lines.</summary>
public sealed class GroupOfItsOwnFile : GroupDefinition
{
    public GroupOfItsOwnFile()
    {
        Header = "Socket";
        Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });
    }
}
