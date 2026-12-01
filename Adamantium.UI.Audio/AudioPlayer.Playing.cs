using System.Collections.Specialized;
using Adamantium.Core.Collections;
using Adamantium.Pulsar;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Audio;

// What the player changes of itself it sets as its current value: a binding of the application's stays.
public partial class AudioPlayer
{
    private const int WaveformParts = 2048;
    // Stations read at once at most: a long list of them opens no more connections than these.
    private const int StationsReadAtOnce = 3;
    // Within these of a track's beginning, "previous" is the track before; after them, its own beginning.
    private static readonly TimeSpan RestartAfter = TimeSpan.FromSeconds(3);

    // Where it is told what was read: the thread it was made on, or else the one it is shown on.
    private SynchronizationContext _context = SynchronizationContext.Current;
    // Queued to be read, not read yet: queued once.
    private readonly HashSet<AudioTrack> _beingRead = [];
    private bool _isShown;
    private readonly Random _random = new();
    // What it read of each track - those listed and the current one -, those it could not, the places in the list: kept
    // here, told to the items that show them.
    private readonly Dictionary<AudioTrack, SoundInfo> _infos = [];
    private readonly HashSet<AudioTrack> _unreadable = [];
    private readonly Dictionary<AudioTrack, int> _numbers = [];
    // How many times each is listed: its length counts as many times in the length of all.
    private readonly Dictionary<AudioTrack, int> _listed = [];
    private readonly HashSet<AudioTrackItem> _items = [];
    private TrackingCollection<AudioTrack> _watchedTracks;
    private AudioPlayback _watchedPlayback;
    // Made by the player for itself, and disposed by it.
    private AudioPlayback _own;
    private CancellationTokenSource _waveformReading;
    // The tracks' info, read one after another.
    private Task _infoReading = Task.CompletedTask;
    private List<AudioTrack> _shuffled = [];
    // The stations listed, read apart from the files - a station that does not answer keeps no file waiting -, a few at
    // once, until the player leaves the tree.
    private CancellationTokenSource _stationReading = new();
    private readonly SemaphoreSlim _stationReads = new(StationsReadAtOnce);
    // The station the list went on to as a track ended: one that turns out not to answer is passed by too.
    private AudioTrack _passedOnTo;
    // The current track taken off the list plays on; the list goes on from its neighbours there, while they are listed.
    private bool _isCurrentTakenOff;
    private AudioTrack _takenOffBefore;
    private AudioTrack _takenOffAfter;
    // The track whose end the playback may tell: the one played, while it is still the current one.
    private AudioTrack _played;
    // The track open in the playback. A station's info comes once it connected: this, not Info, says one is open.
    private AudioTrack _open;
    // The station's problem said last: said once, until it is opened or played again.
    private AudioPlaybackProblem _toldProblem;
    // Out of the tree it is told nothing: neither of the list nor of the playback, which may outlive it.
    private bool _isListening = true;
    private bool _playsChosen;
    private bool _isTelling;
    private bool _isTicking;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isShown = true;
        _context ??= SynchronizationContext.Current;
        if (_stationReading.IsCancellationRequested)
        {
            _stationReading = new CancellationTokenSource();
        }

        // Its own playback is made when shown, its device running: the first play is heard at once.
        PlaybackToUse();
        if (!_isListening)
        {
            _isListening = true;
            Listen(Tracks);
            Listen(Playback);
            Shuffle();
            // The list may have changed while it was told nothing.
            TellList();
            ForgetUnlisted();
            TellState();
        }

        // What was listed before it was shown, or while it was told nothing.
        ReadInfo(Tracks ?? []);
        Tick();
    }

    /// <summary>It is told no more of the list and the playback; its own playback is let go: the device is not held for
    /// a player not shown.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_own != null && Playback == _own)
        {
            SetCurrentValue(PlaybackProperty, null);
        }

        StopListening();
        _isListening = false;
        _isShown = false;
        _waveformReading?.Cancel();
        _stationReading.Cancel();
    }

    private static void OnTracksChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var player = (AudioPlayer)component;
        if (player._watchedTracks != null)
        {
            player._watchedTracks.CollectionChanged -= player.OnTracksListChanged;
            player._watchedTracks = null;
        }

        if (player._isListening)
        {
            player.Listen(e.NewValue as TrackingCollection<AudioTrack>);
        }

        var current = player.CurrentTrack;
        player.KnowTakenOff(current != null && !player.IsListed(current) &&
                            e.OldValue is TrackingCollection<AudioTrack> old && old.Contains(current), -1);
        player.Shuffle();
        player.TellList();
        player.ForgetUnlisted();
        if (player._isListening)
        {
            player.ReadInfo(player.Tracks ?? []);
        }

        player.TellCommands();
    }

    // Numbered first: a track read is kept only while it is listed.
    private void OnTracksListChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        var current = CurrentTrack;
        if (current == null || IsListed(current))
        {
            KnowTakenOff(false, -1);
        }
        else if (e.OldItems?.Contains(current) == true)
        {
            KnowTakenOff(true, e.Action == NotifyCollectionChangedAction.Remove ? e.OldStartingIndex : -1);
        }

        Shuffle();
        TellList();
        if (e.OldItems != null || e.Action == NotifyCollectionChangedAction.Reset)
        {
            ForgetUnlisted();
        }

        if (e.NewItems != null)
        {
            ReadInfo(e.NewItems.OfType<AudioTrack>());
        }

        TellCommands();
    }

    /// <summary>What it read of the track; null until read, or where it can not be.</summary>
    internal SoundInfo InfoOf(AudioTrack track) =>
        track != null && _infos.TryGetValue(track, out var info) ? info : null;

    /// <summary>It is no sound file, or one that can not be read: it is passed by.</summary>
    internal bool CannotRead(AudioTrack track) => track != null && _unreadable.Contains(track);

    /// <summary>Its place in the list, from 1; 0 out of it.</summary>
    internal int NumberOf(AudioTrack track) => track != null && _numbers.TryGetValue(track, out var number) ? number : 0;

    /// <summary>An item shown in it, told what the player reads from now on.</summary>
    internal void Follow(AudioTrackItem item) => _items.Add(item);

    internal void Unfollow(AudioTrackItem item) => _items.Remove(item);

    // Each track's number, how many there are, and how long all are; every item is told its number.
    private void TellList()
    {
        _numbers.Clear();
        _listed.Clear();
        var number = 0;
        var stations = 0;
        var total = TimeSpan.Zero;
        foreach (var track in Tracks ?? [])
        {
            _numbers[track] = ++number;
            _listed[track] = _listed.GetValueOrDefault(track) + 1;
            total += InfoOf(track)?.Duration ?? TimeSpan.Zero;
            stations += track.IsLive ? 1 : 0;
        }

        TrackCount = number;
        StationCount = stations;
        TotalDuration = total;
        TellItems(null);
    }

    // The items of the track, or all of them.
    private void TellItems(AudioTrack track)
    {
        foreach (var item in _items)
        {
            if (track == null || item.Track == track)
            {
                item.Show();
            }
        }
    }

    private void TellTitles()
    {
        TrackTitle = TitleOf(CurrentTrack);
        FailedTrackTitle = TitleOf(FailedTrack);
    }

    /// <summary>Of a file, the title of its tags; of a station, the name it was given, or else the one it says - the song
    /// of an Ogg station's tags is its <see cref="StreamTitle"/>. Its name until read; null of none.</summary>
    internal string TitleOf(AudioTrack track) => track switch
    {
        null => null,
        { IsLive: true, IsNamed: true } => track.Name,
        { IsLive: true } => InfoOf(track)?.Station ?? track.Name,
        _ => InfoOf(track)?.Tags.Title ?? track.Name,
    };

    // Read of the track: kept, its items, the length of all and the titles told. One that could not be read before - a
    // file locked then - is readable from now on.
    private void Know(AudioTrack track, SoundInfo info)
    {
        var wasUnreadable = _unreadable.Remove(track);
        if (!_infos.TryAdd(track, info))
        {
            if (wasUnreadable)
            {
                TellItems(track);
            }

            return;
        }

        if (_listed.TryGetValue(track, out var times))
        {
            TotalDuration += info.Duration * times;
        }

        TellItems(track);
        TellTitles();
    }

    private void KnowUnreadable(AudioTrack track)
    {
        if (_unreadable.Add(track))
        {
            TellItems(track);
        }
    }

    // What was read of the tracks no longer listed, nor current: nothing is kept for them.
    private void ForgetUnlisted()
    {
        foreach (var track in _infos.Keys.Where(IsForgotten).ToList())
        {
            _infos.Remove(track);
        }

        _unreadable.RemoveWhere(IsForgotten);
    }

    // Off the list now, and on it until now: numbered still, where the list is told after whoever dropped it.
    private bool WasJustTakenOff(AudioTrack track) =>
        !IsListed(track) && (_isCurrentTakenOff || _numbers.ContainsKey(track));

    private bool IsForgotten(AudioTrack track) =>
        !_numbers.ContainsKey(track) && track != CurrentTrack && track != FailedTrack;

    private static void OnCurrentTrackChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var player = (AudioPlayer)component;
        // The list dropping its choice of the track just taken off chooses nothing: that track plays on.
        if (e.NewValue == null && e.OldValue is AudioTrack dropped && player.WasJustTakenOff(dropped))
        {
            // Chosen back, it is the same track: where the list goes on from stays.
            var before = player._takenOffBefore;
            var after = player._takenOffAfter;
            player.SetCurrentValue(CurrentTrackProperty, dropped);
            player._isCurrentTakenOff = true;
            player._takenOffBefore = before;
            player._takenOffAfter = after;
            return;
        }

        if (e.OldValue is AudioTrack old && player.IsForgotten(old))
        {
            player._infos.Remove(old);
            player._unreadable.Remove(old);
        }

        player.TellTitles();
        player.IsLive = e.NewValue is AudioTrack { IsLive: true };
        player._passedOnTo = null;
        player.KnowTakenOff(false, -1);
        var plays = player._playsChosen || player.PlaybackPlays;
        player._playsChosen = false;
        if (player.Open(e.NewValue as AudioTrack) && plays)
        {
            player.TryPlay();
        }

        player.TellState();
    }

    private static void OnSourceChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayer)component).Choose(TrackOf(e.NewValue as string), plays: false);

    // A station of an http or https address; a file of any other.
    private static AudioTrack TrackOf(string source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return null;
        }

        return Uri.TryCreate(source, UriKind.Absolute, out var address) &&
               (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
            ? new AudioTrack(address)
            : new AudioTrack(source);
    }

    private static void OnPositionChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var player = (AudioPlayer)component;
        if (!player._isTelling)
        {
            player.SeekTo((TimeSpan)e.NewValue);
        }
    }

    private static void OnVolumeChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var player = (AudioPlayer)component;
        if (player.Playback is { } playback)
        {
            playback.Volume = VolumeOf((double)e.NewValue);
        }
    }

    private static void OnIsShuffledChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var player = (AudioPlayer)component;
        player.Shuffle();
        player.TellCommands();
    }

    private static void OnShowsWaveformChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((AudioPlayer)component).ReadWaveform();

    private static void OnPlaybackChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var player = (AudioPlayer)component;
        player.StopListening(player._watchedPlayback);
        if (player._own != null && player._own != e.NewValue)
        {
            player._own.Dispose();
            player._own = null;
        }

        if (player._isListening)
        {
            player.Listen(e.NewValue as AudioPlayback);
        }

        // What it has open is not this player's: the track is opened again when played - unless it is the current one,
        // a playback of the application's that went on playing while no player showed it.
        player._waveformReading?.Cancel();
        player._played = null;
        player._open = null;
        player.Info = null;
        player.Peaks = null;
        player.StreamTitle = null;
        if (e.NewValue is AudioPlayback playback && player.CurrentTrack is { } track && HasOpen(playback, track))
        {
            player.TakeOver(track, playback);
            return;
        }

        player.TellState();
    }

    // A station that went wrong is not taken up: it is connected to anew.
    private static bool HasOpen(AudioPlayback playback, AudioTrack track) => track.IsLive
        ? track.Address == playback.Address && playback.Problem == AudioPlaybackProblem.None
        : ReferenceEquals(track.Storage, playback.Storage);

    // The track the playback has open already: shown as it plays, not opened again from its beginning.
    private void TakeOver(AudioTrack track, AudioPlayback playback)
    {
        _open = track;
        _toldProblem = AudioPlaybackProblem.None;
        _played = playback.State is AudioPlaybackState.Playing or AudioPlaybackState.Connecting ? track : null;
        SetCurrentValue(HasFailedProperty, false);
        if (track.IsLive)
        {
            StreamTitle = playback.StreamTitle;
            TellStation();
        }
        else
        {
            Know(track, playback.Info);
            Info = playback.Info;
            ReadWaveform();
        }

        TellState();
        Tick();
    }

    private void OnPlaybackStateChanged(object sender, EventArgs e)
    {
        TellStation();
        TellState();
        Tick();
    }

    private void OnStreamTitleChanged(object sender, EventArgs e) => StreamTitle = Playback?.StreamTitle;

    // Of the station open: what it is, once connected, and why it stopped, once.
    private void TellStation()
    {
        if (_open is not { IsLive: true } station || Playback is not { } playback)
        {
            return;
        }

        var problem = playback.Problem;
        if (playback.Info is { } info && problem == AudioPlaybackProblem.None)
        {
            if (info != Info)
            {
                Info = info;
            }

            // Known even where it was before: one that could not be reached then plays from now on.
            Know(station, info);
        }

        if (problem == _toldProblem)
        {
            return;
        }

        _toldProblem = problem;
        if (problem == AudioPlaybackProblem.None || station != CurrentTrack)
        {
            return;
        }

        // One that is not reached, or sends what does not play, is passed by as a broken file is - and where the list went
        // on to it, the list goes on past it; one that dropped may come back.
        var isBroken = problem is AudioPlaybackProblem.Unreachable or AudioPlaybackProblem.Aac
            or AudioPlaybackProblem.Playlist or AudioPlaybackProblem.NotSound;
        var wasPassedOnTo = station == _passedOnTo;
        StreamTitle = null;
        Fail(station, isBroken, problem);
        if (isBroken && wasPassedOnTo)
        {
            PlayAfter(station);
        }
    }

    // To the next, as Repeat says; one that can not be played is passed by. An end told after another track was chosen
    // is that one's no more.
    private void OnPlaybackEnded(object sender, EventArgs e)
    {
        var ended = _played;
        _played = null;
        if (sender != Playback || ended == null || ended != CurrentTrack)
        {
            return;
        }

        if (Repeat == AudioRepeat.Track)
        {
            TryPlay();
            return;
        }

        PlayAfter(ended);
    }

    // The next that opens after it, as Repeat says; one that can not be played is passed by.
    private void PlayAfter(AudioTrack ended)
    {
        var track = ended;
        for (var tried = 0; tried < Order.Count; tried++)
        {
            track = TrackAfter(track, wraps: Repeat == AudioRepeat.List);
            if (track == null || track == ended)
            {
                break;
            }

            if (!CannotRead(track) && Choose(track, plays: true))
            {
                _passedOnTo = track.IsLive ? track : null;
                return;
            }
        }

        // The list wrapped to the one that ended, or a single track: Repeat list plays it again. One taken off is not.
        if (Repeat == AudioRepeat.List && !CannotRead(ended) && !_isCurrentTakenOff && (track == ended || Order.Count == 0))
        {
            Choose(ended, plays: true);
            return;
        }

        TellPosition();
    }

    // Played by hand, a station the list went on to is the one chosen: one that does not answer is said, not passed by.
    private void PlayOrPause()
    {
        _passedOnTo = null;
        if (CurrentTrack == null)
        {
            Choose(TrackAfter(null, wraps: false), plays: true);
            return;
        }

        // A station connecting is not paused: the wait is ended, as by Stop.
        if (Playback is { State: AudioPlaybackState.Connecting })
        {
            Stop();
            return;
        }

        if (PlaybackPlays)
        {
            Playback.Pause();
        }
        else if (IsOpen || Open(CurrentTrack))
        {
            TryPlay();
        }

        TellState();
    }

    // A station stopped says no song: the one it said is over by the time it plays again.
    private void Stop()
    {
        _passedOnTo = null;
        Playback?.Stop();
        if (IsLive)
        {
            StreamTitle = null;
        }

        TellState();
    }

    // A station has no beginning to go back to: the previous is played however long it was listened to.
    private void PlayPrevious()
    {
        var before = TrackBefore(CurrentTrack);
        if (before == null || Position > RestartAfter && !IsLive)
        {
            SeekTo(TimeSpan.Zero);
            return;
        }

        Choose(before, PlaybackPlays);
    }

    private void PlayNext() => Choose(TrackAfter(CurrentTrack, wraps: true), PlaybackPlays);

    // Of the playback itself: what the player was told of it may be on its way still. A station connecting is told to
    // play.
    private bool PlaybackPlays => Playback is { State: AudioPlaybackState.Playing or AudioPlaybackState.Connecting };

    private bool IsOpen => _open != null && _open == CurrentTrack;

    private void RepeatOther() => SetCurrentValue(RepeatProperty, Repeat switch
    {
        AudioRepeat.Off => AudioRepeat.List,
        AudioRepeat.List => AudioRepeat.Track,
        _ => AudioRepeat.Off,
    });

    // Makes it the current one, played where it plays; the same one is played again from its beginning. Whether it
    // opened.
    private bool Choose(AudioTrack track, bool plays)
    {
        if (track == CurrentTrack)
        {
            if (track != null && plays && (IsOpen || Open(track)))
            {
                SeekTo(TimeSpan.Zero);
                TryPlay();
                TellState();
            }

            return IsOpen;
        }

        _playsChosen = plays;
        try
        {
            SetCurrentValue(CurrentTrackProperty, track);
        }
        finally
        {
            _playsChosen = false;
        }

        return IsOpen;
    }

    // Whether it opened; one that could not be is said by HasFailed. A station opens at once, and connects in the
    // background: what it is comes later (TellStation).
    private bool Open(AudioTrack track)
    {
        _waveformReading?.Cancel();
        _played = null;
        _open = null;
        _toldProblem = AudioPlaybackProblem.None;
        Peaks = null;
        StreamTitle = null;
        var playback = track == null ? Playback : PlaybackToUse();
        if (track == null || playback == null)
        {
            playback?.Close();
            Info = null;
            TellState();
            if (track != null)
            {
                // The system has no device output: the track is not to blame.
                Fail(track, isBroken: false);
            }

            return false;
        }

        if (HasOpen(playback, track))
        {
            TakeOver(track, playback);
            return true;
        }

        if (track.IsLive)
        {
            playback.Open(track.Address);
            _open = track;
            Info = null;
            SetCurrentValue(HasFailedProperty, false);
            TellState();
            return true;
        }

        try
        {
            playback.Open(track.Storage);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Info = null;
            TellState();
            Fail(track, isBroken: true);
            return false;
        }

        _open = track;
        Know(track, playback.Info);
        Info = playback.Info;
        SetCurrentValue(HasFailedProperty, false);
        TellState();
        ReadWaveform();
        return true;
    }

    private void TryPlay()
    {
        try
        {
            // A station played again is connected to again: what went wrong before is no more, or is said anew.
            _toldProblem = AudioPlaybackProblem.None;
            if (CurrentTrack is { IsLive: true } && CurrentTrack == FailedTrack)
            {
                SetCurrentValue(HasFailedProperty, false);
            }

            Playback.Play();
            _played = CurrentTrack;
        }
        catch (InvalidOperationException)
        {
            Fail(CurrentTrack, isBroken: false);
        }
    }

    private void SeekTo(TimeSpan position)
    {
        try
        {
            Playback?.Seek(position);
        }
        catch (InvalidOperationException)
        {
            // The engine had no voice to spare: it stopped there.
            Fail(CurrentTrack, isBroken: false);
        }

        TellState();
    }

    // Said by HasFailed; one that is no sound file, or can not be read, is passed by from now on.
    private void Fail(AudioTrack track, bool isBroken, AudioPlaybackProblem problem = AudioPlaybackProblem.None)
    {
        if (track == null)
        {
            return;
        }

        if (isBroken)
        {
            KnowUnreadable(track);
        }

        FailedTrack = track;
        Problem = problem;
        TellTitles();
        SetCurrentValue(HasFailedProperty, true);
    }

    // Its own, made the first time one is needed, where the application gave none; none where the system has no device
    // output.
    private AudioPlayback PlaybackToUse()
    {
        if (Playback is { } given)
        {
            return given;
        }

        try
        {
            _own = new AudioPlayback();
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }

        SetCurrentValue(PlaybackProperty, _own);
        return _own;
    }

    private void Listen(TrackingCollection<AudioTrack> tracks)
    {
        _watchedTracks = tracks;
        if (tracks != null)
        {
            tracks.CollectionChanged += OnTracksListChanged;
        }
    }

    private void Listen(AudioPlayback playback)
    {
        _watchedPlayback = playback;
        if (playback != null)
        {
            playback.StateChanged += OnPlaybackStateChanged;
            playback.Ended += OnPlaybackEnded;
            playback.StreamTitleChanged += OnStreamTitleChanged;
            playback.Volume = VolumeOf(Volume);
        }
    }

    private void StopListening()
    {
        if (_watchedTracks != null)
        {
            _watchedTracks.CollectionChanged -= OnTracksListChanged;
            _watchedTracks = null;
        }

        StopListening(_watchedPlayback);
    }

    private void StopListening(AudioPlayback playback)
    {
        if (playback != null)
        {
            playback.StateChanged -= OnPlaybackStateChanged;
            playback.Ended -= OnPlaybackEnded;
            playback.StreamTitleChanged -= OnStreamTitleChanged;
        }

        _watchedPlayback = null;
    }

    private void ReadWaveform()
    {
        _waveformReading?.Cancel();
        _waveformReading = null;
        // A station has none: it plays as it comes.
        if (!ShowsWaveform || Info == null || Playback == null || IsLive)
        {
            Peaks = null;
            return;
        }

        _waveformReading = new CancellationTokenSource();
        Peaks = Playback.ReadWaveform(WaveformParts, _waveformReading.Token);
    }

    private void ReadInfo(IEnumerable<AudioTrack> tracks)
    {
        foreach (var track in tracks)
        {
            if (_infos.ContainsKey(track) || _unreadable.Contains(track))
            {
                continue;
            }

            // With no thread to be told on, it waits to be shown - the thread it is shown on is one; shown, and none still,
            // it reads a file here: what it keeps is touched on one thread only. A station is not waited for on it.
            if (_context == null)
            {
                if (_isShown && !track.IsLive)
                {
                    ReadInfo(track);
                }

                continue;
            }

            if (!_beingRead.Add(track))
            {
                continue;
            }

            if (track.IsLive)
            {
                var cancellation = _stationReading.Token;
                Task.Run(() => ReadStationAsync(track, cancellation), CancellationToken.None);
            }
            else
            {
                _infoReading = _infoReading.ContinueWith(_ => ReadInfo(track), TaskScheduler.Default);
            }
        }
    }

    // Once one of the few read at once is done.
    private async Task ReadStationAsync(AudioTrack track, CancellationToken cancellation)
    {
        try
        {
            await _stationReads.WaitAsync(cancellation).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Say(track, null, isBroken: false, wasCancelled: true);
            return;
        }

        try
        {
            ReadInfo(track, cancellation);
        }
        finally
        {
            _stationReads.Release();
        }
    }

    // On a thread of the pool. A station is connected to for as long as its first frame takes.
    private void ReadInfo(AudioTrack track, CancellationToken cancellation = default)
    {
        SoundInfo info = null;
        var isBroken = false;
        try
        {
            info = track.IsLive ? SoundInfo.Read(track.Address, cancellation) : SoundInfo.Read(track.Storage);
        }
        catch (Exception e) when (track.IsLive && e is not InvalidDataException)
        {
            // A station not reached - the network down, a server busy, the player gone from the tree - may be reached
            // later: it is not passed by for it.
        }
        catch (Exception)
        {
            // Whatever it was - damaged, taken away, locked, a station sending what does not play - it is passed by, and
            // the next is read.
            isBroken = true;
        }

        Say(track, info, isBroken, cancellation.IsCancellationRequested);
    }

    // On the player's thread, what was read of the track: nothing is kept of one taken off the list meanwhile. A station
    // whose reading was ended as the player left the tree is read again where it is shown by now.
    private void Say(AudioTrack track, SoundInfo info, bool isBroken, bool wasCancelled)
    {
        void Tell()
        {
            _beingRead.Remove(track);
            if (IsForgotten(track))
            {
                return;
            }

            if (info != null)
            {
                Know(track, info);
            }
            else if (isBroken)
            {
                KnowUnreadable(track);
            }
            else if (wasCancelled && _isShown)
            {
                ReadInfo([track]);
            }
        }

        if (_context != null)
        {
            _context.Post(_ => Tell(), null);
        }
        else
        {
            Tell();
        }
    }

    // The shuffled order: the current track first, the others by chance.
    private void Shuffle()
    {
        _shuffled = [];
        if (!IsShuffled || Tracks is not { } tracks)
        {
            return;
        }

        var others = tracks.Where(track => track != CurrentTrack).ToArray();
        _random.Shuffle(others);
        if (CurrentTrack != null && tracks.Contains(CurrentTrack))
        {
            _shuffled.Add(CurrentTrack);
        }

        _shuffled.AddRange(others);
    }

    private IReadOnlyList<AudioTrack> Order => IsShuffled ? _shuffled : Tracks ?? (IReadOnlyList<AudioTrack>)[];

    // Of the list, the one after; the first after none; after the last, the first where it wraps.
    private AudioTrack TrackAfter(AudioTrack track, bool wraps)
    {
        var order = Order;
        if (order.Count == 0)
        {
            return null;
        }

        // The current one taken off the list: the next is the one that took its place.
        if (WasTakenOff(track))
        {
            return IsListed(_takenOffAfter) ? _takenOffAfter : wraps ? order[0] : null;
        }

        var index = track == null ? -1 : IndexOf(order, track);
        return index + 1 < order.Count ? order[index + 1] : wraps ? order[0] : null;
    }

    private AudioTrack TrackBefore(AudioTrack track)
    {
        if (WasTakenOff(track))
        {
            return IsListed(_takenOffBefore) ? _takenOffBefore : null;
        }

        var index = track == null ? -1 : IndexOf(Order, track);
        return index > 0 ? Order[index - 1] : null;
    }

    // Shuffled, the list goes on by chance from its first, as from any track.
    private bool WasTakenOff(AudioTrack track) => _isCurrentTakenOff && track == CurrentTrack && !IsShuffled;

    // Its neighbours are those around the place it was taken off at; none where it went with the whole list.
    private void KnowTakenOff(bool isTakenOff, int wasAt)
    {
        _isCurrentTakenOff = isTakenOff;
        var tracks = Tracks;
        _takenOffBefore = isTakenOff && tracks != null && wasAt > 0 && wasAt <= tracks.Count ? tracks[wasAt - 1] : null;
        _takenOffAfter = isTakenOff && tracks != null && wasAt >= 0 && wasAt < tracks.Count ? tracks[wasAt] : null;
    }

    private static int IndexOf(IReadOnlyList<AudioTrack> order, AudioTrack track)
    {
        for (var index = 0; index < order.Count; index++)
        {
            if (order[index] == track)
            {
                return index;
            }
        }

        return -1;
    }

    private static float VolumeOf(double volume) => (float)Math.Clamp(double.IsFinite(volume) ? volume : 1, 0, 1);

    private void TellState()
    {
        var state = Playback?.State ?? AudioPlaybackState.Stopped;
        State = state;
        IsPlaying = state == AudioPlaybackState.Playing;
        Duration = Playback?.Duration ?? TimeSpan.Zero;
        ReconnectAttempt = Playback?.ReconnectAttempt ?? 0;
        ReconnectAttempts = Playback?.ReconnectAttempts ?? 0;
        IsReconnecting = ReconnectAttempt > 0;
        TellPosition();
        TellCommands();
    }

    // What the playback says, which is not a seek; of a station, what is buffered too.
    private void TellPosition()
    {
        Buffered = Playback?.Buffered ?? TimeSpan.Zero;
        _isTelling = true;
        try
        {
            SetCurrentValue(PositionProperty, Playback?.Position ?? TimeSpan.Zero);
        }
        finally
        {
            _isTelling = false;
        }

        Remaining = Duration > Position ? Duration - Position : TimeSpan.Zero;
    }

    private void RemoveTrack(AudioTrack track) => Tracks.Remove(track);

    private bool IsListed(AudioTrack track) => Tracks?.Contains(track) == true;

    private void TellCommands()
    {
        PlayPauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        PreviousCommand.RaiseCanExecuteChanged();
        NextCommand.RaiseCanExecuteChanged();
        RepeatCommand.RaiseCanExecuteChanged();
        RemoveTrackCommand.RaiseCanExecuteChanged();
    }

    // The position, each frame while it plays; of a station paused, what it buffers meanwhile.
    private void Tick()
    {
        if (_isTicking || !GoesOnTicking)
        {
            return;
        }

        _isTicking = true;
        AnimationManager.AddEndlessTicker(_ =>
        {
            TellPosition();
            var goesOn = GoesOnTicking;
            _isTicking = goesOn;
            return !goesOn;
        });
    }

    private bool GoesOnTicking => IsAttachedToVisualTree &&
        (State == AudioPlaybackState.Playing || IsLive && State == AudioPlaybackState.Paused);
}
