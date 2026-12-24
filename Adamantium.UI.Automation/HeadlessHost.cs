using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;

namespace Adamantium.UI.Automation;

/// <summary>Windows built by a test in its own process, with no application loop and no GPU: the test's thread is the
/// loop, and settling is done here - layout passes, bindings and queued work, then the release of what was let go, as
/// the application's idle frames release it - instead of waiting for frames.</summary>
public sealed class HeadlessHost : IAutomationHost
{
    private const int SettlePasses = 3;

    private readonly List<IWindow> _windows;

    // The application the windows are listed in, until the host is done with them.
    private readonly IUIApplication _application = UIAppContext.Current;

    // The host's own context for windows of no application: what they post and bind runs as the host settles them.
    private IUIContext _ownContext;

    /// <summary>Hosts <paramref name="windows"/> with a pointer of its own: a capture an earlier test left on the mouse of
    /// their context is let go. Under a platform - a <see cref="HeadlessApplication"/> - a window not yet initialized is
    /// initialized as the application would: its markup built, its view-model made, its theme applied. Every window is
    /// listed among the current application's windows, as a platform window lists itself, so a theme swap and a new
    /// language reach it - until <see cref="Release"/>.</summary>
    public HeadlessHost(IEnumerable<IWindow> windows)
    {
        _windows = [.. windows];
        if (UIAppContext.PlatformService != null && UIAppContext.Current?.UIContext is { } context)
        {
            foreach (var window in _windows)
            {
                if (window is IRootVisualComponent { UIContext: null } root)
                {
                    root.AttachContextAndInitialize(context);
                }
            }
        }

        foreach (var window in _windows)
        {
            _application?.AddWindow(window);
            // A window of the application's context, as a platform window is once attached: what its tree posts runs on
            // the application's loop, which the host drains.
            if (window is FundamentalUIComponent { UIContext: null } element)
            {
                element.UIContext = _application?.UIContext ?? (_ownContext ??= IUIContext.Create(new UIDispatcher(), null, null, new DragSession()));
            }

            window.UIContext?.Pointers.MousePointer.Capture(null);
        }
    }

    /// <summary>Closes the windows still open and takes them off the application's list, as a platform window leaves it
    /// when closed - and lets go of what they held, as the application's next frames would: a closed window posts its
    /// discard to the application's loop, which no one drains once the host is done.</summary>
    public void Release()
    {
        foreach (var window in _windows)
        {
            if (!window.IsClosed)
            {
                window.Close();
            }

            _application?.RemoveWindow(window);
        }

        _application?.Dispatcher?.Drain();
        _ownContext?.Dispatcher.Drain();
        ReleaseDiscarded();
    }

    // What was discarded goes at once: the host draws no frames to release it between.
    private void ReleaseDiscarded()
    {
        _application?.UIContext?.Discards.DrainAll();
        _ownContext?.Discards.DrainAll();
    }

    public IReadOnlyList<IWindow> Windows => _windows;

    public Task<T> RunOnLoopAsync<T>(Func<T> work, TimeSpan timeout) => Task.FromResult(work());

    public Task WaitForIdleAsync(TimeSpan timeout)
    {
        for (var pass = 0; pass < SettlePasses; pass++)
        {
            _application?.Dispatcher?.Drain();
            _ownContext?.Dispatcher.Drain();
            foreach (var window in _windows)
            {
                // Once a wait: applied on every pass, it hides and shows a theme change's busy overlay each time, and the
                // pass with nothing to lay out that ends the change never comes.
                if (pass == 0)
                {
                    (window as FundamentalUIComponent)?.ApplyCurrentTheme();
                }

                WindowExtension.UpdateTree(window);
                window.UIContext?.Bindings.Flush();
                window.LayoutPopups();
            }
        }

        ReleaseDiscarded();
        return Task.CompletedTask;
    }

    public Task ShutdownAsync() => Task.CompletedTask;
}
