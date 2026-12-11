using Adamantium.Graphics.Core;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Imaging;

namespace Adamantium.UI.WebView.Cef;

/// <summary>What CEF's thread tells a browser's view, told on the UI loop: news in the loop's channel in the order told,
/// a question there too, CEF's thread waiting for the answer - the loop never waits for CEF, so neither waits for the
/// other at once. Told on the loop itself, it reaches the view at once.</summary>
internal sealed class BrowserViewOnTheLoop(IWebViewBrowserView view) : IWebViewBrowserView
{
    private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(10);

    /// <summary>The view told.</summary>
    public IWebViewBrowserView View { get; } = view;

    public void Show(WebViewBrowser browser, SharedSurfaceDescriptor descriptor) => Tell(() => View.Show(browser, descriptor));

    public void LetGo(WebViewBrowser browser) => Tell(() => View.LetGo(browser));

    public void FrameWritten(WebViewBrowser browser) => Tell(() => View.FrameWritten(browser));

    public void FrameRate(WebViewBrowser browser, int rate) => Tell(() => View.FrameRate(browser, rate));

    public void SharedTextureRefused(WebViewBrowser browser) => Tell(() => View.SharedTextureRefused(browser));

    public void CursorChanged(WebViewBrowser browser, Cursor cursor) => Tell(() => View.CursorChanged(browser, cursor));

    public bool StartDragging(WebViewBrowser browser, DataPackage data, DragDropEffects allowed) =>
        Ask(() => View.StartDragging(browser, data, allowed), false);

    public void AddressChanged(WebViewBrowser browser, string address) => Tell(() => View.AddressChanged(browser, address));

    public void TitleChanged(WebViewBrowser browser, string title) => Tell(() => View.TitleChanged(browser, title));

    public void LoadingChanged(WebViewBrowser browser, bool isLoading, bool canGoBack, bool canGoForward) =>
        Tell(() => View.LoadingChanged(browser, isLoading, canGoBack, canGoForward));

    public void ProgressChanged(WebViewBrowser browser, double progress) => Tell(() => View.ProgressChanged(browser, progress));

    public void StatusChanged(WebViewBrowser browser, string status) => Tell(() => View.StatusChanged(browser, status));

    public void ColorSchemeChanged(WebViewBrowser browser) => Tell(() => View.ColorSchemeChanged(browser));

    public bool NavigationStarting(WebViewBrowser browser, string address, bool userGesture, bool isRedirect) =>
        Ask(() => View.NavigationStarting(browser, address, userGesture, isRedirect), false);

    public void NavigationCompleted(WebViewBrowser browser, string address, WebViewLoadError error) =>
        Tell(() => View.NavigationCompleted(browser, address, error));

    public void MessageReceived(WebViewBrowser browser, string json) => Tell(() => View.MessageReceived(browser, json));

    public IReadOnlyList<WebDocumentScript> ScriptsForNewDocuments(WebViewBrowser browser) =>
        Ask(() => View.ScriptsForNewDocuments(browser), []);

    public void HostCalled(WebViewBrowser browser, WebHostCall call) => Tell(() => View.HostCalled(browser, call));

    public void ResourceRequested(WebViewBrowser browser, WebResourceRequestedEventArgs asked) =>
        Tell(() => View.ResourceRequested(browser, asked));

    public void HostContextGone(WebViewBrowser browser, string context) => Tell(() => View.HostContextGone(browser, context));

    public void ZoomChanged(WebViewBrowser browser, double factor) => Tell(() => View.ZoomChanged(browser, factor));

    public void LoadFailed(WebViewBrowser browser, WebViewLoadError error) => Tell(() => View.LoadFailed(browser, error));

    public void CompositionBoundsChanged(WebViewBrowser browser, Rect bounds) =>
        Tell(() => View.CompositionBoundsChanged(browser, bounds));

    public void IconChanged(WebViewBrowser browser, ImageSource icon) => Tell(() => View.IconChanged(browser, icon));

    public void SecurityChanged(WebViewBrowser browser, bool isSecure) => Tell(() => View.SecurityChanged(browser, isSecure));

    public void ShowPopup(WebViewBrowser browser, SharedSurfaceDescriptor descriptor) =>
        Tell(() => View.ShowPopup(browser, descriptor));

    public void PopupPlaced(WebViewBrowser browser, Rect bounds) => Tell(() => View.PopupPlaced(browser, bounds));

    public void PopupClosed(WebViewBrowser browser) => Tell(() => View.PopupClosed(browser));

    public bool ScriptDialogRequested(WebViewBrowser browser, WebViewScriptDialogRequest request) =>
        Ask(() => View.ScriptDialogRequested(browser, request), false);

    public void ScriptDialogsReset(WebViewBrowser browser) => Tell(() => View.ScriptDialogsReset(browser));

    public bool SignInRequested(WebViewBrowser browser, WebViewSignInRequest request) =>
        Ask(() => View.SignInRequested(browser, request), false);

    public void TooltipChanged(WebViewBrowser browser, string text) => Tell(() => View.TooltipChanged(browser, text));

    public bool ContextMenuRequested(WebViewBrowser browser, WebViewContextMenu menu) =>
        Ask(() => View.ContextMenuRequested(browser, menu), false);

    public bool NewWindowRequested(WebViewBrowser browser, WebViewNewPage page, WebNewWindowKind kind) =>
        Ask(() => View.NewWindowRequested(browser, page, kind), false);

    public void BrowserLost(WebViewBrowser browser) => Tell(() => View.BrowserLost(browser));

    public void AccessibilityChanged(WebViewBrowser browser) => Tell(() => View.AccessibilityChanged(browser));

    public void PageClosed(WebViewBrowser browser) => Tell(() => View.PageClosed(browser));

    public bool FileDialogRequested(WebViewBrowser browser, WebViewFileDialogRequest request) =>
        Ask(() => View.FileDialogRequested(browser, request), false);

    public bool PermissionRequested(WebViewBrowser browser, WebViewPermissionRequest request) =>
        Ask(() => View.PermissionRequested(browser, request), false);

    public bool DownloadRequested(WebViewBrowser browser, WebDownload download) =>
        Ask(() => View.DownloadRequested(browser, download), false);

    public void FindResult(WebViewBrowser browser, int count, int activeMatch, bool final) =>
        Tell(() => View.FindResult(browser, count, activeMatch, final));

    public void PrintAsked(WebViewBrowser browser) => Tell(() => View.PrintAsked(browser));

    /// <summary>Tells the loop <paramref name="told"/>, after what was told before; at once on the loop itself. Told
    /// between frames, where CEF's calls came while it ran on the loop: a panel's surface set there is drawn by the next
    /// frame recorded.</summary>
    internal static void Tell(Action told)
    {
        if (ApplicationDispatcher.IsCurrent)
        {
            told();
            return;
        }

        ApplicationDispatcher.PostBetweenFrames(told);
    }

    /// <summary>Asks the loop <paramref name="question"/> after what was told before it and waits for the answer;
    /// unanswered in time, <paramref name="unanswered"/> - the answer CEF would take with no view.</summary>
    internal static T Ask<T>(Func<T> question, T unanswered)
    {
        if (ApplicationDispatcher.IsCurrent)
        {
            return question();
        }

        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        // In the same queue as what was told, so after it.
        ApplicationDispatcher.PostBetweenFrames(() =>
        {
            try
            {
                answer.TrySetResult(question());
            }
            catch (Exception exception)
            {
                answer.TrySetException(exception);
            }
        });
        if (answer.Task.Wait(AnswerTime))
        {
            return answer.Task.Result;
        }

        Serilog.Log.Logger.Warning("The view did not answer CEF in {Time}: taken as unanswered", AnswerTime);
        return unanswered;
    }
}
