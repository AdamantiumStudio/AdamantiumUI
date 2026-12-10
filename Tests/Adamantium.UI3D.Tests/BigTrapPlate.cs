using Adamantium.UI.Core;

namespace Adamantium.UI3D.Tests;

/// <summary>A plate deriving from another: it names entities of its own, written on its class as markup writes it.
/// </summary>
[MarkupValue(nameof(Target), "BigTrap")]
public class BigTrapPlate : TrapPlate
{
}
