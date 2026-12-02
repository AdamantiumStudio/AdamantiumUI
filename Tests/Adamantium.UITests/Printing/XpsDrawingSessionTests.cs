using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml.Linq;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Platforms.Windows.Printing;
using Adamantium.Win32;
using Adamantium.Win32.Printing;
using Adamantium.Win32.Printing.Xps;
using NUnit.Framework;

namespace Adamantium.UITests.Printing;

/// <summary>A sheet written as XPS through the object model, as a print job writes it - here into a package of its own,
/// whose page is read back as markup.</summary>
[Platform("Win")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public class XpsDrawingSessionTests
{
    private static readonly XNamespace Xps = "http://schemas.microsoft.com/xps/2005/06";

    /// <summary>The probe document written as an XPS package; its first page's markup and the package's parts.</summary>
    private static (XElement Page, string[] Parts) Written(IPrintDocument document = null, PrintSettings settings = null)
    {
        using var zip = new ZipArchive(new MemoryStream(Package(document, settings)), ZipArchiveMode.Read);
        var page = zip.Entries.Single(entry => entry.FullName.EndsWith(".fpage"));
        using var reader = page.Open();
        return (XDocument.Load(reader).Root, zip.Entries.Select(entry => entry.FullName).ToArray());
    }

    /// <summary>The fonts of the package, each read back from its obfuscated part (XPS 1.0, 9.1.7.3): the first 32 bytes
    /// XORed with the GUID of its part's name, its bytes taken from the end.</summary>
    private static List<byte[]> EmbeddedFonts(IPrintDocument document)
    {
        using var zip = new ZipArchive(new MemoryStream(Package(document)), ZipArchiveMode.Read);
        var fonts = new List<byte[]>();
        foreach (var entry in zip.Entries.Where(entry => entry.FullName.EndsWith(".odttf")))
        {
            using var stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            var data = copy.ToArray();
            var guid = Path.GetFileNameWithoutExtension(entry.FullName).Replace("-", "");
            var key = Enumerable.Range(0, 16).Select(at => Convert.ToByte(guid.Substring(at * 2, 2), 16)).ToArray();
            for (var at = 0; at < 32; at++)
            {
                data[at] ^= key[15 - at % 16];
            }

            fonts.Add(data);
        }

        return fonts;
    }

    // Text right to left is written left to right as it shows, each glyph advancing to the next - not stacked at one pen
    // and moved apart by offsets, which Microsoft Print to PDF does not keep.
    [TestCase("ביום ראשון נפגשים ב-Café Marina, והרכבת הביתה יוצאת בשעה 16:15.")]
    [TestCase("نغادر صباح الجمعة ونعود يوم الأحد. لا تنسوا الملابس الدافئة.")]
    public void TextRightToLeft_IsWrittenLeftToRight_EachGlyphAdvancingToTheNext(string text)
    {
        var block = new Adamantium.UI.Controls.Text.TextBlock { Text = text, FontSize = 16, Width = 600 };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(block);

        var glyphs = Written(new Adamantium.UI.Printing.ElementPrintDocument(block, "rtl")).Page
            .Descendants(Xps + "Glyphs").ToArray();
        var entries = glyphs.SelectMany(run => ((string)run.Attribute("Indices")).Split(';'))
            .Select(entry => entry.Split(',')).ToArray();
        double Number(string[] entry, int at) => entry.Length > at && entry[at].Length > 0
            ? double.Parse(entry[at], System.Globalization.CultureInfo.InvariantCulture)
            : 0;

        Assert.Multiple(() =>
        {
            Assert.That(entries, Has.Length.GreaterThan(text.Length / 2), "the text is written as glyphs");
            Assert.That(entries.Count(entry => Number(entry, 1) <= 0), Is.LessThan(entries.Length / 4),
                "glyphs advance - only marks over a letter stand still");
            Assert.That(entries.Select(entry => Math.Abs(Number(entry, 2))), Is.All.LessThan(100),
                "no glyph is moved by more than its em");
        });
    }

    // A clip is written where it lies on the sheet, not as a shape with a transform of its own: Microsoft Print to PDF
    // drops that transform, and a page placed on the sheet came out cut wrongly. Four to a sheet, a page lying across is
    // scaled into its cell, upright.
    [Test]
    public void APagePlacedOnTheSheet_IsCutWhereItLies()
    {
        var lyingAcross = new Adamantium.Mathematics.Size<double>(PaperSize.A4.Height, PaperSize.A4.Width);
        var scale = System.Math.Min(PaperSize.A4.Width / 2 / lyingAcross.Width, PaperSize.A4.Height / 2 / lyingAcross.Height);
        var page = Written(new TurnedPageDocument(), new PrintSettings { PagesPerSheet = 4 }).Page;
        var clips = page.Descendants(Xps + "Canvas").Select(canvas => (string)canvas.Attribute("Clip"))
            .Where(clip => clip != null).ToArray();
        var heights = clips.Select(clip =>
        {
            var ys = System.Text.RegularExpressions.Regex.Matches(clip, @"(-?[\d.e+-]+),(-?[\d.e+-]+)")
                .Select(match => double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();
            return ys.Max() - ys.Min();
        }).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(page.Descendants(Xps + "Canvas.Clip"), Is.Empty, "no clip shape with a transform of its own");
            Assert.That(clips, Has.Length.GreaterThanOrEqualTo(2), "the sheet's clip and the page's");
            Assert.That(heights, Has.All.EqualTo(lyingAcross.Height * scale).Within(1), "each clip spans the page as placed");
        });
    }

    // Pages of both ways, one to a sheet: each sheet is written at its own size, the one turned with the ticket of the
    // paper turned, so the driver feeds it so.
    [Test]
    public void PagesOfBothWays_AreWrittenEachAtItsSize_TheTurnedOneWithItsTicket()
    {
        var turnedTicket = new XDocument(new XElement(PrintSchema.Framework + "PrintTicket", new XAttribute("version", "1")));
        var document = new OwnSizePrintDocument(new Mathematics.Size<double>(400, 600),
            new Mathematics.Size<double>(600, 400), new Mathematics.Size<double>(600, 400));
        using var zip = new ZipArchive(new MemoryStream(Package(document, null, turnedTicket)), ZipArchiveMode.Read);
        var pages = zip.Entries.Where(entry => entry.FullName.EndsWith(".fpage")).OrderBy(entry => entry.FullName)
            .Select(entry =>
            {
                using var reader = entry.Open();
                var root = XDocument.Load(reader).Root!;
                return (Width: (double)root.Attribute("Width"), Height: (double)root.Attribute("Height"));
            }).ToArray();
        var ticketed = zip.Entries.Where(entry => entry.FullName.EndsWith(".fpage.rels")).Where(entry =>
            {
                using var reader = entry.Open();
                return XDocument.Load(reader).Descendants().Any(relationship =>
                    ((string)relationship.Attribute("Type"))?.EndsWith("/printticket") == true);
            }).Select(entry => entry.Name).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(pages, Is.EqualTo(new[]
            {
                (PaperSize.A4.Width, PaperSize.A4.Height), (PaperSize.A4.Height, PaperSize.A4.Width),
                (PaperSize.A4.Height, PaperSize.A4.Width),
            }).Using<(double, double)>((a, b) =>
                Math.Abs(a.Item1 - b.Item1) < 0.01 && Math.Abs(a.Item2 - b.Item2) < 0.01), "standing up, then lying across");
            Assert.That(ticketed.OrderBy(name => name), Is.EqualTo(new[] { "2.fpage.rels", "3.fpage.rels" }),
                "each turned sheet carries the ticket, and only they");
        });
    }

    private static byte[] Package(IPrintDocument document, PrintSettings settings = null, XDocument turnedTicket = null)
    {
        var factoryClass = PrintDocumentPackage.XpsObjectFactoryClass;
        var factoryInterface = typeof(IXpsOMObjectFactory).GUID;
        Marshal.ThrowExceptionForHR(Win32Interop.CoCreateInstance(ref factoryClass, IntPtr.Zero,
            Win32Interop.ClsCtxInprocServer, ref factoryInterface, out var created));
        var factory = (IXpsOMObjectFactory)created;
        using var package = new MemoryStream();
        try
        {
            Marshal.ThrowExceptionForHR(factory.CreatePartUri("/FixedDocumentSequence.fdseq", out var sequence));
            Marshal.ThrowExceptionForHR(factory.CreatePackageWriterOnStream(new ComStream(package), 0,
                XpsInterleaving.Off, sequence, IntPtr.Zero, IntPtr.Zero, null, IntPtr.Zero, out var writer));
            var sheets = new PrintSheets(document ?? new XpsProbeDocument(), settings ?? new PrintSettings(),
                PrinterCapabilities.Pdf);
            sheets.Paginate(sheets.Sheet);
            XpsPrintJob.WriteAsync(factory, writer, sheets, sheets.Sheet, turnedTicket, null, CancellationToken.None)
                .GetAwaiter().GetResult();
            Marshal.ReleaseComObject(writer);
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }

        return package.ToArray();
    }

    private static XElement[] Paths(XElement page) => page.Descendants(Xps + "Path").ToArray();

    [Test]
    public void APenXpsStrokesAsItIs_IsItsOwn_WithItsDashesInWidths()
    {
        var dashed = Paths(Written().Page).Single(path => path.Attribute("StrokeDashArray") != null &&
                                                          path.Attribute("StrokeThickness")?.Value == "4");

        Assert.Multiple(() =>
        {
            Assert.That(dashed.Attribute("StrokeDashArray")!.Value, Is.EqualTo("3 1.5"), "12 and 6 by a width of 4");
            Assert.That(dashed.Attribute("StrokeDashCap")!.Value, Is.EqualTo("Round"));
        });
    }

    [Test]
    public void APenWithATrim_IsStrokedAsTheShaderLaysIt()
    {
        var trimmed = Paths(Written().Page).Single(path => path.Attribute("StrokeThickness")?.Value == "10");

        Assert.That(trimmed.Attribute("StrokeDashArray"), Is.Null, "no dashes: the run itself");
        Assert.That(trimmed.Attribute("Data")!.Value, Does.Contain("120,220").And.Contains("360,220"),
            "the fifth to the four fifths of a line from 40 to 440");
    }

    [Test]
    public void AFadedGroupCutToACircle_IsACanvas()
    {
        var page = Written().Page;

        Assert.That(page.Descendants(Xps + "Canvas").Any(canvas =>
            canvas.Attribute("Opacity")?.Value == "0.5" && canvas.Attribute("Clip") != null));
    }

    /// <summary>A page of one rectangle stroked with dashes round it - laid out in runs - by a gradient of one stop, half
    /// see-through, the brush at half.</summary>
    private sealed class OneStop : IPrintDocument
    {
        public string Title => "One stop";

        public int Paginate(PrintPage page) => 1;

        public void DrawPage(int index, UI.Core.Graphics.IDrawingSession session) =>
            session.DrawRectangle(null, new UI.Core.Rect(10, 10, 100, 50), new UI.Core.Media.Pen(
                new UI.Core.Media.LinearGradientBrush(
                    [new UI.Core.Media.GradientStop(new Mathematics.Color((byte)200, (byte)100, (byte)50, (byte)128), 0.5)])
                {
                    Opacity = 0.5,
                }, 4, dashStrokeArray: [10, 5]));
    }

    // Each brush that says it prints as vector is written - a shape or a picture of the package - not left out.
    [Test]
    public void EveryBrushThatSaysVector_IsWritten()
    {
        Assert.Multiple(() =>
        {
            foreach (var brush in PrintFormSamples.Vector())
            {
                var page = Written(new OneBrushDocument(brush)).Page;

                Assert.That(page.Descendants(Xps + "Path").Count() + page.Descendants(Xps + "ImageBrush").Count(),
                    Is.GreaterThan(0), brush.GetType().Name);
            }
        });
    }

    // A pen in runs is drawn opaque in a canvas faded by the brush's opacity: the stop's own alpha stays in its color.
    [Test]
    public void AGradientOfOneStop_IsItsColor_ItsOwnAlphaKept()
    {
        var page = Written(new OneStop()).Page;
        var faded = page.Descendants(Xps + "Canvas").Single(canvas => canvas.Attribute("Opacity")?.Value == "0.5");

        Assert.That(faded.Descendants(Xps + "Path").Select(path => path.Attribute("Stroke")?.Value),
            Has.All.EqualTo("#80c86432").IgnoreCase);
    }

    [Test]
    public void APicture_IsAnImageOfThePackage_AndAReflectedGradient_IsWrittenOut()
    {
        var (page, parts) = Written();

        Assert.Multiple(() =>
        {
            Assert.That(parts, Has.Some.EndsWith(".png"));
            Assert.That(page.Descendants(Xps + "ImageBrush").Count(), Is.EqualTo(1));
            var linear = page.Descendants(Xps + "LinearGradientBrush").Single();
            Assert.That(linear.Attribute("SpreadMethod")?.Value ?? "Pad", Is.EqualTo("Pad"),
                "repeats written out, not left to the reader");
            Assert.That(linear.Descendants(Xps + "GradientStop").Count(), Is.GreaterThanOrEqualTo(8),
                "a quarter of the box a period: four of them, two stops each");
        });
    }

    [Test]
    public void AFragmentsColorAndSynthesizedBold_AreItsOwnPath()
    {
        var page = Written(new FragmentsPrintDocument()).Page;
        var paths = Paths(page);
        var glyphs = page.Descendants(Xps + "Glyphs").ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(glyphs.Any(run => run.Attribute("Fill")?.Value is { } fill &&
                fill.EndsWith("000000", StringComparison.OrdinalIgnoreCase)),
                Is.True, "the black words are not glyphs filled black");
            Assert.That(paths.Any(path => path.Attribute("Fill")?.Value is { } fill &&
                fill.EndsWith("ff0000", StringComparison.OrdinalIgnoreCase) &&
                path.Attribute("Stroke")?.Value is { } stroke && stroke.EndsWith("ff0000", StringComparison.OrdinalIgnoreCase)),
                Is.True, "the red bold word is not filled and thickened in red");
        });
    }

    // The black words set as glyphs embed their font: a subset of the glyphs the page drew, read back as OpenType.
    [Test]
    public void GlyphsSetOnAPage_EmbedTheirFont_AsASubsetOfWhatThePageDrew()
    {
        var page = Written(new FragmentsPrintDocument()).Page;
        var run = page.Descendants(Xps + "Glyphs").Single();
        var fonts = EmbeddedFonts(new FragmentsPrintDocument());

        Assert.Multiple(() =>
        {
            Assert.That(run.Attribute("FontUri")?.Value, Does.EndWith(".odttf"));
            Assert.That(run.Attribute("Indices")?.Value, Is.Not.Empty);
            Assert.That(fonts, Has.Count.EqualTo(1), "one font for the page");
            var read = Adamantium.Fonts.Typeface.LoadFont(fonts[0], 3);
            Assert.That(read.GlyphCount, Is.EqualTo(6), "glyph 0 and the five letters of 'black'");
            Assert.That(read.GetFont(0).UnitsPerEm, Is.EqualTo(1000));

            // The run's indices are the subset's: each stands for its letter in the font embedded.
            var said = string.Concat(run.Attribute("Indices")!.Value.Split(';').Select(entry =>
                read.GetFont(0).GetGlyphText(uint.Parse(entry.Split(',')[0], System.Globalization.CultureInfo.InvariantCulture))
                    .FirstOrDefault() ?? "?"));
            Assert.That(said, Is.EqualTo("black"), "the indices are not the subset's");
        });
    }
}
