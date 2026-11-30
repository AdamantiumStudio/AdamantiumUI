using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.Pulsar;
using Adamantium.UI.Audio;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The audio player's theme says what went wrong in the words of the player's Problem - a file's title, a
/// station's host -, and that a station is connected to again, in each of its four looks.</summary>
[TestFixture]
public class AudioPlayerThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        var themes = new ThemeManager(new AdamantiumDependencyContainer());
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    public static IEnumerable<AudioPlayerView> Views() => Enum.GetValues<AudioPlayerView>();

    [TestCaseSource(nameof(Views))]
    public void AStationThatDoesNotAnswer_IsSaidWithItsHost(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
            sayer.Fail(new AudioTrack(new Uri("http://radio.example.com/stream"), "Radio"), AudioPlaybackProblem.Unreachable));

        var bar = Bar(player, "AudioFailed");
        Assert.That(bar.IsOpen, Is.True);
        Assert.That(bar.Title, Is.EqualTo("The station does not answer"));
        Assert.That(bar.Message, Is.EqualTo("radio.example.com does not answer"));
    }

    [TestCaseSource(nameof(Views))]
    public void AnAacStation_IsSaid(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
            sayer.Fail(new AudioTrack(new Uri("http://radio.example.com/stream")), AudioPlaybackProblem.Aac));

        var bar = Bar(player, "AudioFailed");
        Assert.That(bar.Title, Is.EqualTo("This stream cannot be played"));
        Assert.That(bar.Message, Does.StartWith("AAC is not supported yet"));
    }

    // A file has no problem of a station's: what cannot be played is said by its title.
    [TestCaseSource(nameof(Views))]
    public void AFile_IsSaidByItsTitle(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
            sayer.Fail(new AudioTrack(new SoundMemoryStorage([1, 2, 3]), "Broken song"), AudioPlaybackProblem.None));

        var bar = Bar(player, "AudioFailed");
        Assert.That(bar.Title, Is.EqualTo("This sound cannot be played"));
        Assert.That(bar.Message, Is.EqualTo("Broken song"));
    }

    [TestCaseSource(nameof(Views))]
    public void AStationConnectedToAgain_IsSaidWithTheTry(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer => sayer.Reconnect(2, 5));

        var bar = Bar(player, "AudioReconnecting");
        Assert.That(bar.IsOpen, Is.True);
        Assert.That(bar.IsClosable, Is.False);
        Assert.That(bar.Title, Is.EqualTo("The connection dropped — reconnecting (2 of 5)…"));
        Assert.That(bar.Message, Is.EqualTo("what is buffered plays on"));
    }

    // While a station connects, the look says so where its song or time is, and the play button ends the wait.
    [TestCaseSource(nameof(Views))]
    public void AStationConnecting_IsSaid_AndThePlayButtonStops(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer => sayer.Connect());

        Assert.That(AutomationProperties.GetName(Part(player, "AudioPlayPause")), Is.EqualTo("Stop"));
        if (view == AudioPlayerView.Mini)
        {
            Assert.That(IsShown(Part(player, "AudioTime")), Is.False);
            Assert.That(IsShown(Part(player, "AudioLive")), Is.False);
        }
        else
        {
            Assert.That(IsShown(Part(player, "AudioConnecting")), Is.True);
        }
    }

    // Live, each look says so, and has no position to seek.
    [TestCaseSource(nameof(Views))]
    public void AStation_IsSaidLive_WithNoPosition(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer => sayer.Live());

        Assert.That(IsShown(Part(player, "AudioLive")), Is.True);
        Assert.That(IsShown(Part(player, "AudioPosition")), Is.False);
        Assert.That(IsShown(Part(player, "AudioWaveform")), Is.False);
    }

    // A station's bar: bands of 10 px in the theme's accent and its darker step, which follow the accent as it changes.
    [TestCaseSource(nameof(Views))]
    public void AStationsBar_IsStripedInTheAccent(AudioPlayerView view)
    {
        var theme = (Theme)_app.ThemeManager.CurrentTheme;
        var player = Laid(new SayingPlayer { View = view }, sayer => sayer.Live());
        var stripes = Stripes(player);
        Assert.That(stripes.Pattern, Is.EqualTo(Adamantium.UI.Core.Media.PatternType.Stripes));
        Assert.That(stripes.CellSize, Is.EqualTo(10));
        Assert.That(stripes.Color1, Is.EqualTo(ColorOf(theme.AccentFillColorDefault)));
        Assert.That(stripes.Color2, Is.EqualTo(ColorOf(theme.AccentFillColorTertiary)));

        var accent = theme.AccentColor;
        try
        {
            theme.AccentColor = new Adamantium.UI.Core.Media.SolidColorBrush(Colors.DarkOrange);
            Assert.That(stripes.Color1, Is.EqualTo(ColorOf(theme.AccentFillColorDefault)), "the new accent");
            Assert.That(stripes.Color2, Is.EqualTo(ColorOf(theme.AccentFillColorTertiary)), "and its darker step");
        }
        finally
        {
            theme.AccentColor = accent;
        }
    }

    private static Color ColorOf(Adamantium.UI.Core.Media.Brush brush) =>
        ((Adamantium.UI.Core.Media.SolidColorBrush)brush).Color;

    // The one striped fill of the look: the station's bar.
    private static Adamantium.UI.Core.Media.PatternBrush Stripes(IUIComponent player)
    {
        var found = player.GetVisualDescendants().OfType<Adamantium.UI.Controls.Decorators.Border>()
            .Select(border => border.Background).OfType<Adamantium.UI.Core.Media.PatternBrush>().ToList();

        Assert.That(found, Has.Count.EqualTo(1), "the look has one striped bar");
        return found.Single();
    }

    // Its song where it said one; no room taken for one it has not said.
    [TestCase(AudioPlayerView.Full)]
    [TestCase(AudioPlayerView.Bar)]
    [TestCase(AudioPlayerView.Line)]
    public void AStationsSong_IsShownOnceSaid(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer => sayer.Live());
        Assert.That(IsShown(Part(player, "AudioSong")), Is.False);

        player.Sing("Artist - Song");
        Adamantium.UI.Core.Data.BindingUpdateQueue.Flush();

        Assert.That(IsShown(Part(player, "AudioSong")), Is.True);
    }

    // A short station and a long one, given all the room there is: the player is as wide for both, and does not jump.
    [TestCaseSource(nameof(Views))]
    public void TheWidth_DoesNotFollowWhatPlays(AudioPlayerView view)
    {
        double WidthOf(string title, string song)
        {
            var player = Laid(new SayingPlayer { View = view }, sayer =>
            {
                sayer.Live();
                sayer.Title(title);
                sayer.Sing(song);
            });
            player.Measure(new Size<double>(double.PositiveInfinity, 600));
            return player.DesiredSize.Width;
        }

        var narrow = WidthOf("Jazz", "A - B");
        var wide = WidthOf("Radio Paradise: Mellow Mix (192k mp3) and a little more",
            "Pink Floyd - Shine On You Crazy Diamond (Parts I-IX), live at Knebworth");

        Assert.That(wide, Is.EqualTo(narrow).Within(0.5));
    }

    private static SayingPlayer Laid(SayingPlayer player, Action<SayingPlayer> say)
    {
        player.ApplyCurrentTheme();
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(player);
        say(player);
        Adamantium.UI.Core.Data.BindingUpdateQueue.Flush();
        player.Measure(new Size<double>(700, 600));
        player.Arrange(new Rect(0, 0, 700, 600));
        return player;
    }

    private static InfoBar Bar(IUIComponent player, string id) => (InfoBar)Part(player, id);

    // The one element of the player's look with this automation id.
    private static IUIComponent Part(IUIComponent player, string id)
    {
        var found = player.GetVisualDescendants().Where(part => AutomationProperties.GetAutomationId(part) == id)
            .ToList();

        Assert.That(found, Has.Count.EqualTo(1), $"the look has one {id}");
        return found.Single();
    }

    // Neither it nor any element it is in is collapsed or hidden.
    private static bool IsShown(IUIComponent element)
    {
        for (var at = element; at != null; at = at.VisualParent as IUIComponent)
        {
            if (at.Visibility != Visibility.Visible)
            {
                return false;
            }
        }

        return true;
    }
}
