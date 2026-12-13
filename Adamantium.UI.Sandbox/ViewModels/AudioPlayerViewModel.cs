using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core.Collections;
using Adamantium.MVVM;
using Adamantium.Pulsar;
using Adamantium.UI.Audio;
using Adamantium.UI.Core;
using Adamantium.UI.Sandbox.Localization;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>AudioPlayer tab: the player with five sounds of the sandbox's, one of each format, and three internet radio
/// stations - two of MP3, one of Ogg Opus -, and what one adds of one's own - files, or all the sounds of a folder - in
/// the look chosen; under it a catalog of stations from the Radio Browser directory, whose "+" adds one to the list.
/// </summary>
[ViewModel]
public partial class AudioPlayerViewModel : TabPageViewModel, IDisposable
{
    private static readonly string[] SoundExtensions = ["wav", "flac", "mp3", "ogg", "oga", "opus"];
    private static readonly string[] NoteNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    private readonly Radio.IRadioBrowserService _radio;
    // The keyboard's tones, by note, and the voices of the notes held.
    private readonly Dictionary<int, SoundId> _tones = new();
    private readonly Dictionary<int, VoiceId> _notes = new();
    // The keyboard's engine and the device output that plays it, made at the first note played.
    private AudioEngine _keys;
    private IAudioOutput _keysOutput;
    // The countries' codes by the names the catalog shows.
    private IReadOnlyDictionary<string, string> _countryCodes = new Dictionary<string, string>();
    // The search on its way: a newer one ends it.
    private CancellationTokenSource _searching;
    private bool _isReadingCountries;
    private AudioPlayer _player;

    public AudioPlayerViewModel(Radio.IRadioBrowserService radio) : base("AudioPlayer")
    {
        _radio = radio;
        foreach (var sound in new[]
                 {
                     "rising-tones.opus", "pink-rain.ogg", "glass-bells.flac", "low-drone.mp3", "chirps.wav",
                 })
        {
            Tracks.Add(new AudioTrack(Path.Combine(AppContext.BaseDirectory, "Sounds", sound)));
        }

        // After the files: played first, the list needs no network.
        Tracks.Add(new AudioTrack(new Uri("https://stream.radioparadise.com/mp3-320"), "Radio Paradise — Main Mix"));
        Tracks.Add(new AudioTrack(new Uri("https://stream.radioparadise.com/mellow-192"), "Radio Paradise — Mellow Mix"));
        Tracks.Add(new AudioTrack(new Uri("http://icecast.err.ee/klassikaraadio.opus"), "Klassikaraadio"));
        // A station taken off the list can be added again; one added, not.
        Tracks.CollectionChanged += (_, _) => AddStationCommand.RaiseCanExecuteChanged();
    }

    public TrackingCollection<AudioTrack> Tracks { get; } = [];

    /// <summary>The page's player, which plays the <see cref="Tracks"/>: kept while another tab is shown, so the music
    /// goes on and the list goes on to its next track; made when the page is first shown - on the window's thread, where
    /// it says what it does -, and let go as the application ends.</summary>
    public AudioPlayer Player => _player ??= new AudioPlayer { Tracks = Tracks };

    public AudioPlayerView[] Views { get; } = Enum.GetValues<AudioPlayerView>();

    [Bindable] private AudioPlayerView _view = AudioPlayerView.Full;
    [Bindable] private bool _showsWaveform;
    [Bindable] private double _listHeight = 240;

    /// <summary>How loud the last note played on the keyboard is, in decibels; silence once all are let go.</summary>
    [Bindable] private double _keyboardLevel = double.NegativeInfinity;

    /// <summary>The note played last, by its name and how hard: "C4 · 0.80".</summary>
    [Bindable] private string _lastNote;

    public void Dispose()
    {
        _player?.Dispose();
        _keysOutput?.Dispose();
        _keys?.Dispose();
    }

    /// <summary>Its tab closed, the music ends; the list, the track and the settings stay for when it is shown again.
    /// </summary>
    public override void OnTabClosed()
    {
        _player?.Close();
        foreach (var voice in _notes.Values)
        {
            _keys?.Stop(voice);
        }

        _notes.Clear();
        KeyboardLevel = double.NegativeInfinity;
    }

    // A tone of the note, as hard as it was pressed.
    [Command]
    private void PlayNote(object note)
    {
        if (note is not PianoNoteEventArgs played)
        {
            return;
        }

        if (_keys == null)
        {
            _keys = new AudioEngine();
            _keysOutput = AudioOutput.CreateDefault(TimeSpan.FromMilliseconds(40));
            _keysOutput.Start(_keys);
        }

        if (!_tones.TryGetValue(played.Note, out var tone))
        {
            _tones[played.Note] = tone = _keys.AddSound(new ToneSound(played.Note));
        }

        var volume = (float)(0.25 * played.Velocity);
        _notes[played.Note] = _keys.Play(tone, new VoiceSettings { Volume = volume, FadeIn = TimeSpan.FromMilliseconds(5) });
        KeyboardLevel = 20 * Math.Log10(volume);
        LastNote = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{NoteNames[played.Note % 12]}{played.Note / 12 - 1} · {played.Velocity:0.00}");
    }

    [Command]
    private void StopNote(object note)
    {
        if (note is not PianoNoteEventArgs released || !_notes.Remove(released.Note, out var voice))
        {
            return;
        }

        _keys.Stop(voice, TimeSpan.FromMilliseconds(150));
        if (_notes.Count == 0)
        {
            KeyboardLevel = double.NegativeInfinity;
        }
    }

    /// <summary>Whether the system can ask for a file: without it, the buttons would do nothing.</summary>
    public bool CanAddFiles => FileDialog.IsAvailable;

    // The catalog: what it found, the countries and formats to choose from, and what is chosen.
    public TrackingCollection<RadioStation> Stations { get; } = [];

    public TrackingCollection<string> Countries { get; } = [];

    public TrackingCollection<string> Codecs { get; } = ["MP3", "OGG", "FLAC", "AAC", "AAC+"];

    /// <summary>What the player plays, to begin with.</summary>
    public TrackingCollection<object> SelectedCodecs { get; } = ["MP3", "OGG"];

    [Bindable] private string _stationSearch;
    [Bindable] private string _stationCountry;
    [Bindable] private bool _isSearchingStations;

    [Command(CanExecute = nameof(CanAddStation))]
    private void AddStation(object station)
    {
        if (CanAddStation(station))
        {
            Tracks.Add(((RadioStation)station).ToTrack());
        }
    }

    // A station already listed is not added again: its "+" is off.
    private bool CanAddStation(object station) =>
        station is RadioStation { IsPlayable: true } found && !Tracks.Any(track => track.Address == found.Address);

    [Command] private void SearchStations() => _ = SearchStationsAsync();

    // The newest search wins: one on its way is ended. The countries are read once, on their own: without them stations
    // are still searched. A directory not reached, or not understood, lists nothing.
    private async Task SearchStationsAsync()
    {
        _searching?.Cancel();
        var searching = _searching = new CancellationTokenSource();
        IsSearchingStations = true;
        if (Countries.Count == 0 && !_isReadingCountries)
        {
            _isReadingCountries = true;
            _ = ReadCountriesAsync();
        }

        try
        {
            var code = StationCountry != null && _countryCodes.TryGetValue(StationCountry, out var found) ? found : null;
            var stations = await _radio.SearchAsync(StationSearch, code, SelectedCodecs.Cast<string>().ToArray(),
                searching.Token);
            if (searching.IsCancellationRequested) return;

            Stations.Clear();
            foreach (var station in stations) Stations.Add(station);
        }
        catch (Exception) when (searching.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            Stations.Clear();
        }
        finally
        {
            if (ReferenceEquals(_searching, searching))
            {
                IsSearchingStations = false;
                _searching = null;
            }

            searching.Dispose();
        }
    }

    // Countries not read are read again with the next search.
    private async Task ReadCountriesAsync()
    {
        try
        {
            _countryCodes = await _radio.CountriesAsync(CancellationToken.None);
            foreach (var name in _countryCodes.Keys) Countries.Add(name);
        }
        catch (Exception)
        {
        }
        finally
        {
            _isReadingCountries = false;
        }
    }

    [Command]
    private async Task AddFile()
    {
        var paths = await FileDialog.OpenManyAsync(new OpenFileRequest
        {
            Title = AudioPlayerPageStrings.AddFile,
            FileTypes = [new FileType(AudioPlayerPageStrings.SoundFiles, SoundExtensions)],
            Key = "sandbox.audio.file",
        });
        foreach (var path in paths)
        {
            Tracks.Add(new AudioTrack(path));
        }
    }

    [Command]
    private async Task AddFolder()
    {
        var folder = await FileDialog.OpenFolderAsync(new OpenFolderRequest
        {
            Title = AudioPlayerPageStrings.AddFolder,
            Key = "sandbox.audio.folder",
        });
        if (folder == null)
        {
            return;
        }

        var sounds = Directory.EnumerateFiles(folder)
            .Where(file => SoundExtensions.Contains(Path.GetExtension(file).TrimStart('.').ToLowerInvariant()))
            .Order(StringComparer.CurrentCultureIgnoreCase);
        foreach (var sound in sounds)
        {
            Tracks.Add(new AudioTrack(sound));
        }
    }
}
