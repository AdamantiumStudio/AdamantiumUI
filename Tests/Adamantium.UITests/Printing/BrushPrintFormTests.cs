using System.Linq;
using Adamantium.Pdf.Document;
using Adamantium.Pdf.Writing;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Extensions;
using Adamantium.UI.Pdf;
using Adamantium.UI.Printing;
using NUnit.Framework;

namespace Adamantium.UITests.Printing;

/// <summary>What a brush says of its print is what the prints do: each that says vector is written by the PDF (and, on
/// Windows, by XPS - see <see cref="XpsDrawingSessionTests"/>), and an element painted with one that says picture is
/// printed as a picture.</summary>
public class BrushPrintFormTests
{
    [Test]
    public void TheSamples_AreOneOfEachBrushThatSaysVector()
    {
        var vector = PrintFormSamples.EveryKind().Where(brush => brush.PrintForm == PrintForm.Vector)
            .Select(brush => brush.GetType()).OrderBy(type => type.Name);

        Assert.That(PrintFormSamples.Vector().Select(brush => brush.GetType()).OrderBy(type => type.Name),
            Is.EqualTo(vector), "a brush that says vector needs a sample here, so both prints are checked to draw it");
    }

    [Test]
    public void EveryBrushThatSaysVector_IsWrittenByThePdf()
    {
        Assert.Multiple(() =>
        {
            foreach (var brush in PrintFormSamples.Vector())
            {
                var session = new PdfContentSession(new PdfContentBuilder(), PdfMatrix.Identity);
                session.DrawRectangle(brush, PrintFormSamples.Area);

                Assert.That(session.Bounds.IsEmpty, Is.False, brush.GetType().Name);
            }
        });
    }

    [TestCase(typeof(PatternBrush))]
    [TestCase(typeof(NoiseBrush))]
    [TestCase(typeof(FractalBrush))]
    [TestCase(typeof(ConicGradientBrush))]
    [TestCase(typeof(MeshGradientBrush))]
    [TestCase(typeof(NineSliceBrush))]
    public void AnElementPaintedWithABrushOfThePicture_IsPrintedAsAPicture(System.Type kind)
    {
        var border = new Border { Width = 40, Height = 20, Background = (Brush)System.Activator.CreateInstance(kind) };
        WindowExtension.UpdateTree(border);

        Assert.That(VectorProbe.Of(border).DrawsVector, Is.False);
    }

    [Test]
    public void ARunInABrushOfThePicture_IsPrintedAsAPicture()
    {
        var text = new TextBlock { Foreground = Brushes.Black };
        text.Inlines.Add(new Run { Text = "plain " });
        text.Inlines.Add(new Run { Text = "noise", Foreground = new NoiseBrush() });
        WindowExtension.UpdateTree(text);

        Assert.That(VectorProbe.Of(text).DrawsVector, Is.False);
    }

    // A surface of its own is a picture; one showing what lies behind the window is left off the page.
    [TestCase(MaterialType.Velvet, false)]
    [TestCase(MaterialType.Metal, false)]
    [TestCase(MaterialType.Wood, false)]
    [TestCase(MaterialType.Acrylic, true)]
    [TestCase(MaterialType.Mica, true)]
    [TestCase(MaterialType.LiquidGlass, true)]
    public void AnElementPaintedWithAMaterial_IsAPictureOnlyWhenTheMaterialIsASurface(MaterialType material,
        bool staysVector)
    {
        var border = new Border { Width = 40, Height = 20, Background = new MaterialBrush { Material = material } };
        WindowExtension.UpdateTree(border);

        Assert.That(VectorProbe.Of(border).DrawsVector, Is.EqualTo(staysVector));
    }

    [Test]
    public void AnElementPaintedWithADrawingThatHoldsAPictureFill_IsPrintedAsAPicture()
    {
        var border = new Border
        {
            Width = 40, Height = 20,
            Background = new DrawingBrush(new Adamantium.UI.Core.Media.Drawings.GeometryDrawing
            {
                Geometry = new RectangleGeometry(new Adamantium.UI.Core.Rect(0, 0, 10, 10)),
                Brush = new PatternBrush { Pattern = PatternType.Stripes, CellSize = 4 },
            }),
        };
        WindowExtension.UpdateTree(border);

        Assert.That(VectorProbe.Of(border).DrawsVector, Is.False);
    }

    [Test]
    public void ADrawingThatHoldsItself_IsAPicture_SoThePrintDoesNotReplayItWithoutEnd()
    {
        var brush = new DrawingBrush();
        brush.Drawing = new Adamantium.UI.Core.Media.Drawings.GeometryDrawing
        {
            Geometry = new RectangleGeometry(new Adamantium.UI.Core.Rect(0, 0, 10, 10)),
            Brush = brush,
        };
        var probe = new VectorProbe();

        probe.DrawRectangle(brush, new Adamantium.UI.Core.Rect(0, 0, 40, 20));

        Assert.That(probe.DrawsVector, Is.False);
    }

    [Test]
    public void AGroupMaskedWithAPictureFill_IsPrintedAsAPicture()
    {
        var probe = new VectorProbe();

        probe.PushGroup(new DrawingGroupOptions
        {
            Mask = new Adamantium.UI.Core.Media.Drawings.GeometryDrawing
            {
                Geometry = new RectangleGeometry(new Adamantium.UI.Core.Rect(0, 0, 10, 10)),
                Brush = new PatternBrush { Pattern = PatternType.Stripes, CellSize = 4 },
            },
        });

        Assert.That(probe.DrawsVector, Is.False);
    }

    [Test]
    public void AStrokeAlongItsPathWithABrushNotPrinted_StaysVector()
    {
        var probe = new VectorProbe();

        probe.DrawGeometry(null, new RectangleGeometry(new Adamantium.UI.Core.Rect(0, 0, 10, 10)),
            new Pen(new MaterialBrush(), 2) { BrushMapping = PenBrushMapping.Along });

        Assert.That(probe.DrawsVector, Is.True);
    }

    [Test]
    public void AnElementStrokedWithAGradientAlongItsPath_IsPrintedAsAPicture()
    {
        var gradient = new LinearGradientBrush([new GradientStop(Adamantium.Mathematics.Colors.Red, 0),
            new GradientStop(Adamantium.Mathematics.Colors.Blue, 1)]);
        var probe = new VectorProbe();
        probe.DrawGeometry(null, new RectangleGeometry(new Adamantium.UI.Core.Rect(0, 0, 10, 10)),
            new Pen(gradient, 2) { BrushMapping = PenBrushMapping.Along });

        Assert.That(probe.DrawsVector, Is.False);
    }

    [TestCase(typeof(CanvasGridBrush))]
    [TestCase(typeof(MaterialBrush))]
    [TestCase(typeof(CurrentColorBrush))]
    public void AnElementPaintedWithABrushNotPrinted_StaysVector(System.Type kind)
    {
        var border = new Border { Width = 40, Height = 20, Background = (Brush)System.Activator.CreateInstance(kind) };
        WindowExtension.UpdateTree(border);

        Assert.That(VectorProbe.Of(border).DrawsVector, Is.True);
    }
}
