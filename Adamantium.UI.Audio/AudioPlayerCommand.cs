using Adamantium.Core.Commands;
using Adamantium.Pulsar;

namespace Adamantium.UI.Audio;

/// <summary>One of an <see cref="AudioPlayerControl"/>'s actions - play, stop, next, repeat, take a track off the list - as a
/// command a button binds to; it reports its own availability, so a bound button disables itself.</summary>
public sealed class AudioPlayerCommand : ICommand
{
    private readonly Action<object> _does;
    private readonly Func<object, bool> _can;

    internal AudioPlayerCommand(Action does, Func<bool> can)
    {
        _does = _ => does();
        _can = _ => can();
    }

    /// <summary>One done to the track it is given.</summary>
    internal AudioPlayerCommand(Action<AudioTrack> does, Func<AudioTrack, bool> can)
    {
        _does = parameter => does((AudioTrack)parameter);
        _can = parameter => parameter is AudioTrack track && can(track);
    }

    public event EventHandler CanExecuteChanged;

    public bool CanExecute(object parameter = null) => _can(parameter);

    public void Execute(object parameter = null)
    {
        if (CanExecute(parameter))
        {
            _does(parameter);
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
