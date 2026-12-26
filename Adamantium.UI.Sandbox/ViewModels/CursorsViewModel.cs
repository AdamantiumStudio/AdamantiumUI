using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.MVVM;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Cursors tab: a tile for every standard cursor, which the pointer takes on over it.</summary>
[ViewModel]
public partial class CursorsViewModel : TabPageViewModel
{
    public CursorsViewModel() : base("Cursors")
    {
    }

    public IReadOnlyList<Cursor> All { get; } =
        [.. Enum.GetValues<CursorType>().Where(type => type != CursorType.Custom).Select(Cursors.Of)];
}
