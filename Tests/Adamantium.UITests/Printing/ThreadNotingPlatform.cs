using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Printing;

namespace Adamantium.UITests.Printing;

/// <summary>A platform noting the thread each question is asked on, its printers answered when the test says.</summary>
internal sealed class ThreadNotingPlatform : IPrintPlatform
{
    public TaskCompletionSource<IReadOnlyList<Printer>> Printers { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<int> AskedOn { get; } = [];

    public Task<IReadOnlyList<Printer>> FindPrintersAsync(CancellationToken cancellation)
    {
        lock (AskedOn) AskedOn.Add(Environment.CurrentManagedThreadId);
        return Printers.Task;
    }

    public Task<PrinterCapabilities> CapabilitiesAsync(Printer printer, CancellationToken cancellation)
    {
        lock (AskedOn) AskedOn.Add(Environment.CurrentManagedThreadId);
        return Task.FromResult(new PrinterCapabilities());
    }

    public PrintSettings Reconcile(PrinterCapabilities capabilities, PrintSettings settings) => settings;

    public PrintSettings EditDriverSettings(PrinterCapabilities capabilities, PrintSettings settings) => null;

    public Task PrintAsync(IPrintDocument sheets, PrintSettings settings, IProgress<PrintProgress> progress,
        CancellationToken cancellation) => Task.CompletedTask;
}
