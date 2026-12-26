using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.Pulsar;
using Adamantium.UI.Audio;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The audio player's theme says what went wrong in the words of the player's Problem - a file's title, a
/// station's host -, and that a station is connected to again, in each of its four looks; its list takes the rows and the
/// files dropped on it.</summary>
[TestFixture]
public partial class AudioPlayerThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    public static IEnumerable<AudioPlayerView> Views() => Enum.GetValues<AudioPlayerView>();

    // Said in the display, where the track's title is: a station's host in its detail; the smallest look says it in a
    // word or two, its detail in the tooltip.
    [TestCaseSource(nameof(Views))]
    public void AStationThatDoesNotAnswer_IsSaidWithItsHost(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
            sayer.Fail(new AudioTrack(new Uri("http://radio.example.com/stream"), "Radio"), AudioPlaybackProblem.Unreachable));

        AssertSaid(player, view, "The station does not answer", "No answer", "radio.example.com does not answer");
    }

    [TestCaseSource(nameof(Views))]
    public void AnAacStation_IsSaid(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
            sayer.Fail(new AudioTrack(new Uri("http://radio.example.com/stream")), AudioPlaybackProblem.Aac));

        AssertSaid(player, view, "This stream cannot be played", "Not supported",
            "AAC is not supported yet; the station may have an MP3 or Ogg stream");
    }

    // A file has no problem of a station's: what cannot be played is said by its title.
    [TestCaseSource(nameof(Views))]
    public void AFile_IsSaidByItsTitle(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
            sayer.Fail(new AudioTrack(new SoundMemoryStorage([1, 2, 3]), "Broken song"), AudioPlaybackProblem.None));

        AssertSaid(player, view, "This sound cannot be played", "Cannot play", "Broken song");
    }

    // A station connected to again says the try where its song is, in words that fit the look; nothing closes it.
    [TestCaseSource(nameof(Views))]
    public void AStationConnectedToAgain_IsSaidWithTheTry(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
        {
            sayer.Live();
            sayer.Reconnect(2, 5);
        });

        var said = Part(player, "AudioReconnecting");
        Assert.That(IsShown(said), Is.True);
        Assert.That(((TextBlock)said).Text,
            Is.EqualTo(view == AudioPlayerView.Mini ? "2 of 5" : "Reconnecting (2 of 5)…"));
        Assert.That(IsShown(Part(player, "AudioDismissFailure")), Is.False);
    }

    // What went wrong, and a station connected to again, take the place of what they replace: the player keeps its size,
    // and the bar's display keeps its width.
    [TestCaseSource(nameof(Views))]
    public void TheSize_StaysWhileSomethingIsSaid(AudioPlayerView view)
    {
        Size<double> SizeOf(Action<SayingPlayer> say)
        {
            var player = Laid(new SayingPlayer { View = view }, sayer =>
            {
                sayer.Live();
                sayer.Title("Radio");
                sayer.Sing("Artist - Song");
                say(sayer);
            });
            player.Measure(new Size<double>(760, 600));
            return player.DesiredSize;
        }

        var playing = SizeOf(_ => { });
        var failed = SizeOf(sayer =>
            sayer.Fail(new AudioTrack(new Uri("http://radio.example.com/stream"), "Radio"), AudioPlaybackProblem.Aac));
        var reconnecting = SizeOf(sayer => sayer.Reconnect(2, 5));

        Assert.That(failed.Height, Is.EqualTo(playing.Height).Within(0.5), "failed");
        Assert.That(reconnecting.Height, Is.EqualTo(playing.Height).Within(0.5), "reconnecting");
        Assert.That(failed.Width, Is.EqualTo(playing.Width).Within(0.5), "failed");
        Assert.That(reconnecting.Width, Is.EqualTo(playing.Width).Within(0.5), "reconnecting");
    }

    // The close button in the display clears the failure.
    [TestCaseSource(nameof(Views))]
    public void TheCloseButton_ClearsTheFailure(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
            sayer.Fail(new AudioTrack(new SoundMemoryStorage([1, 2, 3]), "Broken song"), AudioPlaybackProblem.None));
        var close = (Button)Part(player, "AudioDismissFailure");
        Assert.That(IsShown(close), Is.True);

        close.Command.Execute(close.CommandParameter);
        TreeLoop.Flush(player);

        Assert.That(player.HasFailed, Is.False);
        Assert.That(IsShown(Part(player, "AudioFailedTitle")), Is.False);
    }

    private static void AssertSaid(IUIComponent player, AudioPlayerView view, string title, string shortTitle,
        string detail)
    {
        var said = Part(player, "AudioFailedTitle");
        Assert.That(IsShown(said), Is.True);
        if (view == AudioPlayerView.Mini)
        {
            Assert.That(((TextBlock)said).Text, Is.EqualTo(shortTitle));
            Assert.That(ToolTipService.GetToolTip(said.VisualParent as AdamantiumComponent), Is.EqualTo(detail));
            return;
        }

        Assert.That(((TextBlock)said).Text, Is.EqualTo(title));
        var message = Part(player, "AudioFailedMessage");
        Assert.That(IsShown(message), Is.True);
        Assert.That(((TextBlock)message).Text, Is.EqualTo(detail));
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

    // While a file's sound waits for its storage, the look says so, its time stays shown, and the button still pauses.
    [TestCaseSource(nameof(Views))]
    public void ASoundBuffering_IsSaid_AndThePlayButtonPauses(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
        {
            sayer.Title("Song");
            sayer.Buffer();
        });

        Assert.That(IsShown(Part(player, "AudioBuffering")), Is.True);
        Assert.That(IsShown(Part(player, "AudioTime")), Is.True);
        Assert.That(AutomationProperties.GetName(Part(player, "AudioPlayPause")), Is.EqualTo("Pause"));

        player.Play();
        TreeLoop.Flush(player);
        Assert.That(IsShown(Part(player, "AudioBuffering")), Is.False);
    }

    // A station that dropped and ran dry: the try is said, and the wait not said over it a second time.
    [TestCaseSource(nameof(Views))]
    public void AStationReconnecting_AndBuffering_SaysTheTryOnly(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer =>
        {
            sayer.Live();
            sayer.Buffer();
            sayer.Reconnect(1, 5);
        });

        Assert.That(IsShown(Part(player, "AudioReconnecting")), Is.True);
        Assert.That(IsShown(Part(player, "AudioBuffering")), Is.False);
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
        TreeLoop.Flush(player);

        Assert.That(IsShown(Part(player, "AudioSong")), Is.True);
    }

    // One row has room for the song alone: a station that says none is said by its name there, and a file by neither.
    [Test]
    public void AStationThatSaysNoSong_IsNamedInTheBar()
    {
        var player = Laid(new SayingPlayer { View = AudioPlayerView.Bar }, sayer => sayer.Title("Jazz"));
        Assert.That(IsShown(Part(player, "AudioStation")), Is.False, "a file");

        player.Connect();
        TreeLoop.Flush(player);
        Assert.That(IsShown(Part(player, "AudioStation")), Is.False, "connecting is said in its place");

        player.Play();
        TreeLoop.Flush(player);
        Assert.That(IsShown(Part(player, "AudioStation")), Is.True);
        Assert.That(((TextBlock)Part(player, "AudioStation")).Text, Is.EqualTo("Jazz"));

        player.Sing("Artist - Song");
        TreeLoop.Flush(player);
        Assert.That(IsShown(Part(player, "AudioStation")), Is.False, "the song has the place");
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
        TreeLoop.Of(player);
        player.ApplyCurrentTheme();
        TreeLoop.Of(player);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(player);
        say(player);
        TreeLoop.Flush(player);
        player.Measure(new Size<double>(700, 600));
        player.Arrange(new Rect(0, 0, 700, 600));
        return player;
    }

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
