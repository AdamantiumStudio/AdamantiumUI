using Adamantium.UI.WebView.Cef.Interop;

namespace Adamantium.UI.WebView.Cef;

/// <summary>
/// A page's file field asking for files, waiting to be answered: what it asks, and Chromium's callback held until the
/// answer - once, from whichever thread answers first; CEF hears it on its own thread.
/// </summary>
internal sealed unsafe class WebViewFileDialogRequest
{
    private readonly Action<Action> onCef;
    private nint callback;

    public WebViewFileDialogRequest(WebFileDialogMode mode, string title, string defaultPath,
        IReadOnlyList<WebFileFilter> filters, CefFileDialogCallback* callback, Action<Action> onCef)
    {
        Mode = mode;
        Title = title;
        DefaultPath = defaultPath;
        Filters = filters;
        this.onCef = onCef;
        CefRefCounting.AddRefCef(callback);
        this.callback = (nint)callback;
    }

    public WebFileDialogMode Mode { get; }

    public string Title { get; }

    public string DefaultPath { get; }

    public IReadOnlyList<WebFileFilter> Filters { get; }

    /// <summary>Whether it is answered.</summary>
    public bool IsAnswered => Volatile.Read(ref callback) == 0;

    /// <summary>Gives the page <paramref name="paths"/>; none is a cancel.</summary>
    public void Choose(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0)
        {
            Cancel();
            return;
        }

        var held = Take();
        if (held == null)
        {
            return;
        }

        var chosen = paths.ToArray();
        onCef(() =>
        {
            var list = CefInterop.CefStringListAlloc();
            try
            {
                foreach (var path in chosen)
                {
                    var item = new CefStringUtf16();
                    try
                    {
                        CefStrings.Set(&item, path);
                        CefInterop.CefStringListAppend(list, &item);
                    }
                    finally
                    {
                        CefStrings.Clear(&item);
                    }
                }

                held->cont(held, list);
            }
            finally
            {
                CefInterop.CefStringListFree(list);
                CefRefCounting.ReleaseCef(held);
            }
        });
    }

    /// <summary>Gives the page nothing.</summary>
    public void Cancel()
    {
        var held = Take();
        if (held != null)
        {
            onCef(() =>
            {
                held->cancel(held);
                CefRefCounting.ReleaseCef(held);
            });
        }
    }

    // The callback, taken by the first to answer; null for the rest.
    private CefFileDialogCallback* Take() => (CefFileDialogCallback*)Interlocked.Exchange(ref callback, 0);
}
