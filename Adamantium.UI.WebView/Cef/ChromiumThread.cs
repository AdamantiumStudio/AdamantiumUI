using System.Threading.Channels;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.WebView.Cef;

/// <summary>The thread CEF lives on and the channel that brings it its work: CEF is initialized, pumped, called and shut
/// down there alone. Work written to <see cref="Work"/> from any thread runs there in the order written. Where the thread
/// is, is the host's: a thread of its own, or the window system's main thread on Apple's platforms - Chromium takes no
/// other there.</summary>
internal abstract class ChromiumThread
{
    private readonly Channel<Action> work = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });

    /// <summary>Where work for CEF is written, from any thread.</summary>
    public ChannelWriter<Action> Work => work.Writer;

    /// <summary>Whether the calling thread is CEF's.</summary>
    public abstract bool IsCurrent { get; }

    /// <summary>CEF on a thread started for it, waiting for work between its turns.</summary>
    public static ChromiumThread OwnThread() => new OwnChromiumThread();

    /// <summary>CEF on the thread of <paramref name="windowSystem"/> - the main thread on Apple's platforms: each batch
    /// of work written is queued to it at once, to be read there to the last.</summary>
    public static ChromiumThread On(IWindowSystem windowSystem)
    {
        ArgumentNullException.ThrowIfNull(windowSystem);
        return new WindowSystemChromiumThread(windowSystem);
    }

    /// <summary>No more work is taken; what was written runs, then the thread ends - its own one.</summary>
    public void Complete() => work.Writer.TryComplete();

    /// <summary>Runs the work written so far, on CEF's thread: what was asked before work done there at once comes first.
    /// </summary>
    public void RunWritten()
    {
        while (work.Reader.TryRead(out var next))
        {
            try
            {
                next();
            }
            catch (Exception exception)
            {
                Serilog.Log.Logger.Error(exception, "Work on CEF's thread failed");
            }
        }
    }

    /// <summary>Waits until work is written, or no more will be.</summary>
    protected ValueTask<bool> WaitForWork() => work.Reader.WaitToReadAsync();

    private sealed class OwnChromiumThread : ChromiumThread
    {
        private int threadId;

        public OwnChromiumThread()
        {
            new Thread(Run) { IsBackground = true, Name = "CEF" }.Start();
        }

        public override bool IsCurrent => Environment.CurrentManagedThreadId == Volatile.Read(ref threadId);

        private void Run()
        {
            Volatile.Write(ref threadId, Environment.CurrentManagedThreadId);
            while (WaitForWork().AsTask().GetAwaiter().GetResult())
            {
                RunWritten();
            }
        }
    }

    private sealed class WindowSystemChromiumThread : ChromiumThread
    {
        private readonly IWindowSystem windowSystem;

        public WindowSystemChromiumThread(IWindowSystem windowSystem)
        {
            this.windowSystem = windowSystem;
            _ = HandOver();
        }

        public override bool IsCurrent => windowSystem.CheckAccess();

        // A batch at a time: the thread asked to run it reads the channel empty before the next one is handed over.
        private async Task HandOver()
        {
            while (await WaitForWork().ConfigureAwait(false))
            {
                var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                windowSystem.Invoke(() =>
                {
                    try
                    {
                        RunWritten();
                    }
                    finally
                    {
                        read.TrySetResult();
                    }
                });
                await read.Task.ConfigureAwait(false);
            }
        }
    }
}
