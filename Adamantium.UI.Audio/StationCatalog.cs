using System.Collections;
using System.Collections.Specialized;
using Adamantium.Core.Collections;
using Adamantium.UI.Audio.Themes;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Audio;

/// <summary>A catalog of internet radio stations: a search, a country, the formats - and the stations found, each with
/// its genres, format and country, and a button that adds it (<see cref="AddCommand"/>). It reaches no network: the
/// application fills <see cref="Stations"/>, <see cref="Countries"/> and <see cref="Codecs"/> from a service of its own,
/// and searches anew as <see cref="SearchText"/>, <see cref="Country"/> and <see cref="SelectedCodecs"/> change. A
/// station the player does not play - AAC - is shown faded, and cannot be added. Its look is its theme's.</summary>
public class StationCatalog : Control
{
    public static readonly AdamantiumProperty StationsProperty = AdamantiumProperty.Register(nameof(Stations),
        typeof(TrackingCollection<RadioStation>), typeof(StationCatalog), new PropertyMetadata(null, OnStationsChanged));

    public static readonly AdamantiumProperty SearchTextProperty = AdamantiumProperty.Register(nameof(SearchText),
        typeof(string), typeof(StationCatalog),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSearchTextChanged));

    public static readonly AdamantiumProperty CountriesProperty = AdamantiumProperty.Register(nameof(Countries),
        typeof(TrackingCollection<string>), typeof(StationCatalog), new PropertyMetadata(null, OnCountriesChanged));

    public static readonly AdamantiumProperty CountryProperty = AdamantiumProperty.Register(nameof(Country),
        typeof(string), typeof(StationCatalog),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnCountryChanged));

    public static readonly AdamantiumProperty CountryChoicesProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(CountryChoices), typeof(TrackingCollection<string>), typeof(StationCatalog), new PropertyMetadata(null));

    public static readonly AdamantiumProperty CodecsProperty = AdamantiumProperty.Register(nameof(Codecs),
        typeof(TrackingCollection<string>), typeof(StationCatalog), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SelectedCodecsProperty = AdamantiumProperty.Register(nameof(SelectedCodecs),
        typeof(IList), typeof(StationCatalog),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedCodecsChanged));

    public static readonly AdamantiumProperty CodecsShownProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(CodecsShown), typeof(string), typeof(StationCatalog), new PropertyMetadata(null));

    public static readonly AdamantiumProperty AddCommandProperty = AdamantiumProperty.Register(nameof(AddCommand),
        typeof(Adamantium.Core.Commands.ICommand), typeof(StationCatalog), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SearchCommandProperty = AdamantiumProperty.Register(nameof(SearchCommand),
        typeof(Adamantium.Core.Commands.ICommand), typeof(StationCatalog), new PropertyMetadata(null, OnSearchCommandChanged));

    public static readonly AdamantiumProperty IsSearchingProperty = AdamantiumProperty.Register(nameof(IsSearching),
        typeof(bool), typeof(StationCatalog), new PropertyMetadata(false));

    public static readonly AdamantiumProperty IsEmptyProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsEmpty),
        typeof(bool), typeof(StationCatalog), new PropertyMetadata(true));

    // Typing is searched once it pauses: not a search a key.
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(400);

    private DispatcherTimer _typing;
    // A search is owed - from the start, for the first showing - until the command runs; asked for once a loop turn,
    // after the bindings have written what changed back.
    private bool _searchOwed = true;
    private bool _searchPosted;
    private Action _runOwedSearch;

    static StationCatalog()
    {
        AddStyleSetToThemes<StationCatalogStyleSet>();
    }

    public StationCatalog()
    {
        SetReadOnlyValue(CountryChoicesProperty, new TrackingCollection<string> { null });
        SetCurrentValue(StationsProperty, new TrackingCollection<RadioStation>());
    }

    /// <summary>The stations found, in the order the application gives them.</summary>
    public TrackingCollection<RadioStation> Stations
    {
        get => GetValue<TrackingCollection<RadioStation>>(StationsProperty);
        set => SetValue(StationsProperty, value);
    }

    /// <summary>What is searched for, as typed.</summary>
    public string SearchText
    {
        get => GetValue<string>(SearchTextProperty);
        set => SetValue(SearchTextProperty, value);
    }

    /// <summary>The countries to choose from, by name, as the application names them.</summary>
    public TrackingCollection<string> Countries
    {
        get => GetValue<TrackingCollection<string>>(CountriesProperty);
        set => SetValue(CountriesProperty, value);
    }

    /// <summary>The country chosen, one of <see cref="Countries"/>; null is any.</summary>
    public string Country
    {
        get => GetValue<string>(CountryProperty);
        set => SetValue(CountryProperty, value);
    }

    /// <summary>What the country's list offers: any - null - then <see cref="Countries"/>.</summary>
    public TrackingCollection<string> CountryChoices => GetValue<TrackingCollection<string>>(CountryChoicesProperty);

    /// <summary>The formats to choose from, as the catalog names them: "MP3", "OGG", "AAC".</summary>
    public TrackingCollection<string> Codecs
    {
        get => GetValue<TrackingCollection<string>>(CodecsProperty);
        set => SetValue(CodecsProperty, value);
    }

    /// <summary>The formats chosen and applied; none is any. Settable and two-way, as a split button's selection is.
    /// </summary>
    public IList SelectedCodecs
    {
        get => GetValue<IList>(SelectedCodecsProperty);
        set => SetValue(SelectedCodecsProperty, value);
    }

    /// <summary>The formats applied, as the format's button says them: "MP3, OGG"; null for any.</summary>
    public string CodecsShown
    {
        get => GetValue<string>(CodecsShownProperty);
        private set => SetReadOnlyValue(CodecsShownProperty, value);
    }

    /// <summary>What a station's button runs, given the station; it is not offered for one the player does not play.
    /// </summary>
    public Adamantium.Core.Commands.ICommand AddCommand
    {
        get => GetValue<Adamantium.Core.Commands.ICommand>(AddCommandProperty);
        set => SetValue(AddCommandProperty, value);
    }

    /// <summary>What the catalog runs to have the application search anew, for <see cref="SearchText"/>,
    /// <see cref="Country"/> and <see cref="SelectedCodecs"/> as they are: when it is first shown, when the country or
    /// the formats change, and when typing pauses.</summary>
    public Adamantium.Core.Commands.ICommand SearchCommand
    {
        get => GetValue<Adamantium.Core.Commands.ICommand>(SearchCommandProperty);
        set => SetValue(SearchCommandProperty, value);
    }

    /// <summary>The application is searching: the theme says so.</summary>
    public bool IsSearching
    {
        get => GetValue<bool>(IsSearchingProperty);
        set => SetValue(IsSearchingProperty, value);
    }

    /// <summary>No station is listed.</summary>
    public bool IsEmpty
    {
        get => GetValue<bool>(IsEmptyProperty);
        private set => SetReadOnlyValue(IsEmptyProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GroupAutomationPeer(this);

    // Shown, it asks for what it owes: the first list, or what was typed before it was taken away.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PostOwedSearch();
    }

    // Out of the tree it waits for no typing; what was typed is searched once it is back.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_typing == null) return;

        _searchOwed |= _typing.IsEnabled;
        _typing.Tick -= OnTypingPaused;
        _typing.Dispose();
        _typing = null;
    }

    private void Search()
    {
        _searchOwed = true;
        PostOwedSearch();
    }

    // One search a loop turn, however many changes asked: a format list applied by several changes is searched once,
    // and with the values the bindings wrote back.
    private void PostOwedSearch()
    {
        if (!_searchOwed || _searchPosted || !IsAttachedToVisualTree) return;

        _searchPosted = true;
        LoopSignal.Post(_runOwedSearch ??= RunOwedSearch);
    }

    // Owed still while there is no command to run: one bound later runs it.
    private void RunOwedSearch()
    {
        _searchPosted = false;
        if (!_searchOwed || !IsAttachedToVisualTree || SearchCommand is not { } command || !command.CanExecute(null)) return;

        // What is typed is read by this search: no other is owed for it.
        _typing?.Stop();
        _searchOwed = false;
        command.Execute(null);
    }

    private static void OnSearchCommandChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((StationCatalog)component).PostOwedSearch();

    private static void OnSearchTextChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var catalog = (StationCatalog)component;
        if (!catalog.IsAttachedToVisualTree)
        {
            // Out of the tree there is no typing: what was put in is searched once it is back.
            catalog._searchOwed = true;
            return;
        }

        if (catalog._typing == null)
        {
            catalog._typing = new DispatcherTimer { Interval = TypingPause };
            catalog._typing.Tick += catalog.OnTypingPaused;
        }

        catalog._typing.Stop();
        catalog._typing.Start();
    }

    private void OnTypingPaused(object sender, EventArgs e)
    {
        _typing?.Stop();
        Search();
    }

    private static void OnCountryChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((StationCatalog)component).Search();

    private static void OnStationsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var catalog = (StationCatalog)component;
        catalog.Follow(StationsProperty, e.NewValue as INotifyCollectionChanged, catalog.OnStationsListChanged);
        catalog.TellEmpty();
    }

    private void OnStationsListChanged(object sender, NotifyCollectionChangedEventArgs e) => TellEmpty();

    private void TellEmpty() => IsEmpty = Stations is not { Count: > 0 };

    private static void OnCountriesChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var catalog = (StationCatalog)component;
        catalog.Follow(CountriesProperty, e.NewValue as INotifyCollectionChanged, catalog.OnCountriesListChanged);
        catalog.TellCountryChoices();
    }

    private void OnCountriesListChanged(object sender, NotifyCollectionChangedEventArgs e) => TellCountryChoices();

    // Any first, then the countries. Only what differs is moved, put in or taken out: a country still offered stays
    // chosen in the list. Whether the one chosen is still offered is the application's to say.
    private void TellCountryChoices()
    {
        var choices = CountryChoices;
        var countries = Countries ?? [];
        for (var index = 0; index < countries.Count; index++)
        {
            var at = index + 1;
            if (at < choices.Count && choices[at] == countries[index]) continue;

            var found = at + 1;
            while (found < choices.Count && choices[found] != countries[index]) found++;

            if (found < choices.Count)
            {
                choices.Move(found, at);
            }
            else
            {
                choices.Insert(at, countries[index]);
            }
        }

        while (choices.Count > countries.Count + 1)
        {
            choices.RemoveAt(choices.Count - 1);
        }
    }

    // Formats given anew - a list of the button's own, or one the application puts in - are searched for too.
    private static void OnSelectedCodecsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var catalog = (StationCatalog)component;
        catalog.Follow(SelectedCodecsProperty, e.NewValue as INotifyCollectionChanged, catalog.OnSelectedCodecsListChanged);
        catalog.TellCodecsShown();
        catalog.Search();
    }

    // Formats applied - by the button's body or its reset - are searched for.
    private void OnSelectedCodecsListChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        TellCodecsShown();
        Search();
    }

    private void TellCodecsShown() =>
        CodecsShown = SelectedCodecs is { Count: > 0 } codecs ? string.Join(", ", codecs.Cast<object>()) : null;
}
