using System;

namespace Adamantium.UI.Controls;

/// <summary>One choice of an object line's kind: a type to make anew, none, or a copy of what is held, named as the
/// list shows it.</summary>
public sealed class ObjectKind
{
    private readonly Func<object, object> _make;

    public ObjectKind(string name, Type type, Func<object, object> make)
    {
        Name = name;
        Type = type;
        _make = make;
    }

    /// <summary>What the list shows.</summary>
    public string Name { get; }

    /// <summary>The type a value of this kind has; none for the choices that make no new type - nothing, a copy.</summary>
    public Type Type { get; }

    /// <summary>The value this choice puts in place of <paramref name="current"/>.</summary>
    public object Make(object current) => _make(current);

    public override string ToString() => Name;
}
