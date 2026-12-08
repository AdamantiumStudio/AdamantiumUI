using System.ComponentModel;
using Adamantium.Core.Collections;
using Adamantium.Pulsar;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Audio;

public partial class AudioPlayerControl
{
    /// <summary>An item shown in it, told what the player reads from now on.</summary>
    internal void Follow(AudioTrackItem item) => _items.Add(item);

    internal void Unfollow(AudioTrackItem item) => _items.Remove(item);

    /// <summary>Shown, it shows its player as it is now - one given went on while it was away -, or makes its own where it
    /// was given none.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isShown = true;
        if (Player == null)
            MakeOwnPlayer();
        else
            Watch(Player);

        Tick();
    }

    /// <summary>Out of the tree it neither listens to its player nor drives it: one given outlives it, holds nothing of it,
    /// and is not changed by what is left of a view no longer shown. Its own player is let go, and the device with it.
    /// </summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isShown = false;
        _waveformReading?.Cancel();
        StopWatching();
        if (_own != null && Player == _own)
            SetCurrentValue(PlayerProperty, null);
    }

    private static void OnPlayerChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayerControl)component).UsePlayer(e.NewValue as AudioPlayer);

    private static void OnTracksChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayerControl)component).Forward(player => player.Tracks = e.NewValue as TrackingCollection<AudioTrack>);

    private static void OnCurrentTrackChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var control = (AudioPlayerControl)component;
        control.Forward(player => player.CurrentTrack = e.NewValue as AudioTrack);
        // The rows of the one left and of the one now current say it.
        foreach (var track in new[] { e.OldValue as AudioTrack, e.NewValue as AudioTrack })
        {
            if (track != null)
                control.TellItems(track);
        }
    }

    private static void OnSourceChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        component.SetCurrentValue(CurrentTrackProperty, TrackOf(e.NewValue as string));

    private static void OnPositionChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayerControl)component).Forward(player => player.Position = (TimeSpan)e.NewValue);

    private static void OnVolumeChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayerControl)component).Forward(player => player.Volume = (float)(double)e.NewValue);

    private static void OnRepeatChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayerControl)component).Forward(player => player.Repeat = (AudioRepeat)e.NewValue);

    private static void OnIsShuffledChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayerControl)component).Forward(player => player.IsShuffled = (bool)e.NewValue);

    private static void OnHasFailedChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var control = (AudioPlayerControl)component;
        control.Forward(player => player.HasFailed = (bool)e.NewValue);
        control.DismissFailureCommand?.RaiseCanExecuteChanged();
    }

    private static void OnShowsWaveformChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayerControl)component).ReadWaveform();

    private static AudioTrack TrackOf(string source)
    {
        if (string.IsNullOrEmpty(source))
            return null;

        return Uri.TryCreate(source, UriKind.Absolute, out var address) &&
               (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
            ? new AudioTrack(address)
            : new AudioTrack(source);
    }

    private void MakeOwnPlayer()
    {
        var own = new AudioPlayer
        {
            Tracks = Tracks,
            Repeat = Repeat,
            IsShuffled = IsShuffled,
            Volume = (float)Volume,
        };
        own.CurrentTrack = CurrentTrack;
        _own = own;
        SetCurrentValue(PlayerProperty, own);
    }

    private void UsePlayer(AudioPlayer player)
    {
        StopWatching();
        if (_own != null && _own != player)
        {
            _own.Dispose();
            _own = null;
        }

        if (!_isShown)
            return;

        if (player == null)
            MakeOwnPlayer();
        else
            Watch(player);
    }

    private void Watch(AudioPlayer player)
    {
        StopWatching();
        _watched = player;
        player.PropertyChanged += OnPlayerPropertyChanged;
        player.TrackInfoChanged += OnTrackInfoChanged;
        player.PlayOrPauseCommand.CanExecuteChanged += OnPlayOrPauseCanChange;
        player.StopCommand.CanExecuteChanged += OnStopCanChange;
        player.PlayPreviousCommand.CanExecuteChanged += OnPreviousCanChange;
        player.PlayNextCommand.CanExecuteChanged += OnNextCanChange;
        player.ChangeRepeatCommand.CanExecuteChanged += OnRepeatCanChange;
        foreach (var property in PlayerProperties)
        {
            Show(property);
        }

        TellItems(null);
        TellCommands();
    }

    private void StopWatching()
    {
        if (_watched == null)
            return;

        _watched.PropertyChanged -= OnPlayerPropertyChanged;
        _watched.TrackInfoChanged -= OnTrackInfoChanged;
        _watched.PlayOrPauseCommand.CanExecuteChanged -= OnPlayOrPauseCanChange;
        _watched.StopCommand.CanExecuteChanged -= OnStopCanChange;
        _watched.PlayPreviousCommand.CanExecuteChanged -= OnPreviousCanChange;
        _watched.PlayNextCommand.CanExecuteChanged -= OnNextCanChange;
        _watched.ChangeRepeatCommand.CanExecuteChanged -= OnRepeatCanChange;
        _watched = null;
    }

    private void OnPlayOrPauseCanChange(object sender, EventArgs e) => PlayPauseCommand.RaiseCanExecuteChanged();

    private void OnStopCanChange(object sender, EventArgs e) => StopCommand.RaiseCanExecuteChanged();

    private void OnPreviousCanChange(object sender, EventArgs e) => PreviousCommand.RaiseCanExecuteChanged();

    private void OnNextCanChange(object sender, EventArgs e) => NextCommand.RaiseCanExecuteChanged();

    private void OnRepeatCanChange(object sender, EventArgs e) => RepeatCommand.RaiseCanExecuteChanged();

    private void Forward(Action<AudioPlayer> change)
    {
        if (!_isMirroring && _watched != null)
            change(_watched);
    }

    private void OnPlayerPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (sender == _watched)
            Show(e.PropertyName);
    }

    private void Show(string property)
    {
        var player = _watched;
        switch (property)
        {
            case nameof(AudioPlayer.Tracks):
                SetMirrored(TracksProperty, player.Tracks);
                break;
            case nameof(AudioPlayer.CurrentTrack):
                SetMirrored(CurrentTrackProperty, player.CurrentTrack);
                break;
            case nameof(AudioPlayer.Volume) when (float)Volume != player.Volume:
                SetMirrored(VolumeProperty, (double)player.Volume);
                break;
            case nameof(AudioPlayer.Repeat):
                SetMirrored(RepeatProperty, player.Repeat);
                break;
            case nameof(AudioPlayer.IsShuffled):
                SetMirrored(IsShuffledProperty, player.IsShuffled);
                break;
            case nameof(AudioPlayer.HasFailed):
                SetMirrored(HasFailedProperty, player.HasFailed);
                break;
            case nameof(AudioPlayer.Playback):
                Playback = player.Playback;
                break;
            case nameof(AudioPlayer.IsLive):
                IsLive = player.IsLive;
                break;
            case nameof(AudioPlayer.State):
                State = player.State;
                Tick();
                break;
            case nameof(AudioPlayer.IsPlaying):
                IsPlaying = player.IsPlaying;
                break;
            case nameof(AudioPlayer.Duration):
                Duration = player.Duration;
                break;
            case nameof(AudioPlayer.Position):
                TellPosition();
                break;
            case nameof(AudioPlayer.TrackCount):
                TrackCount = player.TrackCount;
                break;
            case nameof(AudioPlayer.StationCount):
                StationCount = player.StationCount;
                break;
            case nameof(AudioPlayer.TotalDuration):
                TotalDuration = player.TotalDuration;
                break;
            case nameof(AudioPlayer.Info):
                Info = player.Info;
                ReadWaveform();
                break;
            case nameof(AudioPlayer.FailedTrack):
                FailedTrack = player.FailedTrack;
                break;
            case nameof(AudioPlayer.TrackTitle):
                TrackTitle = player.TrackTitle;
                break;
            case nameof(AudioPlayer.FailedTrackTitle):
                FailedTrackTitle = player.FailedTrackTitle;
                break;
            case nameof(AudioPlayer.Problem):
                Problem = player.Problem;
                break;
            case nameof(AudioPlayer.StreamTitle):
                StreamTitle = player.StreamTitle;
                break;
            case nameof(AudioPlayer.IsReconnecting):
                IsReconnecting = player.IsReconnecting;
                break;
            case nameof(AudioPlayer.ReconnectAttempt):
                ReconnectAttempt = player.ReconnectAttempt;
                break;
            case nameof(AudioPlayer.ReconnectAttempts):
                ReconnectAttempts = player.ReconnectAttempts;
                break;
        }
    }

    private void SetMirrored(AdamantiumProperty property, object value)
    {
        var wasMirroring = _isMirroring;
        _isMirroring = true;
        try
        {
            SetCurrentValue(property, value);
        }
        finally
        {
            _isMirroring = wasMirroring;
        }
    }

    private void OnTrackInfoChanged(object sender, AudioTrack track)
    {
        TellItems(track);
        if (track == null)
        {
            RemoveTrackCommand.RaiseCanExecuteChanged();
            PlayTrackCommand.RaiseCanExecuteChanged();
        }
    }

    private void TellItems(AudioTrack track)
    {
        foreach (var item in _items)
        {
            if (track == null || item.Track == track)
                item.Show();
        }
    }

    private void TellCommands()
    {
        PlayPauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        PreviousCommand.RaiseCanExecuteChanged();
        NextCommand.RaiseCanExecuteChanged();
        RepeatCommand.RaiseCanExecuteChanged();
        RemoveTrackCommand.RaiseCanExecuteChanged();
        PlayTrackCommand.RaiseCanExecuteChanged();
    }

    private void TellPosition()
    {
        if (_watched is not { } player)
            return;

        Buffered = player.Buffered;
        Remaining = player.Remaining;
        SetMirrored(PositionProperty, player.Position);
    }

    private void ReadWaveform()
    {
        _waveformReading?.Cancel();
        _waveformReading = null;
        if (!ShowsWaveform || Info == null || Playback == null || IsLive)
        {
            Peaks = null;
            return;
        }

        _waveformReading = new CancellationTokenSource();
        Peaks = Playback.ReadWaveform(WaveformParts, _waveformReading.Token);
    }

    private void Tick()
    {
        if (_isTicking || !IsTickNeeded())
            return;

        _isTicking = true;
        AddEndlessTicker(_ =>
        {
            TellPosition();
            var goesOn = IsTickNeeded();
            _isTicking = goesOn;
            return !goesOn;
        });
    }

    private bool IsTickNeeded() => _isShown &&
        (State == AudioPlaybackState.Playing ||
         // A station's buffer fills while it waits: its seconds are shown going up.
         IsLive && State is AudioPlaybackState.Paused or AudioPlaybackState.Buffering);
}
