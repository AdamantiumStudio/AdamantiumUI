using System.Linq;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI.Audio;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using NUnit.Framework;
using Path = Adamantium.UI.Controls.Shapes.Path;

namespace Adamantium.XamlTests;

// Where things stand: an icon in the middle of its button, a row's text in the middle of the row, all within the look.
public partial class AudioPlayerThemeTests
{
    [TestCaseSource(nameof(Views))]
    public void TheIcons_StandInTheMiddleOfTheirButtons(AudioPlayerView view)
    {
        var player = Laid(new SayingPlayer { View = view }, sayer => sayer.Title("Song"));
        var icons = player.GetVisualDescendants().OfType<Path>()
            .Where(icon => IsShown(icon) && ButtonOf(icon) != null).ToList();
        Assert.That(icons, Is.Not.Empty);

        Assert.Multiple(() =>
        {
            foreach (var icon in icons)
            {
                var button = ButtonOf(icon);
                var name = AutomationProperties.GetAutomationId(button);
                var drawn = icon.RenderBounds;
                Assert.That(Left(icon) + drawn.X + drawn.Width / 2,
                    Is.EqualTo(Left(button) + button.RenderSize.Width / 2).Within(0.5), $"{name} across");
                Assert.That(Top(icon) + drawn.Y + drawn.Height / 2,
                    Is.EqualTo(MiddleOf(button)).Within(0.5), $"{name} down");
            }
        });
    }

    [Test]
    public void TheButtons_StandInOneRow()
    {
        var player = Laid(new SayingPlayer(), sayer => sayer.Title("Song"));

        var ids = new[]
            { "AudioPrevious", "AudioPlayPause", "AudioStop", "AudioNext", "AudioRepeat", "AudioShuffle" };
        var middles = ids.Select(id => MiddleOf(Part(player, id))).ToList();

        Assert.That(middles.Max() - middles.Min(), Is.LessThanOrEqualTo(0.5));
    }

    [Test]
    public async Task TheTextOfARow_StandsInItsMiddle()
    {
        var player = Listed("A", "B");
        await using var session = await Driving(player);
        await session.WaitForIdleAsync();
        var row = Rows(player)[0];
        var texts = Items(player)[0].GetVisualDescendants().OfType<TextBlock>()
            .Where(text => IsShown(text) && text.RenderSize.Height > 0).ToList();
        Assert.That(texts, Is.Not.Empty);

        Assert.Multiple(() =>
        {
            foreach (var text in texts)
            {
                // As drawn: a stretched text takes the row's height and draws at its top.
                Assert.That(Top(text) + text.DesiredSize.Height / 2, Is.EqualTo(MiddleOf(row)).Within(1),
                    $"\"{text.Text}\"");
            }
        });
    }

    [TestCase(900, 330)]
    [TestCase(701, 330)]
    [TestCase(680, null)]
    [TestCase(600, null)]
    [TestCase(520, null)]
    public void TheBar_KeepsItsPartsApart_InANarrowRow(double width, double? display)
    {
        var player = Laid(new SayingPlayer { View = AudioPlayerView.Bar }, sayer => sayer.Title("Song"));

        player.Measure(new Size<double>(width, 60));
        player.Arrange(new Rect(0, 0, width, 60));

        var screen = Screen(player);
        var parts = new[] { "AudioPlayPause", "AudioStop" }.Select(id => Part(player, id)).Append(screen)
            .Append(Part(player, IsShown(Part(player, "AudioPosition")) ? "AudioPosition" : "AudioWaveform"))
            .Append(Part(player, "AudioDuration")).Append(Part(player, "AudioRepeat")).Append(Part(player, "AudioVolume"))
            .ToList();
        Assert.Multiple(() =>
        {
            for (var i = 1; i < parts.Count; i++)
            {
                Assert.That(Left(parts[i]), Is.GreaterThanOrEqualTo(Right(parts[i - 1])), $"{parts[i]} after {parts[i - 1]}");
            }

            Assert.That(Right(parts[^1]), Is.LessThanOrEqualTo(width));
            if (display is { } wide) Assert.That(screen.RenderSize.Width, Is.EqualTo(wide).Within(1.5));
        });
    }

    [TestCase("A")]
    [TestCase("A song whose title is much longer than the display of the bar has room to show at once")]
    public void TheBar_WithRoomForAnything_IsAsWideWhateverPlays(string title)
    {
        var player = Laid(new SayingPlayer { View = AudioPlayerView.Bar }, sayer => sayer.Title(title));

        player.Measure(new Size<double>(double.PositiveInfinity, 60));
        player.Arrange(new Rect(0, 0, player.DesiredSize.Width, 60));

        Assert.That(Screen(player).RenderSize.Width, Is.EqualTo(330).Within(0.5));
    }

    [TestCase(560)]
    [TestCase(480)]
    public void TheFullLook_DrawsTheSpectrumBesideAStationsMarks(double width)
    {
        var player = Laid(new SayingPlayer { Width = width }, sayer => sayer.Live());
        var spectrum = player.GetVisualDescendants().OfType<Spectrum>().Single();

        Assert.Multiple(() =>
        {
            Assert.That(Left(spectrum) - Left(Screen(player)), Is.GreaterThanOrEqualTo(300), "the marks have their room");
            Assert.That(Right(spectrum), Is.LessThanOrEqualTo(Right(Screen(player))));
            if (width >= 560) Assert.That(spectrum.RenderSize.Width, Is.EqualTo(190).Within(0.5));
        });
    }

    private static IUIComponent Screen(IUIComponent player) =>
        player.GetVisualDescendants().OfType<Adamantium.UI.Controls.Decorators.Border>().Single(border => border.Name == "Screen");

    private static double Right(IUIComponent element) => Left(element) + element.RenderSize.Width;

    // Nothing waits: what would say so takes no room, and the bar ends before the edge.
    [Test]
    public void TheSmallestLook_HoldsAStation()
    {
        var player = Laid(new SayingPlayer { View = AudioPlayerView.Mini }, sayer => sayer.Live());

        var bar = player.GetVisualDescendants().OfType<Adamantium.UI.Controls.Decorators.Border>()
            .Single(border => border.Background is Adamantium.UI.Core.Media.PatternBrush);

        Assert.That(Left(bar) + bar.RenderSize.Width,
            Is.LessThanOrEqualTo(Left(player) + player.RenderSize.Width - player.Padding.Right));
    }

    private static ButtonBase ButtonOf(IUIComponent icon) =>
        icon.GetVisualAncestors().OfType<ButtonBase>().FirstOrDefault();

    private static double Left(IUIComponent element) => element.WorldTransform.M41;

    private static double Top(IUIComponent element) => element.WorldTransform.M42;

    private static double MiddleOf(IUIComponent element) => Top(element) + element.RenderSize.Height / 2;
}
