using System.Runtime.CompilerServices;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls;

// What the library of controls sets up as it loads, before any element exists: the base of the controls knows none of
// them, so the library tells it what to make plain content of, and starts following holds and hovers itself.
internal static class ControlsLibrary
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void SetUp()
    {
        ContentPresenter.MakeLabel = static () => new TextBlock();
        WindowBase.WatchHolds();
        ToolTipService.WatchPointers();
    }
#pragma warning restore CA2255
}
