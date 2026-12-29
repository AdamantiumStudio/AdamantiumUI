namespace Adamantium.UI3D;

/// <summary>Who a press over an output belongs to until every button is let go (<see cref="OutputPointer"/>).</summary>
internal enum PressHolder
{
    None,
    // Pressed over a control, or while one held the pointer: the controls take the pointer until it is let go.
    Controls,
    // Pressed beside them: the game's drag - the controls see the pointer gone until it is let go.
    Game,
    // Pressed over a control while the inspection picks: it chose the control, which never sees the press.
    Inspection
}
