using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Printing;
using Adamantium.UITests.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Printing;

/// <summary>An element printed as it shows: each element drawn by its own rendering where it lies in the element, cut,
/// faded and hidden as on the screen; on a page of its own size, which the print scales to the sheet, where it takes one
/// sheet, or laid on the sheets inside what the printer reaches and run on over them.</summary>
public class ElementPrintDocumentTests
{
    // A sheet of 400 by 300 the printer reaches 360 by 240 of, from (20, 30).
    private static readonly PrintPage Sheet = new(new PaperSize("Test", 400, 300), PageOrientation.Portrait,
        new Thickness(20, 30, 20, 30));

    private static Border Card(double width, double height, out Border inner)
    {
        inner = new Border
        {
            Width = 50,
            Height = 20,
            Margin = new Thickness(30, 10, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Colors.Blue),
        };
        var card = new Border { Width = width, Height = height, Background = new SolidColorBrush(Colors.Red), Child = inner };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(card);
        return card;
    }

    private static Vector2<double> OriginOf(Matrix4x4F transform)
    {
        var at = Vector3F.TransformCoordinate(new Vector3F(0, 0, 0), transform);
        return new Vector2<double>(at.X, at.Y);
    }

    private static Vector2<double> Scaled(Matrix4x4F transform)
    {
        var at = Vector3F.TransformCoordinate(new Vector3F(1, 0, 0), transform);
        return new Vector2<double>(at.X - OriginOf(transform).X, 0);
    }

    [Test]
    public void AnElementTakingOneSheet_IsAPageOfItsOwnSize_EachElementWhereItLiesInIt()
    {
        var card = Card(200, 100, out _);
        var document = new ElementPrintDocument(card, "Card");
        var session = new RecordingDrawingSession();

        Assert.That(document.Paginate(Sheet), Is.EqualTo(1));
        document.DrawPage(0, session);

        var drawn = session.Geometries.Select(entry => OriginOf(entry.Transform)).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(document.PageSize(0), Is.EqualTo(new Size<double>(200, 100)));
            Assert.That(drawn, Has.Length.EqualTo(2), "the card and the box in it");
            Assert.That(drawn[0], Is.EqualTo(new Vector2<double>(0, 0)), "the card at the page's corner");
            Assert.That(drawn[1], Is.EqualTo(new Vector2<double>(30, 10)), "the box at its margin inside the card");
            Assert.That(session.GroupsOpen, Is.Zero);
        });
    }

    // A part of an element - a page of an editor showing several - is printed alone, its corner at the page's.
    [Test]
    public void ARegionOfAnElement_IsPrintedAlone_OnAPageOfItsSize()
    {
        var card = Card(200, 100, out _);
        var document = new ElementPrintDocument(card) { Region = new Rect(30, 10, 50, 20) };
        var session = new RecordingDrawingSession();

        Assert.That(document.Paginate(Sheet), Is.EqualTo(1), "the region fits one sheet");
        document.DrawPage(0, session);

        Assert.Multiple(() =>
        {
            Assert.That(document.PageSize(0), Is.EqualTo(new Size<double>(50, 20)));
            Assert.That(OriginOf(session.Geometries[1].Transform), Is.EqualTo(new Vector2<double>(0, 0)),
                "the box filling the region at the page's corner");
            Assert.That(OriginOf(session.Geometries[0].Transform), Is.EqualTo(new Vector2<double>(-30, -10)),
                "the card moved with it");
        });
    }

    [Test]
    public void ATallElement_RunsOnDownTheSheets()
    {
        var card = Card(200, 500, out _);
        var document = new ElementPrintDocument(card);
        var session = new RecordingDrawingSession();

        Assert.That(document.Paginate(Sheet), Is.EqualTo(3), "500 over 240 a sheet");
        document.DrawPage(1, session);

        Assert.Multiple(() =>
        {
            Assert.That(document.PageSize(1), Is.Null, "laid on the sheet, not a page of its own size");
            Assert.That(OriginOf(session.Geometries[0].Transform), Is.EqualTo(new Vector2<double>(20, 30 - 240)),
                "the second sheet starts 240 down the card");
        });
    }

    // Fitted to the sheet - the print's default - a small element is stretched to the sheet's width or height, whichever
    // it reaches first, turned a quarter where it is larger so. The sheet stands up, as the print dialog has it for a
    // document with no way up of its own.
    [TestCase(100, 200, false)]
    [TestCase(200, 100, true)]
    public void ASmallElement_IsStretchedToTheSheet_TurnedWhereItIsLargerSo(double width, double height, bool turned)
    {
        var document = new ElementPrintDocument(Card(width, height, out _));
        var sheets = new PrintSheets(document,
            new PrintSettings { Paper = PaperSize.A4, Orientation = PrintOrientation.Portrait }, PrinterCapabilities.Pdf);
        var session = new RecordingDrawingSession();

        sheets.Paginate(sheets.Sheet);
        sheets.DrawPage(0, session);

        var area = sheets.Sheet.ContentArea;
        var drawn = turned ? new Size<double>(height, width) : new Size<double>(width, height);
        var scale = System.Math.Min(area.Width / drawn.Width, area.Height / drawn.Height);
        var card = session.Geometries[0].Transform;
        var along = Vector3F.TransformCoordinate(new Vector3F(1, 0, 0), card) -
                    Vector3F.TransformCoordinate(Vector3F.Zero, card);
        Assert.Multiple(() =>
        {
            Assert.That(scale, Is.GreaterThan(1), "larger than it shows");
            Assert.That(along.Length(), Is.EqualTo(scale).Within(1e-4), "as large as the sheet takes");
            Assert.That(System.Math.Abs(along.Y) > System.Math.Abs(along.X), Is.EqualTo(turned));
        });
    }

    [Test]
    public void AsItIs_ASmallElementKeepsItsSize_InTheMiddleOfTheSheet()
    {
        var document = new ElementPrintDocument(Card(200, 100, out _));
        var sheets = new PrintSheets(document, new PrintSettings
        {
            Paper = PaperSize.A4,
            Orientation = PrintOrientation.Portrait,
            Scaling = PrintScaling.ActualSize,
        }, PrinterCapabilities.Pdf);
        var session = new RecordingDrawingSession();

        sheets.Paginate(sheets.Sheet);
        sheets.DrawPage(0, session);

        var area = sheets.Sheet.ContentArea;
        var card = session.Geometries[0].Transform;
        Assert.Multiple(() =>
        {
            Assert.That(Scaled(card).X, Is.EqualTo(1).Within(1e-6));
            Assert.That(OriginOf(card).X, Is.EqualTo(area.X + (area.Width - 200) / 2).Within(1e-3));
            Assert.That(OriginOf(card).Y, Is.EqualTo(area.Y + (area.Height - 100) / 2).Within(1e-3));
        });
    }

    [Test]
    public void ASheet_LeavesOutWhatLiesWhollyOnOtherSheets()
    {
        var card = Card(200, 500, out var inner);
        inner.Margin = new Thickness(30, 400, 0, 0);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(card);
        var document = new ElementPrintDocument(card);
        var first = new RecordingDrawingSession();
        var second = new RecordingDrawingSession();

        document.Paginate(Sheet);
        document.DrawPage(0, first);
        document.DrawPage(1, second);

        Assert.Multiple(() =>
        {
            Assert.That(first.Geometries, Has.Count.EqualTo(1), "the box 400 down is not on the first sheet");
            Assert.That(second.Geometries, Has.Count.EqualTo(2), "the card runs on over the second, the box with it");
        });
    }

    [Test]
    public void AWideElement_ShrunkToTheWidthTakesOneSheet_OrAtItsOwnSizeRunsOnAcross()
    {
        var card = Card(720, 100, out _);
        var fitted = new ElementPrintDocument(card);
        var own = new ElementPrintDocument(card, fit: ElementFit.None);
        var session = new RecordingDrawingSession();

        Assert.Multiple(() =>
        {
            Assert.That(fitted.Paginate(Sheet), Is.EqualTo(1));
            Assert.That(own.Paginate(Sheet), Is.EqualTo(2), "720 over 360 a sheet, across");
        });

        own.DrawPage(1, session);
        Assert.Multiple(() =>
        {
            Assert.That(fitted.PageSize(0), Is.EqualTo(new Size<double>(720, 100)),
                "a page of its own size, which the print scales to the sheet");
            Assert.That(own.PageSize(0), Is.Null);
            Assert.That(OriginOf(session.Geometries[0].Transform), Is.EqualTo(new Vector2<double>(20 - 360, 30)),
                "the second sheet across starts 360 into the card");
        });
    }

    [Test]
    public void AnElementCutToItsBoundsAndFaded_IsCutAndFadedOnTheSheet_AndAHiddenOneIsLeftOut()
    {
        var card = Card(200, 100, out var inner);
        card.ClipToBounds = true;
        card.Opacity = 0.5;
        inner.Visibility = Visibility.Hidden;
        var document = new ElementPrintDocument(card);
        var session = new RecordingDrawingSession();

        document.Paginate(Sheet);
        document.DrawPage(0, session);

        Assert.Multiple(() =>
        {
            Assert.That(session.Groups.Count(group => group.Opacity == 0.5), Is.EqualTo(1), "faded once, as a whole");
            Assert.That(session.Groups.Count(group => group.Clip is RectangleGeometry), Is.EqualTo(2),
                "cut to the page, and to the card");
            Assert.That(session.Geometries, Has.Count.EqualTo(1), "the hidden box draws nothing");
            Assert.That(session.GroupsOpen, Is.Zero);
        });
    }

    [Test]
    public void Fades_MultiplyDownToEachElementsOwnDrawing_AndALayerIsFadedWhole()
    {
        var card = Card(200, 100, out var inner);
        card.Opacity = 0.5;
        inner.Opacity = 0.5;
        var session = new RecordingDrawingSession();
        var document = new ElementPrintDocument(card);
        document.Paginate(Sheet);
        document.DrawPage(0, session);

        var layered = Card(200, 100, out var held);
        layered.Opacity = 0.5;
        layered.IsLayer = true;
        held.Opacity = 0.5;
        var whole = new RecordingDrawingSession();
        document = new ElementPrintDocument(layered);
        document.Paginate(Sheet);
        document.DrawPage(0, whole);

        Assert.Multiple(() =>
        {
            Assert.That(session.Groups.Select(group => group.Opacity).Where(opacity => opacity < 1),
                Is.EqualTo(new[] { 0.5, 0.25 }), "the card's own drawing, then the box's - faded by both");
            Assert.That(whole.Groups.Select(group => group.Opacity).Where(opacity => opacity < 1),
                Is.EqualTo(new[] { 0.5, 0.5 }), "the layer as a whole, then the box in it by its own fade alone");
        });
    }

    [Test]
    public void ALayer_IsFadedByTheFadesAboveIt_TooAsOnTheScreen()
    {
        var card = Card(200, 100, out var inner);
        card.Opacity = 0.5;
        inner.IsLayer = true;
        inner.Opacity = 0.5;
        var session = new RecordingDrawingSession();
        var document = new ElementPrintDocument(card);

        document.Paginate(Sheet);
        document.DrawPage(0, session);

        Assert.That(session.Groups.Select(group => group.Opacity).Where(opacity => opacity < 1),
            Is.EqualTo(new[] { 0.5, 0.25 }), "the card's own drawing, then the box laid down by both fades");
    }

    [Test]
    public void WhatARoundedStrokedElementHolds_IsCutInsideItsStroke()
    {
        var card = Card(200, 100, out _);
        card.ClipToBounds = true;
        card.CornerRadius = new Adamantium.ProceduralGeometry.CornerRadius(14);
        card.BorderThickness = new Thickness(3);
        card.BorderBrush = new SolidColorBrush(Colors.Black);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(card);
        var session = new RecordingDrawingSession();
        var document = new ElementPrintDocument(card);

        document.Paginate(Sheet);
        document.DrawPage(0, session);

        var clips = session.Groups.Select(group => group.Clip).OfType<RectangleGeometry>().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(clips, Has.Length.EqualTo(3), "the sheet, the card's edge, inside its stroke");
            Assert.That(clips[1].Rect, Is.EqualTo(new Rect(0, 0, 200, 100)));
            Assert.That(clips[1].CornerRadius.TopLeft, Is.EqualTo(14));
            Assert.That(clips[2].Rect, Is.EqualTo(new Rect(3, 3, 194, 94)));
            Assert.That(clips[2].CornerRadius.TopLeft, Is.EqualTo(11));
        });
    }

    [Test]
    public void APage_IsDrawnOnlyOnceTheElementIsLaidOnASheet_AndOnlyOneItMade()
    {
        var document = new ElementPrintDocument(Card(200, 100, out _));

        Assert.Throws<System.InvalidOperationException>(() => document.DrawPage(0, new RecordingDrawingSession()));
        document.Paginate(Sheet);
        Assert.Throws<System.ArgumentOutOfRangeException>(() => document.DrawPage(1, new RecordingDrawingSession()));
    }

    [Test]
    public void Printing_LeavesTheElementsRenderingAsItWas()
    {
        var card = Card(200, 100, out var inner);
        var before = (card.IsGeometryValid, inner.IsGeometryValid);
        var document = new ElementPrintDocument(card);

        document.Paginate(Sheet);
        document.DrawPage(0, new RecordingDrawingSession());

        Assert.That((card.IsGeometryValid, inner.IsGeometryValid), Is.EqualTo(before));
    }
}
