using System.Threading.Channels;

namespace Adamantium.UI.WebView.Cef;

/// <summary>The thread CEF lives on and the channel that brings it its work: CEF is initialized, pumped, called and shut
/// down there alone. Work written to <see cref="Work"/> from any thread runs there in the order written. Where the thread
/// is, is the host's: a thread of its own, or the main thread on Apple's platforms - Chromium takes no other there.
/// </summary>
internal sealed class ChromiumThread
{
    private readonly Channel<Action> work = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });

    private int threadId;

    private ChromiumThread()
    {
    }

    /// <summary>Where work for CEF is written, from any thread.</summary>
    public ChannelWriter<Action> Work => work.Writer;

    /// <summary>Whether the calling thread is CEF's.</summary>
    public bool IsCurrent => Environment.CurrentManagedThreadId == Volatile.Read(ref threadId);

    /// <summary>CEF on a thread started for it, waiting for work between its turns.</summary>
    public static ChromiumThread OwnThread()
    {
        var cef = new ChromiumThread();
        new Thread(cef.RunOwnThread) { IsBackground = true, Name = "CEF" }.Start();
        return cef;
    }

    /// <summary>CEF on the thread <paramref name="wake"/> runs work on - the main thread on Apple's platforms: each batch
    /// of work written is handed to it at once, to be read there to the last.</summary>
    public static ChromiumThread On(Action<Action> wake)
    {
        ArgumentNullException.ThrowIfNull(wake);
        var cef = new ChromiumThread();
        _ = cef.HandOver(wake);
        return cef;
    }

    /// <summary>No more work is taken; what was written runs, then the thread ends - its own one.</summary>
    public void Complete() => work.Writer.TryComplete();

    private void RunOwnThread()
    {
        Volatile.Write(ref threadId, Environment.CurrentManagedThreadId);
        while (work.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
        {
            ReadAll();
        }
    }

    // A batch at a time: the thread asked to run it reads the channel empty before the next one is handed over.
    private async Task HandOver(Action<Action> wake)
    {
        while (await work.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            wake(() =>
            {
                try
                {
                    Volatile.Write(ref threadId, Environment.CurrentManagedThreadId);
                    ReadAll();
                }
                finally
                {
                    read.TrySetResult();
                }
            });
            await read.Task.ConfigureAwait(false);
        }
    }

    private void ReadAll()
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
}
