using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Multiverse;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>The universes an application keeps: every one is shut down on the application's exit.</summary>
public class UniverseServiceTests
{
    [Test]
    public async Task OnExit_EveryUniverse_LiveOrRemoved_IsShutDown()
    {
        var service = new UniverseService();
        var live = await service.CreateUniverseAsync("live", () => RecordingUniverse.Make(out _));
        var removed = await service.CreateUniverseAsync("removed", () => RecordingUniverse.Make(out _));
        service.RemoveUniverse(removed);

        service.ShutDownAll();

        Assert.Multiple(() =>
        {
            Assert.That(Calls(live).Count(call => call == "ShutDown"), Is.EqualTo(1));
            Assert.That(Calls(removed).Count(call => call == "ShutDown"), Is.EqualTo(1));
            Assert.That(service.Universes, Is.Empty);
        });

        service.RetireRemoved();
        service.ShutDownAll();
        Assert.That(Calls(removed).Count(call => call == "ShutDown"), Is.EqualTo(1), "shut down once");
    }

    // Made with no window to show it, it runs at once: work posted to it is not left waiting for a view.
    [Test]
    public async Task AUniverseMade_RunsItsLoopBeforeItIsShown()
    {
        var service = new UniverseService();
        var universe = await service.CreateUniverseAsync("hidden", () => RecordingUniverse.Make(out _));

        Assert.That(Calls(universe), Does.Contain(nameof(IUniverse.StartHostedLoop)));
        service.ShutDownAll();
    }

    // Cancelled while it was being made, it is retired unstarted: shut down with the rest, never run.
    [Test]
    public void AUniverseCancelledWhileMade_IsRetiredAndNeverRun()
    {
        var service = new UniverseService();
        using var cancel = new CancellationTokenSource();
        RecordingUniverse recorder = null;

        Assert.That(async () => await service.CreateUniverseAsync("cancelled", () =>
        {
            var made = RecordingUniverse.Make(out recorder);
            cancel.Cancel();
            return made;
        }, cancel.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(recorder.Calls, Does.Not.Contain(nameof(IUniverse.StartHostedLoop)));
        Assert.That(service.Universes, Is.Empty);
        service.RetireRemoved();
        Assert.That(recorder.Calls, Does.Contain(nameof(IUniverse.ShutDown)));
    }

    // Made after the exit, it is shut down as it comes, never run.
    [Test]
    public void AUniverseMadeAsyncAfterTheExit_IsShutDownAndNeverRun()
    {
        var service = new UniverseService();
        service.ShutDownAll();
        RecordingUniverse recorder = null;

        Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.CreateUniverseAsync("late", () => RecordingUniverse.Make(out recorder)));
        Assert.That(recorder.Calls, Does.Contain(nameof(IUniverse.ShutDown)));
        Assert.That(recorder.Calls, Does.Not.Contain(nameof(IUniverse.StartHostedLoop)));
    }

    // Made while the loops are held, it is held with them until they go on.
    [Test]
    public async Task AUniverseMadeWhileLoopsAreSuspended_IsHeldUntilResumed()
    {
        var service = new UniverseService();
        service.SuspendLoops();
        var universe = await service.CreateUniverseAsync("held", () => RecordingUniverse.Make(out _));

        Assert.That(Calls(universe), Does.Contain(nameof(IUniverse.SuspendHostedLoop)));
        service.ResumeLoops();
        Assert.That(Calls(universe), Does.Contain(nameof(IUniverse.ResumeHostedLoop)));
        service.ShutDownAll();
    }

    [Test]
    public void AUniverseMadeAfterTheExit_IsShutDownAsItComes()
    {
        var service = new UniverseService();
        service.ShutDownAll();
        RecordingUniverse recorder = null;

        Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.CreateUniverseAsync("late", () => RecordingUniverse.Make(out recorder)));
        Assert.That(recorder.Calls, Does.Contain("ShutDown"));
        Assert.That(service.Universes, Is.Empty);
    }

    private static List<string> Calls(object universe) =>
        ((RecordingUniverse)universe).Calls;
}
