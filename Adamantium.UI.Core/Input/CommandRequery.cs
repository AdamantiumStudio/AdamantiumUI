using System;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core.Input;

/// <summary>A loop's ask for its command sources to ask their commands again: at most once a frame, on a ticker of the
/// loop's animations.</summary>
internal sealed class CommandRequery
{
    private readonly IDispatcher _dispatcher;
    private readonly IUIContext _context;
    private readonly Func<double, bool> _onFrame;
    private readonly Action _askOnLoop;
    private bool _pending;

    // One ticker at a time, so the sources ask at most once a frame; one set before a reset of the animations was
    // dropped with them.
    private bool _tickerSet;
    private long _tickerSetOnReset;

    internal CommandRequery(IUIContext context)
    {
        _context = context;
        _dispatcher = context.Dispatcher;
        // Only while still asked for: a menu opened since may have asked right away. The ticker is let go first, so an ask
        // made while the sources answer waits for the next frame.
        _askOnLoop = AskOnLoop;
        _onFrame = _ =>
        {
            _tickerSet = false;
            if (_pending)
            {
                Done();
                CommandManager.RaiseRequerySuggested();
            }

            return true;
        };
    }

    /// <summary>Has the sources ask again on the loop's next frame. Any thread: a view model's command may say it changed
    /// from a worker.</summary>
    public void Ask() => _dispatcher.Invoke(_askOnLoop);

    private void AskOnLoop()
    {
        _pending = true;
        var animations = _context.Animations;
        if (_tickerSet && _tickerSetOnReset == animations.Resets)
        {
            return;
        }

        _tickerSet = true;
        _tickerSetOnReset = animations.Resets;
        animations.AddTicker(_onFrame);
    }

    /// <summary>The sources asked: nothing waits for the next frame.</summary>
    public void Done() => _pending = false;
}
