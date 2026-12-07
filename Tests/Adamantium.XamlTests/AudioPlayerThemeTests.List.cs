using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.Pulsar;
using Adamantium.UI.Audio;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// The list in its theme: a row dropped moves before the one it lands on, and files dropped on the list are put in where
// they land. As the engine raises the drop on the list; the gesture itself, which needs real windows, is the sandbox's
// scenario.
public partial class AudioPlayerThemeTests
{
    // Dropped before another, or after the last (-1); dropped by itself, before it or after it, it stays.
    [TestCase(0, 3, "B C A D")]
    [TestCase(3, 1, "A D B C")]
    [TestCase(1, -1, "A C D B")]
    [TestCase(2, 2, "A B C D")]
    [TestCase(2, 3, "A B C D")]
    public async Task ARowDropped_MovesWhereItLands(int row, int at, string order)
    {
        var player = Listed("A", "B", "C", "D");
        await using var session = await Driving(player);
        var data = new DataPackage();
        data.Set(player.Tracks[row]);
        await Press(session, row);

        var over = Raise(List(player), DragDropEvents.DragOverEvent, data, at, Rows(player)[row]);
        Raise(List(player), DragDropEvents.DropEvent, data, at, Rows(player)[row]);

        Assert.That(over.Effects, Is.EqualTo(DragDropEffects.Move));
        Assert.That(string.Join(" ", player.Tracks.Select(track => track.Name)), Is.EqualTo(order));
    }

    // The list scrolls: with the gap open before the last row, the list scrolled to its end - as a drag held at its edge
    // scrolls it - puts the pointer at its bottom after the last row, not before it.
    [Test]
    public async Task TheGapBeforeTheLastRow_LeavesRoomToDropAfterIt()
    {
        var player = Listed("A", "B", "C", "D", "E", "F", "G", "H", "I", "J");
        await using var session = await Driving(player);
        var list = List(player);
        var panel = (IDropGapPanel)list.ItemsHostPanel;
        var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assume.That(scroller.ExtentSize.Height, Is.GreaterThan(scroller.ViewportSize.Height), "the list must scroll");

        panel.ShowDropGap(new DropSlot(9), null);
        await session.WaitForIdleAsync();
        scroller.SetScrollOffset(new Vector2<double>(0, scroller.ExtentSize.Height));
        await session.WaitForIdleAsync();
        var bottom = scroller.TranslatePoint(new Vector2<double>(10, scroller.ViewportSize.Height - 2), (IUIComponent)panel);

        Assert.That(panel.TryGetDropSlot(bottom, null, out var slot), Is.True);
        Assert.That(slot.Index, Is.EqualTo(10));
    }

    // A track added to a list longer than it shows is scrolled to; one moved within it is not.
    [Test]
    public async Task ATrackAdded_IsScrolledTo()
    {
        var player = Listed("A", "B", "C", "D", "E", "F", "G", "H", "I", "J");
        await using var session = await Driving(player);
        var scroller = List(player).GetVisualDescendants().OfType<ScrollViewer>().First();
        Assume.That(scroller.ExtentSize.Height, Is.GreaterThan(scroller.ViewportSize.Height), "the list must scroll");

        player.Tracks.Move(0, 9);
        await session.WaitForIdleAsync();
        var afterMove = scroller.ScrollOffset.Y;

        player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(Silence()), "K"));
        await session.WaitForIdleAsync();

        Assert.That(afterMove, Is.Zero);
        Assert.That(scroller.ScrollOffset.Y,
            Is.EqualTo(scroller.ExtentSize.Height - scroller.ViewportSize.Height).Within(0.5), "the new last row is shown");
    }

    // A track listed twice, A B A: the row dragged is the one that moves, and it lands where the line showed - not by the
    // other row of the same track.
    [TestCase(1, 2, "A B A")]
    [TestCase(2, 1, "A A B")]
    public async Task ATrackListedTwice_MovesByTheRowsNotTheTrack(int row, int at, string order)
    {
        var player = Listed("A", "B");
        player.Tracks.Add(player.Tracks[0]);
        await using var session = await Driving(player);
        var data = new DataPackage();
        data.Set(player.Tracks[row]);
        await Press(session, row);

        Raise(List(player), DragDropEvents.DragOverEvent, data, at, Rows(player)[row]);
        Raise(List(player), DragDropEvents.DropEvent, data, at, Rows(player)[row]);

        Assert.That(string.Join(" ", player.Tracks.Select(track => track.Name)), Is.EqualTo(order));
    }

    // Dropped between the first and the second, in the order they came; a folder is not taken.
    [Test]
    public async Task FilesDropped_AreListedWhereTheyLand()
    {
        var folder = Directory.CreateTempSubdirectory("audio-list-");
        try
        {
            var first = Path.Combine(folder.FullName, "One.flac");
            var second = Path.Combine(folder.FullName, "Two.mp3");
            File.WriteAllBytes(first, [1, 2, 3]);
            File.WriteAllBytes(second, [1, 2, 3]);
            var player = Listed("A", "B");
            await using var session = await Driving(player);
            var data = new DataPackage();
            data.Set(DataFormats.Files, new[] { first, folder.FullName, second });

            var over = Raise(List(player), DragDropEvents.DragOverEvent, data, 1);
            var drop = Raise(List(player), DragDropEvents.DropEvent, data, 1);

            Assert.Multiple(() =>
            {
                Assert.That(over.Effects, Is.EqualTo(DragDropEffects.Copy));
                Assert.That(drop.Handled, Is.True);
                Assert.That(player.Tracks.Select(track => track.Name), Is.EqualTo(new[] { "A", "One", "Two", "B" }));
            });
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // Files only promised land when another application promised them, as every drag on Wayland does; promised from
    // inside, a picture's, they do not.
    [TestCase(false, "A Promised B")]
    [TestCase(true, "A B")]
    public async Task FilesPromised_LandOnlyFromOutside(bool fromInside, string order)
    {
        var file = Path.Combine(Path.GetTempPath(), $"Promised-{Path.GetRandomFileName()}.ogg");
        File.WriteAllBytes(file, [1, 2, 3]);
        try
        {
            var player = Listed("A", "B");
            await using var session = await Driving(player);
            var data = new DataPackage();
            data.SetDeferred(DataFormats.Files, () => new[] { file });
            var source = fromInside ? new object() : null;

            Raise(List(player), DragDropEvents.DragOverEvent, data, 1, source);
            Raise(List(player), DragDropEvents.DropEvent, data, 1, source);

            Assert.That(string.Join(" ", player.Tracks.Select(track => track.Name.StartsWith("Promised") ? "Promised" : track.Name)),
                Is.EqualTo(order));
        }
        finally
        {
            File.Delete(file);
        }
    }

    // What is neither a row of the list nor a file does not land there.
    [Test]
    public async Task SomethingElse_DoesNotLand()
    {
        var player = Listed("A", "B");
        await using var session = await Driving(player);
        var data = new DataPackage();
        data.Set(DataFormats.Text, "Not a song");

        var over = Raise(List(player), DragDropEvents.DragOverEvent, data, 1);
        Raise(List(player), DragDropEvents.DropEvent, data, 1);

        Assert.That(over.Effects, Is.EqualTo(DragDropEffects.None));
        Assert.That(player.Tracks.Select(track => track.Name), Is.EqualTo(new[] { "A", "B" }));
    }

    // The row chosen is not the current track: choosing plays nothing, and the current one's row is marked whichever is
    // chosen.
    [Test]
    public async Task ARowChosen_IsNotTheCurrentTrack_WhoseRowIsMarked()
    {
        var player = Listed("A", "B", "C");
        await using var session = await Driving(player);
        player.CurrentTrack = player.Tracks[1];
        List(player).SelectedItem = player.Tracks[2];
        await session.WaitForIdleAsync();

        Assert.That(player.CurrentTrack, Is.SameAs(player.Tracks[1]));
        Assert.That(Items(player).Select(item => item.IsCurrent), Is.EqualTo(new[] { false, true, false }));
    }

    // Enter plays the row chosen, Delete takes it off: keys of the theme, only while the list has the focus.
    [Test]
    public async Task EnterAndDelete_ActOnTheRowChosen()
    {
        var player = Listed("A", "B", "C");
        await using var session = await Driving(player);
        var list = List(player);
        list.SelectedItem = player.Tracks[2];
        Rows(player)[2].Focus();
        await session.WaitForIdleAsync();

        await session.Find(By.Id("AudioTracks")).PressKeysAsync("Enter");
        Assert.That(player.CurrentTrack?.Name, Is.EqualTo("C"));

        list.SelectedItem = player.Tracks[0];
        await session.WaitForIdleAsync();
        await session.Find(By.Id("AudioTracks")).PressKeysAsync("Delete");
        Assert.That(player.Tracks.Select(track => track.Name), Is.EqualTo(new[] { "B", "C" }));
    }

    private static AudioTrackItem[] Items(IUIComponent player) =>
        player.GetVisualDescendants().OfType<AudioTrackItem>().ToArray();

    private static AudioPlayerControl Listed(params string[] names)
    {
        var player = new AudioPlayerControl();
        foreach (var name in names)
        {
            player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(Silence()), name));
        }

        return player;
    }

    // A tenth of a second of silence, as a WAV file: 16-bit mono at 8 kHz.
    private static byte[] Silence()
    {
        const int rate = 8000;
        const int samples = rate / 10;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + samples * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        writer.Write(new byte[samples * 2]);
        writer.Flush();
        return stream.ToArray();
    }

    private static async Task<AutomationSession> Driving(UIComponent content)
    {
        var window = new Window { Width = 800, Height = 700, ClientWidth = 800, ClientHeight = 700, Content = content };
        var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        return session;
    }

    // A drag of a row starts with a press on it.
    private static Task Press(AutomationSession session, int row) =>
        session.Find(By.Id("AudioTracks")).Child(By.Type(AutomationControlType.ListItem).At(row)).ClickAsync();

    private static ListBox List(IUIComponent player) => player.GetVisualDescendants().OfType<ListBox>().Single();

    private static ListBoxItem[] Rows(IUIComponent player) =>
        player.GetVisualDescendants().OfType<ListBoxItem>().ToArray();

    // As the engine raises it on the list: what is dragged, from where, and the place its insertion line shows.
    private static DragDropEventArgs Raise(IObservableComponent target, RoutedEvent routedEvent, IDataPackage data,
        int at, object source = null)
    {
        var args = new DragDropEventArgs(data, source, default) { InsertIndex = at, RoutedEvent = routedEvent };
        target.RaiseEvent(args);
        return args;
    }
}
