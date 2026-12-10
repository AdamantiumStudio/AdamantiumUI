using System;

namespace Adamantium.UI3D.Tests;

/// <summary>A game's plate for entities named Trap whose constructor throws once <see cref="Breaks"/> is set: read
/// fine as the code is given, it fails as it is put on an entity.</summary>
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
