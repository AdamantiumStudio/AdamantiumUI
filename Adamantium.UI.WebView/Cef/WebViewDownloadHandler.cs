using System.Runtime.InteropServices;
using Adamantium.UI.WebView.Cef.Interop;

namespace Adamantium.UI.WebView.Cef;

/// <summary>A browser's downloads: each is asked of the view, which says where to save it - never a dialog of
/// Chromium's own - and followed as it comes in. CEF calls on its thread; what it says of a download is read there and
/// taken in on the UI loop, where the downloads live.</summary>
internal sealed unsafe class WebViewDownloadHandler : CefObject
{
    private readonly WebViewBrowser browser;

    public WebViewDownloadHandler(WebViewBrowser browser) : base(sizeof(CefDownloadHandler))
    {
        this.browser = browser;
        var handler = (CefDownloadHandler*)Native;
        handler->can_download = &CanDownload;
        handler->on_before_download = &OnBeforeDownload;
        handler->on_download_updated = &OnDownloadUpdated;
    }

    // Any download may start: it is asked of the view before anything is saved.
    [UnmanagedCallersOnly]
    private static int CanDownload(CefDownloadHandler* self, CefBrowser* cefBrowser, CefStringUtf16* url,
        CefStringUtf16* requestMethod)
    {
        CefRefCounting.ReleaseCef(cefBrowser);
        return 1;
    }

    // Asked of the view: taken, Chromium waits for the answer; not taken, it cancels the download.
    [UnmanagedCallersOnly]
    private static int OnBeforeDownload(CefDownloadHandler* self, CefBrowser* cefBrowser, CefDownloadItem* item,
        CefStringUtf16* suggestedName, CefBeforeDownloadCallback* callback)
    {
        var taken = false;
        try
        {
            var owner = From<WebViewDownloadHandler>(self).browser;
            var seen = WebDownloadSnapshot.Read(item);
            var suggested = CefStrings.Read(suggestedName);
            var ours = owner.Is(cefBrowser);
            // Held until the loop has taken it, whenever that is.
            CefRefCounting.AddRefCef(callback);
            taken = BrowserViewOnTheLoop.Ask(() =>
            {
                try
                {
                    return BeforeDownload(owner, seen, suggested, callback, ours);
                }
                finally
                {
                    CefRefCounting.ReleaseCef(callback);
                }
            }, false);
        }
        catch (Exception exception)
        {
            CefCallbacks.Report(exception);
            taken = false;
        }

        CefRefCounting.ReleaseCef(callback);
        CefRefCounting.ReleaseCef(item);
        CefRefCounting.ReleaseCef(cefBrowser);
        return taken ? 1 : 0;
    }

    // On the UI loop.
    private static bool BeforeDownload(WebViewBrowser owner, WebDownloadSnapshot seen, string suggested,
        CefBeforeDownloadCallback* callback, bool ours)
    {
        var taken = false;
        WebDownload download = null;
        try
        {
            if (owner.IsDownloadGivenUp(seen.Id))
            {
                // Given up here while Chromium kept it to resume: not going on is the cancel it honours.
                taken = false;
            }
            else if ((download = owner.Download(seen.Id)).Ended)
            {
                taken = false;
            }
            else
            {
                download.Origin = owner;
                download.Read(seen);
                download.SeenOn(owner.Address);
                // Resuming one interrupted, Chromium asks again: it goes on where the application said, unasked.
                if (download.GoOnWhereSaved(callback))
                {
                    taken = true;
                }
                else
                {
                    download.Suggest(suggested);
                    download.Ask(callback);
                    taken = ours && owner.OnDownloadRequested(download);
                }
            }
        }
        catch (Exception exception)
        {
            CefCallbacks.Report(exception);
            taken = false;
        }

        try
        {
            if (!taken && download is { Ended: false })
            {
                download.Refuse();
                owner.DownloadHeard(download);
            }
        }
        catch (Exception exception)
        {
            CefCallbacks.Report(exception);
        }

        return taken;
    }

    [UnmanagedCallersOnly]
    private static void OnDownloadUpdated(CefDownloadHandler* self, CefBrowser* cefBrowser, CefDownloadItem* item,
        CefDownloadItemCallback* callback)
    {
        try
        {
            var owner = From<WebViewDownloadHandler>(self).browser;
            var seen = WebDownloadSnapshot.Read(item);
            // Held until the loop has taken it.
            CefRefCounting.AddRefCef(callback);
            BrowserViewOnTheLoop.Tell(() =>
            {
                try
                {
                    DownloadUpdated(owner, seen, callback);
                }
                finally
                {
                    CefRefCounting.ReleaseCef(callback);
                }
            });
        }
        catch (Exception exception)
        {
            CefCallbacks.Report(exception);
        }

        CefRefCounting.ReleaseCef(callback);
        CefRefCounting.ReleaseCef(item);
        CefRefCounting.ReleaseCef(cefBrowser);
    }

    // On the UI loop.
    private static void DownloadUpdated(WebViewBrowser owner, WebDownloadSnapshot seen, CefDownloadItemCallback* callback)
    {
        try
        {
            if (!owner.IsDownloadGivenUp(seen.Id))
            {
                var download = owner.Download(seen.Id);
                if (!download.Ended)
                {
                    download.Origin = owner;
                    download.Read(seen);
                    download.TakeControl(callback);
                }

                owner.DownloadHeard(download);
            }
        }
        catch (Exception exception)
        {
            CefCallbacks.Report(exception);
        }
    }
}
