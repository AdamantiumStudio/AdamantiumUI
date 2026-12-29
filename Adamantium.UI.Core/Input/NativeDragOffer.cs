namespace Adamantium.UI.Core.Input;

/// <summary>What a press would drag into other applications, where it is the OS that begins the drag
/// (<see cref="INativeDragDrop.BeginsDrags"/>).</summary>
/// <param name="Source">The element pressed.</param>
/// <param name="Data">What it carries.</param>
/// <param name="AllowedEffects">What may be done with that.</param>
public sealed record NativeDragOffer(IInputComponent Source, IDataPackage Data, DragDropEffects AllowedEffects);
