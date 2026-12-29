using System;
using System.IO;
using Adamantium.Core.Commands;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>
/// <c>DragDrop.DoDragDrop</c> - starting a drag from CODE, for the gestures the engine cannot recognize itself (a
/// context menu's "Move to…", a keyboard pick-up, a source that is not an element). No pointer is involved in starting
/// one, which is exactly what makes it testable here; the drop itself needs a window, so what is covered is the session:
/// it starts, it carries the payload, it refuses to overlap another, and it lets go cleanly.
/// </summary>
[TestFixture]
public class ProgrammaticDragTests
{
    private Border _source;

    // A real 2x2 PNG: the file fallback only offers what it can recognize as a picture, so arbitrary bytes will not do.
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7D" +
        "AcdvqGQAAAATSURBVBhXY/jPwPAfDBkY/oMBAEnICfeW3k0uAAAAAElFTkSuQmCC");

    [SetUp]
    public void SetUp()
    {
        _source = new Border { Width = 100, Height = 40, UIContext = TreeLoop.Context };
        var root = new Grid();
        root.Children.Add(_source);
        root.Measure(new Size<double>(100, 40));
        root.Arrange(new Rect(0, 0, 100, 40));
    }

    // The drag is its context's, shared by the tests: a test that left one running would break every test after it.
    [TearDown]
    public void TearDown() => ReleaseButton();

    // Ending a drag the way the engine does - the left button coming up. DoDragDrop subscribes the same handler a press
    // would, so this is the real completion path, not a test-only back door.
    private void ReleaseButton()
    {
        PointerInput.Release(_source);
    }

    [Test]
    public void DoDragDrop_StartsWithoutAPress_AndHandsThePayloadToDragStarted()
    {
        object payload = null;
        DragDrop.SetDragStartedCommand(_source, new TestCommand(arg => payload = ((DragDropEventArgs)arg).Data?.Get<string>()));

        var started = DragDrop.DoDragDrop(_source, "Item 42");

        Assert.That(started, Is.True);
        Assert.That(payload, Is.EqualTo("Item 42"), "the payload passed to DoDragDrop must reach the source unchanged");
    }

    // No payload given: the source's own DragDrop.DragData stands in, so a code-started drag on a source that already
    // declares its data needs to say nothing twice.
    [Test]
    public void DoDragDrop_WithoutData_FallsBackToTheSourcesDragData()
    {
        object payload = null;
        DragDrop.SetDragData(_source, "from the attached property");
        DragDrop.SetDragStartedCommand(_source, new TestCommand(arg => payload = ((DragDropEventArgs)arg).Data?.Get<string>()));

        DragDrop.DoDragDrop(_source);

        Assert.That(payload, Is.EqualTo("from the attached property"));
    }

    // One drag at a time, and the session must be given back afterwards - a leak here would leave the whole app unable
    // to drag anything again.
    [Test]
    public void DoDragDrop_RefusesToOverlapAnother_AndFreesTheSessionOnRelease()
    {
        Assert.That(DragDrop.DoDragDrop(_source, "first"), Is.True);
        Assert.That(DragDrop.DoDragDrop(_source, "second"), Is.False, "a second drag must not start while one is in flight");

        ReleaseButton();

        Assert.That(DragDrop.DoDragDrop(_source, "third"), Is.True, "the session must be free again once the gesture ended");
    }

    // Each context drags on its own - a universe's scene beside the application's windows: a drag in one leaves the
    // other free to start its own.
    [Test]
    public void ADragInOneContext_LeavesAnotherFreeToStartItsOwn()
    {
        var elsewhere = new Border
        {
            Width = 100, Height = 40, UIContext = IUIContext.Create(new Adamantium.UI.Core.Dispatcher.UIDispatcher(), null, null, new DragSession())
        };

        Assert.That(DragDrop.DoDragDrop(_source, "here"), Is.True);
        Assert.That(DragDrop.DoDragDrop(elsewhere, "elsewhere"), Is.True, "the other context's drag is not this one");
        Assert.That(DragDrop.DoDragDrop(_source, "again"), Is.False, "this context's drag is still in flight");

        ReleaseIn(elsewhere);
        Assert.That(DragDrop.DoDragDrop(elsewhere, "once more"), Is.True, "the other context's drag ended on its release");
        ReleaseIn(elsewhere);
    }

    // The left button coming up on the mouse of the element's own context.
    private static void ReleaseIn(Border element) =>
        element.RaiseEvent(new PointerReleasedEventArgs(element.UIContext.Pointers.MousePointer, MouseButtons.Left,
            InputModifiers.None, 0)
        {
            RoutedEvent = PointerEvents.PointerReleasedEvent,
            Properties = PointerPointProperties.FromMouse(InputModifiers.None)
        });

    // The gesture ends through the ordinary path, so the source hears the outcome - None here, because there is no
    // window and therefore no drop target under the pointer.
    [Test]
    public void ReleasingTheButton_RunsDragCompletedWithTheOutcome()
    {
        DragDropEffects? outcome = null;
        DragDrop.SetDragCompletedCommand(_source, new TestCommand(arg => outcome = ((DragDropEventArgs)arg).Effects));

        DragDrop.DoDragDrop(_source, "Item 42");
        ReleaseButton();

        Assert.That(outcome, Is.EqualTo(DragDropEffects.None));
    }

    // A control dragging its own content hears the outcome as an event on itself; handling it answers for the source,
    // and the command is left alone.
    [Test]
    public void TheSourceHearsDragCompleted_AndHandlingItKeepsTheCommandFromRunning()
    {
        DragDropEffects? heard = null;
        var commandRuns = 0;
        _source.AddHandler(DragDropEvents.DragCompletedEvent, new DragDropEventHandler((_, e) =>
        {
            heard = e.Effects;
            e.Handled = true;
        }));
        DragDrop.SetDragCompletedCommand(_source, new TestCommand(_ => commandRuns++));

        DragDrop.DoDragDrop(_source, "Item 42");
        ReleaseButton();

        Assert.Multiple(() =>
        {
            Assert.That(heard, Is.EqualTo(DragDropEffects.None));
            Assert.That(commandRuns, Is.Zero);
        });
    }

    [Test]
    public void DoDragDrop_RefusesAnEmptyEffectMask()
    {
        Assert.That(DragDrop.DoDragDrop(_source, "nothing allowed", DragDropEffects.None), Is.False);
    }

    // OfferImagesAsFiles: the opt-in that makes a dragged picture droppable on the many targets that ask only for a
    // file list. The file must be a PROMISE - a drag that goes nowhere must not touch the disk.
    [Test]
    public void OfferImagesAsFiles_AddsAPromisedFile_WithoutWritingIt()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Adamantium", "drag-tests");
        var previous = (DragDropOptions.OfferImagesAsFiles, DragDropOptions.ImageFileDirectory);
        DragDropOptions.OfferImagesAsFiles = true;
        DragDropOptions.ImageFileDirectory = directory;
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        try
        {
            var package = new DataPackage();
            package.Set(DataFormats.Image, TinyPng);

            DragDrop.DoDragDrop(_source, package);

            Assert.That(package.Contains(DataFormats.Files), Is.True, "the picture must also be offered as a file");
            Assert.That(package.IsDeferred(DataFormats.Files), Is.True);
            Assert.That(Directory.Exists(directory), Is.False, "nothing may be written until a target asks");

            var files = package.Get(DataFormats.Files) as string[];
            Assert.That(files, Has.Length.EqualTo(1));
            Assert.That(File.ReadAllBytes(files[0]), Is.EqualTo(TinyPng));
            Assert.That(files[0], Does.EndWith(".png"), "the extension must match what the bytes actually are");
        }
        finally
        {
            (DragDropOptions.OfferImagesAsFiles, DragDropOptions.ImageFileDirectory) = previous;
        }
    }

    // A source that already says which files it means owns that decision - the fallback must not overwrite it.
    [Test]
    public void OfferImagesAsFiles_LeavesAnExplicitFileListAlone()
    {
        var previous = DragDropOptions.OfferImagesAsFiles;
        DragDropOptions.OfferImagesAsFiles = true;
        try
        {
            var package = new DataPackage();
            package.Set(DataFormats.Image, TinyPng);
            var said = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "the-source-said-so.png");
            package.Set(DataFormats.Files, new[] { said });

            DragDrop.DoDragDrop(_source, package);

            Assert.That(package.Get(DataFormats.Files), Is.EqualTo(new[] { said }));
        }
        finally
        {
            DragDropOptions.OfferImagesAsFiles = previous;
        }
    }

    [Test]
    public void WithoutTheOptIn_APictureCarriesNoFile()
    {
        var package = new DataPackage();
        package.Set(DataFormats.Image, TinyPng);

        DragDrop.DoDragDrop(_source, package);

        Assert.That(package.Contains(DataFormats.Files), Is.False, "off by default - it writes to disk");
    }

    private sealed class TestCommand : ICommand
    {
        private readonly Action<object> _run;
        public TestCommand(Action<object> run) => _run = run;
        public bool CanExecute(object parameter = null) => true;
        public void Execute(object parameter = null) => _run(parameter);
        public event EventHandler CanExecuteChanged;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
