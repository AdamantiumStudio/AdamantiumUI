using Adamantium.Pulsar;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using NUnit.Framework;

namespace Adamantium.UI.Audio.Tests;

/// <summary>The control shows the engine's player it is given and gives it what is pressed, through an engine rendered
/// here a block at a time; what the player is told on its thread is run by the test.</summary>
[TestFixture]
public class AudioPlayerControlTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private SynchronizationContext _previous;
    private QueuedContext _context;
    private AudioEngine _engine;
    private AudioPlayback _playback;
    private AudioPlayer _player;
    private DetachableControl _control;

    [SetUp]
    public void SetUp()
    {
        _previous = SynchronizationContext.Current;
        _context = new QueuedContext();
        SynchronizationContext.SetSynchronizationContext(_context);
        _engine = new AudioEngine();
        _playback = new AudioPlayback(_engine);
        _player = new AudioPlayer(_playback);
        _control = Show(_player);
    }

    [TearDown]
    public void TearDown()
    {
        _player.Dispose();
        _playback.Dispose();
        _engine.Dispose();
        SynchronizationContext.SetSynchronizationContext(_previous);
    }

    // Given a player that has a list and a track, the control shows them as they are.
    [Test]
    public void APlayerGiven_IsShownAsItIs()
    {
        var player = new AudioPlayer(_playback) { Volume = 0.25f, Repeat = AudioRepeat.List };
        var tracks = MakeTracks(("one", 1), ("two", 1));
        foreach (var track in tracks)
        {
            player.Tracks.Add(track);
        }

        player.CurrentTrack = tracks[1];

        var control = Show(player);

        Assert.That(control.Tracks, Is.SameAs(player.Tracks));
        Assert.That(control.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(control.TrackTitle, Is.EqualTo("two"));
        Assert.That(control.TrackCount, Is.EqualTo(2));
        Assert.That(control.Volume, Is.EqualTo(0.25));
        Assert.That(control.Repeat, Is.EqualTo(AudioRepeat.List));
        Assert.That(control.Info.Tags.Title, Is.EqualTo("two"));
        Assert.That(control.Playback, Is.SameAs(_playback));
        player.Dispose();
    }

    // What is set on the control - by its template, or a binding - is the player's.
    [Test]
    public void WhatIsSetOnTheControl_GoesToThePlayer()
    {
        var tracks = Add(("one", 3), ("two", 3));

        _control.Volume = 0.3;
        _control.Repeat = AudioRepeat.Track;
        _control.IsShuffled = true;
        _control.CurrentTrack = tracks[1];
        _control.PlayPauseCommand.Execute();
        _control.Position = TimeSpan.FromSeconds(2);

        Assert.That(_player.Volume, Is.EqualTo(0.3f));
        Assert.That(_control.Volume, Is.EqualTo(0.3), "not written back rounded to the player's float");
        Assert.That(_player.Repeat, Is.EqualTo(AudioRepeat.Track));
        Assert.That(_player.IsShuffled, Is.True);
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(_playback.Position, Is.EqualTo(TimeSpan.FromSeconds(2)));
        Assert.That(_control.Remaining, Is.EqualTo(TimeSpan.FromSeconds(1)));
    }

    // The player went on along its list while no control showed it - a tab left -: a control shown again shows the track
    // it plays now.
    [Test]
    public void APlayerThatWentOnWhileNotShown_IsShownWhereItIs()
    {
        var tracks = MakeTracks(("one", 0.2), ("two", 3));
        _control.Detach();
        foreach (var track in tracks)
        {
            _player.Tracks.Add(track);
        }

        _player.PlayOrPause();
        RenderUntil(() => _player.CurrentTrack == tracks[1] && _player.IsPlaying);

        var shown = Show(_player);

        Assert.That(shown.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(shown.TrackTitle, Is.EqualTo("two"));
        Assert.That(shown.IsPlaying, Is.True);
        Assert.That(shown.State, Is.EqualTo(AudioPlaybackState.Playing));
    }

    [Test]
    public void TheButtons_PlayThePlayer_AndSayWhenTheyCanBePressed()
    {
        var told = 0;
        _control.StopCommand.CanExecuteChanged += (_, _) => told++;
        Assert.That(_control.PlayPauseCommand.CanExecute(), Is.False);
        Assert.That(_control.StopCommand.CanExecute(), Is.False);

        var tracks = Add(("one", 1), ("two", 1));
        Assert.That(_control.PlayPauseCommand.CanExecute(), Is.True);
        _control.PlayPauseCommand.Execute();
        _context.Run();

        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_control.IsPlaying, Is.True);
        Assert.That(_control.StopCommand.CanExecute(), Is.True);
        Assert.That(told, Is.GreaterThan(0));
        _control.NextCommand.Execute();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
        _control.RepeatCommand.Execute();
        Assert.That(_control.Repeat, Is.EqualTo(AudioRepeat.List));
        Assert.That(_control.RemoveTrackCommand.CanExecute(tracks[0]), Is.True);
        _control.RemoveTrackCommand.Execute(tracks[0]);
        Assert.That(_control.Tracks, Is.EqualTo(new[] { tracks[1] }));
        Assert.That(_control.RemoveTrackCommand.CanExecute(tracks[0]), Is.False);
    }

    // The rows show what the player read: number, title, format, length; numbered anew as one is taken off.
    [Test]
    public void TheItems_ShowWhatThePlayerRead()
    {
        var tracks = Add(("one", 0.3), ("two", 0.5), ("three", 0.2));
        var items = tracks.Select(track => new AudioTrackItem { Track = track }).ToArray();
        foreach (var item in items)
        {
            item.Join(_control);
        }

        RunUntil(() => items.All(item => item.Codec != null));

        Assert.That(items.Select(item => item.Number), Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(items[1].Title, Is.EqualTo("two"));
        Assert.That(items[1].Duration.TotalSeconds, Is.EqualTo(0.5).Within(0.001));
        Assert.That(items[1].Codec, Is.EqualTo("WAV"));
        Assert.That(_control.TotalDuration.TotalSeconds, Is.EqualTo(1.0).Within(0.001));

        _player.Remove(tracks[1]);

        Assert.That(items[2].Number, Is.EqualTo(2));
    }

    // As the list in the template does when its chosen row goes: it chooses nothing; the track plays on, and the control
    // shows it chosen still.
    [Test]
    public void NothingChosenForATrackJustTakenOff_IsShownBack()
    {
        var tracks = Add(("one", 5), ("two", 5));
        _control.CurrentTrack = tracks[0];
        _control.PlayPauseCommand.Execute();
        _context.Run();
        _player.Remove(tracks[0]);

        _control.CurrentTrack = null;

        Assert.That(_control.CurrentTrack, Is.SameAs(tracks[0]));
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
        Assert.That(_control.IsPlaying, Is.True);
    }

    // Given another, it shows that one, and the first is no longer listened to.
    [Test]
    public void AnotherPlayerGiven_IsShown_AndTheFirstNoLonger()
    {
        Add(("one", 1));
        var other = new AudioPlayer(_playback) { Tracks = [] };

        _control.Player = other;
        _player.Tracks.Add(MakeTracks(("two", 1))[0]);

        Assert.That(_control.Tracks, Is.SameAs(other.Tracks));
        Assert.That(_control.TrackCount, Is.EqualTo(0));
        _control.Volume = 0.2;
        Assert.That(other.Volume, Is.EqualTo(0.2f));
        Assert.That(_player.Volume, Is.EqualTo(0.5f));
        other.Dispose();
    }

    // Out of the tree, the control leaves a player it was given as it is: playing on, not disposed.
    [Test]
    public void AControlOutOfTheTree_LeavesThePlayerItWasGiven()
    {
        var control = new DetachableControl { Player = _player };
        Add(("one", 3));
        control.PlayPauseCommand.Execute();

        control.Detach();
        _context.Run();

        Assert.That(control.Player, Is.SameAs(_player));
        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_player.Playback, Is.SameAs(_playback));
    }

    // Out of the tree - a tab left -, the control is told nothing by the player, which holds nothing of it; back, it
    // shows the player as it is now, its waveform read again.
    [Test]
    public void AControlOutOfTheTree_ListensNoMore_AndBackShowsThePlayerAsItIs()
    {
        var control = Show(_player);
        control.ShowsWaveform = true;
        var tracks = Add(("one", 1), ("two", 1));
        _player.CurrentTrack = tracks[0];
        var peaks = control.Peaks;
        Assert.That(peaks, Is.Not.Null);

        control.Detach();
        _player.Volume = 0.2f;
        _player.CurrentTrack = tracks[1];

        Assert.That(control.Volume, Is.EqualTo(0.5));
        Assert.That(control.TrackTitle, Is.EqualTo("one"));

        control.Attach();

        Assert.That(control.Volume, Is.EqualTo(0.2).Within(1e-6));
        Assert.That(control.TrackTitle, Is.EqualTo("two"));
        Assert.That(control.Peaks, Is.Not.Null.And.Not.SameAs(peaks));
    }

    // A view left behind - its list choosing nothing as a track it chose is taken off - does not stop the player that
    // went on without it; given a player while out of the tree, a control neither hears nor drives it until shown.
    [Test]
    public void AControlNotShown_NeitherHearsNorDrivesThePlayer()
    {
        var tracks = Add(("one", 5), ("two", 5));
        _control.CurrentTrack = tracks[0];
        _control.Detach();
        _player.CurrentTrack = tracks[1];
        _player.PlayOrPause();
        _player.Remove(tracks[0]);

        _control.CurrentTrack = null;
        _control.Volume = 0.2;

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_player.Volume, Is.EqualTo(0.5f));
        var control = new DetachableControl { Player = _player };
        _player.Repeat = AudioRepeat.List;
        Assert.That(control.Repeat, Is.EqualTo(AudioRepeat.Off));
        control.Attach();
        Assert.That(control.Repeat, Is.EqualTo(AudioRepeat.List));
        Assert.That(control.CurrentTrack, Is.SameAs(tracks[1]));
    }

    [Test]
    public void TheWaveform_IsReadWhereItIsShown()
    {
        var tracks = Add(("one", 1));
        _control.CurrentTrack = tracks[0];
        Assert.That(_control.Peaks, Is.Null);

        _control.ShowsWaveform = true;

        Assert.That(_control.Peaks, Is.Not.Null);
        Assert.That(SpinWait.SpinUntil(() => _control.Peaks.IsComplete, Patience), Is.True);
        _control.ShowsWaveform = false;
        Assert.That(_control.Peaks, Is.Null);
    }

    [Test]
    public void ASource_IsTheCurrentTrack()
    {
        var path = Path.Combine(Path.GetTempPath(), $"audio-player-{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(path, WavFiles.Tone(0.5, title: "from a file"));
        try
        {
            _control.Source = path;

            Assert.That(_player.CurrentTrack.Name, Is.EqualTo(Path.GetFileNameWithoutExtension(path)));
            Assert.That(_control.Info.Tags.Title, Is.EqualTo("from a file"));
        }
        finally
        {
            _control.Source = null;
            File.Delete(path);
        }
    }

    [Test]
    public void AnAddressSource_IsAStation()
    {
        var address = new Uri("http://127.0.0.1:1/stream");

        _control.Source = address.ToString();

        Assert.That(_control.CurrentTrack.IsLive, Is.True);
        Assert.That(_control.CurrentTrack.Address, Is.EqualTo(address));
        Assert.That(_control.IsLive, Is.True);
    }

    // What the player changes of itself goes to the view model, and what the view model changes still comes to it.
    [Test]
    public void BindingsToTheTrackAndPosition_LiveOn()
    {
        var tracks = Add(("one", 3), ("two", 3), ("three", 3));
        var choice = new Choice();
        _control.SetBinding(AudioPlayerControl.CurrentTrackProperty,
            new Binding { Path = new PropertyPath(nameof(Choice.Track)), Source = choice, Mode = BindingMode.TwoWay });
        _control.SetBinding(AudioPlayerControl.PositionProperty,
            new Binding { Path = new PropertyPath(nameof(Choice.Position)), Source = choice, Mode = BindingMode.TwoWay });

        _control.PlayPauseCommand.Execute();
        _control.NextCommand.Execute();
        Assert.That(choice.Track, Is.SameAs(tracks[1]));

        choice.Track = tracks[2];
        BindingUpdateQueue.Flush();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[2]));
        choice.Position = TimeSpan.FromSeconds(2);
        BindingUpdateQueue.Flush();
        Assert.That(_playback.Position, Is.EqualTo(TimeSpan.FromSeconds(2)));
    }

    private static DetachableControl Show(AudioPlayer player)
    {
        var control = new DetachableControl { Player = player };
        control.Attach();
        return control;
    }

    private static AudioTrack[] MakeTracks(params (string Title, double Seconds)[] sounds) => sounds
        .Select(sound => new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(sound.Seconds, title: sound.Title)),
            sound.Title))
        .ToArray();

    private AudioTrack[] Add(params (string Title, double Seconds)[] sounds)
    {
        var tracks = MakeTracks(sounds);
        foreach (var track in tracks)
        {
            _player.Tracks.Add(track);
        }

        return tracks;
    }

    private void RunUntil(Func<bool> condition)
    {
        var waited = SpinWait.SpinUntil(() =>
        {
            _context.Run();
            return condition();
        }, Patience);
        Assert.That(waited, Is.True);
    }

    private void RenderUntil(Func<bool> condition)
    {
        var block = new float[2 * 480];
        var waited = SpinWait.SpinUntil(() =>
        {
            _engine.Render(block, AudioFormat.Default);
            _ = _playback.State;
            _context.Run();
            return condition();
        }, Patience);
        Assert.That(waited, Is.True);
    }
}
