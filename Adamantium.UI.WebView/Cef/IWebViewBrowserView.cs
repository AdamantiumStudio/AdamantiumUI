using Adamantium.Graphics.Core;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Imaging;

namespace Adamantium.UI.WebView.Cef;

/// <summary>What a <see cref="WebViewBrowser"/> tells the view it draws for; each call names the browser, so a view that
/// has made another since leaves the old one's calls alone.</summary>
internal interface IWebViewBrowserView
{
    /// <summary>The surfaces the browser's frames are written to from now on.</summary>
    void Show(WebViewBrowser browser, SharedSurfaceDescriptor descriptor);

    /// <summary>The browser lets go of its surfaces: the view is to stop showing them first.</summary>
    void LetGo(WebViewBrowser browser);

    /// <summary>A frame was written: the window is to draw again.</summary>
    void FrameWritten(WebViewBrowser browser);

    /// <summary>The frames written in the last second.</summary>
    void FrameRate(WebViewBrowser browser, int rate);

    /// <summary>The browser's frames cannot be copied from Chromium's texture: the view is to make it again on pixels.
    /// </summary>
    void SharedTextureRefused(WebViewBrowser browser);

    /// <summary>The cursor the page asks for over the view.</summary>
    void CursorChanged(WebViewBrowser browser, Cursor cursor);

    /// <summary>The page starts dragging <paramref name="data"/>, allowing <paramref name="allowed"/>: false when the
    /// view does not take the drag, which the page then drops.</summary>
    bool StartDragging(WebViewBrowser browser, DataPackage data, DragDropEffects allowed);

    /// <summary>The page's address, after it went somewhere of its own - a link, a redirect, back or forward.</summary>
    void AddressChanged(WebViewBrowser browser, string address);

    /// <summary>The page's title.</summary>
    void TitleChanged(WebViewBrowser browser, string title);

    /// <summary>Whether the page is loading, and whether it can go back and forward.</summary>
    void LoadingChanged(WebViewBrowser browser, bool isLoading, bool canGoBack, bool canGoForward);

    /// <summary>How far the page has loaded, 0 to 1.</summary>
    void ProgressChanged(WebViewBrowser browser, double progress);

    /// <summary>What the page puts in a status line: the address of the link under the pointer; empty for none.</summary>
    void StatusChanged(WebViewBrowser browser, string status);

    /// <summary>The pages are asked in another color scheme now; what shows under the page follows.</summary>
    void ColorSchemeChanged(WebViewBrowser browser);

    /// <summary>The page is about to go to <paramref name="address"/> in its main frame: true keeps it where it is.
    /// </summary>
    bool NavigationStarting(WebViewBrowser browser, string address, bool userGesture, bool isRedirect);

    /// <summary>The page at <paramref name="address"/> loaded in the main frame, or failed to: <paramref name="error"/>
    /// says why.</summary>
    void NavigationCompleted(WebViewBrowser browser, string address, WebViewLoadError error);

    /// <summary>The page sent <paramref name="json"/> with <c>window.adamantium.postMessage</c>.</summary>
    void MessageReceived(WebViewBrowser browser, string json);

    /// <summary>The scripts the page's new documents run before their own, in order.</summary>
    IReadOnlyList<WebDocumentScript> ScriptsForNewDocuments(WebViewBrowser browser);

    /// <summary>The page calls an object of the application's: answered through <paramref name="call"/>, refused by a
    /// view that has none.</summary>
    void HostCalled(WebViewBrowser browser, WebHostCall call);

    /// <summary>The page is about to make a request - asked only while the browser's
    /// <see cref="WebViewBrowser.InterceptsResources"/> is set: the view answers, redirects or refuses it through
    /// <paramref name="asked"/>, or leaves it alone.</summary>
    void ResourceRequested(WebViewBrowser browser, WebResourceRequestedEventArgs asked);

    /// <summary>A script world of the page is gone, and whatever it was given with it.</summary>
    void HostContextGone(WebViewBrowser browser, string context);

    /// <summary>The page's zoom, as Chromium keeps it for its site, once a page has loaded.</summary>
    void ZoomChanged(WebViewBrowser browser, double factor);

    /// <summary>The page failed to load; null when one starts loading again.</summary>
    void LoadFailed(WebViewBrowser browser, WebViewLoadError error);

    /// <summary>Where the text an input method composes stands in the view, in its units: the input method's windows go
    /// beside it.</summary>
    void CompositionBoundsChanged(WebViewBrowser browser, Rect bounds);

    /// <summary>The page's icon, shown at the screen's scale; null for none or not yet.</summary>
    void IconChanged(WebViewBrowser browser, ImageSource icon);

    /// <summary>Whether the page came over a connection with nothing wrong.</summary>
    void SecurityChanged(WebViewBrowser browser, bool isSecure);

    /// <summary>The surfaces the frames of the page's dropped list - a select's - are written to from now on.</summary>
    void ShowPopup(WebViewBrowser browser, SharedSurfaceDescriptor descriptor);

    /// <summary>Where the page's dropped list stands, in the view's device-independent pixels: shown there over the
    /// page.</summary>
    void PopupPlaced(WebViewBrowser browser, Rect bounds);

    /// <summary>The page put its dropped list away.</summary>
    void PopupClosed(WebViewBrowser browser);

    /// <summary>Asks the dialog the page's script asks, over the page, and answers it once the user has; false leaves it
    /// to be answered as cancelled.</summary>
    bool ScriptDialogRequested(WebViewBrowser browser, WebViewScriptDialogRequest request);

    /// <summary>The page went on: a dialog of its still asked is asked no more.</summary>
    void ScriptDialogsReset(WebViewBrowser browser);

    /// <summary>A site or a proxy asks to sign in: the view answers <paramref name="request"/> - at once, or once its
    /// user has; false leaves it to be refused.</summary>
    bool SignInRequested(WebViewBrowser browser, WebViewSignInRequest request);

    /// <summary>The tooltip the page wants for what is under the pointer; empty for none.</summary>
    void TooltipChanged(WebViewBrowser browser, string text);

    /// <summary>Shows the menu the page asks for and answers it once the user picks a row or lets it go; false leaves it
    /// to be answered with none.</summary>
    bool ContextMenuRequested(WebViewBrowser browser, WebViewContextMenu menu);

    /// <summary>The page opens <paramref name="page"/> as <paramref name="kind"/> says: true when the application shows
    /// it, false refuses it.</summary>
    bool NewWindowRequested(WebViewBrowser browser, WebViewNewPage page, WebNewWindowKind kind);

    /// <summary>CEF will not make the browser after all - a page another opened, given up as its opener went: the view
    /// is to make one of its own at the page's address.</summary>
    void BrowserLost(WebViewBrowser browser);

    /// <summary>The page's accessibility tree changed: <see cref="WebViewBrowser.Accessibility"/> holds it as it is now,
    /// and what Chromium said happened with the change.</summary>
    void AccessibilityChanged(WebViewBrowser browser);

    /// <summary>The page closed itself - <c>window.close()</c>, where Chromium lets a script close its page: CEF has let
    /// the browser go, and the view is to say so to the application.</summary>
    void PageClosed(WebViewBrowser browser);

    /// <summary>The page's file field asks for files: the view model is asked, and answers <paramref name="request"/>;
    /// false leaves it to be answered with none.</summary>
    bool FileDialogRequested(WebViewBrowser browser, WebViewFileDialogRequest request);

    /// <summary>A site asks to use something it was never answered for: the view model is asked, and answers
    /// <paramref name="request"/>; false leaves it to be refused.</summary>
    bool PermissionRequested(WebViewBrowser browser, WebViewPermissionRequest request);

    /// <summary>The page downloads a file: the view model is asked where to save <paramref name="download"/>; false
    /// leaves it to be refused.</summary>
    bool DownloadRequested(WebViewBrowser browser, WebDownload download);

    /// <summary>The search of the page found <paramref name="count"/> matches, <paramref name="activeMatch"/> the
    /// current one counted from 1 (0 for none yet); <paramref name="final"/> once Chromium has counted them all.
    /// </summary>
    void FindResult(WebViewBrowser browser, int count, int activeMatch, bool final);

    /// <summary>The page's script asked for it to be printed - <c>window.print()</c>: the view opens its print page. A
    /// page nobody sees yet is not printed: nothing by default.</summary>
    void PrintAsked(WebViewBrowser browser)
    {
    }
}
