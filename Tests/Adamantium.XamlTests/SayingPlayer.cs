using Adamantium.Pulsar;
using Adamantium.UI.Audio;

namespace Adamantium.XamlTests;

/// <summary>An audio player told what plays and what went wrong, as playing would tell it, for its theme to show.
/// </summary>
internal sealed class SayingPlayer : AudioPlayerControl
{
    public void Fail(AudioTrack track, AudioPlaybackProblem problem)
    {
        SetReadOnlyValue(FailedTrackProperty, track);
        SetReadOnlyValue(FailedTrackTitleProperty, track.Name);
        SetReadOnlyValue(ProblemProperty, problem);
        HasFailed = true;
    }

    public void Live() => SetReadOnlyValue(IsLiveProperty, true);

    public void Sing(string song) => SetReadOnlyValue(StreamTitleProperty, song);

    public void Title(string title) => SetReadOnlyValue(TrackTitleProperty, title);

    public void Connect()
    {
        Live();
        SetReadOnlyValue(StateProperty, AudioPlaybackState.Connecting);
    }

    /// <summary>Playing, its sound coming as it should.</summary>
    public void Play()
    {
        SetReadOnlyValue(StateProperty, AudioPlaybackState.Playing);
        SetReadOnlyValue(IsPlayingProperty, true);
    }

    /// <summary>Playing, its sound waiting for its storage.</summary>
    public void Buffer()
    {
        SetReadOnlyValue(StateProperty, AudioPlaybackState.Buffering);
        SetReadOnlyValue(IsPlayingProperty, true);
    }

    public void Reconnect(int attempt, int attempts)
    {
        SetReadOnlyValue(ReconnectAttemptProperty, attempt);
        SetReadOnlyValue(ReconnectAttemptsProperty, attempts);
        SetReadOnlyValue(IsReconnectingProperty, true);
    }
}
