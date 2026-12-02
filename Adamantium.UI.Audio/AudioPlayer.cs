using Adamantium.Core.Collections;
using Adamantium.MVVM;
using Adamantium.Pulsar;
using Adamantium.UI.Audio.Themes;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Audio;

/// <summary>Plays sound files - WAV, FLAC, MP3, Ogg Vorbis, Opus - and internet radio stations one after another from its
/// <see cref="Tracks"/>: play and pause, stop, the previous and the next, repeat and shuffle, the position and the volume;
/// what plays - title, format, time - with its spectrum, and its waveform where <see cref="ShowsWaveform"/>; of a station,
/// its song, how long it is listened to and what is buffered. The theme draws it in one of four
/// looks (<see cref="View"/>), each of its parts a template property an application may set: the display, the buttons,
/// the position, a row of the list. It plays through its own <see cref="AudioPlayback"/> while it is shown, to the
/// default device, unless it is given one.</summary>
public partial class AudioPlayer : Control
{
    public static readonly AdamantiumProperty ViewProperty = AdamantiumProperty.Register(nameof(View),
        typeof(AudioPlayerView), typeof(AudioPlayer), new PropertyMetadata(AudioPlayerView.Full));

    public static readonly AdamantiumProperty TracksProperty = AdamantiumProperty.Register(nameof(Tracks),
        typeof(TrackingCollection<AudioTrack>), typeof(AudioPlayer), new PropertyMetadata(null, OnTracksChanged));

    public static readonly AdamantiumProperty CurrentTrackProperty = AdamantiumProperty.Register(nameof(CurrentTrack),
        typeof(AudioTrack), typeof(AudioPlayer),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnCurrentTrackChanged));

    public static readonly AdamantiumProperty SourceProperty = AdamantiumProperty.Register(nameof(Source),
        typeof(string), typeof(AudioPlayer), new PropertyMetadata(null, OnSourceChanged));

    public static readonly AdamantiumProperty StateProperty = AdamantiumProperty.RegisterReadOnly(nameof(State),
        typeof(AudioPlaybackState), typeof(AudioPlayer), new PropertyMetadata(AudioPlaybackState.Stopped));

    public static readonly AdamantiumProperty IsPlayingProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsPlaying),
        typeof(bool), typeof(AudioPlayer), new PropertyMetadata(false));

    public static readonly AdamantiumProperty PositionProperty = AdamantiumProperty.Register(nameof(Position),
        typeof(TimeSpan), typeof(AudioPlayer),
        new PropertyMetadata(TimeSpan.Zero, PropertyMetadataOptions.BindsTwoWayByDefault, OnPositionChanged));

    public static readonly AdamantiumProperty DurationProperty = AdamantiumProperty.RegisterReadOnly(nameof(Duration),
        typeof(TimeSpan), typeof(AudioPlayer), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty RemainingProperty = AdamantiumProperty.RegisterReadOnly(nameof(Remaining),
        typeof(TimeSpan), typeof(AudioPlayer), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty VolumeProperty = AdamantiumProperty.Register(nameof(Volume),
        typeof(double), typeof(AudioPlayer),
        new PropertyMetadata(0.5, PropertyMetadataOptions.BindsTwoWayByDefault, OnVolumeChanged));

    public static readonly AdamantiumProperty RepeatProperty = AdamantiumProperty.Register(nameof(Repeat),
        typeof(AudioRepeat), typeof(AudioPlayer),
        new PropertyMetadata(AudioRepeat.Off, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty IsShuffledProperty = AdamantiumProperty.Register(nameof(IsShuffled),
        typeof(bool), typeof(AudioPlayer),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnIsShuffledChanged));

    public static readonly AdamantiumProperty ShowsWaveformProperty = AdamantiumProperty.Register(nameof(ShowsWaveform),
        typeof(bool), typeof(AudioPlayer), new PropertyMetadata(false, OnShowsWaveformChanged));

    public static readonly AdamantiumProperty WaveformHeightProperty = AdamantiumProperty.Register(
        nameof(WaveformHeight), typeof(double), typeof(AudioPlayer), new PropertyMetadata(48.0));

    public static readonly AdamantiumProperty ListHeightProperty = AdamantiumProperty.Register(nameof(ListHeight),
        typeof(double), typeof(AudioPlayer),
        new PropertyMetadata(240.0, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty ShowsRemainingProperty = AdamantiumProperty.Register(nameof(ShowsRemaining),
        typeof(bool), typeof(AudioPlayer), new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty PlaybackProperty = AdamantiumProperty.Register(nameof(Playback),
        typeof(AudioPlayback), typeof(AudioPlayer), new PropertyMetadata(null, OnPlaybackChanged));

    public static readonly AdamantiumProperty TrackCountProperty = AdamantiumProperty.RegisterReadOnly(nameof(TrackCount),
        typeof(int), typeof(AudioPlayer), new PropertyMetadata(0));

    public static readonly AdamantiumProperty TotalDurationProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(TotalDuration), typeof(TimeSpan), typeof(AudioPlayer), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty InfoProperty = AdamantiumProperty.RegisterReadOnly(nameof(Info),
        typeof(SoundInfo), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PeaksProperty = AdamantiumProperty.RegisterReadOnly(nameof(Peaks),
        typeof(SoundWaveform), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty FailedTrackProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(FailedTrack), typeof(AudioTrack), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TrackTitleProperty = AdamantiumProperty.RegisterReadOnly(nameof(TrackTitle),
        typeof(string), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty FailedTrackTitleProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(FailedTrackTitle), typeof(string), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty HasFailedProperty = AdamantiumProperty.Register(nameof(HasFailed),
        typeof(bool), typeof(AudioPlayer),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty ProblemProperty = AdamantiumProperty.RegisterReadOnly(nameof(Problem),
        typeof(AudioPlaybackProblem), typeof(AudioPlayer), new PropertyMetadata(AudioPlaybackProblem.None));

    public static readonly AdamantiumProperty IsLiveProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsLive),
        typeof(bool), typeof(AudioPlayer), new PropertyMetadata(false));

    public static readonly AdamantiumProperty StreamTitleProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(StreamTitle), typeof(string), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty BufferedProperty = AdamantiumProperty.RegisterReadOnly(nameof(Buffered),
        typeof(TimeSpan), typeof(AudioPlayer), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty IsReconnectingProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsReconnecting), typeof(bool), typeof(AudioPlayer), new PropertyMetadata(false));

    public static readonly AdamantiumProperty ReconnectAttemptProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ReconnectAttempt), typeof(int), typeof(AudioPlayer), new PropertyMetadata(0));

    public static readonly AdamantiumProperty ReconnectAttemptsProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ReconnectAttempts), typeof(int), typeof(AudioPlayer), new PropertyMetadata(0));

    public static readonly AdamantiumProperty StationCountProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(StationCount), typeof(int), typeof(AudioPlayer), new PropertyMetadata(0));

    public static readonly AdamantiumProperty DisplayTemplateProperty = AdamantiumProperty.Register(
        nameof(DisplayTemplate), typeof(DataTemplate), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TransportTemplateProperty = AdamantiumProperty.Register(
        nameof(TransportTemplate), typeof(DataTemplate), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PositionTemplateProperty = AdamantiumProperty.Register(
        nameof(PositionTemplate), typeof(DataTemplate), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TrackTemplateProperty = AdamantiumProperty.Register(
        nameof(TrackTemplate), typeof(DataTemplate), typeof(AudioPlayer), new PropertyMetadata(null));

    // The buttons' commands: properties of the player, as its template binds them.
    public static readonly AdamantiumProperty PlayPauseCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PlayPauseCommand), typeof(AdamantiumCommand), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty StopCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(StopCommand), typeof(AdamantiumCommand), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PreviousCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PreviousCommand), typeof(AdamantiumCommand), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty NextCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(NextCommand), typeof(AdamantiumCommand), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty RepeatCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(RepeatCommand), typeof(AdamantiumCommand), typeof(AudioPlayer), new PropertyMetadata(null));

    public static readonly AdamantiumProperty RemoveTrackCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(RemoveTrackCommand), typeof(AdamantiumCommand<AudioTrack>), typeof(AudioPlayer), new PropertyMetadata(null));

    /// <summary>The least the list's grip leaves it: a row and a half.</summary>
    public const double MinListHeight = 56;

    // The list's grip, and the list's height as its drag began.
    private Thumb _listGrip;
    private double _listHeightAtGrip;

    static AudioPlayer()
    {
        AddStyleSetToThemes<AudioPlayerStyleSet>();
    }

    public AudioPlayer()
    {
        SetReadOnlyValue(PlayPauseCommandProperty,
            new AdamantiumCommand(PlayOrPause, () => CurrentTrack != null || Tracks is { Count: > 0 }));
        SetReadOnlyValue(StopCommandProperty, new AdamantiumCommand(Stop, () => State != AudioPlaybackState.Stopped));
        // A station has no beginning to go back to: with none before it, previous does nothing.
        SetReadOnlyValue(PreviousCommandProperty, new AdamantiumCommand(PlayPrevious,
            () => CurrentTrack != null && (!IsLive || TrackBefore(CurrentTrack) != null)));
        SetReadOnlyValue(NextCommandProperty,
            new AdamantiumCommand(PlayNext, () => TrackAfter(CurrentTrack, wraps: true) != null));
        SetReadOnlyValue(RepeatCommandProperty, new AdamantiumCommand(RepeatOther, () => !IsLive));
        SetReadOnlyValue(RemoveTrackCommandProperty, new AdamantiumCommand<AudioTrack>(RemoveTrack, IsListed));
        SetCurrentValue(TracksProperty, new TrackingCollection<AudioTrack>());
    }

    public AudioPlayerView View
    {
        get => GetValue<AudioPlayerView>(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>The list, played in its order unless <see cref="IsShuffled"/>; what each is is read once listed.</summary>
    public TrackingCollection<AudioTrack> Tracks
    {
        get => GetValue<TrackingCollection<AudioTrack>>(TracksProperty);
        set => SetValue(TracksProperty, value);
    }

    /// <summary>What plays, or will once played; choosing another plays it, if one was playing.</summary>
    public AudioTrack CurrentTrack
    {
        get => GetValue<AudioTrack>(CurrentTrackProperty);
        set => SetValue(CurrentTrackProperty, value);
    }

    /// <summary>One file to play, without a list: the <see cref="CurrentTrack"/>. An http or https address is a station's.
    /// </summary>
    public string Source
    {
        get => GetValue<string>(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public AudioPlaybackState State
    {
        get => GetValue<AudioPlaybackState>(StateProperty);
        private set => SetReadOnlyValue(StateProperty, value);
    }

    public bool IsPlaying
    {
        get => GetValue<bool>(IsPlayingProperty);
        private set => SetReadOnlyValue(IsPlayingProperty, value);
    }

    /// <summary>Where in the track it is; set, it goes there.</summary>
    public TimeSpan Position
    {
        get => GetValue<TimeSpan>(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public TimeSpan Duration
    {
        get => GetValue<TimeSpan>(DurationProperty);
        private set => SetReadOnlyValue(DurationProperty, value);
    }

    public TimeSpan Remaining
    {
        get => GetValue<TimeSpan>(RemainingProperty);
        private set => SetReadOnlyValue(RemainingProperty, value);
    }

    /// <summary>0 is silence, 1 as it is; half to begin with.</summary>
    public double Volume
    {
        get => GetValue<double>(VolumeProperty);
        set => SetValue(VolumeProperty, value);
    }

    public AudioRepeat Repeat
    {
        get => GetValue<AudioRepeat>(RepeatProperty);
        set => SetValue(RepeatProperty, value);
    }

    /// <summary>The list played in an order of chance, each track once.</summary>
    public bool IsShuffled
    {
        get => GetValue<bool>(IsShuffledProperty);
        set => SetValue(IsShuffledProperty, value);
    }

    /// <summary>The position drawn over the track's waveform, read in the background as each track opens.</summary>
    public bool ShowsWaveform
    {
        get => GetValue<bool>(ShowsWaveformProperty);
        set => SetValue(ShowsWaveformProperty, value);
    }

    /// <summary>How high the waveform is drawn; the theme sets it for each look.</summary>
    public double WaveformHeight
    {
        get => GetValue<double>(WaveformHeightProperty);
        set => SetValue(WaveformHeightProperty, value);
    }

    /// <summary>How high the list is; a longer one scrolls. Its grip, dragged, changes it, no less than
    /// <see cref="MinListHeight"/>. Default 240.</summary>
    public double ListHeight
    {
        get => GetValue<double>(ListHeightProperty);
        set => SetValue(ListHeightProperty, value);
    }

    /// <summary>The display's time is what is left, not what was played.</summary>
    public bool ShowsRemaining
    {
        get => GetValue<bool>(ShowsRemainingProperty);
        set => SetValue(ShowsRemainingProperty, value);
    }

    /// <summary>What it plays through: its own while shown, to the default device, unless the application gives one,
    /// which it then does not dispose. One given goes on playing while the player is not shown - a tab left -, and a
    /// player shown over it with the track it has open takes that track up where it is, not from its beginning.
    /// </summary>
    public AudioPlayback Playback
    {
        get => GetValue<AudioPlayback>(PlaybackProperty);
        set => SetValue(PlaybackProperty, value);
    }

    /// <summary>How many tracks the list has.</summary>
    public int TrackCount
    {
        get => GetValue<int>(TrackCountProperty);
        private set => SetReadOnlyValue(TrackCountProperty, value);
    }

    /// <summary>Of all the tracks whose length is read so far.</summary>
    public TimeSpan TotalDuration
    {
        get => GetValue<TimeSpan>(TotalDurationProperty);
        private set => SetReadOnlyValue(TotalDurationProperty, value);
    }

    /// <summary>Of the track open; null while none is.</summary>
    public SoundInfo Info
    {
        get => GetValue<SoundInfo>(InfoProperty);
        private set => SetReadOnlyValue(InfoProperty, value);
    }

    /// <summary>The waveform of the track open, where <see cref="ShowsWaveform"/>.</summary>
    public SoundWaveform Peaks
    {
        get => GetValue<SoundWaveform>(PeaksProperty);
        private set => SetReadOnlyValue(PeaksProperty, value);
    }

    /// <summary>The track that could not be played, while <see cref="HasFailed"/>.</summary>
    public AudioTrack FailedTrack
    {
        get => GetValue<AudioTrack>(FailedTrackProperty);
        private set => SetReadOnlyValue(FailedTrackProperty, value);
    }

    /// <summary>The current track's title, of its tags once read; its name until then. Null while there is none.</summary>
    public string TrackTitle
    {
        get => GetValue<string>(TrackTitleProperty);
        private set => SetReadOnlyValue(TrackTitleProperty, value);
    }

    /// <summary>The title of <see cref="FailedTrack"/>, as <see cref="TrackTitle"/> is the current one's.</summary>
    public string FailedTrackTitle
    {
        get => GetValue<string>(FailedTrackTitleProperty);
        private set => SetReadOnlyValue(FailedTrackTitleProperty, value);
    }

    /// <summary>A track could not be played: the theme says so until this is cleared, as closing what says it does.
    /// </summary>
    public bool HasFailed
    {
        get => GetValue<bool>(HasFailedProperty);
        set => SetValue(HasFailedProperty, value);
    }

    /// <summary>Why <see cref="FailedTrack"/>, a station, did not play, or stopped by itself; none of a file.</summary>
    public AudioPlaybackProblem Problem
    {
        get => GetValue<AudioPlaybackProblem>(ProblemProperty);
        private set => SetReadOnlyValue(ProblemProperty, value);
    }

    /// <summary>The current track is a station: of no length and no position, it is listened to as it comes.</summary>
    public bool IsLive
    {
        get => GetValue<bool>(IsLiveProperty);
        private set => SetReadOnlyValue(IsLiveProperty, value);
    }

    /// <summary>What the station says plays now; null of a file, and until the station says.</summary>
    public string StreamTitle
    {
        get => GetValue<string>(StreamTitleProperty);
        private set => SetReadOnlyValue(StreamTitleProperty, value);
    }

    /// <summary>Of a station, what came and was not played yet: what plays on through a drop.</summary>
    public TimeSpan Buffered
    {
        get => GetValue<TimeSpan>(BufferedProperty);
        private set => SetReadOnlyValue(BufferedProperty, value);
    }

    /// <summary>The station dropped, and is connected to again while what came plays on.</summary>
    public bool IsReconnecting
    {
        get => GetValue<bool>(IsReconnectingProperty);
        private set => SetReadOnlyValue(IsReconnectingProperty, value);
    }

    /// <summary>The try of connecting again it is at, from 1 to <see cref="ReconnectAttempts"/>; 0 while connected.
    /// </summary>
    public int ReconnectAttempt
    {
        get => GetValue<int>(ReconnectAttemptProperty);
        private set => SetReadOnlyValue(ReconnectAttemptProperty, value);
    }

    /// <summary>How many times a station that dropped is connected to again before it is given up.</summary>
    public int ReconnectAttempts
    {
        get => GetValue<int>(ReconnectAttemptsProperty);
        private set => SetReadOnlyValue(ReconnectAttemptsProperty, value);
    }

    /// <summary>How many of the list are stations.</summary>
    public int StationCount
    {
        get => GetValue<int>(StationCountProperty);
        private set => SetReadOnlyValue(StationCountProperty, value);
    }

    /// <summary>What plays: title, format, time, spectrum.</summary>
    public DataTemplate DisplayTemplate
    {
        get => GetValue<DataTemplate>(DisplayTemplateProperty);
        set => SetValue(DisplayTemplateProperty, value);
    }

    /// <summary>The buttons and the volume.</summary>
    public DataTemplate TransportTemplate
    {
        get => GetValue<DataTemplate>(TransportTemplateProperty);
        set => SetValue(TransportTemplateProperty, value);
    }

    /// <summary>The position: a slider, over the waveform where it is shown.</summary>
    public DataTemplate PositionTemplate
    {
        get => GetValue<DataTemplate>(PositionTemplateProperty);
        set => SetValue(PositionTemplateProperty, value);
    }

    /// <summary>A row of the list, of an <see cref="AudioTrack"/>.</summary>
    public DataTemplate TrackTemplate
    {
        get => GetValue<DataTemplate>(TrackTemplateProperty);
        set => SetValue(TrackTemplateProperty, value);
    }

    /// <summary>Plays, or pauses what plays; with nothing chosen, the first of the list.</summary>
    public AdamantiumCommand PlayPauseCommand => GetValue<AdamantiumCommand>(PlayPauseCommandProperty);

    public AdamantiumCommand StopCommand => GetValue<AdamantiumCommand>(StopCommandProperty);

    /// <summary>The previous track; within the first seconds of one, the same from its beginning.</summary>
    public AdamantiumCommand PreviousCommand => GetValue<AdamantiumCommand>(PreviousCommandProperty);

    public AdamantiumCommand NextCommand => GetValue<AdamantiumCommand>(NextCommandProperty);

    /// <summary>Repeat: off, then the list, then the track.</summary>
    public AdamantiumCommand RepeatCommand => GetValue<AdamantiumCommand>(RepeatCommandProperty);

    /// <summary>Takes the track it is given off <see cref="Tracks"/>; a row's "−" binds to it.</summary>
    public AdamantiumCommand<AudioTrack> RemoveTrackCommand =>
        GetValue<AdamantiumCommand<AudioTrack>>(RemoveTrackCommandProperty);

    protected override AutomationPeer OnCreateAutomationPeer() => new GroupAutomationPeer(this);

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (_listGrip != null)
        {
            _listGrip.DragStarted -= OnListGripStarted;
            _listGrip.DragDelta -= OnListGripMoved;
        }

        _listGrip = GetTemplateChild("PART_ListGrip") as Thumb;
        if (_listGrip != null)
        {
            _listGrip.DragStarted += OnListGripStarted;
            _listGrip.DragDelta += OnListGripMoved;
        }
    }

    private void OnListGripStarted(object sender, DragStartedEventArgs e) => _listHeightAtGrip = ListHeight;

    // The change is from where the drag began.
    private void OnListGripMoved(object sender, DragEventArgs e) =>
        SetCurrentValue(ListHeightProperty, Math.Max(MinListHeight, _listHeightAtGrip + e.Change.Y));

    // Delete on a row of the list takes its track off, as players do.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        const InputModifiers held = InputModifiers.LeftControl | InputModifiers.RightControl | InputModifiers.LeftShift |
                                    InputModifiers.RightShift | InputModifiers.LeftAlt | InputModifiers.RightAlt;
        if (e.Handled || e.Key != Key.Delete || (e.Modifiers & held) != 0)
        {
            return;
        }

        if (TrackOfRow(e.OriginalSource as IUIComponent) is { } track && RemoveTrackCommand.CanExecute(track))
        {
            RemoveTrackCommand.Execute(track);
            e.Handled = true;
        }
    }

    // A double click on a row plays its track, from its beginning, as players do. Seen before the row takes the press.
    protected override void OnPreviewPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPreviewPointerPressed(e);
        if (e.ClickCount == 2 && e.ChangedButton == MouseButtons.Left &&
            TrackOfRow(e.OriginalSource as IUIComponent) is { } track && !CannotRead(track))
        {
            Choose(track, plays: true);
        }
    }

    private AudioTrack TrackOfRow(IUIComponent source)
    {
        for (var at = source; at != null && at != this; at = at.VisualParent)
        {
            if (at is ListBoxItem { Content: AudioTrack track })
            {
                return track;
            }
        }

        return null;
    }
}
