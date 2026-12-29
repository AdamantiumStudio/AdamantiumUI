namespace Adamantium.UI.Core.Input.Raw;

public class RawTextInputEventArgs:RawInputEventArgs
{
   public string Text { get; }

   internal bool IsHandled { get; set; }

   public RawTextInputEventArgs(String text, InputModifiers modifiers, uint timeStep) : base(modifiers, timeStep)
   {
      Text = text;
   }
}