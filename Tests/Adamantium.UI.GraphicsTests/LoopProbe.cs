using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A plate's content that notes the loop the thread laying it out works as - what code made there answers to.
/// </summary>
internal sealed class LoopProbe : Border
{
    public IDispatcher MeasuredOn { get; private set; }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        MeasuredOn = IUIContext.OfThisThread?.Dispatcher;
        return base.MeasureOverride(availableSize);
    }
}
