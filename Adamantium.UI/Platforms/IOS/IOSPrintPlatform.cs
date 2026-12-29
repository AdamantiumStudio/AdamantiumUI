using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Pdf;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Printing on an iPad. iPadOS tells no application of its printers: AirPrint stands for them all, and the
/// user picks one in the system's sheet once the pages are laid out.</summary>
internal sealed class IOSPrintPlatform : IPrintPlatform
{
    private const double PointsPerDip = 72.0 / 96;

    private static readonly Printer AirPrint = new("adamantium:airprint", "AirPrint", isDefault: true);

    // Copies are laid out here, as the sheet takes no number of them to begin with.
    private static readonly PrinterCapabilities Capabilities = new()
    {
        Duplex = [DuplexMode.OneSided, DuplexMode.LongEdge, DuplexMode.ShortEdge],
        Colors = [PrintColorMode.Color, PrintColorMode.Grayscale],
    };

    private readonly IOSPlatform _platform;
    private readonly IntPtr _observer;
    private readonly IntPtr _onDone;

    // UIKit has one sheet for the whole application: a job waits for the end of the one ahead of it.
    private readonly SemaphoreSlim _turn = new(1, 1);

    // The one whose turn it is; null for none.
    private IOSPrintSheet _sheet;

    internal IOSPrintPlatform(IOSPlatform platform)
    {
        _platform = platform;
        _observer = IOSPrintObserver.Create(this);
        _onDone = IOSPrintObserver.CreateDone(_observer);
    }

    public async Task<IReadOnlyList<Printer>> FindPrintersAsync(CancellationToken cancellation)
    {
        var isAvailable = false;
        await _platform.InvokeAsync(() => isAvailable = UIPrintInteractionController.IsAvailable)
            .WaitAsync(cancellation);
        return isAvailable ? [AirPrint] : [];
    }

    public Task<PrinterCapabilities> CapabilitiesAsync(Printer printer, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(printer);
        return Task.FromResult(printer.IsFile ? PrinterCapabilities.Pdf : Capabilities);
    }

    public PrintSettings Reconcile(PrinterCapabilities capabilities, PrintSettings settings) => settings;

    /// <summary>Never asked: what the printer picked has of its own is in the system's sheet.</summary>
    public PrintSettings EditDriverSettings(PrinterCapabilities capabilities, PrintSettings settings) => null;

    public async Task PrintAsync(IPrintDocument sheets, PrintSettings settings, IProgress<PrintProgress> progress,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(settings);
        var scene = _platform.ActiveScene;
        var page = new PrintPage(settings.Paper, settings.SheetOrientation)
        {
            RasterDotsPerInch = settings.RasterDotsPerInch,
        };
        using var pdf = new MemoryStream();
        await PdfPrintFile.SaveAsync(sheets, page, pdf, cancellation, progress);

        var title = sheets.Title;
        var data = pdf.GetBuffer().AsMemory(0, (int)pdf.Length);
        await _turn.WaitAsync(cancellation);
        IOSPrintSheet sheet = null;
        await _platform.InvokeAsync(() => sheet = Show(scene, settings, title, data.Span, cancellation));
        if (sheet == null)
        {
            throw new OperationCanceledException(cancellation);
        }

        using var dismiss = cancellation.Register(() => Dismiss(sheet));
        await sheet.Answer;
    }

    /// <summary>The UIViewController the sheet comes up over.</summary>
    internal IntPtr FindParent() => _sheet?.Controller ?? IntPtr.Zero;

    /// <summary>The one of <paramref name="papers"/>, the printer's, that suits the pages best.</summary>
    internal IntPtr FindPaper(IntPtr papers) => UIPrintPaper.FindBest(_sheet?.PageSize ?? default, papers);

    /// <summary>The job is handed over, called off by the user, or cannot be printed.</summary>
    internal void TakeAnswer(bool isPrinted, bool isFailed)
    {
        if (_sheet is not { } sheet)
        {
            return;
        }

        _sheet = null;

        // The pages, which nobody needs any more.
        UIPrintInteractionController.SetItem(UIPrintInteractionController.Shared, IntPtr.Zero);
        sheet.Finish(isPrinted, isFailed);
        _platform.ActivateFront(sheet.Scene);
        _turn.Release();
    }

    /// <summary>UIKit let go of <paramref name="scene"/>, and its sheet goes too. A job already on its way to the
    /// printer still ends as it ends.</summary>
    internal void LeaveScene(IOSScene scene)
    {
        if (_sheet is { } sheet && sheet.Scene == scene)
        {
            Dismiss(sheet);
            sheet.CloseWindow();
        }
    }

    // Null when the job was called off, or its scene went, by the time its turn came.
    private IOSPrintSheet Show(IOSScene scene, PrintSettings settings, string title, ReadOnlySpan<byte> pdf,
        CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested || scene.Handle == IntPtr.Zero)
        {
            _turn.Release();
            return null;
        }

        _platform.ReleaseKeys();
        var paper = settings.Paper;
        var sheet = new IOSPrintSheet(scene, new CGSize(paper.Width * PointsPerDip, paper.Height * PointsPerDip));
        _sheet = sheet;

        var controller = UIPrintInteractionController.Shared;
        UIPrintInteractionController.SetDelegate(controller, _observer);
        UIPrintInteractionController.SetInfo(controller, CreateInfo(settings, title));
        UIPrintInteractionController.SetShowsCopies(controller, false);
        UIPrintInteractionController.SetShowsOrientation(controller, false);
        UIPrintInteractionController.SetItem(controller, NSData.Create(pdf));
        if (!UIPrintInteractionController.Present(controller, _onDone))
        {
            TakeAnswer(false, true);
        }

        return sheet;
    }

    private static IntPtr CreateInfo(PrintSettings settings, string title) => UIPrintInfo.Create(
        string.IsNullOrWhiteSpace(title) ? "Document" : title,
        settings.Color == PrintColorMode.Grayscale ? UIPrintInfoOutputType.Grayscale : UIPrintInfoOutputType.General,
        settings.SheetOrientation == PageOrientation.Landscape
            ? UIPrintInfoOrientation.Landscape
            : UIPrintInfoOrientation.Portrait,
        settings.Duplex switch
        {
            DuplexMode.LongEdge => UIPrintInfoDuplex.LongEdge,
            DuplexMode.ShortEdge => UIPrintInfoDuplex.ShortEdge,
            _ => UIPrintInfoDuplex.None,
        });

    private void Dismiss(IOSPrintSheet sheet) => _platform.RunOnMainThread(() =>
    {
        if (sheet == _sheet)
        {
            UIPrintInteractionController.Dismiss(UIPrintInteractionController.Shared);
        }
    });
}
