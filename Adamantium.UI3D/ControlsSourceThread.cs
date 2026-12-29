using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI3D;

/// <summary>Where a binding on another thread - a window's inspector - writes the scene's controls: on their dispatcher.
/// </summary>
internal sealed class ControlsSourceThread(IDispatcher dispatcher) : ISourceThread
{
    public bool Holds(object source) => source is IDispatcherComponent control && ReferenceEquals(control.Dispatcher, dispatcher);

    public void Run(Action update) => dispatcher.Post(update);
}
