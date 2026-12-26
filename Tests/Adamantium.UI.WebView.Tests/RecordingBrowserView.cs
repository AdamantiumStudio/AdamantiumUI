using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.WebView.Cef;

namespace Adamantium.UI.WebView.Tests;

/// <summary>A view a test makes a browser for: it keeps what the browser tells it.</summary>
internal sealed class RecordingBrowserView : IWebViewBrowserView
{
    /// <summary>The surfaces shown last; null once the browser let go of them.</summary>
    public SharedSurfaceDescriptor Shown { get; private set; }

    /// <summary>The frames written.</summary>
    public int Frames { get; private set; }

    /// <summary>Whether the browser's frames could not be copied from Chromium's texture.</summary>
    public bool Refused { get; private set; }

    /// <summary>The cursor the page asked for last.</summary>
    public Cursor Cursor { get; private set; }

    /// <summary>What the page started dragging last; null before it did.</summary>
    public DataPackage Dragged { get; private set; }

    /// <summary>The page's address, as the browser said last.</summary>
    public string Address { get; private set; }

    /// <summary>The page's title, as the browser said last.</summary>
    public string Title { get; private set; }

    /// <summary>Whether the page is loading, and can go back and forward, as the browser said last.</summary>
    public bool IsLoading { get; private set; }

    public bool CanGoBack { get; private set; }

    public bool CanGoForward { get; private set; }

    /// <summary>The addresses the page was about to go to, in order.</summary>
    public List<string> Started { get; } = [];

    /// <summary>The addresses the page loaded or failed to, in order.</summary>
    public List<string> Completed { get; } = [];

    /// <summary>The messages the page sent, as JSON.</summary>
    public List<string> Messages { get; } = [];

    /// <summary>The scripts the page's new documents are to run.</summary>
    public List<WebDocumentScript> Scripts { get; } = [];

    /// <summary>The bridge whose objects the page calls; none refuses its calls.</summary>
    public WebViewBridge Bridge { get; set; }

    /// <summary>Says which addresses the page is barred from going to.</summary>
    public Func<string, bool> Refuse { get; set; }

    /// <summary>The page's zoom the browser gave last.</summary>
    public double Zoom { get; private set; } = 1;

    /// <summary>The status text the browser gave last.</summary>
    public string Status { get; private set; }

    /// <summary>How many times the browser said its pages are asked in another color scheme.</summary>
    public int ColorSchemeChanges { get; private set; }

    /// <summary>The load error the browser gave last; null once it said the error was over.</summary>
    public WebViewLoadError Error { get; private set; }

    /// <summary>How many times the page started loading.</summary>
    public int LoadsStarted { get; private set; }

    public void Show(WebViewBrowser browser, SharedSurfaceDescriptor descriptor) => Shown = descriptor;

    public void LetGo(WebViewBrowser browser) => Shown = null;

    public void FrameWritten(WebViewBrowser browser) => Frames++;

    public void FrameRate(WebViewBrowser browser, int rate)
    {
    }

    public void SharedTextureRefused(WebViewBrowser browser) => Refused = true;

    public void CursorChanged(WebViewBrowser browser, Cursor cursor) => Cursor = cursor;

    public void CompositionBoundsChanged(WebViewBrowser browser, Rect bounds)
    {
    }

    /// <summary>The page's icon as last told; null for none.</summary>
    public ImageSource Icon { get; private set; }

    /// <summary>Whether the page was last told secure.</summary>
    public bool IsSecure { get; private set; }

    public void IconChanged(WebViewBrowser browser, ImageSource icon) => Icon = icon;

    public void SecurityChanged(WebViewBrowser browser, bool isSecure) => IsSecure = isSecure;

    /// <summary>The page's tooltip as last told.</summary>
    public string Tooltip { get; private set; }

    /// <summary>The menus the page asked for, in order.</summary>
    public List<WebViewContextMenu> Menus { get; } = [];

    public void TooltipChanged(WebViewBrowser browser, string text) => Tooltip = text;

    /// <summary>The surfaces the page's dropped list was last given; null for none.</summary>
    public SharedSurfaceDescriptor PopupShown { get; private set; }

    /// <summary>Where the page's dropped list stands; null while none is dropped.</summary>
    public Rect? Popup { get; private set; }

    public void ShowPopup(WebViewBrowser browser, SharedSurfaceDescriptor descriptor) => PopupShown = descriptor;

    public void PopupPlaced(WebViewBrowser browser, Rect bounds) => Popup = bounds;

    public void PopupClosed(WebViewBrowser browser) => Popup = null;

    /// <summary>The script dialogs the page asked, in order.</summary>
    public List<WebViewScriptDialogRequest> Dialogs { get; } = [];

    /// <summary>How many times the page's dialogs were reset.</summary>
    public int DialogResets { get; private set; }

    public List<WebViewSignInRequest> SignIns { get; } = [];

    /// <summary>Answers a sign-in as it is asked; false refuses it. None: the sign-in is taken and left waiting.</summary>
    public Func<WebViewSignInRequest, bool> AnswerSignIn { get; set; }

    public bool ScriptDialogRequested(WebViewBrowser browser, WebViewScriptDialogRequest request)
    {
        Dialogs.Add(request);
        return true;
    }

    public void ScriptDialogsReset(WebViewBrowser browser) => DialogResets++;

    public bool SignInRequested(WebViewBrowser browser, WebViewSignInRequest request)
    {
        SignIns.Add(request);
        return AnswerSignIn?.Invoke(request) ?? true;
    }

    public bool ContextMenuRequested(WebViewBrowser browser, WebViewContextMenu menu)
    {
        Menus.Add(menu);
        return true;
    }

    /// <summary>The pages the page opened, in order, and how.</summary>
    public List<(WebViewNewPage Page, WebNewWindowKind Kind)> NewPages { get; } = [];

    /// <summary>Whether the pages the page opens are shown apart; false leaves them to the page itself.</summary>
    public bool ShowsNewPages { get; set; } = true;

    /// <summary>Whether a page opened is let go of at once, though said to be shown.</summary>
    public bool DropsNewPages { get; set; }

    public bool NewWindowRequested(WebViewBrowser browser, WebViewNewPage page, WebNewWindowKind kind)
    {
        NewPages.Add((page, kind));
        if (DropsNewPages)
        {
            page.Dispose();
            return true;
        }

        return ShowsNewPages;
    }

    /// <summary>How many times CEF gave the browser up before it was made.</summary>
    public int Lost { get; private set; }

    public void BrowserLost(WebViewBrowser browser) => Lost++;

    /// <summary>How many times the page's accessibility tree changed.</summary>
    public int AccessibilityChanges { get; private set; }

    public void AccessibilityChanged(WebViewBrowser browser) => AccessibilityChanges++;

    /// <summary>How many times the page closed itself.</summary>
    public int ClosedItself { get; private set; }

    public void PageClosed(WebViewBrowser browser) => ClosedItself++;

    /// <summary>The file dialogs the page asked for, in order.</summary>
    public List<WebViewFileDialogRequest> FileDialogs { get; } = [];

    public bool FileDialogRequested(WebViewBrowser browser, WebViewFileDialogRequest request)
    {
        FileDialogs.Add(request);
        return true;
    }

    /// <summary>The permissions sites asked for, in order.</summary>
    public List<WebViewPermissionRequest> Permissions { get; } = [];

    public bool PermissionRequested(WebViewBrowser browser, WebViewPermissionRequest request)
    {
        Permissions.Add(request);
        return true;
    }

    /// <summary>The downloads the page asked about, in order.</summary>
    public List<WebDownload> Downloads { get; } = [];

    /// <summary>Whether downloads are taken to be answered; false refuses them unasked.</summary>
    public bool TakesDownloads { get; set; } = true;

    public bool DownloadRequested(WebViewBrowser browser, WebDownload download)
    {
        Downloads.Add(download);
        return TakesDownloads;
    }

    /// <summary>The matches the page's search found, as last told.</summary>
    public int FindCount { get; private set; }

    /// <summary>The current match, counted from 1, as last told.</summary>
    public int FindActive { get; private set; }

    /// <summary>Whether the last search told was counted to its end; cleared by a test before it searches again.
    /// </summary>
    public bool FindFinal { get; set; }

    public void FindResult(WebViewBrowser browser, int count, int activeMatch, bool final)
    {
        FindCount = count;
        FindActive = activeMatch;
        FindFinal = final;
    }

    /// <summary>How many times the page's script asked to be printed.</summary>
    public int PrintsAsked { get; private set; }

    public void PrintAsked(WebViewBrowser browser) => PrintsAsked++;

    public void AddressChanged(WebViewBrowser browser, string address) => Address = address;

    public void TitleChanged(WebViewBrowser browser, string title) => Title = title;

    public void LoadingChanged(WebViewBrowser browser, bool isLoading, bool canGoBack, bool canGoForward)
    {
        if (isLoading && !IsLoading)
        {
            LoadsStarted++;
        }

        IsLoading = isLoading;
        CanGoBack = canGoBack;
        CanGoForward = canGoForward;
    }

    public void ProgressChanged(WebViewBrowser browser, double progress)
    {
    }

    public void StatusChanged(WebViewBrowser browser, string status) => Status = status;

    public void ColorSchemeChanged(WebViewBrowser browser) => ColorSchemeChanges++;

    public void ZoomChanged(WebViewBrowser browser, double factor) => Zoom = factor;

    public bool NavigationStarting(WebViewBrowser browser, string address, bool userGesture, bool isRedirect)
    {
        Started.Add(address);
        return Refuse?.Invoke(address) == true;
    }

    public void NavigationCompleted(WebViewBrowser browser, string address, WebViewLoadError error) =>
        Completed.Add(address);

    public void MessageReceived(WebViewBrowser browser, string json) => Messages.Add(json);

    public IReadOnlyList<WebDocumentScript> ScriptsForNewDocuments(WebViewBrowser browser) => Scripts;

    public void HostCalled(WebViewBrowser browser, WebHostCall call)
    {
        if (Bridge != null)
        {
            Bridge.OnHostCall(call);
        }
        else
        {
            call.Refuse("There is no object here.");
        }
    }

    public void HostContextGone(WebViewBrowser browser, string context) => Bridge?.OnHostContextGone(browser, context);

    public void ResourceRequested(WebViewBrowser browser, WebResourceRequestedEventArgs asked) =>
        Bridge?.OnResourceRequested(asked);

    public void LoadFailed(WebViewBrowser browser, WebViewLoadError error) => Error = error;

    public bool StartDragging(WebViewBrowser browser, DataPackage data, DragDropEffects allowed)
    {
        Dragged = data;
        return false;
    }
}
