namespace Adamantium.UI.Core;

/// <summary>The value a view's markup gives a property marked <see cref="ClassValueAttribute"/> on its root, written on
/// the generated class: <see cref="Value"/> is the text as written, or the <see cref="Type"/> for a type-valued property.
/// Each class carries its own: one deriving from another reads its own first, then its base's.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class MarkupValueAttribute : Attribute
{
    public MarkupValueAttribute(string property, object value)
    {
        Property = property;
        Value = value;
    }

    public string Property { get; }

    public object Value { get; }
}
