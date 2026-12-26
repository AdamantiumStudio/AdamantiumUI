using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.UI.Core;
using Adamantium.UI.WebView.Cef;
using Adamantium.UI.WebView.Cef.Interop;

namespace Adamantium.UI.WebView;

/// <summary>
/// CEF for the application, one for the process as CEF is: initialized once with every setting at the first
/// <see cref="WebView"/>, its work run on the UI thread when CEF asks for it, shut down on it as the application
/// stops, its browsers closed first. Registered in the application's container
/// (<see cref="WebViewRegistration.AddWebView"/>); a view model takes it from there and a WebView's
/// <see cref="WebView.Engine"/> is bound to it.
/// </summary>
public sealed unsafe partial class WebViewEngine : IDisposable
{
    private const long MaxPumpDelayMs = 1000 / 30;
    private const int CloseTurns = 100;
    private const int CloseTurnMs = 10;

    private readonly IGraphicsDeviceService devices;
    private readonly IUIApplication application;
    private readonly WebViewOptions options;
    private readonly Timer pumpTimer;
    private readonly ChromiumThread cef;
    // Replaced whole under the lock, never changed: read without it (Browsers).
    private WebViewBrowser[] browsers = [];
    private readonly Lock browsersLock = new();
    private readonly WebViewSitePermissions sitePermissions;
    private readonly Lock sitesLock = new();
    private readonly Dictionary<string, IWebSiteContent> sites = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, WebDownload> downloadsById = [];
    private readonly HashSet<uint> downloadsGivenUp = [];
    private readonly Adamantium.Core.Collections.TrackingCollection<WebDownload> downloads = [];
    private readonly WebViewDownloadHistory downloadHistory;
    private WebViewBrowserProcessHandler browserProcess;
    private WebViewApp app;
    private WebSiteSchemeHandlerFactory siteFactory;
    private WebViewBrowser warmUp;
    private WebViewAccessibilityReading accessibilityReading;
    private CefMainArguments mainArguments;
    private IGraphicsDevice device;
    private int pumpPosted;
    private int timerArmed;
    private bool adapterNamed;
    private bool sharedTextureRefused;
    private bool changingDevice;
    private bool initialized;
    private bool failed;
    private volatile bool shutDown;

    public WebViewEngine(IGraphicsDeviceService devices, IUIApplication application, WebViewOptions options)
    {
        this.devices = devices;
        this.application = application;
        this.options = options ?? new WebViewOptions();
        // Chromium lives on AppKit's main thread on Apple's platforms, as it must there; on a thread of its own elsewhere.
        cef = OperatingSystem.IsMacOS() && application != null
            ? ChromiumThread.On(application.WindowSystem)
            : ChromiumThread.OwnThread();
        ProfileFolder = this.options.ProfileFolder ?? DefaultProfileFolder();
        sitePermissions = new WebViewSitePermissions(ProfileFolder);
        downloadHistory = new WebViewDownloadHistory(ProfileFolder);
        foreach (var record in downloadHistory.Load())
        {
            downloads.Add(WebDownload.Restore(record, _ => KeepDownloads()));
        }

        pumpTimer = new Timer(_ => OnPumpTimer());
        colorScheme = this.options.ColorScheme;
        if (application != null)
        {
            application.UIThreadExiting += OnUIThreadExiting;
        }

        FollowApplicationTheme();

        devices.DeviceChangeBegin += OnDeviceChanging;
        devices.DeviceChangeEnd += OnDeviceChanged;
    }

    /// <summary>Serves <paramref name="content"/> as the site <c>app://<paramref name="host"/>/</c>, at an origin of
    /// its own - one an object of the application's can be let in for - with what a secure site has: fetch, modules,
    /// storage. A site added under the host before is replaced; every page of every view reaches it.</summary>
    public void AddSite(string host, IWebSiteContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (string.IsNullOrEmpty(host) || Uri.CheckHostName(host) != UriHostNameType.Dns)
        {
            throw new ArgumentException($"'{host}' is no host name.", nameof(host));
        }

        lock (sitesLock)
        {
            sites[ChromiumHost(host)] = content;
        }
    }

    // A host as Chromium asks for it: an international name in punycode.
    private static string ChromiumHost(string host) => new System.Globalization.IdnMapping().GetAscii(host);

    /// <summary>The site <c>app://<paramref name="host"/>/</c> is served no more; false for one not added.</summary>
    public bool RemoveSite(string host)
    {
        lock (sitesLock)
        {
            return !string.IsNullOrEmpty(host) && sites.Remove(ChromiumHost(host));
        }
    }

    // The site a request names, asked on CEF's IO thread.
    private IWebSiteContent Site(string host)
    {
        lock (sitesLock)
        {
            return sites.GetValueOrDefault(host);
        }
    }

    /// <summary>The downloads the application said where to save, in the order it did - those coming in and those
    /// finished, until forgotten (<see cref="ForgetDownload"/>). Saved in the profile: the next run lists them again,
    /// one that was coming in as interrupted (<see cref="WebDownloadInterruption.ApplicationClosed"/>). Changes are told
    /// as a collection's, on the UI thread.</summary>
    public IReadOnlyList<WebDownload> Downloads => downloads;

    /// <summary>The folder of the profile - its cookies, cache, site permissions and downloads: the one
    /// <see cref="WebViewOptions.ProfileFolder"/> named, or the application's own. What tells this profile's saved
    /// sign-ins from another's in a store the system shares.</summary>
    public string ProfileFolder { get; }

    /// <summary>Takes a download done with off <see cref="Downloads"/> - finished, or left from an earlier run; its file
    /// stays where it is, the part of one an earlier run left unfinished is deleted. False for one not there, or still
    /// coming in or able to go on.</summary>
    public bool ForgetDownload(WebDownload download)
    {
        if (download is not ({ IsFinished: true } or { Ended: true }) || !downloads.Contains(download))
        {
            return false;
        }

        if (!download.IsFinished)
        {
            download.Cancel();
        }

        downloads.Remove(download);
        download.SavedAs = null;

        if (download.Ended)
        {
            if (downloadsById.TryGetValue(download.Id, out var known) && ReferenceEquals(known, download))
            {
                downloadsById.Remove(download.Id);
            }

            download.Origin = null;
        }

        KeepDownloads();
        return true;
    }

    /// <summary>The download Chromium numbers <paramref name="id"/>: made the first time it is heard of.</summary>
    internal WebDownload Download(uint id)
    {
        if (!downloadsById.TryGetValue(id, out var download))
        {
            download = new WebDownload(id, Listed, DownloadHeard, IsSavedAt);
            downloadsById[id] = download;
        }

        return download;
    }

    private void Listed(WebDownload download)
    {
        downloads.Add(download);
        KeepDownloads();
    }

    private void KeepDownloads()
    {
        // Closing, what Chromium says - canceled, every one - is not what the next run is to list.
        if (!shutDown)
        {
            downloadHistory.Save(downloads);
        }
    }

    private bool IsSavedAt(string path)
    {
        // Linux's names differ by case; Windows' and macOS's do not.
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var full = Path.GetFullPath(path);
        foreach (var download in downloadsById.Values)
        {
            if (!download.IsFinished && download.FilePath.Length > 0 &&
                string.Equals(Path.GetFullPath(download.FilePath), full, comparison))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A download Chromium says no more of, not on <see cref="Downloads"/>, is dropped; the page closed while
    /// it came in goes once its last download is done. A listed one whose state or reason changed is written to the
    /// profile - closing, only one that completed, the rest saved as they were before Chromium canceled them.</summary>
    internal void DownloadHeard(WebDownload download)
    {
        if (download.SavedDiffers && !shutDown)
        {
            KeepDownloads();
        }
        else if (download.SavedDiffers && download.State == WebDownloadState.Completed)
        {
            downloadHistory.Update(download);
        }
        else if (downloadHistory.LastWriteFailed && !shutDown)
        {
            KeepDownloads();
        }

        if (!download.IsFinished)
        {
            return;
        }

        if (download.IsGivenUp)
        {
            downloadsGivenUp.Add(download.Id);
        }

        if (!downloads.Contains(download))
        {
            downloadsById.Remove(download.Id);
        }

        var origin = download.Origin;
        if (download.Ended)
        {
            // Done with: it holds the page it came from no longer.
            download.Origin = null;
        }

        if (origin is { IsHeldForDownloads: true } && !HasDownloadsComingIn(origin))
        {
            // Out of Chromium's callback, which is telling of the download now.
            origin.OnCef(origin.CloseHeld);
        }
    }

    /// <summary>Whether the download Chromium numbers <paramref name="id"/> was given up here, interrupted: Chromium keeps
    /// it to resume, and is answered no each time it tries.</summary>
    internal bool IsDownloadGivenUp(uint id) => downloadsGivenUp.Contains(id);

    /// <summary>Refuses the downloads <paramref name="browser"/> asked about and the application has not answered: the
    /// page goes, and an answer coming later would start a download nobody hears of.</summary>
    internal void RefuseAsked(WebViewBrowser browser)
    {
        List<WebDownload> refused = null;
        foreach (var download in downloadsById.Values)
        {
            if (ReferenceEquals(download.Origin, browser) && download.IsAsked)
            {
                (refused ??= []).Add(download);
            }
        }

        if (refused == null)
        {
            return;
        }

        foreach (var download in refused)
        {
            download.Refuse();
            DownloadHeard(download);
        }
    }

    /// <summary>Whether a download <paramref name="browser"/> started is still coming in - paused too.</summary>
    internal bool HasDownloadsComingIn(WebViewBrowser browser)
    {
        foreach (var download in downloadsById.Values)
        {
            if (ReferenceEquals(download.Origin, browser) && !download.IsFinished && !download.IsAsked)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The answers sites were given - what each may use, or may not - saved in the profile, so a site is not
    /// asked again; in the order of the sites.</summary>
    public IReadOnlyList<WebSitePermission> SitePermissions => sitePermissions.All;

    /// <summary><see cref="SitePermissions"/> changed: an answer saved, or taken back.</summary>
    public event EventHandler SitePermissionsChanged;

    /// <summary>Takes back what <paramref name="site"/> was answered for <paramref name="permission"/>: it is asked
    /// again the next time it wants it.</summary>
    public void ForgetSitePermission(string site, WebPermission permission)
    {
        if (!sitePermissions.Forget(site, permission))
        {
            return;
        }

        OnCef(() =>
        {
            SetChromiumSetting(site, permission, CefContentSettingValues.Default);
            ClearSiteEmbargo(site);
        });
        SitePermissionsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Clears what Chromium counted against <paramref name="site"/> - prompts let go unanswered - after which it
    /// would block the site for days unasked.</summary>
    internal void ClearSiteEmbargo(string site)
    {
        if (!initialized || shutDown)
        {
            return;
        }

        var context = CefInterop.CefRequestContextGetGlobalContext();
        if (context == null)
        {
            return;
        }

        var address = new CefStringUtf16();
        try
        {
            CefStrings.Set(&address, site);
            context->set_website_setting(context, &address, &address, CefContentSettingTypes.PermissionAutoblockerData, null);
        }
        finally
        {
            CefStrings.Clear(&address);
            CefRefCounting.ReleaseCef(context);
        }
    }

    /// <summary>What <paramref name="site"/> was answered for all of <paramref name="permissions"/>: true when each was
    /// allowed, false when any was blocked, null when one was never answered.</summary>
    internal bool? SitePermissionAnswer(string site, WebPermission permissions) => sitePermissions.Answer(site, permissions);

    /// <summary>Keeps the user's answer for the site, here and in Chromium's own settings - whose answer would otherwise
    /// outlive one taken back here.</summary>
    internal void KeepSitePermission(string site, WebPermission permissions, bool allowed)
    {
        sitePermissions.Keep(site, permissions, allowed);
        OnCef(() =>
        {
            foreach (var permission in WebViewSitePermissions.Each(permissions & ~WebPermission.ScreenCapture))
            {
                SetChromiumSetting(site, permission, allowed ? CefContentSettingValues.Allow : CefContentSettingValues.Block);
            }
        });

        SitePermissionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetChromiumSetting(string site, WebPermission permission, CefContentSettingValues value)
    {
        CefContentSettingTypes? type = permission switch
        {
            WebPermission.Camera => CefContentSettingTypes.MediastreamCamera,
            WebPermission.Microphone => CefContentSettingTypes.MediastreamMic,
            WebPermission.Geolocation => CefContentSettingTypes.Geolocation,
            WebPermission.Notifications => CefContentSettingTypes.Notifications,
            WebPermission.Clipboard => CefContentSettingTypes.ClipboardReadWrite,
            _ => null
        };
        if (type == null || !initialized || shutDown)
        {
            return;
        }

        var context = CefInterop.CefRequestContextGetGlobalContext();
        if (context == null)
        {
            return;
        }

        var address = new CefStringUtf16();
        try
        {
            CefStrings.Set(&address, site);
            context->set_content_setting(context, &address, &address, type.Value, value);
        }
        finally
        {
            CefStrings.Clear(&address);
            CefRefCounting.ReleaseCef(context);
        }
    }

    // The main device is made again - lost, most often: the frames and the device they were written on go while the
    // old main device is still there to let go of them. The pages live on, CEF knows nothing of it.
    // On the UI loop: the views let go of the frames here, then CEF's thread lets go of them and of their device - waited
    // for, as all of it is to be gone before the old main device goes.
    private void OnDeviceChanging(object sender, EventArgs e)
    {
        changingDevice = true;
        foreach (var browser in Browsers())
        {
            browser.LetGoOfFramesNow();
        }

        RunOnCefNow(() =>
        {
            foreach (var browser in Browsers())
            {
                try
                {
                    browser.LetGoOfDevice();
                }
                catch (Exception exception)
                {
                    Serilog.Log.Logger.Warning(exception, "A WebView's frames did not go cleanly with the lost device");
                }
            }

            if (device == null)
            {
                return;
            }

            try
            {
                device.Dispose();
            }
            catch (Exception exception)
            {
                Serilog.Log.Logger.Warning(exception, "The WebView's device did not go cleanly with the lost main device");
            }

            device = null;
        });
    }

    // Runs work on CEF's thread and waits for it - at once on that thread itself, after what was written for it before:
    // for what has to be done before the loop goes on. CEF's thread may be waiting for the loop's answer to one of its
    // questions meanwhile: those give up in less time than this waits.
    private void RunOnCefNow(Action work)
    {
        if (cef.IsCurrent)
        {
            cef.RunWritten();
            work();
            return;
        }

        var done = AskCef(() =>
        {
            work();
            return true;
        });
        try
        {
            if (!done.Wait(TimeSpan.FromSeconds(15)))
            {
                Serilog.Log.Logger.Warning("CEF's thread did not get to work the loop waited for");
            }
        }
        catch (AggregateException failed) when (failed.InnerExceptions.Count == 1)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed.InnerException).Throw();
        }
    }

    // A device on the new main device, the pages' frames written on it from now on, each page asked for a whole one; the
    // new device may take Chromium's textures where the old refused them. Nothing thrown here may stop the rest of the
    // application making itself again: a device not made now is made by the next browser.
    private void OnDeviceChanged(object sender, EventArgs e)
    {
        changingDevice = false;
        sharedTextureRefused = false;
        if (!shutDown && Browsers().Length > 0)
        {
            OnCef(() => EnsureDevice());
        }
    }

    // The engine's device on the main one, made when there is none and the main device can make one - not while it is
    // being made again; the pages left without a device take it then. Null while none can be made.
    private IGraphicsDevice EnsureDevice()
    {
        if (device != null)
        {
            return device;
        }

        if (changingDevice || devices.MainGraphicsDevice is not { IsLost: false } main)
        {
            return null;
        }

        try
        {
            device = main.CreateRenderDevice();
        }
        catch (Exception exception)
        {
            Serilog.Log.Logger.Warning(exception, "The WebView's device could not be made on the main device");
            device = null;
            return null;
        }

        foreach (var browser in Browsers())
        {
            if (!browser.IsDeviceLost)
            {
                continue;
            }

            try
            {
                browser.TakeDevice(device);
            }
            catch (Exception exception)
            {
                Serilog.Log.Logger.Warning(exception, "A WebView did not take the new device");
            }
        }

        return device;
    }

    /// <summary>Whether CEF is beside the application, where native/fetch-cef stages it, and has not refused to start.
    /// </summary>
    public bool IsAvailable => !failed && !shutDown && File.Exists(CefLibrary.LibraryFile(CefLibrary.ApplicationFolder));

    /// <summary>The helper CEF starts its processes on, beside CEF.</summary>
    public static string HelperFile => Path.Combine(CefLibrary.ApplicationFolder,
        OperatingSystem.IsWindows() ? "Adamantium.UI.WebView.Helper.exe" : "Adamantium.UI.WebView.Helper");

    /// <summary>Whether CEF is initialized, or can be now: on Windows and Linux it is started on the main graphics device's
    /// adapter, which its textures are then of, so not before that device is made - asked before, it is not tried and not
    /// given up on.</summary>
    internal bool CanInitialize => initialized || OperatingSystem.IsMacOS() || devices.MainGraphicsDevice != null;

    /// <summary>Initializes CEF on the UI loop, once; throws when CEF or its helper is missing or refuses, and CEF is not
    /// tried again - it allows one initialization a process. Before the main graphics device it throws and may be tried
    /// again (<see cref="CanInitialize"/>).</summary>
    internal void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }

        if (failed || shutDown)
        {
            throw new InvalidOperationException("CEF is shut down or refused to start.");
        }

        if (!CanInitialize)
        {
            throw new InvalidOperationException("CEF waits for the main graphics device, whose adapter it is started on.");
        }

        try
        {
            // Read here, where the theme lives; CEF's thread takes it with Initialize.
            schemeAsked = PagesColorScheme;
            // On CEF's thread, which it lives on from then on.
            RunOnCefNow(Initialize);
        }
        catch
        {
            failed = true;
            throw;
        }
    }

    /// <summary>Initializes CEF for a call of the profile's - its cookies, its components: false, logged, with no CEF
    /// beside the application, before the main graphics device on Windows and Linux, or where CEF refuses.</summary>
    private bool TryInitializeFor(string purpose)
    {
        if (!IsAvailable || !CanInitialize)
        {
            return false;
        }

        try
        {
            EnsureInitialized();
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or FileNotFoundException)
        {
            Serilog.Log.Logger.Warning(exception, "CEF could not be started for {Purpose}", purpose);
            return false;
        }
    }

    /// <summary>A browser for one WebView, its frames written on the engine's device on the UI's main device: copied
    /// from Chromium's textures when <paramref name="allowSharedTexture"/> and the device takes them, else written from
    /// pixels in memory.</summary>
    internal WebViewBrowser CreateBrowser(bool allowSharedTexture, IWebViewBrowserView view)
    {
        EnsureInitialized();
        var browser = new WebViewBrowser(this, null, WebViewFramePath.PixelBuffer, view);
        AddBrowser(browser);
        OnCef(() =>
        {
            // None while the main device is made again: the page starts without one, and takes the next with the rest.
            var made = EnsureDevice();
            browser.UseDevice(made, made != null && allowSharedTexture && SharesTextures()
                ? WebViewFramePath.SharedTexture
                : WebViewFramePath.PixelBuffer);
        });
        ArmPumpTimer(MaxPumpDelayMs);
        warmUp?.Dispose();
        warmUp = null;
        return browser;
    }

    // Added on the thread it is made on: listed for whatever comes after.
    private void AddBrowser(WebViewBrowser browser)
    {
        lock (browsersLock)
        {
            browsers = [.. browsers, browser];
        }
    }

    // The browsers now, read on any thread: an array never changed, so a browser closed meanwhile is gone from the next.
    private WebViewBrowser[] Browsers() => Volatile.Read(ref browsers);

    /// <summary>Starts Chromium ahead of the first page: CEF, and its processes - the GPU's, the network's, a page's -
    /// alive on a blank page shown nowhere until the first browser is made. That page then shows without waiting for
    /// them; until it does, they hold their memory - the blank page draws nothing and takes no device. On the UI loop;
    /// nothing while a browser is open, before the main graphics device is made, or with no CEF beside the application.
    /// </summary>
    public void StartAhead()
    {
        if (!IsAvailable || !CanInitialize || warmUp != null || BrowserCount > 0)
        {
            return;
        }

        try
        {
            EnsureInitialized();
            var blank = new WebViewBrowser(this, null, WebViewFramePath.PixelBuffer, new WebViewUnseenView());
            warmUp = blank;
            AddBrowser(blank);
            ArmPumpTimer(MaxPumpDelayMs);
            warmUp.SetHidden(true);
            warmUp.Create(WebViewBrowser.Blank, 1, 1, 1f, IntPtr.Zero);
        }
        catch (Exception exception)
        {
            Serilog.Log.Logger.Warning(exception, "Chromium could not be started ahead of the first page");
            warmUp?.Dispose();
            warmUp = null;
        }
    }

    /// <summary>Whether the blank page of <see cref="StartAhead"/> keeps Chromium up: made by CEF, no browser made since.
    /// </summary>
    internal bool IsStartedAhead => warmUp is { IsMade: true };

    /// <summary>The browsers made and not closed yet - the blank page of <see cref="StartAhead"/> among them.</summary>
    internal int BrowserCount => Browsers().Length;

    /// <summary>A browser for a page another one opens, its frames coming as its opener's do: CEF makes it, from the
    /// opener's request. None while the device is lost and not made anew.</summary>
    internal WebViewBrowser CreatePopupBrowser(WebViewFramePath path, IWebViewBrowserView view)
    {
        if (device == null)
        {
            return null;
        }

        var browser = new WebViewBrowser(this, device, path, view);
        AddBrowser(browser);
        return browser;
    }

    /// <summary>A browser of <see cref="CreateBrowser"/> closed by CEF, or never made by it.</summary>
    internal void BrowserClosed(WebViewBrowser browser)
    {
        lock (browsersLock)
        {
            var at = Array.IndexOf(browsers, browser);
            if (at >= 0)
            {
                browsers = [.. browsers.AsSpan(0, at), .. browsers.AsSpan(at + 1)];
            }
        }
    }

    /// <summary>Where the browsers' accessibility is read off the UI loop; started when a page first tells of it.</summary>
    internal WebViewAccessibilityReading AccessibilityReading => accessibilityReading ??= new WebViewAccessibilityReading();

    /// <summary>A texture of Chromium's the device did not take: browsers made from now on get pixels in memory.</summary>
    internal void SharedTextureRefused() => sharedTextureRefused = true;

    // An IOSurface is read by any card of a Mac; the others' textures, by the card Chromium was given alone.
    private bool SharesTextures() =>
        !sharedTextureRefused && (adapterNamed || OperatingSystem.IsMacOS()) && SharedSurface.CanCopyFrom(device,
            OperatingSystem.IsWindows() ? SharedHandleType.D3D11Texture
            : OperatingSystem.IsMacOS() ? SharedHandleType.IOSurface
            : SharedHandleType.DmaBuf,
            SurfaceFormat.B8G8R8A8.UNorm);

    /// <summary>Closes the browsers and CEF, running CEF's work until they have gone; on the UI loop, which CEF was
    /// started on.</summary>
    public void Dispose()
    {
        if (shutDown)
        {
            return;
        }

        shutDown = true;
        warmUp = null;
        devices.DeviceChangeBegin -= OnDeviceChanging;
        devices.DeviceChangeEnd -= OnDeviceChanged;
        if (application != null)
        {
            application.UIThreadExiting -= OnUIThreadExiting;
        }

        StopFollowingApplicationTheme();
        if (initialized)
        {
            // Saved as they are now: closing, Chromium cancels what comes in, which the next run lists as interrupted.
            downloadHistory.Save(downloads);
            // Downloads end with the application: a page held for them closes too - after its closing, which goes to
            // CEF's thread first.
            foreach (var browser in Browsers())
            {
                browser.Dispose();
            }

            // What Chromium gave the downloads goes while it is there to take it back.
            foreach (var download in downloadsById.Values)
            {
                download.LetGo();
            }

            RunOnCefNow(ShutDownCef);
        }

        downloadHistory.Dispose();
        pumpTimer.Dispose();
        cef.Complete();
        ReleaseHandlers();
    }

    // On CEF's thread, the thread CEF was started on: the browsers closed, CEF's work run until they have gone, then CEF
    // shut down and the frames' device let go.
    private void ShutDownCef()
    {
        foreach (var browser in Browsers())
        {
            browser.CloseHeld();
        }

        for (var turn = 0; turn < CloseTurns && Browsers().Length > 0; turn++)
        {
            foreach (var browser in Browsers())
            {
                browser.CloseIfOwed();
            }

            CefInterop.CefDoMessageLoopWork();
            Thread.Sleep(CloseTurnMs);
        }

        // Chromium's values still being read are let go of while it is there.
        accessibilityReading?.Dispose();
        CefInterop.CefShutdown();
        foreach (var browser in Browsers())
        {
            browser.Abandon();
        }

        lock (browsersLock)
        {
            browsers = [];
        }

        if (device != null)
        {
            device.AddToDeferDisposeQueue(device);
            device = null;
        }
    }

    private void Initialize()
    {
        if (!File.Exists(HelperFile))
        {
            throw new FileNotFoundException($"The WebView helper is not at {HelperFile}.", HelperFile);
        }

        CefLibrary.Load(CefLibrary.ApplicationFolder);
        browserProcess = new WebViewBrowserProcessHandler(SchedulePumpWork);
        app = new WebViewApp(browserProcess, Switches());
        mainArguments = new CefMainArguments(Environment.GetCommandLineArgs());

        var settings = new CefSettings
        {
            size = (ulong)sizeof(CefSettings),
            no_sandbox = 1,
            external_message_pump = 1,
            windowless_rendering_enabled = 1,
            log_severity = CefLogSeverity.Warning,
        };
        var profile = ProfileFolder;
        CefStrings.Set(&settings.browser_subprocess_path, HelperFile);
        if (OperatingSystem.IsMacOS())
        {
            // No app bundle round it: the framework, its resources and locales are where the application put them.
            var framework = Path.Combine(CefLibrary.ApplicationFolder, "Chromium Embedded Framework.framework");
            CefStrings.Set(&settings.framework_dir_path, framework);
            CefStrings.Set(&settings.main_bundle_path, CefLibrary.ApplicationFolder);
            CefStrings.Set(&settings.resources_dir_path, Path.Combine(framework, "Resources"));
            CefStrings.Set(&settings.locales_dir_path, Path.Combine(framework, "Resources"));
        }
        else
        {
            CefStrings.Set(&settings.resources_dir_path, CefLibrary.ApplicationFolder);
            CefStrings.Set(&settings.locales_dir_path, Path.Combine(CefLibrary.ApplicationFolder, "locales"));
        }
        CefStrings.Set(&settings.root_cache_path, profile);
        CefStrings.Set(&settings.cache_path, profile);
        CefStrings.Set(&settings.locale, options.Locale);
        CefStrings.Set(&settings.log_file, Path.Combine(profile, "cef.log"));
        try
        {
            if (CefInterop.CefInitialize(mainArguments.Pointer, &settings, app.Shared, null) == 0)
            {
                throw new InvalidOperationException($"CEF refused to initialize (exit code {CefInterop.CefGetExitCode()}).");
            }
        }
        catch
        {
            ReleaseHandlers();
            throw;
        }
        finally
        {
            CefStrings.Clear(&settings.browser_subprocess_path);
            CefStrings.Clear(&settings.framework_dir_path);
            CefStrings.Clear(&settings.main_bundle_path);
            CefStrings.Clear(&settings.resources_dir_path);
            CefStrings.Clear(&settings.locales_dir_path);
            CefStrings.Clear(&settings.root_cache_path);
            CefStrings.Clear(&settings.cache_path);
            CefStrings.Clear(&settings.locale);
            CefStrings.Clear(&settings.log_file);
        }

        siteFactory = new WebSiteSchemeHandlerFactory(Site);
        var scheme = new CefStringUtf16();
        try
        {
            CefStrings.Set(&scheme, WebViewSchemes.App);
            CefInterop.CefRegisterSchemeHandlerFactory(&scheme, null, siteFactory.Shared);
        }
        finally
        {
            CefStrings.Clear(&scheme);
        }

        initialized = true;
        // Always: Chromium keeps the proxy in the profile, and an earlier run's would otherwise outlive it.
        ApplyProxy();
        ApplyChromeColorScheme(schemeAsked);
    }

    private List<KeyValuePair<string, string>> Switches()
    {
        var switches = new List<KeyValuePair<string, string>>();
        var adapter = devices.MainGraphicsDevice?.GraphicsAdapter;
        adapterNamed = false;
        if (OperatingSystem.IsWindows() && adapter?.Luid is { } luid)
        {
            switches.Add(new("use-adapter-luid", $"{(int)(luid >> 32)},{(uint)luid}"));
            adapterNamed = true;
        }
        else if (OperatingSystem.IsLinux() && adapter?.RenderNode is { } renderNode)
        {
            switches.Add(new("render-node-override", renderNode));
            adapterNamed = true;
        }

        // Chromium forks its processes on Linux from a zygote it starts first, without exec - and the helper is a .NET
        // process, whose runtime does not live through a fork. Each process is exec'd instead, as with no sandbox
        // Chromium allows.
        if (OperatingSystem.IsLinux())
        {
            switches.Add(new("no-zygote", null));
            if (OzonePlatformFor(Environment.GetEnvironmentVariable("DISPLAY"),
                    Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) is { } platform)
            {
                switches.Add(new("ozone-platform", platform));
            }

            switches.Add(new(WebViewApp.DisableFeaturesSwitch, "WaylandFractionalScaleV1"));
        }

        // Minutes after its start Chromium measures, for Google's statistics, whether the process is signed as its bundle
        // is - and CHECKs that the bundle has an Info.plist to compare with: an application run by the dotnet host has
        // none, and the process was brought down three minutes in. Nothing of it is for us.
        if (OperatingSystem.IsMacOS())
        {
            switches.Add(new(WebViewApp.DisableFeaturesSwitch, "GatherProcessRequirementMetrics"));
        }

        // A site or a proxy asking to sign in is asked of the view: Chrome's own prompt is a window of its own, which a
        // page drawn off screen has none to hang on - it brings the process down.
        switches.Add(new("disable-chrome-login-prompt", null));

        // An http address goes where it says, as in other embedded web views: Chrome's upgrade to https gives the attempt
        // three seconds and then falls back to http - and a sign-in asked of the attempt waits for the user longer than
        // that, so the user's answer went to a request already given up and the page loaded on without it.
        switches.Add(new(WebViewApp.DisableFeaturesSwitch, "HttpsUpgrades"));

        if (ProprietaryCodecs.IsInstalled(CefLibrary.ApplicationFolder))
        {
            switches.Add(new(WebViewApp.EnableFeaturesSwitch, ProprietaryCodecs.Feature));
        }

        // Chromium fetches from Google only the components the application lets it - with none, nothing.
        switches.Add(new(CefComponents.AllowedSwitch, CefComponents.Allowed(options.Components)));

        // Chromium holds its lowest tasks - writing a component's download to disk among them - until its start is over,
        // which a page that loaded tells it: with none, after three minutes. This ends the wait without a page in five
        // seconds.
        switches.Add(new(WebViewApp.EnableFeaturesSwitch, "ImprovedStartupBestEffortDelay"));

        // Runs nobody watches - tests, automation - keep the key cookies are encrypted with in the profile: the system's
        // store (the macOS Keychain, the Secret Service on Linux) would ask the user for a password over everything.
        if (Environment.GetEnvironmentVariable(ApplicationData.SecretsInFolderVariable) == "1")
        {
            if (OperatingSystem.IsMacOS())
            {
                switches.Add(new("use-mock-keychain", null));
            }
            else if (OperatingSystem.IsLinux())
            {
                switches.Add(new("password-store", "basic"));
            }
        }

        return switches;
    }

    /// <summary>The platform Chromium starts on Linux, drawing off screen: none named - X11, as before - while there is an
    /// X server; else the Wayland compositor, else none at all. With no X server Chromium's X11 does not start, nor CEF
    /// with it (measured 24.11: "Missing X server", exit 1, under a Wayland-only Mutter); with no display at all a site
    /// asking where the user is is not asked (measured).</summary>
    internal static string OzonePlatformFor(string display, string waylandDisplay) =>
        !string.IsNullOrEmpty(display) ? null
        : !string.IsNullOrEmpty(waylandDisplay) ? "wayland"
        : "headless";

    private void ReleaseHandlers()
    {
        app?.Release();
        app = null;
        siteFactory?.Release();
        siteFactory = null;
        browserProcess?.Release();
        browserProcess = null;
        mainArguments?.Dispose();
        mainArguments = null;
    }

    private void OnUIThreadExiting(object sender, EventArgs e) => Dispose();

    private void SchedulePumpWork(long delayMs)
    {
        if (shutDown)
        {
            return;
        }

        if (delayMs <= 0)
        {
            PostPumpWork();
            return;
        }

        ArmPumpTimer(Math.Min(delayMs, MaxPumpDelayMs));
    }

    private void ArmPumpTimer(long delayMs)
    {
        Volatile.Write(ref timerArmed, 1);
        try
        {
            pumpTimer.Change(delayMs, Timeout.Infinite);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void PostPumpWork()
    {
        if (Interlocked.Exchange(ref pumpPosted, 1) == 0)
        {
            cef.Work.TryWrite(DoPumpWork);
        }
    }

    private void DoPumpWork()
    {
        Volatile.Write(ref pumpPosted, 0);
        if (!initialized || shutDown)
        {
            return;
        }

        CefInterop.CefDoMessageLoopWork();
        var now = Environment.TickCount64;
        foreach (var browser in Browsers())
        {
            browser.RepaintIfOwed();
            browser.MeasureFrameRate(now);
            browser.FollowSecurity(now);
        }

        if (Volatile.Read(ref timerArmed) == 0)
        {
            ArmPumpTimer(MaxPumpDelayMs);
        }
    }

    /// <summary>Work for CEF, run on its thread in the order written; none once the engine is disposed.</summary>
    internal void OnCef(Action work) => cef.Work.TryWrite(work);

    /// <summary>Work for CEF done at once on its thread - an answer to Chromium, given while it is there - else written
    /// for it as <see cref="OnCef"/>.</summary>
    internal void DoOnCef(Action work)
    {
        if (cef.IsCurrent)
        {
            work();
            return;
        }

        OnCef(work);
    }

    /// <summary>A question for CEF, answered on its thread; the task faults with what it threw, or as disposed when no
    /// thread takes it any more.</summary>
    internal Task<T> AskCef<T>(Func<T> question)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var written = cef.Work.TryWrite(() =>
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
        if (!written)
        {
            answer.TrySetException(new ObjectDisposedException(nameof(WebViewEngine)));
        }

        return answer.Task;
    }

    private void OnPumpTimer()
    {
        Volatile.Write(ref timerArmed, 0);
        PostPumpWork();
    }

    private static string DefaultProfileFolder() => Path.Combine(ApplicationData.Folder, "WebView");
}
