using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.Pdf.Document;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Pdf;
using Adamantium.UI.Printing;

namespace Adamantium.UI.Sandbox.Controls;

/// <summary>An element as the PDF writer prints it: written to a PDF in memory on paper of the element's size, read back
/// and drawn - no printer, no file. Printed as it is shown, and again a moment after <see cref="Version"/> changes, which
/// says that what the element shows was edited.</summary>
public class PrintedCopy : Image
{
    // How long it waits for edits to settle: a slider dragged prints once it stops, not at every step.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

    public static readonly AdamantiumProperty ElementProperty = AdamantiumProperty.Register(nameof(Element),
        typeof(IUIComponent), typeof(PrintedCopy), new PropertyMetadata(null, OnPrintedChanged));

    public static readonly AdamantiumProperty VersionProperty = AdamantiumProperty.Register(nameof(Version),
        typeof(int), typeof(PrintedCopy), new PropertyMetadata(0, OnPrintedChanged));

    // The print on its way; a newer one ends it.
    private CancellationTokenSource _printing;

    public PrintedCopy()
    {
        AttachedToVisualTreeEvent += (_, _) => PrintSoon();
        DetachedFromVisualTreeEvent += (_, _) => _printing?.Cancel();
    }

    /// <summary>The element printed.</summary>
    public IUIComponent Element
    {
        get => GetValue<IUIComponent>(ElementProperty);
        set => SetValue(ElementProperty, value);
    }

    /// <summary>Changed whenever what the element shows is edited, so it is printed again.</summary>
    public int Version
    {
        get => GetValue<int>(VersionProperty);
        set => SetValue(VersionProperty, value);
    }

    private static void OnPrintedChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((PrintedCopy)component).PrintSoon();

    private void PrintSoon()
    {
        if (!IsAttachedToVisualTree)
        {
            return;
        }

        _printing?.Cancel();
        _printing = new CancellationTokenSource();
        _ = PrintAsync(_printing.Token);
    }

    private async Task PrintAsync(CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(Settle, cancellation);
            if (Element is not { RenderSize: { Width: > 0, Height: > 0 } size } element)
            {
                return;
            }

            var page = new PrintPage(new PaperSize("Sheet", size.Width, size.Height)) { Margins = default(Thickness) };
            using var document = new ElementPrintDocument(element);
            await document.PrepareAsync(page, cancellation);
            using var output = new MemoryStream();
            await PdfPrintFile.SaveAsync(document, page, output, cancellation);
            var pdf = PdfDocument.Open(output.ToArray());
            if (!cancellation.IsCancellationRequested)
            {
                Source = new DrawingImage { Drawing = PdfPageDrawing.Build(pdf, pdf.Pages[0]) };
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
