namespace Adamantium.UI.Core;

/// <summary>Says the value a view's markup gives this property on its root is written on the generated class too
/// (<see cref="MarkupValueAttribute"/>), read from the type before any instance is made: what to make one for, say.
/// Only a plain value - text, or a type - is written so.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ClassValueAttribute : Attribute
{
}
