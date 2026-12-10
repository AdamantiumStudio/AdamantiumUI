using System.Reflection;

namespace Adamantium.UI.Core.Markup;

/// <summary>Names the class an assembly's markup made of its one file whose root is <see cref="Kind"/> - a kind of
/// <see cref="IMarkupSingleton"/>. Written by the markup generator.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class MarkupSingletonAttribute : Attribute
{
    public MarkupSingletonAttribute(Type kind, Type type)
    {
        Kind = kind;
        Type = type;
    }

    /// <summary>The type written at the root of the markup file.</summary>
    public Type Kind { get; }

    /// <summary>The class made of the file.</summary>
    public Type Type { get; }

    /// <summary>The class <paramref name="assembly"/>'s markup made of its file whose root is <paramref name="kind"/>;
    /// null when it has none.</summary>
    public static Type Of(Assembly assembly, Type kind)
    {
        foreach (var named in assembly.GetCustomAttributes<MarkupSingletonAttribute>())
        {
            if (named.Kind == kind)
            {
                return named.Type;
            }
        }

        return null;
    }
}
