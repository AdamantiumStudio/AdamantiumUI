using Adamantium.UI.Controls.Automation;

namespace Adamantium.UI.Audio.Automation;

/// <summary>The peer of a <see cref="PianoKey"/>: a button called by its note - "C4" - held down while on, as the
/// pointer holds it; pressed so at <see cref="PianoKeyboard.AutomationVelocity"/>.</summary>
public class PianoKeyAutomationPeer : UIComponentAutomationPeer, IToggleProvider
{
    public PianoKeyAutomationPeer(PianoKey owner) : base(owner)
    {
    }

    public override AutomationControlType ControlType => AutomationControlType.Button;

    public ToggleState ToggleState => ((PianoKey)Owner).IsPressed ? ToggleState.On : ToggleState.Off;

    public void Toggle()
    {
        var key = (PianoKey)Owner;
        if (key.IsPressed)
        {
            key.Keyboard.Release(key.Note);
        }
        else
        {
            key.Keyboard.Press(key.Note, PianoKeyboard.AutomationVelocity);
        }
    }

    protected override IReadOnlyList<AutomationPeer> ChildrenCore() => [];
}
