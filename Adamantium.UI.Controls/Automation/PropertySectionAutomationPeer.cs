namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="PropertySection"/>. A section written in a file of its own is a class of its own,
/// yet the same kind of thing to who reads the grid: every section goes by one class name, told apart by its header.
/// </summary>
public class PropertySectionAutomationPeer : ExpanderAutomationPeer
{
    public PropertySectionAutomationPeer(PropertySection owner) : base(owner)
    {
    }

    public override string ClassName => nameof(PropertySection);
}
