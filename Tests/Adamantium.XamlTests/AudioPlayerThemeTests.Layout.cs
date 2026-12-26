using System.Linq;
using System.Threading.Tasks;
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
