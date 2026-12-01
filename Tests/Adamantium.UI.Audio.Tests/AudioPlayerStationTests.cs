using System.Diagnostics;
using Adamantium.Pulsar;
using NUnit.Framework;

namespace Adamantium.UI.Audio.Tests;

/// <summary>The player with stations - a station on this computer, through an engine rendered here about as fast as it
/// plays: what a station is, its song, its connecting, its drops and what goes wrong with it.</summary>
[TestFixture]
public class AudioPlayerStationTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private SynchronizationContext _previous;
    private QueuedContext _context;
    private AudioEngine _engine;
    private AudioPlayback _playback;
    private AudioPlayer _player;

    [SetUp]
    public void SetUp()
    {
        _previous = SynchronizationContext.Current;
        _context = new QueuedContext();
        SynchronizationContext.SetSynchronizationContext(_context);
        _engine = new AudioEngine();
        _playback = new AudioPlayback(_engine);
        _player = new AudioPlayer { Playback = _playback };
    }

    [TearDown]
    public void TearDown()
    {
        _playback.Dispose();
        _engine.Dispose();
        SynchronizationContext.SetSynchronizationContext(_previous);
    }

    // Unnamed, its name as the station says it; its song, no length, what is buffered; repeat is not of it.
    [Test]
    public void AStation_Plays_AndSaysWhatItIs()
    {
        using var station = new StationServer();
        _player.Tracks.Add(new AudioTrack(station.Address));

        _player.PlayPauseCommand.Execute();
        Assert.That(_player.IsLive, Is.True);
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Connecting));
        Assert.That(_player.TrackTitle, Is.EqualTo("127.0.0.1"));
        RenderInTimeUntil(() => _player.IsPlaying && _player.StreamTitle != null);

        Assert.That(_player.TrackTitle, Is.EqualTo("Test Radio"));
        Assert.That(_player.StreamTitle, Is.EqualTo("Artist - Song"));
        Assert.That(_player.Info.IsLive, Is.True);
        Assert.That(_player.Info.Codec, Is.EqualTo("MP3"));
        Assert.That(_player.Duration, Is.EqualTo(TimeSpan.Zero));
        Assert.That(_player.Buffered, Is.GreaterThan(TimeSpan.Zero));
        Assert.That(_player.RepeatCommand.CanExecute(), Is.False);
        Assert.That(_player.PreviousCommand.CanExecute(), Is.False, "no track before it, and no beginning to go back to");
        Assert.That(_player.HasFailed, Is.False);

        // Stopped, its song is over by the time it plays again.
        _player.StopCommand.Execute();
        Assert.That(_player.StreamTitle, Is.Null);
    }

    // Stopped and played by hand, a station the list went on to is the one chosen: not answering, it is said, and the
    // player stays on it.
    [Test]
    public void AStationTheListWentOnTo_PlayedByHand_IsNotPassedBy()
    {
        using var station = new StationServer { Refuses = true };
        var first = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(0.2, title: "one")), "one");
        var track = new AudioTrack(station.Address);
        _player.Tracks.Add(first);
        _player.Tracks.Add(track);
        _player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(1, title: "two")), "two"));
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.CurrentTrack == track);

        _player.StopCommand.Execute();
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.HasFailed);

        Assert.That(_player.CurrentTrack, Is.SameAs(track));
        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Unreachable));
    }

    // Read once listed, as a file is: its name, codec and bitrate for its row; the stations of the list counted.
    [Test]
    public void AListedStation_IsReadForItsRow()
    {
        using var station = new StationServer();
        var file = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(0.2, title: "one")), "one");
        var track = new AudioTrack(station.Address);
        var named = new AudioTrack(station.Address, "My station");
        _player.Tracks.Add(file);
        _player.Tracks.Add(track);
        _player.Tracks.Add(named);
        var item = new AudioTrackItem { Track = track };
        item.Join(_player);
        var namedItem = new AudioTrackItem { Track = named };
        namedItem.Join(_player);

        RunUntil(() => item.Codec != null && namedItem.Codec != null);

        // The name the station says, where it was given none; the name it was given stays.
        Assert.That(item.Title, Is.EqualTo("Test Radio"));
        Assert.That(namedItem.Title, Is.EqualTo("My station"));
        Assert.That(item.Codec, Is.EqualTo("MP3"));
        Assert.That(item.Kilobits, Is.EqualTo(128));
        Assert.That(item.IsLive, Is.True);
        Assert.That(item.Duration, Is.EqualTo(TimeSpan.Zero));
        Assert.That(_player.TrackCount, Is.EqualTo(3));
        Assert.That(_player.StationCount, Is.EqualTo(2));
    }

    // Play while it connects ends the wait, as Stop does.
    [Test]
    public void AStationConnecting_IsStoppedByThePlayButton()
    {
        using var station = new StationServer { SendsNothing = true };
        _player.Tracks.Add(new AudioTrack(station.Address));

        _player.PlayPauseCommand.Execute();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Connecting));

        _player.PlayPauseCommand.Execute();
        _context.Run();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Stopped));
    }

    // Said by its problem, and passed by from now on, as a broken file is: the list that went on to it goes on past it.
    [Test]
    public void AStationThatDoesNotAnswer_IsSaid_AndPassedBy()
    {
        using var station = new StationServer { Refuses = true };
        var first = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(0.2, title: "one")), "one");
        var track = new AudioTrack(station.Address, "My station");
        var last = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(1, title: "two")), "two");
        _player.Tracks.Add(first);
        _player.Tracks.Add(track);
        _player.Tracks.Add(last);
        var item = new AudioTrackItem { Track = track };
        item.Join(_player);

        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.CurrentTrack == track);
        RenderInTimeUntil(() => _player.CurrentTrack == last && _player.IsPlaying);

        // As of a file passed by on the way, the next opened closes what was said.
        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Unreachable));
        Assert.That(_player.FailedTrack, Is.SameAs(track));
        Assert.That(_player.FailedTrackTitle, Is.EqualTo("My station"));
        Assert.That(item.CannotBeRead, Is.True);
    }

    // Chosen by hand, one that does not answer is said, and the player stays on it.
    [Test]
    public void AStationChosenThatDoesNotAnswer_IsSaid()
    {
        using var station = new StationServer { Refuses = true };
        var track = new AudioTrack(station.Address, "My station");
        var last = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(1, title: "two")), "two");
        _player.Tracks.Add(track);
        _player.Tracks.Add(last);

        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.HasFailed);

        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Unreachable));
        Assert.That(_player.FailedTrack, Is.SameAs(track));
        Assert.That(_player.CurrentTrack, Is.SameAs(track));
    }

    // Back, it is played again: what was said of it is closed, and it is passed by no more.
    [Test]
    public void AStationBackAfterItDidNotAnswer_PlaysAgain()
    {
        using var station = new StationServer();
        var track = new AudioTrack(station.Address);
        _player.Tracks.Add(track);
        var item = new AudioTrackItem { Track = track };
        item.Join(_player);
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.IsPlaying);
        _player.StopCommand.Execute();
        station.Refuses = true;
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.HasFailed);
        Assert.That(item.CannotBeRead, Is.True);

        station.Refuses = false;
        _player.PlayPauseCommand.Execute();

        Assert.That(_player.HasFailed, Is.False);
        RenderInTimeUntil(() => _player.IsPlaying);
        Assert.That(item.CannotBeRead, Is.False);
        Assert.That(_player.HasFailed, Is.False);
    }

    // A tab come back to: a new player over the playback, which went on playing the station, shows it as it plays - its
    // name, its song - and does not connect to it again.
    [Test]
    public void AStationPlayingTakenUp_IsNotConnectedToAgain()
    {
        using var station = new StationServer();
        var track = new AudioTrack(station.Address, "My Radio");
        _player.Tracks.Add(track);
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.IsPlaying && _player.StreamTitle != null);
        var info = _playback.Info;
        _player.Playback = null;

        var shown = new AudioPlayer { Tracks = _player.Tracks, Playback = _playback, CurrentTrack = track };

        Assert.That(shown.IsPlaying, Is.True);
        Assert.That(shown.IsLive, Is.True);
        Assert.That(shown.TrackTitle, Is.EqualTo("My Radio"));
        Assert.That(shown.StreamTitle, Is.EqualTo("Artist - Song"));
        Assert.That(shown.Info, Is.SameAs(info));
        Assert.That(_playback.Info, Is.SameAs(info), "not opened again");
    }

    // One that did not answer is not taken up with what went wrong: it is connected to anew, and plays once it answers.
    [Test]
    public void AStationThatDidNotAnswer_IsNotTakenUp_ButConnectedToAgain()
    {
        using var station = new StationServer { Refuses = true };
        var track = new AudioTrack(station.Address, "My station");
        _player.Tracks.Add(track);
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.HasFailed);
        _player.Playback = null;
        station.Refuses = false;

        var shown = new AudioPlayer { Tracks = _player.Tracks, Playback = _playback, CurrentTrack = track };
        Assert.That(shown.HasFailed, Is.False);
        Assert.That(_playback.Problem, Is.EqualTo(AudioPlaybackProblem.None), "opened anew");

        shown.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => shown.IsPlaying);
    }

    // Shown again while it was read, a station is read again.
    [Test]
    public void AStationReadAsThePlayerLeftTheTree_IsReadWhenItIsBack()
    {
        using var station = new StationServer { SendsNothing = true };
        var player = new DetachablePlayer { Playback = _playback };
        var track = new AudioTrack(station.Address);
        player.Tracks.Add(track);
        var item = new AudioTrackItem { Track = track };
        item.Join(player);

        player.Detach();
        player.Attach();
        station.SendsNothing = false;

        RunUntil(() => item.Codec != null);
        Assert.That(item.Title, Is.EqualTo("Test Radio"));
    }

    // Asked for its waveform, a station has none.
    [Test]
    public void AStation_HasNoWaveform()
    {
        using var station = new StationServer();
        _player.Source = station.Address.ToString();
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.Info != null);

        _player.ShowsWaveform = true;

        Assert.That(_player.Peaks, Is.Null);
    }

    [Test]
    public void AnAacStation_IsSaid()
    {
        using var station = new StationServer { ContentType = "audio/aac" };
        _player.Tracks.Add(new AudioTrack(station.Address));

        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.HasFailed);

        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Aac));
    }

    // A file that can not be played says no problem of a station's.
    [Test]
    public void AFileThatCanNotBePlayed_HasNoProblemOfAStation()
    {
        using var station = new StationServer { ContentType = "audio/aac" };
        _player.Tracks.Add(new AudioTrack(station.Address));
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.HasFailed);
        var broken = new AudioTrack(new SoundMemoryStorage([1, 2, 3, 4]), "broken");
        _player.Tracks.Add(broken);

        _player.CurrentTrack = broken;

        Assert.That(_player.FailedTrack, Is.SameAs(broken));
        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.None));
    }

    // Dropped, it is connected to again while what came plays on: the try it is at is said, then that it is back. Not
    // listed: a listed station is read for its row by a connection of its own, which the drop could take.
    [Test]
    public void AStationThatDrops_IsConnectedToAgain()
    {
        using var station = new StationServer { DropAfter = 30000, Drops = 1 };
        _player.Source = station.Address.ToString();

        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _player.IsReconnecting);

        Assert.That(_player.ReconnectAttempt, Is.EqualTo(1));
        Assert.That(_player.ReconnectAttempts, Is.EqualTo(5));
        Assert.That(_player.IsPlaying, Is.True);
        RenderInTimeUntil(() => !_player.IsReconnecting);
        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_player.HasFailed, Is.False);
    }

    // However long it was listened to: a station has no beginning to go back to.
    [Test]
    public void PreviousOnAStation_PlaysTheTrackBefore()
    {
        using var station = new StationServer();
        var file = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(1, title: "one")), "one");
        var live = new AudioTrack(station.Address);
        _player.Tracks.Add(file);
        _player.Tracks.Add(live);
        _player.CurrentTrack = live;
        _player.PlayPauseCommand.Execute();
        RenderInTimeUntil(() => _playback.Position > TimeSpan.FromSeconds(3.2));
        // Paused, the player is told where it is: past the seconds a file goes back to its beginning in.
        _player.PlayPauseCommand.Execute();
        _context.Run();
        Assert.That(_player.Position, Is.GreaterThan(TimeSpan.FromSeconds(3)));

        _player.PreviousCommand.Execute();

        Assert.That(_player.CurrentTrack, Is.SameAs(file));
        Assert.That(_player.IsLive, Is.False);
    }

    [Test]
    public void AnAddressSource_IsAStation()
    {
        var address = new Uri("http://127.0.0.1:1/stream");

        _player.Source = address.ToString();

        Assert.That(_player.CurrentTrack.IsLive, Is.True);
        Assert.That(_player.CurrentTrack.Address, Is.EqualTo(address));
        Assert.That(_player.CurrentTrack.Storage, Is.Null);
    }

    [Test]
    public void AStation_IsAtAnHttpAddress()
    {
        Assert.Throws<ArgumentException>(() => _ = new AudioTrack(new Uri("ftp://example.com/stream")));
        Assert.That(new AudioTrack(new Uri("https://example.com/stream")).Name, Is.EqualTo("example.com"));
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

    // Blocks of 10 ms, no faster than they play: a station is not played ahead of what came.
    private void RenderInTimeUntil(Func<bool> condition)
    {
        var block = new float[2 * 480];
        var clock = Stopwatch.StartNew();
        while (!condition() && clock.Elapsed < Patience)
        {
            _engine.Render(block, AudioFormat.Default);
            _ = _playback.State;
            _context.Run();
            Thread.Sleep(5);
        }

        Assert.That(condition(), Is.True);
    }
}
