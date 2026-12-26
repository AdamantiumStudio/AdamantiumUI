using System.Text.Json;
using Adamantium.UI.WebView.Cef;

namespace Adamantium.UI.WebView;

/// <summary>
/// What a view model does with the page of the <see cref="WebView"/> whose <see cref="WebView.Bridge"/> it is bound
/// to: show HTML it has, run a script and get its answer, send the page a message and hear the ones it sends, and know
/// where the page goes - and stop it. The page sends with <c>window.adamantium.postMessage(value)</c> and hears with
/// <c>window.adamantium.addEventListener('message', e =&gt; e.data)</c>. Used on the UI thread.
/// </summary>
public sealed class WebViewBridge
{
    private readonly List<WebDocumentScript> scriptsForNewDocuments = [];
    private readonly WebHostObjects hostObjects = new();
    private EventHandler<WebResourceRequestedEventArgs> resourceRequested;

    // Every view the bridge is bound to hears what changes; the page reached is the last bound's.
    private readonly List<WebView> views = [];
    private WebView view;

    /// <summary>The scripts every new document of the page runs before its own, in the order they were added - held
    /// here, so a page made again, or opened by this one, runs them too.</summary>
    public IReadOnlyList<WebDocumentScript> ScriptsForNewDocuments => scriptsForNewDocuments;

    /// <summary>Has every document the page loads from now on run <paramref name="source"/> before its own scripts,
    /// <c>window.adamantium</c> already there; the document shown now does not. What it gives takes it away again.
    /// </summary>
    public WebDocumentScript AddScriptToNewDocument(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var script = new WebDocumentScript(source);
        scriptsForNewDocuments.Add(script);
        ScriptsChanged();
        return script;
    }

    /// <summary>Documents loaded from now on no longer run <paramref name="script"/>; false for one not added here.
    /// </summary>
    public bool RemoveScriptFromNewDocument(WebDocumentScript script)
    {
        if (!scriptsForNewDocuments.Remove(script))
        {
            return false;
        }

        ScriptsChanged();
        return true;
    }

    /// <summary>Lets pages at <paramref name="origins"/> - in their main frame, nowhere else - call
    /// <paramref name="hostObject"/> as <c>adamantium.hostObjects.<paramref name="name"/></c>; one added under the name
    /// before is taken away. Arguments and answers are written by <see cref="JsonSerializerOptions.Web"/>. For an
    /// interface marked <see cref="WebHostObjectAttribute"/>, the build gives an <c>AddHostObject</c> taking the object
    /// itself.</summary>
    public void AddHostObject(string name, WebHostObject hostObject, params string[] origins) =>
        hostObjects.Add(name, hostObject, null, origins);

    /// <summary>As <see cref="AddHostObject(string, WebHostObject, string[])"/>, its arguments and answers written by
    /// <paramref name="options"/> - their type information resolver for an application compiled ahead of time.
    /// </summary>
    public void AddHostObject(string name, WebHostObject hostObject, JsonSerializerOptions options, params string[] origins) =>
        hostObjects.Add(name, hostObject, options, origins);

    /// <summary>Pages can no longer call the object added under <paramref name="name"/>, nor the objects its calls
    /// answered with; false for a name none was added under.</summary>
    public bool RemoveHostObject(string name) => hostObjects.Remove(name);

    /// <summary>The page sent a message.</summary>
    public event EventHandler<WebMessageEventArgs> MessageReceived;

    /// <summary>The page is about to go somewhere in its main frame; a handler may keep it where it is.</summary>
    public event EventHandler<WebNavigationStartingEventArgs> NavigationStarting;

    /// <summary>The page in the main frame loaded, or failed to.</summary>
    public event EventHandler<WebNavigationCompletedEventArgs> NavigationCompleted;

    /// <summary>The page opens another, by the user's doing: the view model shows it in a view of its own, or the page
    /// goes there itself.</summary>
    public event EventHandler<WebNewWindowRequestedEventArgs> NewWindowRequested;

    /// <summary>The page closed itself - <c>window.close()</c>, which Chromium allows a page opened by a script or never
    /// gone on from. The view is left with no page until it is given an address again; where the page was and what it was
    /// called come with it - a browser closes its tab, and keeps it to bring back.</summary>
    public event EventHandler<WebPageClosedEventArgs> PageClosed;

    /// <summary>The page's file field asks for files: the view model asks the user, or the page gets none.</summary>
    public event EventHandler<WebFileDialogRequestedEventArgs> FileDialogRequested;

    /// <summary>A site asks to use something it was never answered for: the view model asks the user, or it is refused.
    /// </summary>
    public event EventHandler<WebPermissionRequestedEventArgs> PermissionRequested;

    /// <summary>The page downloads a file: the view model says where to save it - asking the user, say - or it is
    /// refused.</summary>
    public event EventHandler<WebDownloadRequestedEventArgs> DownloadRequested;

    /// <summary>A site or a proxy asks to sign in: a handler may answer or refuse it; left alone, the view answers from
    /// the engine's saved sign-ins or asks its user.</summary>
    public event EventHandler<WebSignInRequestedEventArgs> SignInRequested;

    /// <summary>The page is about to make a request - its document, a frame's, a script, an image, a fetch: a handler
    /// may answer it, send it elsewhere or refuse it. Listened to, every request of the page waits a turn of the UI
    /// thread; not listened to, none is asked.</summary>
    public event EventHandler<WebResourceRequestedEventArgs> ResourceRequested
    {
        add
        {
            resourceRequested += value;
            InterceptionChanged();
        }
        remove
        {
            resourceRequested -= value;
            InterceptionChanged();
        }
    }

    private void ScriptsChanged()
    {
        for (var i = 0; i < views.Count; i++)
        {
            views[i].ScriptsForNewDocumentsChanged();
        }
    }

    private void InterceptionChanged()
    {
        for (var i = 0; i < views.Count; i++)
        {
            views[i].ResourceInterceptionChanged();
        }
    }

    internal bool InterceptsResources => resourceRequested != null;

    /// <summary>Whether the bridge is bound to a view with a page.</summary>
    public bool HasPage => view?.HasPage == true;

    /// <summary>Goes to <paramref name="address"/>, loading it again when the page is there already - as Enter in a
    /// browser's address does, which setting <see cref="WebView.Source"/> to the address it has cannot.</summary>
    public void Navigate(Uri address) => Page().Navigate(address);

    /// <summary>Downloads <paramref name="address"/> - an http, https or application site's address - from the page's
    /// browser, as a link to it would: asked through <see cref="DownloadRequested"/> like any download; the page stays as
    /// it is. Again, a download from the list (<see cref="WebViewEngine.Downloads"/>) is fetched anew this way. False
    /// while the page's browser is still being made, or closing; throws, as the page's other calls do, when the bridge
    /// is bound to no view with a page.</summary>
    public bool StartDownload(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || address.Scheme is not ("http" or "https" or WebViewSchemes.App))
        {
            throw new ArgumentException($"'{address}' is no web address to download.", nameof(address));
        }

        return Page().StartDownload(address);
    }

    /// <summary>Shows <paramref name="html"/> as the page.</summary>
    public void LoadHtml(string html) => Page().LoadHtml(html);

    /// <summary>Runs <paramref name="script"/> in the page and answers with what it comes to, as JSON (a promise is
    /// waited for); throws <see cref="WebViewScriptException"/> with the page's message when it throws.</summary>
    public Task<string> ExecuteScriptAsync(string script) => Page().ExecuteScriptAsync(script);

    /// <summary>Sends the page <paramref name="json"/>: its message listeners get it, parsed, as the event's data.
    /// </summary>
    public void PostMessage(string json) => Page().PostMessage(json);

    internal void Attach(WebView attached)
    {
        views.Remove(attached);
        views.Add(attached);
        view = attached;
    }

    internal void Detach(WebView detached)
    {
        views.Remove(detached);
        if (ReferenceEquals(view, detached))
        {
            view = views.Count > 0 ? views[^1] : null;
            hostObjects.ForgetGiven();
        }
    }

    internal void OnMessage(string json) => MessageReceived?.Invoke(this, new WebMessageEventArgs(json));

    internal void OnHostCall(WebHostCall call) => hostObjects.Call(call);

    internal void OnResourceRequested(WebResourceRequestedEventArgs asked) => resourceRequested?.Invoke(this, asked);

    internal void OnHostContextGone(WebViewBrowser browser, string context) => hostObjects.ContextGone(browser, context);

    internal bool OnNavigationStarting(string address, bool userGesture, bool isRedirect)
    {
        var args = new WebNavigationStartingEventArgs(address, userGesture, isRedirect);
        NavigationStarting?.Invoke(this, args);
        return args.Cancel;
    }

    internal void OnNavigationCompleted(string address, WebViewLoadError error) =>
        NavigationCompleted?.Invoke(this, new WebNavigationCompletedEventArgs(address, error));

    internal void OnFileDialogRequested(WebFileDialogRequestedEventArgs args) => FileDialogRequested?.Invoke(this, args);

    internal void OnPermissionRequested(WebPermissionRequestedEventArgs args) => PermissionRequested?.Invoke(this, args);

    internal void OnDownloadRequested(WebDownloadRequestedEventArgs args) => DownloadRequested?.Invoke(this, args);

    internal void OnSignInRequested(WebSignInRequestedEventArgs args) => SignInRequested?.Invoke(this, args);

    internal void OnPageClosed(WebPageClosedEventArgs closed) => PageClosed?.Invoke(this, closed);

    internal bool OnNewWindowRequested(WebViewNewPage page, WebNewWindowKind kind)
    {
        var args = new WebNewWindowRequestedEventArgs(page, kind);
        NewWindowRequested?.Invoke(this, args);
        return args.Handled;
    }

    private WebView Page() =>
        view?.HasPage == true ? view : throw new InvalidOperationException("The bridge is bound to no WebView with a page.");
}
