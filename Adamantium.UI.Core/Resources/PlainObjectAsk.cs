namespace Adamantium.UI.Core.Resources;

/// <summary>A <c>{ResourceReference}</c> on a plain object's property, waiting for the element it is written under to
/// join an instance.</summary>
internal sealed class PlainObjectAsk
{
    public PlainObjectAsk(object target, string property, string key)
    {
        Target = target;
        Property = property;
        Key = key;
    }

    /// <summary>The object the property is on.</summary>
    public object Target { get; }

    /// <summary>The property's name.</summary>
    public string Property { get; }

    /// <summary>The resource's key.</summary>
    public string Key { get; }
}
