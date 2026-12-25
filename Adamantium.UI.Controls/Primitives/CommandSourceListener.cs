using System;
using Adamantium.Core.Commands;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Controls.Primitives;

// Weak, so a command owned by a long-lived view-model does not keep a removed source alive; a routed command is
// listened to only while the source is in a visual tree, where its route has somewhere to go.
internal sealed class CommandSourceListener<TSource> where TSource : class, IFundamentalUIComponent
{
    private readonly TSource _source;
    private readonly Action<TSource> _askAgain;
    private bool _isAttached;
    private ICommand _command;

    public CommandSourceListener(TSource source, Action<TSource> askAgain)
    {
        _source = source;
        _isAttached = source is IUIComponent { IsAttachedToVisualTree: true };
        // On the source's own loop: a shared routed command is told of an ask from whichever instance made it, and a view
        // model's command may say so from a worker thread.
        _askAgain = from => from.RunOnUIThread(() => askAgain(from));
    }

    public void Listen(ICommand command)
    {
        StopFollowing();
        _command = command;
        if (command != null && (command is not RoutedCommand || _isAttached))
        {
            Follow();
        }
    }

    public void Attached()
    {
        _isAttached = true;
        if (_command is RoutedCommand)
        {
            Follow();
            _askAgain(_source);
        }
    }

    public void Detached()
    {
        _isAttached = false;
        if (_command is RoutedCommand)
        {
            StopFollowing();
        }
    }

    // Let go of as the source is discarded too: a command that never tells of a change would hold the relay of every
    // source it ever had.
    private void Follow()
    {
        var relay = new WeakCanExecuteChangedRelay<TSource>(_command, _source, _askAgain);
        _source.Follow(this, relay.Detach);
    }

    private void StopFollowing() => _source.Follow(this, null);
}
