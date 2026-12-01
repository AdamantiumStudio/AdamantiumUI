using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.MVVM;
using Adamantium.UI.Audio;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The station catalog in each theme: the stations it is given in rows, one the player does not play faded and
/// not to be added; the formats applied on the format's button, any country in the country's box; and the search it
/// asks of the application - when first shown, when the country or the formats change, when typing pauses.</summary>
[TestFixture]
public class StationCatalogThemeTests
{
    private FakeApp _app;
    private Window _window;

    public static IEnumerable<TestCaseData> Themes()
    {
        yield return new TestCaseData((Func<Theme>)(() => new Adamantium.UI.Themes.FluentTheme.Fluent())).SetArgDisplayNames("Fluent");
        yield return new TestCaseData((Func<Theme>)(() => new Adamantium.UI.Themes.GraphiteTheme.Graphite())).SetArgDisplayNames("Graphite");
        yield return new TestCaseData((Func<Theme>)(() => new Adamantium.UI.Themes.MacOsTheme.MacOs())).SetArgDisplayNames("MacOs");
    }

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(Func<Theme> made)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var theme = made();
        var themes = new ThemeManager(new AdamantiumDependencyContainer());
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
        // The catalog adds its look once, to the themes of then; these are new.
        themes.AddStyleSet<Adamantium.UI.Audio.Themes.StationCatalogStyleSet>();
    }

    private void Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
            _window.PopupLayer.UpdateLayout(new Adamantium.Mathematics.Size<double>(_window.Width, _window.Height));
            Adamantium.UI.Core.Data.BindingUpdateQueue.Flush();
        }
    }

    private StationCatalog Shown(StationCatalog catalog)
    {
        _window = new Window { Width = 900, Height = 500, Content = catalog };
        _window.ApplyCurrentTheme();
        Settle();
        return catalog;
    }

    private static RadioStation Station(string name, string codec, int kilobits = 128) =>
        new(name, new Uri("http://radio.example.com/" + name.Replace(' ', '-')))
        {
            Codec = codec, Kilobits = kilobits, Country = "US", Genres = "jazz, smooth",
        };

    private static IUIComponent Part(IUIComponent root, string id) =>
        root.GetVisualDescendants().First(part => AutomationProperties.GetAutomationId(part) == id);

    private static bool IsShown(IUIComponent element)
    {
        for (var at = element; at != null; at = at.VisualParent as IUIComponent)
        {
            if (at.Visibility != Visibility.Visible) return false;
        }

        return true;
    }

    [TestCaseSource(nameof(Themes))]
    public void ItsStations_AreRows_AndOneThePlayerDoesNotPlay_CannotBeAdded(Func<Theme> theme)
    {
        Use(theme);
        var added = new List<object>();
        var catalog = new StationCatalog { AddCommand = new AdamantiumCommand<object>(added.Add) };
        catalog.Stations.Add(Station("Jazz24", "MP3"));
        catalog.Stations.Add(Station("Smooth Jazz Florida", "AAC", 64));
        Shown(catalog);

        var list = (ListBox)Part(catalog, "CatalogStations");
        var rows = Enumerable.Range(0, 2).Select(index => (IUIComponent)list.ItemContainerGenerator.ContainerFromIndex(index)).ToList();
        var add = rows.Select(row => (Button)Part(row, "CatalogAdd")).ToList();

        Assert.That(rows[0].GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text),
            Is.SupersetOf(new[] { "Jazz24", "jazz, smooth", "MP3", "128", "US" }));
        Assert.That(add[0].IsEnabled, Is.True);
        Assert.That(add[1].IsEnabled, Is.False, "AAC is not played");
        Assert.That(IsShown(Part(catalog, "CatalogNothing")), Is.False);

        add[0].Command.Execute(add[0].CommandParameter);
        Assert.That(added, Is.EqualTo(new object[] { catalog.Stations[0] }));
    }

    [TestCaseSource(nameof(Themes))]
    public void TheFormatsApplied_AreOnItsButton_AndNoneIsAny(Func<Theme> theme)
    {
        Use(theme);
        var codecs = new TrackingCollection<object> { "MP3", "OGG" };
        var catalog = Shown(new StationCatalog
        {
            Codecs = ["MP3", "OGG", "AAC"], SelectedCodecs = codecs, Countries = ["Germany", "Japan"],
        });
        var formats = (SplitButton)Part(catalog, "CatalogFormats");
        Assert.That(catalog.CodecsShown, Is.EqualTo("MP3, OGG"));
        Assert.That(formats.GetVisualDescendants().OfType<TextBlock>().Where(IsShown).Select(text => text.Text),
            Has.Some.EqualTo("Format: MP3, OGG"));

        codecs.Clear();
        Settle();

        Assert.That(formats.GetVisualDescendants().OfType<TextBlock>().Where(IsShown).Select(text => text.Text),
            Has.Some.EqualTo("Format: any"));
        Assert.That(catalog.CountryChoices, Is.EqualTo(new[] { null, "Germany", "Japan" }), "any first");
        Assert.That(IsShown(Part(catalog, "CatalogNothing")), Is.True, "no stations");
    }

    // It asks the application to search: shown, the country and formats changed, typing paused.
    [TestCaseSource(nameof(Themes))]
    public void ItAsksForASearch_WhenShown_AndAsItsChoicesChange(Func<Theme> theme)
    {
        Use(theme);
        var searches = 0;
        var codecs = new TrackingCollection<object> { "MP3" };
        var catalog = new StationCatalog
        {
            Countries = ["Germany"], Codecs = ["MP3", "OGG"], SelectedCodecs = codecs,
            SearchCommand = new AdamantiumCommand(() => searches++),
        };
        catalog.Country = "Germany";
        Assert.That(searches, Is.Zero, "nothing asked before it is shown");

        Shown(catalog);
        Assert.That(searches, Is.EqualTo(1), "shown");

        catalog.Country = null;
        Assert.That(searches, Is.EqualTo(2), "the country");

        codecs.Add("OGG");
        Assert.That(searches, Is.EqualTo(3), "the formats applied");

        catalog.SearchText = "j";
        catalog.SearchText = "ja";
        Assert.That(searches, Is.EqualTo(3), "typing is not searched a key");
    }

    [TestCaseSource(nameof(Themes))]
    public void WhileSearching_ItSaysSo(Func<Theme> theme)
    {
        Use(theme);
        var catalog = Shown(new StationCatalog());
        Assert.That(IsShown(Part(catalog, "CatalogSearching")), Is.False);

        catalog.IsSearching = true;
        Settle();

        Assert.That(IsShown(Part(catalog, "CatalogSearching")), Is.True);
        Assert.That(IsShown(Part(catalog, "CatalogNothing")), Is.False);
    }

    [Test]
    public void AStation_IsPlayed_OfMp3AndOgg_AndBecomesATrack()
    {
        Assert.That(RadioStation.IsPlayableCodec("MP3"), Is.True);
        Assert.That(RadioStation.IsPlayableCodec("ogg"), Is.True);
        Assert.That(RadioStation.IsPlayableCodec("AAC+"), Is.False);
        Assert.That(RadioStation.IsPlayableCodec(null), Is.False);

        var track = Station("Jazz24", "MP3").ToTrack();
        Assert.That(track.IsLive, Is.True);
        Assert.That(track.Name, Is.EqualTo("Jazz24"));
        Assert.Throws<ArgumentException>(() => _ = new RadioStation("x", new Uri("ftp://example.com/x")));
    }
}
