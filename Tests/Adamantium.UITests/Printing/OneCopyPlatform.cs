using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Printing;

namespace Adamantium.UITests.Printing;

/// <summary>A printer that makes no copies, whose system puts any asked for back to one - as a driver whose ticket
/// allows a single copy does.</summary>
internal sealed class OneCopyPlatform : IPrintPlatform
{
    public static readonly Printer Inkjet = new("inkjet", "Inkjet", isDefault: true);

    public Task<IReadOnlyList<Printer>> FindPrintersAsync(CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyList<Printer>>([Inkjet]);

    public Task<PrinterCapabilities> CapabilitiesAsync(Printer printer, CancellationToken cancellation) =>
        Task.FromResult(new PrinterCapabilities());

    public PrintSettings Reconcile(PrinterCapabilities capabilities, PrintSettings settings) =>
        settings with { Copies = 1, Collate = false };

    public PrintSettings EditDriverSettings(PrinterCapabilities capabilities, PrintSettings settings) => null;

    public Task PrintAsync(IPrintDocument sheets, PrintSettings settings, IProgress<PrintProgress> progress,
        CancellationToken cancellation) => Task.CompletedTask;
}
