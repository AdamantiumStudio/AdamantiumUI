using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Printing;
using Adamantium.UITests.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Printing;

/// <summary>The print dialog's own options, as arithmetic: which pages, the printer's choices fitted to what it can do,
/// and pages laid out on sheets - scaled, placed, several to a sheet.</summary>
public class PrintSheetsTests
{
    /// <summary>Pages that each draw one rectangle of their whole size - where it lands is where the page went.</summary>
    private sealed class Pages(int count) : IPrintDocument
    {
        public PrintPage LaidOutOn { get; private set; }

        public bool HasOwnMargins { get; init; }

        public string Title => "Pages";

        public int Paginate(PrintPage page)
        {
            LaidOutOn = page;
            return count;
        }

        public void DrawPage(int index, IDrawingSession session)
        {
            var size = LaidOutOn.Size;
            session.DrawGeometry(new SolidColorBrush(new Color((byte)index, (byte)0, (byte)0, (byte)255)),
                new RectangleGeometry(new Rect(0, 0, size.Width, size.Height)), null);
        }
    }

    /// <summary>Where page rectangle <paramref name="drawn"/> lands on the sheet.</summary>
    private static Rect Landed((Brush Brush, Geometry Geometry, Pen Pen, Matrix4x4F Transform) drawn)
    {
        var box = ((RectangleGeometry)drawn.Geometry).Rect;
        var m = drawn.Transform;
        var left = box.X * m.M11 + m.M41;
        var top = box.Y * m.M22 + m.M42;
        return new Rect(left, top, box.Width * m.M11, box.Height * m.M22);
    }

    [TestCase("1-3, 5", 6, new[] { 0, 1, 2, 4 })]
    [TestCase("8-", 10, new[] { 7, 8, 9 })]
    [TestCase("-2", 5, new[] { 0, 1 })]
    [TestCase("5, 1, 5", 6, new[] { 0, 4 })]
    [TestCase("3-30", 4, new[] { 2, 3 })]
    public void ChosenPages_AreTheOnesWrittenOut_InOrder_OncEach(string text, int count, int[] expected)
    {
        Assert.That(PageRange.TryParse(text, out var range), Is.True);
        Assert.That(range.Pages(count, 0), Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase("0")]
    [TestCase("4-2")]
    [TestCase("a")]
    [TestCase("1,,x")]
    public void WhatIsNotPageNumbers_IsNoRange(string text) =>
        Assert.That(PageRange.TryParse(text, out _), Is.False);

    [Test]
    public void TheCurrentPage_IsTheOneShown_LimitedToTheDocument()
    {
        Assert.That(PageRange.Current.Pages(5, 3), Is.EqualTo(new[] { 3 }));
        Assert.That(PageRange.Current.Pages(5, 9), Is.EqualTo(new[] { 4 }));
        Assert.That(PageRange.All.Pages(3, 0), Is.EqualTo(new[] { 0, 1, 2 }));
    }

    // A choice the printer does not offer goes back to its default; what it offers stays.
    [Test]
    public void SettingsFittedToAPrinter_KeepOnlyWhatItOffers()
    {
        var capabilities = new PrinterCapabilities
        {
            Papers = [PaperSize.Letter, PaperSize.Legal],
            DefaultPaper = PaperSize.Letter,
            MaxCopies = 99,
            Duplex = [DuplexMode.OneSided, DuplexMode.LongEdge],
            Colors = [PrintColorMode.Grayscale],
            Qualities = [new PrintQuality(300, 300), new PrintQuality(600, 600)],
            DefaultQuality = new PrintQuality(600, 600),
            Trays = ["Auto", "Manual"],
        };
        var asked = new PrintSettings
        {
            Printer = new Printer("laser", "Laser"),
            Paper = PaperSize.A4,
            Copies = 500,
            Duplex = DuplexMode.ShortEdge,
            Color = PrintColorMode.Color,
            Quality = new PrintQuality(1200, 1200),
            Tray = "Manual",
            PagesPerSheet = 3,
            ScalePercent = 1000,
        };

        var fitted = asked.FitTo(capabilities);

        Assert.Multiple(() =>
        {
            Assert.That(fitted.Paper, Is.EqualTo(PaperSize.Letter), "no A4: the printer's own default");
            Assert.That(fitted.Copies, Is.EqualTo(99));
            Assert.That(fitted.Duplex, Is.EqualTo(DuplexMode.OneSided));
            Assert.That(fitted.Color, Is.EqualTo(PrintColorMode.Grayscale));
            Assert.That(fitted.Quality, Is.EqualTo(new PrintQuality(600, 600)));
            Assert.That(fitted.Tray, Is.EqualTo("Manual"), "offered, so it stays");
            Assert.That(fitted.PagesPerSheet, Is.EqualTo(1));
            Assert.That(fitted.ScalePercent, Is.EqualTo(400));
            Assert.That(fitted.Collate, Is.False, "it does not collate");
        });
    }

    // Laid out on the sheet with margins of its own, which the printer may not reach: fitted inside what it reaches.
    [Test]
    public void APageWithItsOwnMargins_FitsTheSheetInsideThePrintersMargins_Centered()
    {
        var capabilities = new PrinterCapabilities
        {
            Margins = new Dictionary<string, Thickness> { [PaperSize.A4.Name] = new Thickness(20) },
        };
        var document = new Pages(1) { HasOwnMargins = true };
        var sheets = new PrintSheets(document, new PrintSettings { Paper = PaperSize.A4 }, capabilities);

        Assert.That(sheets.Paginate(sheets.Sheet), Is.EqualTo(1));
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        var landed = Landed(session.Geometries.Single());
        var scale = Math.Min((PaperSize.A4.Width - 40) / PaperSize.A4.Width, (PaperSize.A4.Height - 40) / PaperSize.A4.Height);
        Assert.That(landed.Width, Is.EqualTo(PaperSize.A4.Width * scale).Within(1e-2));
        Assert.That(landed.X, Is.EqualTo(20).Within(1e-2), "A4's width is what fits between the margins first");
        Assert.That(landed.Y + landed.Height / 2, Is.EqualTo(PaperSize.A4.Height / 2).Within(1e-2), "centered down");
        Assert.That(session.Groups.Single().Clip, Is.InstanceOf<RectangleGeometry>(), "cut to what the printer reaches");
    }

    // A rectangle a page draws by itself is a shape moved with the page, not one placed by layout.
    [Test]
    public void ARectangleAPageDraws_GoesOnAsItsShape_MovedWithThePage()
    {
        Matrix4x4F transform = Matrix4x4.CreateScale(0.5f, 0.5f, 1f) * Matrix4x4.CreateTranslation(10f, 20f, 0f);
        var recording = new RecordingDrawingSession();
        var session = new TransformedDrawingSession(recording, transform);
        var brush = new SolidColorBrush(Mathematics.Colors.Red);

        session.DrawRectangle(brush, new Rect(0, 0, 100, 50), new CornerRadius(4));
        session.DrawBorder(brush, new Rect(0, 0, 100, 50), new CornerRadius(0), null, new Thickness(0));

        Assert.That(recording.Rectangles, Is.Empty, "no placement it did not ask for");
        Assert.That(recording.Geometries, Has.Count.EqualTo(2));
        Assert.That(recording.Geometries.Select(drawn => drawn.Transform), Is.All.EqualTo(transform));
        Assert.That(Landed(recording.Geometries[1]), Is.EqualTo(new Rect(10, 20, 50, 25)));
    }

    [Test]
    public void APageAtItsOwnSize_KeepsItsPlaceOnTheSheet()
    {
        var sheets = new PrintSheets(new Pages(1), new PrintSettings { Scaling = PrintScaling.ActualSize },
            PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        Assert.That(Landed(session.Geometries.Single()), Is.EqualTo(new Rect(0, 0, PaperSize.A4.Width,
            PaperSize.A4.Height)));
    }

    // Four pages to a portrait sheet: two across, two down, each a quarter of the sheet, in reading order.
    [Test]
    public void FourPagesToASheet_AreLaidTwoByTwo_InReadingOrder()
    {
        var sheets = new PrintSheets(new Pages(6), new PrintSettings { PagesPerSheet = 4 }, PrinterCapabilities.Pdf);

        Assert.That(sheets.Paginate(sheets.Sheet), Is.EqualTo(2), "six pages fill two sheets");
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);
        var landed = session.Geometries.Select(Landed).ToList();
        Assert.That(landed, Has.Count.EqualTo(4));
        Assert.That(landed[0].Width, Is.EqualTo(PaperSize.A4.Width / 2).Within(1e-2));
        Assert.That(landed[1].X, Is.GreaterThan(landed[0].X), "the second to the right of the first");
        Assert.That(landed[2].Y, Is.GreaterThan(landed[0].Y), "the third below the first");

        var second = new RecordingDrawingSession();
        sheets.DrawPage(1, second);
        Assert.That(second.Geometries, Has.Count.EqualTo(2), "pages 5 and 6");
    }

    // Two portrait pages on a portrait sheet are larger one above the other than side by side.
    [Test]
    public void TwoPagesToASheet_TakeTheWayThatShowsThemLargest()
    {
        var sheets = new PrintSheets(new Pages(2), new PrintSettings { PagesPerSheet = 2 }, PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        var landed = session.Geometries.Select(Landed).ToList();
        Assert.That(landed[1].Y, Is.GreaterThan(landed[0].Y));
        Assert.That(landed[1].X, Is.EqualTo(landed[0].X).Within(1e-2));
    }

    [Test]
    public void TheRange_PicksThePagesPrinted_AndTheDocumentIsLaidOutOnTheSheet()
    {
        PageRange.TryParse("2, 4", out var range);
        var document = new Pages(5);
        var sheets = new PrintSheets(document, new PrintSettings
        {
            Range = range,
            Paper = PaperSize.Letter,
            Orientation = PrintOrientation.Landscape,
        }, PrinterCapabilities.Pdf);

        Assert.That(sheets.Paginate(sheets.Sheet), Is.EqualTo(2));
        Assert.That(sheets.Pages, Is.EqualTo(new[] { 1, 3 }));
        Assert.That(document.LaidOutOn.Size.Width, Is.EqualTo(PaperSize.Letter.Height), "landscape letter");
        var session = new RecordingDrawingSession();
        sheets.DrawPage(1, session);
        Assert.That(((SolidColorBrush)session.Geometries.Single().Brush).Color.R, Is.EqualTo(3), "the fourth page");
    }

    [Test]
    public void NoPagesChosen_IsOneBlankSheet()
    {
        PageRange.TryParse("9", out var range);
        var sheets = new PrintSheets(new Pages(2), new PrintSettings { Range = range }, PrinterCapabilities.Pdf);

        Assert.That(sheets.Paginate(sheets.Sheet), Is.EqualTo(1));
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);
        Assert.That(session.Geometries, Is.Empty);
    }

    // Where the four corners of a page rectangle land, turned or not: their box, and where its top left corner went.
    private static (Rect Box, Vector2<double> TopLeft) Corners((Brush Brush, Geometry Geometry, Pen Pen, Matrix4x4F Transform) drawn)
    {
        var box = ((RectangleGeometry)drawn.Geometry).Rect;
        var m = drawn.Transform;
        Vector2<double> At(double x, double y) => new(x * m.M11 + y * m.M21 + m.M41, x * m.M12 + y * m.M22 + m.M42);
        var corners = new[] { At(box.X, box.Y), At(box.Right, box.Y), At(box.X, box.Bottom), At(box.Right, box.Bottom) };
        var left = corners.Min(corner => corner.X);
        var top = corners.Min(corner => corner.Y);
        return (new Rect(left, top, corners.Max(corner => corner.X) - left, corners.Max(corner => corner.Y) - top),
            corners[0]);
    }

    // The center of what the printer reaches of the sheet.
    private static Vector2<double> MiddleOf(PrintSheets sheets)
    {
        var size = sheets.Sheet.Size;
        var margins = sheets.Sheet.PrintableMargins;
        return new Vector2<double>((margins.Left + size.Width - margins.Right) / 2,
            (margins.Top + size.Height - margins.Bottom) / 2);
    }

    private static Rect Printed(PrintSheets sheets, int sheet = 0, int page = 0)
    {
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(sheet, session);
        return Corners(session.Geometries[page]).Box;
    }

    [Test]
    public void APageOfItsOwnSize_IsPrintedAtThatSize_Centered()
    {
        var sheets = new PrintSheets(new OwnSizePrintDocument(new Size<double>(300, 400)),
            new PrintSettings { Scaling = PrintScaling.ActualSize }, PrinterCapabilities.Pdf);
        var box = Printed(sheets);
        var middle = MiddleOf(sheets);

        Assert.Multiple(() =>
        {
            Assert.That(box.Width, Is.EqualTo(300).Within(1e-2));
            Assert.That(box.Height, Is.EqualTo(400).Within(1e-2));
            Assert.That(box.X + box.Width / 2, Is.EqualTo(middle.X).Within(1e-2), "not centered across");
            Assert.That(box.Y + box.Height / 2, Is.EqualTo(middle.Y).Within(1e-2), "not centered down");
        });
    }

    // At its own size a page lying across goes on the paper turned its way, as it is - small or the paper's size.
    [TestCase(600, 400)]
    [TestCase(1000, 700)]
    public void APageLyingAcross_AtItsOwnSize_GoesAsItIs_OnThePaperTurnedItsWay(double width, double height)
    {
        var sheets = new PrintSheets(new OwnSizePrintDocument(new Size<double>(width, height)),
            new PrintSettings { Paper = PaperSize.A4, Scaling = PrintScaling.ActualSize }, PrinterCapabilities.Pdf);
        var box = Printed(sheets);

        Assert.Multiple(() =>
        {
            Assert.That(sheets.SheetOf(0, sheets.Sheet).Orientation, Is.EqualTo(PageOrientation.Landscape));
            Assert.That(box.Width, Is.EqualTo(width).Within(1e-2), "turned");
        });
    }

    // The paper turned keeps what the printer cannot reach where it is on the paper: its edges go round with it.
    [Test]
    public void ThePaperTurned_TakesThePrintersMargins_RoundWithIt()
    {
        var capabilities = new PrinterCapabilities
        {
            Margins = new Dictionary<string, Thickness> { [PaperSize.A4.Name] = new Thickness(10, 20, 30, 40) },
        };
        var sheets = new PrintSheets(new OwnSizePrintDocument(new Size<double>(PaperSize.A4.Height, PaperSize.A4.Width)),
            new PrintSettings { Paper = PaperSize.A4 }, capabilities);
        sheets.Paginate(sheets.Sheet);

        var turned = sheets.SheetOf(0, sheets.Sheet);
        Assert.Multiple(() =>
        {
            Assert.That(turned.Size.Width, Is.EqualTo(PaperSize.A4.Height));
            Assert.That(turned.PrintableMargins, Is.EqualTo(new Thickness(40, 10, 20, 30)), "the bottom edge to the left");
        });
    }

    // Margins chosen go with the paper turned, limited to what it allows: never where the printer cannot reach, and
    // leaving room on the sheet lying across, lower than it is wide.
    [Test]
    public void MarginsChosen_OnThePaperTurned_StayWithinWhatItAllows()
    {
        var capabilities = new PrinterCapabilities
        {
            Margins = new Dictionary<string, Thickness> { [PaperSize.A4.Name] = new Thickness(10, 20, 30, 40) },
        };
        var settings = new PrintSettings
        {
            Paper = PaperSize.A4,
            Margins = PrintMargins.Custom,
            CustomMargins = new Thickness(10, 450, 30, 450),
        };
        var sheets = new PrintSheets(new OwnSizePrintDocument(new Size<double>(PaperSize.A4.Height, PaperSize.A4.Width)),
            settings, capabilities);
        sheets.Paginate(sheets.Sheet);

        var turned = sheets.SheetOf(0, sheets.Sheet);
        var margins = turned.Margins.Value;
        Assert.Multiple(() =>
        {
            Assert.That(margins.Left, Is.EqualTo(40), "the printer reaches no nearer the turned left edge");
            Assert.That(margins.Top + margins.Bottom, Is.LessThan(turned.Size.Height - 1), "room left down the sheet");
            Assert.That(turned.ContentArea.Height, Is.GreaterThan(1));
        });
    }

    // Pages of both ways, one to a sheet, printed as in the document: each goes on the paper its own way, as Word prints
    // a section on its side. Every sheet one way puts them all so, a page lying the other way upright, shrunk to fit.
    [TestCase(PrintOrientation.Document, PageOrientation.Portrait, PageOrientation.Landscape, true)]
    [TestCase(PrintOrientation.Portrait, PageOrientation.Portrait, PageOrientation.Portrait, false)]
    [TestCase(PrintOrientation.Landscape, PageOrientation.Landscape, PageOrientation.Landscape, false)]
    public void PagesOfBothWays_GoOnThePaperAsTheWayChosenSays(PrintOrientation chosen, PageOrientation first,
        PageOrientation second, bool follows)
    {
        var sheets = new PrintSheets(new OwnSizePrintDocument(new Size<double>(400, 600), new Size<double>(600, 400)),
            new PrintSettings { Paper = PaperSize.A4, Orientation = chosen }, PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);

        Assert.Multiple(() =>
        {
            Assert.That(sheets.FollowsPagesWayUp, Is.EqualTo(follows));
            Assert.That(new[] { sheets.SheetOf(0, sheets.Sheet), sheets.SheetOf(1, sheets.Sheet) }
                .Select(sheet => sheet.Orientation), Is.EqualTo(new[] { first, second }));
        });
    }

    // Copies a printer does not make are sent: each copy its sheets again - in order, or each sheet's copies together.
    // On both sides each copy starts on a sheet of paper of its own - an odd one ends on a blank back - and each sheet's
    // copies together repeat the front and the back of a sheet of paper as a pair. -1 is a blank side.
    [TestCase(true, DuplexMode.OneSided, new[] { 0, 1, 2, 0, 1, 2 })]
    [TestCase(false, DuplexMode.OneSided, new[] { 0, 0, 1, 1, 2, 2 })]
    [TestCase(true, DuplexMode.LongEdge, new[] { 0, 1, 2, -1, 0, 1, 2, -1 })]
    [TestCase(false, DuplexMode.LongEdge, new[] { 0, 1, 0, 1, 2, -1, 2, -1 })]
    public void CopiesAPrinterDoesNotMake_AreSent_InTheOrderChosen(bool collate, DuplexMode sides, int[] drawn)
    {
        var document = new Pages(3);
        var settings = new PrintSettings
        {
            Printer = new Printer("p", "P"), Copies = 2, Collate = collate, Duplex = sides,
        };
        var sheets = new PrintSheets(document, settings, new PrinterCapabilities { MaxCopies = 1 });
        var count = sheets.Paginate(sheets.Sheet);
        var pages = new List<int>();
        for (var sheet = 0; sheet < count; sheet++)
        {
            var session = new RecordingDrawingSession();
            sheets.DrawPage(sheet, session);
            pages.Add(session.Geometries.Count == 0 ? -1 : ((SolidColorBrush)session.Geometries.Single().Brush).Color.R);
        }

        Assert.Multiple(() =>
        {
            Assert.That(sheets.SendsCopies, Is.True);
            Assert.That(pages, Is.EqualTo(drawn));
        });
    }

    // Copies sent are limited to the most sent, whoever asks.
    [Test]
    public void CopiesSent_AreLimitedToTheMostSent()
    {
        var sheets = new PrintSheets(new Pages(1),
            new PrintSettings { Printer = new Printer("p", "P"), Copies = 100_000 }, new PrinterCapabilities());

        Assert.That(sheets.Paginate(sheets.Sheet), Is.EqualTo(PrintSettings.MostCopies));
    }

    // A printer that makes copies, and a file, are sent one copy's sheets.
    [TestCase(5)]
    [TestCase(1)]
    public void CopiesThePrinterMakes_OrAFile_AreNotSent(int maxCopies)
    {
        var printer = maxCopies > 1 ? new Printer("p", "P") : Printer.Pdf;
        var sheets = new PrintSheets(new Pages(3), new PrintSettings { Printer = printer, Copies = 2 },
            new PrinterCapabilities { MaxCopies = maxCopies });

        Assert.Multiple(() =>
        {
            Assert.That(sheets.Paginate(sheets.Sheet), Is.EqualTo(3));
            Assert.That(sheets.SendsCopies, Is.False);
        });
    }

    // Several to a sheet keep the way chosen, and a page lying across lies across in its cell: never turned.
    [Test]
    public void SeveralToASheet_KeepTheWayChosen_APageLyingAcrossUprightInItsCell()
    {
        var page = new Size<double>(PaperSize.A4.Height, PaperSize.A4.Width);
        var sheets = new PrintSheets(new OwnSizePrintDocument(page, page, page, page),
            new PrintSettings { Paper = PaperSize.A4, PagesPerSheet = 4 }, PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        Assert.Multiple(() =>
        {
            Assert.That(sheets.FollowsPagesWayUp, Is.False);
            Assert.That(sheets.SheetOf(0, sheets.Sheet), Is.SameAs(sheets.Sheet));
            Assert.That(session.Geometries.Select(drawn => drawn.Transform.M12), Is.All.EqualTo(0f), "turned");
        });
    }

    // Laid out on the sheet - a text document laid out anew - pages take the sheet's way: nothing to follow.
    [Test]
    public void PagesLaidOutOnTheSheet_KeepTheWayChosen()
    {
        var sheets = new PrintSheets(new Pages(2), new PrintSettings { Paper = PaperSize.A4 }, PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);

        Assert.Multiple(() =>
        {
            Assert.That(sheets.FollowsPagesWayUp, Is.False);
            Assert.That(sheets.SheetOf(1, sheets.Sheet), Is.SameAs(sheets.Sheet));
        });
    }

    // Laid out on the sheet - a text document - pages are never turned, even several to a sheet in cells lying across.
    [Test]
    public void PagesLaidOutOnTheSheet_AreNotTurned_TwoToASheet()
    {
        var sheets = new PrintSheets(new Pages(2), new PrintSettings { Paper = PaperSize.A4, PagesPerSheet = 2 },
            PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        Assert.That(session.Geometries.Select(drawn => drawn.Transform.M12), Is.All.EqualTo(0f), "turned");
    }

    // A page lying across, the paper chosen standing up: the paper is turned its way and the page fills it, upright.
    [Test]
    public void APageLyingAcross_FillsThePaperTurnedItsWay_Upright()
    {
        var page = new Size<double>(800, 400);
        var sheets = new PrintSheets(new OwnSizePrintDocument(page), new PrintSettings { Paper = PaperSize.A4 }, PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        var (box, topLeft) = Corners(session.Geometries.Single());
        var scale = Math.Min(PaperSize.A4.Height / page.Width, PaperSize.A4.Width / page.Height);
        Assert.Multiple(() =>
        {
            Assert.That(box.Width, Is.EqualTo(page.Width * scale).Within(1e-2), "turned: not as wide as it is");
            Assert.That(box.Height, Is.EqualTo(page.Height * scale).Within(1e-2), "turned: not as high as it is");
            Assert.That(box.X + box.Width / 2, Is.EqualTo(PaperSize.A4.Height / 2).Within(1e-2), "not centered across");
            Assert.That(topLeft.X, Is.EqualTo(box.X).Within(1e-2), "its top left corner is elsewhere");
            Assert.That(topLeft.Y, Is.EqualTo(box.Y).Within(1e-2), "its top left corner is elsewhere");
        });
    }

    // Two to a sheet, each in its own size: each fitted into its cell by its own, not by the first page's.
    [Test]
    public void PagesOfTwoSizes_OnOneSheet_AreEachFittedByTheirOwn()
    {
        var sheets = new PrintSheets(new OwnSizePrintDocument(new Size<double>(400, 600), new Size<double>(200, 300)),
            new PrintSettings { PagesPerSheet = 2 }, PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        var first = Corners(session.Geometries[0]).Box;
        var second = Corners(session.Geometries[1]).Box;
        Assert.That(second.Width, Is.EqualTo(first.Width).Within(1e-2), "the half-size page is printed half the size");
        Assert.That(second.Height, Is.EqualTo(first.Height).Within(1e-2));
    }

    // Four to a sheet: the second sheet makes ready the document's pages five to eight, and only those.
    [Test]
    public async Task ASheetMadeReady_MakesReadyThePagesOnIt()
    {
        var document = new PreparedPagesDocument(10);
        var sheets = new PrintSheets(document, new PrintSettings { PagesPerSheet = 4 }, PrinterCapabilities.Pdf);
        sheets.Paginate(sheets.Sheet);

        await sheets.PreparePagesAsync([1], sheets.Sheet, CancellationToken.None);
        await sheets.PreparePagesAsync([2], sheets.Sheet, CancellationToken.None);

        int[][] expected = [[4, 5, 6, 7], [8, 9]];
        Assert.That(document.Prepared, Is.EqualTo(expected));
    }

    // A document without margins of its own is laid out inside the normal ones; chosen ones replace them.
    [Test]
    public void ADocumentWithoutItsOwnMargins_IsLaidOutInsideTheNormalOnes()
    {
        var normal = new PreparedPagesDocument(1);
        new PrintSheets(normal, new PrintSettings(), PrinterCapabilities.Pdf).Paginate(null);
        var wide = new PreparedPagesDocument(1);
        new PrintSheets(wide, new PrintSettings { Margins = PrintMargins.Wide }, PrinterCapabilities.Pdf).Paginate(null);

        Assert.Multiple(() =>
        {
            Assert.That(normal.LaidOutOn.Margins, Is.EqualTo(PrintSettings.MarginsOf(PrintMargins.Normal)));
            Assert.That(wide.LaidOutOn.Margins, Is.EqualTo(PrintSettings.MarginsOf(PrintMargins.Wide)));
        });
    }

    // One with its own keeps them - no margins are handed to it - until others are chosen.
    [Test]
    public void ADocumentWithItsOwnMargins_KeepsThem_UntilOthersAreChosen()
    {
        var own = new PreparedPagesDocument(1, hasOwnMargins: true);
        new PrintSheets(own, new PrintSettings(), PrinterCapabilities.Pdf).Paginate(null);
        var narrow = new PreparedPagesDocument(1, hasOwnMargins: true);
        new PrintSheets(narrow, new PrintSettings { Margins = PrintMargins.Narrow }, PrinterCapabilities.Pdf)
            .Paginate(null);

        Assert.Multiple(() =>
        {
            Assert.That(own.LaidOutOn.Margins, Is.Null);
            Assert.That(narrow.LaidOutOn.Margins, Is.EqualTo(PrintSettings.MarginsOf(PrintMargins.Narrow)));
        });
    }

    // Margins are never narrower than the printer reaches, nor so wide no room is left on the sheet.
    [Test]
    public void CustomMargins_StayBetweenThePrintersAndWhatLeavesRoom()
    {
        var capabilities = new PrinterCapabilities
        {
            Margins = new Dictionary<string, Thickness> { [PaperSize.A4.Name] = new Thickness(15) },
        };
        var settings = new PrintSettings
        {
            Paper = PaperSize.A4,
            Margins = PrintMargins.Custom,
            CustomMargins = new Thickness(2, 5000, 40, double.NaN),
        };
        var sheet = new PrintSheets(new PreparedPagesDocument(1), settings, capabilities).Sheet;

        Assert.Multiple(() =>
        {
            Assert.That(sheet.Margins.Value.Left, Is.EqualTo(15), "narrower than the printer reaches");
            Assert.That(sheet.Margins.Value.Top, Is.EqualTo((PaperSize.A4.Height - 96) / 2).Within(1e-9),
                "an inch is left between top and bottom");
            Assert.That(sheet.Margins.Value.Right, Is.EqualTo(40), "as chosen");
            Assert.That(sheet.Margins.Value.Bottom, Is.EqualTo(15), "not a number: the printer's");
        });
    }

    // Laid out inside the margins chosen, which the printer reaches, a page goes on the sheet as it is - fitting it to
    // the printer's reach would shrink the margins chosen.
    [Test]
    public void APageLaidOutInsideTheMarginsChosen_GoesOnTheSheetAsItIs()
    {
        var capabilities = new PrinterCapabilities
        {
            Margins = new Dictionary<string, Thickness> { [PaperSize.A4.Name] = new Thickness(15) },
        };
        var sheets = new PrintSheets(new Pages(1), new PrintSettings { Paper = PaperSize.A4 }, capabilities);
        sheets.Paginate(sheets.Sheet);
        var session = new RecordingDrawingSession();
        sheets.DrawPage(0, session);

        Assert.That(Landed(session.Geometries.Single()), Is.EqualTo(new Rect(0, 0, PaperSize.A4.Width, PaperSize.A4.Height)));
    }

    // A page of its own size, with margins chosen, is fitted inside them rather than inside the printer's.
    [Test]
    public void APageOfItsOwnSize_IsFittedInsideTheMarginsChosen()
    {
        var sheets = new PrintSheets(new OwnSizePrintDocument(new Size<double>(PaperSize.A4.Width, PaperSize.A4.Height)),
            new PrintSettings { Paper = PaperSize.A4, Margins = PrintMargins.Wide }, PrinterCapabilities.Pdf);
        var box = Printed(sheets);

        var inch = 96.0;
        Assert.Multiple(() =>
        {
            Assert.That(box.X, Is.EqualTo(inch).Within(1e-2), "the left margin");
            Assert.That(box.Width, Is.EqualTo(PaperSize.A4.Width - 2 * inch).Within(1e-2), "fitted between them");
            Assert.That(box.Y, Is.GreaterThanOrEqualTo(inch - 1e-2), "inside the top margin");
        });
    }
}
