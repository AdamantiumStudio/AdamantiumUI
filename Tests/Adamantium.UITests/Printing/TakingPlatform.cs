using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Printing;

namespace Adamantium.UITests.Printing;

/// <summary>A printer that takes every job, telling how many sheets each came as.</summary>
internal sealed class TakingPlatform : IPrintPlatform
{
    public List<int> Sheets { get; } = [];

    public Task<IReadOnlyList<Printer>> FindPrintersAsync(CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyList<Printer>>([]);

    public Task<PrinterCapabilities> CapabilitiesAsync(Printer printer, CancellationToken cancellation) =>
        Task.FromResult(new PrinterCapabilities { MaxCopies = 99 });

    public PrintSettings Reconcile(PrinterCapabilities capabilities, PrintSettings settings) => settings;

    public PrintSettings EditDriverSettings(PrinterCapabilities capabilities, PrintSettings settings) => null;

    public Task PrintAsync(IPrintDocument sheets, PrintSettings settings, IProgress<PrintProgress> progress,
        CancellationToken cancellation)
    {
        Sheets.Add(sheets.Paginate(null));
        return Task.CompletedTask;
    }
}
