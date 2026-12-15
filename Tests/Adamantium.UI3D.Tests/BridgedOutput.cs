using System;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI3D.Tests;

/// <summary>An output that is a window's panel of this process: it records the drags that pass through it and lets the
/// test say how the window ended one it carried on.</summary>
public sealed class BridgedOutput : TestOutput, IDragBridge
{
    public IRootVisualComponent Root { get; private set; }

    public IDataPackage CarriedData { get; private set; }

    public DragGhostPicture CarriedPicture { get; private set; }

    public int CarriedOnCount { get; private set; }

    /// <summary>Set by the test: false while the pointer is off the scene or over the window's controls above it.</summary>
    public bool IsPointerOverRoot { get; set; } = true;

    private Action<DragDropEffects> _completed = _ => { };

    public void Connect(IRootVisualComponent root) => Root = root;

    public void Disconnect() => Root = null;

    public void CarryOn(IDataPackage data, DragDropEffects allowedEffects, DragGhostPicture picture,
        Action<DragDropEffects> completed)
    {
        CarriedOnCount++;
        CarriedData = data;
        CarriedPicture = picture;
        _completed = completed;
    }

    /// <summary>The window's drag it carried on ended with <paramref name="effects"/>.</summary>
    public void EndCarriedDrag(DragDropEffects effects) => _completed(effects);
}
