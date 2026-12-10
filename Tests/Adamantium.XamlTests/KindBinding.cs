using System;
using Adamantium.UI.Core.Data;

namespace Adamantium.XamlTests;

/// <summary>A binding of a library's own, deriving from <see cref="Binding"/>, with a property of its own: what markup
/// writes as it writes a Binding.</summary>
public sealed class KindBinding : Binding
{
    public KindBinding()
    {
    }

    public KindBinding(string path) : base(path)
    {
    }

    public Type Kind { get; set; }

    public override object Clone() => CopiedBindingInto(new KindBinding { Kind = Kind });
}
