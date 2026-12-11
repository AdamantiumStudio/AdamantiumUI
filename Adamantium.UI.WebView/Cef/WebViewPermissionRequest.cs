using Adamantium.UI.Core;
using Adamantium.UI.WebView.Cef.Interop;

namespace Adamantium.UI.WebView.Cef;

/// <summary>
/// A site asking to use something - the camera and the microphone through Chromium's media request, the rest through
/// its permission prompt: Chromium's callback held until the answer, once, from whichever thread answers first; CEF hears
/// it on its own thread. An answer the user gives is kept for the site (<see cref="Decide"/>); the browser's own - a page
/// gone, a request refused unasked - is not (<see cref="Answer"/>).
/// </summary>
internal sealed unsafe class WebViewPermissionRequest
{
    private readonly Action<WebViewPermissionRequest, bool> decided;
    private readonly Action<WebViewPermissionRequest> refusedUnasked;
    private readonly Action<Action> onCef;
    private readonly uint mediaAsked;
    private nint media;
    private nint prompt;

    public WebViewPermissionRequest(string site, WebPermission permissions, CefMediaAccessCallback* media, uint mediaAsked,
        Action<WebViewPermissionRequest, bool> decided, Action<Action> onCef)
    {
        Site = site;
        Permissions = permissions;
        this.mediaAsked = mediaAsked;
        this.decided = decided;
        this.onCef = onCef;
        CefRefCounting.AddRefCef(media);
        this.media = (nint)media;
    }

    public WebViewPermissionRequest(string site, WebPermission permissions, ulong promptId,
        CefPermissionPromptCallback* prompt, Action<WebViewPermissionRequest, bool> decided,
        Action<WebViewPermissionRequest> refusedUnasked, Action<Action> onCef)
    {
        Site = site;
        Permissions = permissions;
        PromptId = promptId;
        this.decided = decided;
        this.refusedUnasked = refusedUnasked;
        this.onCef = onCef;
        CefRefCounting.AddRefCef(prompt);
        this.prompt = (nint)prompt;
    }

    /// <summary>The site asking, as its origin.</summary>
    public string Site { get; }

    /// <summary>What it asks to use.</summary>
    public WebPermission Permissions { get; }

    /// <summary>Which of Chromium's prompts it is; 0 for a media request.</summary>
    public ulong PromptId { get; }

    /// <summary>Whether it is answered or gone.</summary>
    public bool IsAnswered => Volatile.Read(ref media) == 0 && Volatile.Read(ref prompt) == 0;

    /// <summary>Answered or gone: whoever shows it puts it away. Told on the UI loop.</summary>
    public event EventHandler Closed;

    /// <summary>The user's answer: kept for the site, and given to the page.</summary>
    public void Decide(bool allowed)
    {
        if (IsAnswered)
        {
            return;
        }

        // Answered first: what is kept reaches Chromium's own settings, which would settle the request itself.
        Reply(allowed, blocked: !allowed);
        decided?.Invoke(this, allowed);
    }

    /// <summary>Gives the page <paramref name="allowed"/>, kept for nobody: a refusal is put away, as a prompt the user
    /// let go - Chromium's "block", which it keeps for the site, is the user's alone.</summary>
    public void Answer(bool allowed) => Reply(allowed, blocked: false);

    private void Reply(bool allowed, bool blocked)
    {
        if ((CefMediaAccessCallback*)Interlocked.Exchange(ref media, 0) is var heldMedia && heldMedia != null)
        {
            var asked = mediaAsked;
            onCef(() =>
            {
                if (allowed)
                {
                    heldMedia->cont(heldMedia, asked);
                }
                else
                {
                    heldMedia->cancel(heldMedia);
                }

                CefRefCounting.ReleaseCef(heldMedia);
            });
        }
        else if ((CefPermissionPromptCallback*)Interlocked.Exchange(ref prompt, 0) is var heldPrompt && heldPrompt != null)
        {
            onCef(() =>
            {
                heldPrompt->cont(heldPrompt, allowed ? CefPermissionRequestResult.Accept
                    : blocked ? CefPermissionRequestResult.Deny
                    : CefPermissionRequestResult.Ignore);
                CefRefCounting.ReleaseCef(heldPrompt);
                // Chromium counts prompts let go unanswered and blocks the site for days after a few: one the user
                // never saw is not counted against it.
                if (!allowed && !blocked)
                {
                    refusedUnasked?.Invoke(this);
                }
            });
        }
        else
        {
            return;
        }

        TellClosed();
    }

    /// <summary>The page went on: Chromium put its prompt away itself, nothing to answer; a media request is refused,
    /// kept for nobody.</summary>
    public void Withdraw()
    {
        if (Volatile.Read(ref media) != 0)
        {
            Answer(false);
            return;
        }

        var held = (CefPermissionPromptCallback*)Interlocked.Exchange(ref prompt, 0);
        if (held == null)
        {
            return;
        }

        onCef(() => CefRefCounting.ReleaseCef(held));
        TellClosed();
    }

    private void TellClosed()
    {
        if (ApplicationDispatcher.IsCurrent)
        {
            Closed?.Invoke(this, EventArgs.Empty);
            return;
        }

        ApplicationDispatcher.Post(() => Closed?.Invoke(this, EventArgs.Empty));
    }
}
