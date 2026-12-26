using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Printing;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Printing;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// The sheets' preview zoomed from its status bar: whole at first and staying whole as its room changes, zoomed in by any of
// its ways, 100% the sheet as large as it prints, and whole again from the zoom's card.
public partial class PrintDialogPreviewTests
{
    private static ZoomBox Zoom(Window window) =>
        window.GetVisualDescendants().OfType<ZoomBox>().Single(box => box.Name == "PART_Zoom");

    private static Slider ZoomSlider(Window window) =>
        window.GetVisualDescendants().OfType<Slider>().Single(slider => slider.Name == "PART_ZoomSlider");

    private static StatusBarItem StatusZoom(Window window) =>
        window.GetVisualDescendants().OfType<StatusBarItem>().Single(item => item.Name == "PART_StatusZoom");


    // Whole: the sheet as large as the room lets it be on one side, no larger on the other - and so again in a larger
    // window; the status bar says the zoom that is, and saying it does not take the sheet out of whole.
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
            Assert.That(StatusZoom(window).Content, Is.EqualTo(zoom.ScaleX.ToString("0%")));
            Assert.That(ZoomSlider(window).Value, Is.EqualTo(zoom.ZoomPosition).Within(1e-9));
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
        var fitsZoomed = zoom.FitsContent;
        var extentZoomed = zoom.ScrollPart.ExtentSize;
        var viewport = zoom.ScrollPart.ViewportSize;
        zoom.FitContentCommand.Execute(null);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(zoomed, Is.EqualTo(whole * zoom.ZoomStep).Within(1e-9));
            Assert.That(fitsZoomed, Is.False, "zoomed, not whole");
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

    // The slider: 100% in its middle, the limits at its ends; moved, it zooms both ways alike.
    [Test]
    public void TheSlider_HasAHundredPercentInItsMiddle_AndTheLimitsAtItsEnds()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3), Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);
        var slider = ZoomSlider(window);

        // As a drag moves it: the current value, under the binding.
        slider.SetCurrentValue(Slider.ValueProperty, 0.5);
        Settle(window);
        var middle = zoom.ScaleX;
        var middleY = zoom.ScaleY;
        zoom.ZoomTo(zoom.MaxScale);
        Settle(window);
        var atMost = slider.Value;
        zoom.ZoomTo(zoom.MinScale);
        Settle(window);
        var atLeast = slider.Value;
        var thumb = slider.GetVisualDescendants().OfType<Adamantium.UI.Controls.Primitives.Thumb>().Single();

        Assert.Multiple(() =>
        {
            Assert.That(thumb.Bounds.Height, Is.LessThanOrEqualTo(14), "the bar's small slider");
            Assert.That(middle, Is.EqualTo(1).Within(1e-9));
            Assert.That(middleY, Is.EqualTo(1).Within(1e-9), "both ways alike");
            Assert.That(atMost, Is.EqualTo(1).Within(1e-9));
            Assert.That(atLeast, Is.EqualTo(0).Within(1e-9));
        });
    }

    // 100% from the zoom's card is the sheet as large as it prints: an A4 sheet in DIPs, with the room round it.
    [Test]
    public void AHundredPercent_IsTheSheetAsLargeAsItPrints()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3), Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);
        var preview = window.GetVisualDescendants().OfType<PrintPreview>().Single();

        zoom.ResetZoomCommand.Execute(null);
        Settle(window);
        var sheet = dialog.Sheets.Sheet.Size;
        var extent = zoom.ScrollPart.ExtentSize;

        Assert.Multiple(() =>
        {
            Assert.That(zoom.ScaleX, Is.EqualTo(1).Within(1e-9));
            Assert.That(zoom.ScaleY, Is.EqualTo(1).Within(1e-9), "both ways alike - the sheet keeps its proportions");
            Assert.That(zoom.FitsContent, Is.False);
            Assert.That(StatusZoom(window).Content, Is.EqualTo("100%"));
            Assert.That(preview.Paper.Width, Is.EqualTo(sheet.Width).Within(1));
            Assert.That(preview.Paper.Height, Is.EqualTo(sheet.Height).Within(1));
            Assert.That(extent.Width, Is.EqualTo(preview.DesiredSize.Width).Within(1), "shown as large as it prints");
            Assert.That(extent.Height, Is.EqualTo(preview.DesiredSize.Height).Within(1));
        });
    }

    // The zoom's card, opened from the percent: its field says the zoom and sets it, its buttons are the zoom box's own.
    [Test]
    public void TheZoomsCard_SaysTheZoom_AndSetsIt()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3), Paper = PaperSize.A4 };
        var window = Shown(dialog);
        var zoom = Zoom(window);

        dialog.ToggleZoomCardCommand.Execute();
        Settle(window);
        var card = window.GetVisualDescendants().OfType<Popup>().Single(popup => popup.Name == "PART_ZoomCard");
        var parts = ((IUIComponent)card.Child).GetVisualDescendants().ToArray();
        var percent = parts.OfType<NumericUpDown>().Single(box => box.Name == "PART_ZoomPercent");
        var shown = percent.Value;
        var was = zoom.Zoom;
        var actualSize = parts.OfType<Button>().Single(button => button.Name == "PART_ZoomActualSize");
        var wholeSheet = parts.OfType<Button>().Single(button => button.Name == "PART_WholeSheet");
        percent.Value = 150;
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(card.IsOpen, Is.True);
            Assert.That(shown, Is.EqualTo(was * 100).Within(1e-6));
            Assert.That(zoom.ScaleX, Is.EqualTo(1.5).Within(1e-9));
            Assert.That(zoom.ScaleY, Is.EqualTo(1.5).Within(1e-9));
            Assert.That(percent.Minimum, Is.EqualTo(zoom.MinScale * 100).Within(1e-9));
            Assert.That(percent.Maximum, Is.EqualTo(zoom.MaxScale * 100).Within(1e-9));
            Assert.That(actualSize.Height, Is.EqualTo(22), "the bar's card: buttons as tall as the bar's");
            Assert.That(percent.Height, Is.EqualTo(22), "...and its field");
            Assert.That(percent.MinWidth, Is.EqualTo(0), "...no wider than it is told");
            Assert.That(((Adamantium.UI.Controls.Decorators.Border)card.Child).Classes, Does.Contain("StatusBarCard"));
            Assert.That((((Adamantium.UI.Controls.Decorators.Border)card.Child).Background as Adamantium.UI.Core.Media.SolidColorBrush)?.Color.A,
                Is.EqualTo(255), "solid, as a floating pane is - not glass over one");
            Assert.That(actualSize.Command, Is.SameAs(zoom.ResetZoomCommand));
            Assert.That(wholeSheet.Command, Is.SameAs(zoom.FitContentCommand));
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
