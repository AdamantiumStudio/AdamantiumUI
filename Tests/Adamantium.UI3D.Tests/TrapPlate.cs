using System;
using Adamantium.UI.Core;

namespace Adamantium.UI3D.Tests;

/// <summary>A game's plate for entities named Trap - the name written on the class, as markup writes it - whose
/// constructor throws while <see cref="Breaks"/> is set: it fails as it is put on an entity.</summary>
[MarkupValue(nameof(Target), "Trap")]
public class TrapPlate : UIRoot3D
{
    public static bool Breaks { get; set; }

    public TrapPlate()
    {
        Target = "Trap";
        if (Breaks)
        {
            throw new InvalidOperationException("The trap's plate is broken");
        }
    }
}
