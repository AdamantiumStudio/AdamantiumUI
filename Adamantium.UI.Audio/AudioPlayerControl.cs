using System.Collections.Specialized;
using Adamantium.Core.Collections;
using Adamantium.MVVM;
using Adamantium.Pulsar;
using Adamantium.UI.Audio.Themes;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Audio;

/// <summary>Shows an <see cref="AudioPlayer"/> of the Pulsar engine, which plays sound files - WAV, FLAC, MP3, Ogg Vorbis,
/// Opus - and internet radio stations one after another from its <see cref="Tracks"/>, and gives it what is pressed:
/// play and pause, stop, the previous and the next, repeat and shuffle, the position and the volume; what plays - title,
/// format, time - with its spectrum, and its waveform where <see cref="ShowsWaveform"/>; of a station, its song, how long
/// it is listened to and what is buffered. The theme draws it in one of four looks (<see cref="View"/>), each of its parts
/// a template property an application may set: the display, the buttons, the position, a row of the list. It shows the
/// <see cref="Player"/> it is given - one that outlives it plays on while it is not shown -, or else one of its own,
/// made while it is shown. A row of the list dragged moves to where it is dropped, and files dropped on the list are put
/// in there.</summary>
public partial class AudioPlayerControl : Control
{
    public static readonly AdamantiumProperty ViewProperty = AdamantiumProperty.Register(nameof(View),
        typeof(AudioPlayerView), typeof(AudioPlayerControl), new PropertyMetadata(AudioPlayerView.Full));

    public static readonly AdamantiumProperty PlayerProperty = AdamantiumProperty.Register(nameof(Player),
        typeof(AudioPlayer), typeof(AudioPlayerControl), new PropertyMetadata(null, OnPlayerChanged));

    public static readonly AdamantiumProperty TracksProperty = AdamantiumProperty.Register(nameof(Tracks),
        typeof(TrackingCollection<AudioTrack>), typeof(AudioPlayerControl), new PropertyMetadata(null, OnTracksChanged));

    public static readonly AdamantiumProperty CurrentTrackProperty = AdamantiumProperty.Register(nameof(CurrentTrack),
        typeof(AudioTrack), typeof(AudioPlayerControl),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnCurrentTrackChanged));

    public static readonly AdamantiumProperty SourceProperty = AdamantiumProperty.Register(nameof(Source),
        typeof(string), typeof(AudioPlayerControl), new PropertyMetadata(null, OnSourceChanged));

    public static readonly AdamantiumProperty StateProperty = AdamantiumProperty.RegisterReadOnly(nameof(State),
        typeof(AudioPlaybackState), typeof(AudioPlayerControl), new PropertyMetadata(AudioPlaybackState.Stopped));

    public static readonly AdamantiumProperty IsPlayingProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsPlaying),
        typeof(bool), typeof(AudioPlayerControl), new PropertyMetadata(false));

    public static readonly AdamantiumProperty PositionProperty = AdamantiumProperty.Register(nameof(Position),
        typeof(TimeSpan), typeof(AudioPlayerControl),
        new PropertyMetadata(TimeSpan.Zero, PropertyMetadataOptions.BindsTwoWayByDefault, OnPositionChanged));

    public static readonly AdamantiumProperty DurationProperty = AdamantiumProperty.RegisterReadOnly(nameof(Duration),
        typeof(TimeSpan), typeof(AudioPlayerControl), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty RemainingProperty = AdamantiumProperty.RegisterReadOnly(nameof(Remaining),
        typeof(TimeSpan), typeof(AudioPlayerControl), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty VolumeProperty = AdamantiumProperty.Register(nameof(Volume),
        typeof(double), typeof(AudioPlayerControl),
        new PropertyMetadata(0.5, PropertyMetadataOptions.BindsTwoWayByDefault, OnVolumeChanged));

    public static readonly AdamantiumProperty RepeatProperty = AdamantiumProperty.Register(nameof(Repeat),
        typeof(AudioRepeat), typeof(AudioPlayerControl),
        new PropertyMetadata(AudioRepeat.Off, PropertyMetadataOptions.BindsTwoWayByDefault, OnRepeatChanged));

    public static readonly AdamantiumProperty IsShuffledProperty = AdamantiumProperty.Register(nameof(IsShuffled),
        typeof(bool), typeof(AudioPlayerControl),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnIsShuffledChanged));

    public static readonly AdamantiumProperty ShowsWaveformProperty = AdamantiumProperty.Register(nameof(ShowsWaveform),
        typeof(bool), typeof(AudioPlayerControl), new PropertyMetadata(false, OnShowsWaveformChanged));

    public static readonly AdamantiumProperty WaveformHeightProperty = AdamantiumProperty.Register(
        nameof(WaveformHeight), typeof(double), typeof(AudioPlayerControl), new PropertyMetadata(48.0));

    public static readonly AdamantiumProperty ListHeightProperty = AdamantiumProperty.Register(nameof(ListHeight),
        typeof(double), typeof(AudioPlayerControl),
        new PropertyMetadata(240.0, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty ShowsRemainingProperty = AdamantiumProperty.Register(nameof(ShowsRemaining),
        typeof(bool), typeof(AudioPlayerControl),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty PlaybackProperty = AdamantiumProperty.RegisterReadOnly(nameof(Playback),
        typeof(AudioPlayback), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TrackCountProperty = AdamantiumProperty.RegisterReadOnly(nameof(TrackCount),
        typeof(int), typeof(AudioPlayerControl), new PropertyMetadata(0));

    public static readonly AdamantiumProperty TotalDurationProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(TotalDuration), typeof(TimeSpan), typeof(AudioPlayerControl), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty InfoProperty = AdamantiumProperty.RegisterReadOnly(nameof(Info),
        typeof(SoundInfo), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PeaksProperty = AdamantiumProperty.RegisterReadOnly(nameof(Peaks),
        typeof(SoundWaveform), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty FailedTrackProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(FailedTrack), typeof(AudioTrack), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TrackTitleProperty = AdamantiumProperty.RegisterReadOnly(nameof(TrackTitle),
        typeof(string), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty FailedTrackTitleProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(FailedTrackTitle), typeof(string), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty HasFailedProperty = AdamantiumProperty.Register(nameof(HasFailed),
        typeof(bool), typeof(AudioPlayerControl),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnHasFailedChanged));

    public static readonly AdamantiumProperty ProblemProperty = AdamantiumProperty.RegisterReadOnly(nameof(Problem),
        typeof(AudioPlaybackProblem), typeof(AudioPlayerControl), new PropertyMetadata(AudioPlaybackProblem.None));

    public static readonly AdamantiumProperty IsLiveProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsLive),
        typeof(bool), typeof(AudioPlayerControl), new PropertyMetadata(false));

    public static readonly AdamantiumProperty StreamTitleProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(StreamTitle), typeof(string), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty BufferedProperty = AdamantiumProperty.RegisterReadOnly(nameof(Buffered),
        typeof(TimeSpan), typeof(AudioPlayerControl), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty IsReconnectingProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsReconnecting), typeof(bool), typeof(AudioPlayerControl), new PropertyMetadata(false));

    public static readonly AdamantiumProperty ReconnectAttemptProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ReconnectAttempt), typeof(int), typeof(AudioPlayerControl), new PropertyMetadata(0));

    public static readonly AdamantiumProperty ReconnectAttemptsProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ReconnectAttempts), typeof(int), typeof(AudioPlayerControl), new PropertyMetadata(0));

    public static readonly AdamantiumProperty StationCountProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(StationCount), typeof(int), typeof(AudioPlayerControl), new PropertyMetadata(0));

    public static readonly AdamantiumProperty DisplayTemplateProperty = AdamantiumProperty.Register(
        nameof(DisplayTemplate), typeof(DataTemplate), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TransportTemplateProperty = AdamantiumProperty.Register(
        nameof(TransportTemplate), typeof(DataTemplate), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PositionTemplateProperty = AdamantiumProperty.Register(
        nameof(PositionTemplate), typeof(DataTemplate), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TrackTemplateProperty = AdamantiumProperty.Register(
        nameof(TrackTemplate), typeof(DataTemplate), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PlayPauseCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PlayPauseCommand), typeof(AdamantiumCommand), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty StopCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(StopCommand), typeof(AdamantiumCommand), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PreviousCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PreviousCommand), typeof(AdamantiumCommand), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty NextCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(NextCommand), typeof(AdamantiumCommand), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty RepeatCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(RepeatCommand), typeof(AdamantiumCommand), typeof(AudioPlayerControl), new PropertyMetadata(null));

    public static readonly AdamantiumProperty RemoveTrackCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(RemoveTrackCommand), typeof(AdamantiumCommand<AudioTrack>), typeof(AudioPlayerControl),
        new PropertyMetadata(null));

    public static readonly AdamantiumProperty PlayTrackCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PlayTrackCommand), typeof(AdamantiumCommand<AudioTrack>), typeof(AudioPlayerControl),
        new PropertyMetadata(null));

    public static readonly AdamantiumProperty DismissFailureCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(DismissFailureCommand), typeof(AdamantiumCommand), typeof(AudioPlayerControl), new PropertyMetadata(null));

    /// <summary>The least the list's grip leaves it: a row and a half.</summary>
    public const double MinListHeight = 56;

    private const int WaveformParts = 2048;

    private static readonly string[] PlayerProperties =
    [
        nameof(AudioPlayer.Tracks), nameof(AudioPlayer.CurrentTrack), nameof(AudioPlayer.Volume),
        nameof(AudioPlayer.Repeat), nameof(AudioPlayer.IsShuffled), nameof(AudioPlayer.HasFailed),
        nameof(AudioPlayer.Playback), nameof(AudioPlayer.IsLive), nameof(AudioPlayer.State),
        nameof(AudioPlayer.IsPlaying), nameof(AudioPlayer.Duration), nameof(AudioPlayer.Position),
        nameof(AudioPlayer.TrackCount), nameof(AudioPlayer.StationCount), nameof(AudioPlayer.TotalDuration),
        nameof(AudioPlayer.Info), nameof(AudioPlayer.FailedTrack), nameof(AudioPlayer.TrackTitle),
        nameof(AudioPlayer.FailedTrackTitle), nameof(AudioPlayer.Problem), nameof(AudioPlayer.StreamTitle),
        nameof(AudioPlayer.IsReconnecting), nameof(AudioPlayer.ReconnectAttempt), nameof(AudioPlayer.ReconnectAttempts),
    ];

    private readonly HashSet<AudioTrackItem> _items = [];
    private Thumb _listGrip;
    private double _listHeightAtGrip;
    private AudioPlayer _watched;
    private AudioPlayer _own;
    private CancellationTokenSource _waveformReading;
    private bool _isShown;
    private bool _isMirroring;
    private bool _isTicking;
    private ItemsControl _trackList;
    private ListBoxItem _pressedRow;
    private AudioTrack _pressedTrack;
    private int _pressedIndex = -1;

    static AudioPlayerControl()
    {
        AddStyleSetToThemes<AudioPlayerControlStyleSet>();
    }

    public AudioPlayerControl()
    {
        SetReadOnlyValue(PlayPauseCommandProperty, new AdamantiumCommand(() => Player?.PlayOrPauseCommand.Execute(),
            () => Player?.PlayOrPauseCommand.CanExecute() == true));
        SetReadOnlyValue(StopCommandProperty, new AdamantiumCommand(() => Player?.StopCommand.Execute(),
            () => Player?.StopCommand.CanExecute() == true));
        SetReadOnlyValue(PreviousCommandProperty, new AdamantiumCommand(() => Player?.PlayPreviousCommand.Execute(),
            () => Player?.PlayPreviousCommand.CanExecute() == true));
        SetReadOnlyValue(NextCommandProperty, new AdamantiumCommand(() => Player?.PlayNextCommand.Execute(),
            () => Player?.PlayNextCommand.CanExecute() == true));
        SetReadOnlyValue(RepeatCommandProperty, new AdamantiumCommand(() => Player?.ChangeRepeatCommand.Execute(),
            () => Player?.ChangeRepeatCommand.CanExecute() == true));
        SetReadOnlyValue(RemoveTrackCommandProperty,
            new AdamantiumCommand<AudioTrack>(track => Player?.Remove(track), track => Player?.IsListed(track) == true));
        SetReadOnlyValue(PlayTrackCommandProperty,
            new AdamantiumCommand<AudioTrack>(track => Player?.Play(track), track => Player?.IsListed(track) == true));
        SetReadOnlyValue(DismissFailureCommandProperty,
            new AdamantiumCommand(() => SetCurrentValue(HasFailedProperty, false), () => HasFailed));
        SetCurrentValue(TracksProperty, new TrackingCollection<AudioTrack>());
        AddHandler(DragDropEvents.DragOverEvent, new DragDropEventHandler(OnListDragOver));
        AddHandler(DragDropEvents.DropEvent, new DragDropEventHandler(OnListDrop));
    }

    public AudioPlayerView View
    {
        get => GetValue<AudioPlayerView>(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>What it shows and gives what is pressed. One given - of a view model that outlives the view - plays on
    /// while the control is not shown, and is not disposed by it; its list, track and settings are what the control shows
    /// while it is shown. Out of the tree the control neither listens to it nor drives it. With none given, the control
    /// makes its own as
    /// it is shown, from its own <see cref="Tracks"/>, <see cref="CurrentTrack"/> and settings, and lets it go as it
    /// leaves the tree.</summary>
    public AudioPlayer Player
    {
        get => GetValue<AudioPlayer>(PlayerProperty);
        set => SetValue(PlayerProperty, value);
    }

    /// <summary>The <see cref="Player"/>'s list, played in its order unless <see cref="IsShuffled"/>.</summary>
    public TrackingCollection<AudioTrack> Tracks
    {
        get => GetValue<TrackingCollection<AudioTrack>>(TracksProperty);
        set => SetValue(TracksProperty, value);
    }

    /// <inheritdoc cref="AudioPlayer.CurrentTrack"/>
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

    /// <summary>Where in the track it is, told each frame while it plays; set, it goes there.</summary>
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

    /// <summary>What the <see cref="Player"/> plays through; its spectrum is drawn.</summary>
    public AudioPlayback Playback
    {
        get => GetValue<AudioPlayback>(PlaybackProperty);
        private set => SetReadOnlyValue(PlaybackProperty, value);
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

    /// <summary>Takes the track it is given off <see cref="Tracks"/>; a row's "−", and the theme's Delete on the row
    /// chosen, run it.</summary>
    public AdamantiumCommand<AudioTrack> RemoveTrackCommand =>
        GetValue<AdamantiumCommand<AudioTrack>>(RemoveTrackCommandProperty);

    /// <summary>Plays the track it is given from its beginning; a double click on a row, and the theme's Enter on the
    /// row chosen, run it. A row chosen is only chosen: it is not the current track until played.</summary>
    public AdamantiumCommand<AudioTrack> PlayTrackCommand => GetValue<AdamantiumCommand<AudioTrack>>(PlayTrackCommandProperty);

    /// <summary>Clears <see cref="HasFailed"/>: what says the failure closes, and the display shows the track again.
    /// </summary>
    public AdamantiumCommand DismissFailureCommand => GetValue<AdamantiumCommand>(DismissFailureCommandProperty);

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

        // The list's own items, not the tracks: they change once the list has the new row, and not before.
        _trackList = GetTemplateChild("PART_Tracks") as ItemsControl;
        Follow("PART_Tracks", _trackList?.Items, OnListRowsChanged);
    }

    // A track put in the list while it is shown is scrolled to, the last of several: whoever added it - a file dropped, a
    // view model's command - is not left to look for it.
    private void OnListRowsChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_isShown || e.Action != NotifyCollectionChangedAction.Add || e.NewItems is not { Count: > 0 } added ||
            _trackList is not { } list)
            return;

        list.ScrollIndexIntoView(e.NewStartingIndex >= 0 ? e.NewStartingIndex + added.Count - 1 : list.Items.Count - 1);
    }

    /// <summary>A double click on a row plays its track from its beginning, as players do; seen before the row takes the
    /// press. Every press on a row is remembered: a drag of it starts from there.</summary>
    protected override void OnPreviewPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPreviewPointerPressed(e);
        if (e.ChangedButton != MouseButtons.Left)
            return;

        KeepPressedRow(RowOf(e.OriginalSource as IUIComponent));
        if (e.ClickCount == 2 && _pressedTrack is { } track && PlayTrackCommand.CanExecute(track))
            PlayTrackCommand.Execute(track);
    }

    // A row of the list moves to where it is dropped; files dropped on the list are put in there. Nothing else lands.
    private void OnListDragOver(object sender, DragDropEventArgs e)
    {
        if (IndexOfRow(e.DragSource) >= 0)
            e.Effects = DragDropEffects.Move;
        else if (MayHoldFiles(e))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;

        e.Handled = true;
    }

    private void OnListDrop(object sender, DragDropEventArgs e)
    {
        e.Handled = true;
        if (Tracks is not { } tracks)
            return;

        // Where the insertion line showed, counted with the row dragged still in its place; with none, at the end.
        var at = e.InsertIndex is >= 0 and var index ? Math.Min(index, tracks.Count) : tracks.Count;
        var from = IndexOfRow(e.DragSource);
        if (from >= 0)
        {
            // Taken out first, the row leaves a place behind it.
            var to = from < at ? at - 1 : at;
            if (to != from)
                tracks.Move(from, to);

            return;
        }

        if (!MayHoldFiles(e) || e.Data.Get(DataFormats.Files) is not string[] paths)
            return;

        // Folders are not taken.
        foreach (var file in paths.Where(File.Exists))
        {
            tracks.Insert(at++, new AudioTrack(file));
        }
    }

    // The row pressed last, with its track and place taken while its container is surely live: scrolled during a drag,
    // the list may give the container to another track.
    private void KeepPressedRow(ListBoxItem row)
    {
        _pressedRow = row;
        _pressedTrack = row?.Content as AudioTrack;
        _pressedIndex = row != null && row.GetVisualAncestors().OfType<ItemsControl>().FirstOrDefault() is { } list &&
                        ReferenceEquals(list.ItemsSource, Tracks)
            ? list.ItemContainerGenerator.IndexFromContainer(row)
            : -1;
    }

    // Where in the list the row dragged is; -1 for anything else, a row of another list too. A drag of a row starts from
    // its press; if the list changed since, the track is looked for again.
    private int IndexOfRow(object source)
    {
        if (_pressedIndex < 0 || !ReferenceEquals(source, _pressedRow) || Tracks is not { } tracks)
            return -1;

        return _pressedIndex < tracks.Count && ReferenceEquals(tracks[_pressedIndex], _pressedTrack)
            ? _pressedIndex
            : tracks.IndexOf(_pressedTrack);
    }

    // Whether what is dragged may hold files. Another application may only promise them until they land - every drag on
    // Wayland does; a promise from inside this one is a picture's, written as it lands, and is not taken.
    private static bool MayHoldFiles(DragDropEventArgs e) =>
        e.Data is { } data && data.Contains(DataFormats.Files) && (e.DragSource == null || !data.IsDeferred(DataFormats.Files));

    private void OnListGripStarted(object sender, DragStartedEventArgs e) => _listHeightAtGrip = ListHeight;

    private void OnListGripMoved(object sender, DragEventArgs e) =>
        SetCurrentValue(ListHeightProperty, Math.Max(MinListHeight, _listHeightAtGrip + e.Change.Y));

    private ListBoxItem RowOf(IUIComponent source)
    {
        for (var at = source; at != null && at != this; at = at.VisualParent)
        {
            if (at is ListBoxItem { Content: AudioTrack } row)
                return row;
        }

        return null;
    }
}
