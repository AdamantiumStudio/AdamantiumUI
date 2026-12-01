using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Printing;
using Adamantium.UI.Core.Printing;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// The sheets' preview zoomed: whole at first and kept whole as its room changes, zoomed in by any of its ways, 100% the
// sheet as large as it prints, and whole again at a click.
public partial class PrintDialogPreviewTests
{
    private static ZoomBox Zoom(Window window) =>
        window.GetVisualDescendants().OfType<ZoomBox>().Single(box => box.Name == "PART_Zoom");

    private static NumericUpDown ZoomPercent(Window window) =>
        window.GetVisualDescendants().OfType<NumericUpDown>().Single(box => box.Name == "PART_ZoomPercent");

    private static ToggleButton WholeSheet(Window window) =>
        window.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name == "PART_WholeSheet");

    // Whole: the sheet as large as the room lets it be on one side, no larger on the other - and so again in a larger
    // window; the field shows the zoom that is, and showing it does not take the sheet out of whole.
    [Test]
    public void TheSheet_ShowsWhole_AndStaysWholeAsItsRoomChanges()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3), Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);
        var scroll = zoom.ScrollPart;
        var small = zoom.ScaleX;
        var fitsSmall = Fits(scroll.ExtentSize, scroll.ViewportSize);

        window.Width = window.ClientWidth = 1400;
        window.Height = window.ClientHeight = 1000;
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(fitsSmall, Is.True, "whole in the first window");
            Assert.That(Fits(scroll.ExtentSize, scroll.ViewportSize), Is.True, "whole in the larger one");
            Assert.That(zoom.ScaleX, Is.GreaterThan(small * 1.2), "larger with the room");
            Assert.That(zoom.FitsContent, Is.True);
            Assert.That(WholeSheet(window).IsChecked, Is.True);
            Assert.That(ZoomPercent(window).Value, Is.EqualTo(zoom.ScaleX * 100).Within(1e-6));
        });
    }

    // A step in, by the button, leaves whole; "Whole sheet" fits it again.
    [Test]
    public void ZoomingIn_LeavesTheWholeSheet_AndWholeSheetFitsItAgain()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3), Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);
        var whole = zoom.ScaleX;

        zoom.ZoomInCommand.Execute(null);
        Settle(window);
        var zoomed = zoom.ScaleX;
        var checkedZoomed = WholeSheet(window).IsChecked;
        var extentZoomed = zoom.ScrollPart.ExtentSize;
        var viewport = zoom.ScrollPart.ViewportSize;
        WholeSheet(window).IsChecked = true;
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(zoomed, Is.EqualTo(whole * zoom.ZoomStep).Within(1e-9));
            Assert.That(checkedZoomed, Is.False, "zoomed, not whole");
            Assert.That(extentZoomed.Height, Is.GreaterThan(viewport.Height + 1), "scrolls zoomed in");
            Assert.That(zoom.ScaleX, Is.EqualTo(whole).Within(whole * 1e-3), "whole again");
            Assert.That(zoom.FitsContent, Is.True);
        });
    }

    // At the zoom's limits the step that would pass them is off, and comes back a step inside them.
    [Test]
    public void AtTheZoomsLimits_TheStepPastThemIsOff()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3), Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);

        zoom.ZoomTo(zoom.MaxScale);
        var inAtMost = zoom.ZoomInCommand.CanExecute();
        zoom.ZoomOutCommand.Execute();
        var inBelow = zoom.ZoomInCommand.CanExecute();
        zoom.ZoomTo(zoom.MinScale);
        var outAtLeast = zoom.ZoomOutCommand.CanExecute();

        Assert.Multiple(() =>
        {
            Assert.That(inAtMost, Is.False);
            Assert.That(inBelow, Is.True);
            Assert.That(outAtLeast, Is.False);
            Assert.That(zoom.ZoomInCommand.CanExecute(), Is.True);
        });
    }

    // 100% typed is the sheet as large as it prints: an A4 sheet in DIPs, with the room round it.
    [Test]
    public void AHundredPercent_IsTheSheetAsLargeAsItPrints()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3), Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);
        var preview = window.GetVisualDescendants().OfType<PrintPreview>().Single();

        ZoomPercent(window).Value = 100;
        Settle(window);
        var sheet = dialog.Sheets.Sheet.Size;
        var extent = zoom.ScrollPart.ExtentSize;

        Assert.Multiple(() =>
        {
            Assert.That(zoom.ScaleX, Is.EqualTo(1).Within(1e-9));
            Assert.That(zoom.ScaleY, Is.EqualTo(1).Within(1e-9), "both ways alike - the sheet keeps its proportions");
            Assert.That(zoom.FitsContent, Is.False);
            Assert.That(preview.Paper.Width, Is.EqualTo(sheet.Width).Within(1));
            Assert.That(preview.Paper.Height, Is.EqualTo(sheet.Height).Within(1));
            Assert.That(extent.Width, Is.EqualTo(preview.DesiredSize.Width).Within(1), "shown as large as it prints");
            Assert.That(extent.Height, Is.EqualTo(preview.DesiredSize.Height).Within(1));
        });
    }

    // Zoomed in, the pictures are made a step finer for each doubling past 100%, no finer than a printer is sent.
    [Test]
    public void ZoomedIn_ThePicturesAreMadeFiner_UpToAPrintersResolution()
    {
        var document = new ResolutionRecordingDocument();
        var dialog = new PrintDialog { IsInline = true, Document = document, Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);

        zoom.ZoomTo(1);
        Settle(window);
        var atHundred = document.PreparedDotsPerInch;
        zoom.ZoomTo(1.5);
        Settle(window);
        var atOneAndAHalf = document.PreparedDotsPerInch;
        zoom.ZoomTo(4);
        Settle(window);
        var atFour = document.PreparedDotsPerInch;

        Assert.Multiple(() =>
        {
            Assert.That(atHundred, Is.EqualTo(96));
            Assert.That(atOneAndAHalf, Is.EqualTo(192));
            Assert.That(atFour, Is.EqualTo(384));
        });
    }

    private static bool Fits(Adamantium.Mathematics.Size<double> extent, Adamantium.Mathematics.Size<double> viewport) =>
        extent.Width <= viewport.Width + 1 && extent.Height <= viewport.Height + 1 &&
        (System.Math.Abs(extent.Width - viewport.Width) <= 1 || System.Math.Abs(extent.Height - viewport.Height) <= 1);
}
