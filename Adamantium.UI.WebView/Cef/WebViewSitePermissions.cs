using System.Text.Json;

namespace Adamantium.UI.WebView.Cef;

/// <summary>
/// The answers sites were given, one per site and permission, held in the profile's folder so they outlive the run - as
/// a browser keeps them. Chromium keeps answers of its own, but tells nobody which; these are the ones the application
/// lists and lets the user take back. Written on the UI loop, read on CEF's thread too.
/// </summary>
internal sealed class WebViewSitePermissions
{
    private const string FileName = "site-permissions.json";

    private readonly string file;
    private readonly object keeping = new();
    // Replaced whole under the lock, never changed: read without it.
    private WebSitePermission[] answers = [];

    public WebViewSitePermissions(string profileFolder)
    {
        file = profileFolder == null ? null : Path.Combine(profileFolder, FileName);
        Load();
    }

    /// <summary>The answers, site by site.</summary>
    public IReadOnlyList<WebSitePermission> All => Volatile.Read(ref answers);

    /// <summary>What <paramref name="site"/> was answered for all of <paramref name="permissions"/>: true when each was
    /// allowed, false when any was blocked, null when one was never answered.</summary>
    public bool? Answer(string site, WebPermission permissions)
    {
        var allAllowed = true;
        foreach (var permission in Each(permissions))
        {
            var saved = Find(site, permission);
            if (saved == null)
            {
                allAllowed = false;
                continue;
            }

            if (!saved.IsAllowed)
            {
                return false;
            }
        }

        return allAllowed ? true : null;
    }

    /// <summary>Keeps <paramref name="allowed"/> for each of <paramref name="permissions"/> of <paramref name="site"/>.
    /// </summary>
    public void Keep(string site, WebPermission permissions, bool allowed)
    {
        // What the screen shows is asked every time, as browsers ask it: saved, a site would take it unasked.
        var lasting = Each(permissions & ~WebPermission.ScreenCapture).ToList();
        lock (keeping)
        {
            List<WebSitePermission> changed = [.. answers.Where(answer => answer.Site != site || !lasting.Contains(answer.Permission))];
            changed.AddRange(lasting.Select(permission => new WebSitePermission(site, permission, allowed)));
            changed.Sort((a, b) => string.CompareOrdinal(a.Site, b.Site) is var bySite and not 0
                ? bySite
                : a.Permission.CompareTo(b.Permission));
            Volatile.Write(ref answers, [.. changed]);
            Save();
        }
    }

    /// <summary>Takes back the answer for <paramref name="permission"/> of <paramref name="site"/>: asked again next time.
    /// </summary>
    public bool Forget(string site, WebPermission permission)
    {
        lock (keeping)
        {
            if (Array.FindIndex(answers, answer => answer.Site == site && answer.Permission == permission) < 0)
            {
                return false;
            }

            Volatile.Write(ref answers, [.. answers.Where(answer => answer.Site != site || answer.Permission != permission)]);
            Save();
            return true;
        }
    }

    /// <summary>The single permissions in <paramref name="permissions"/>.</summary>
    public static IEnumerable<WebPermission> Each(WebPermission permissions)
    {
        foreach (var permission in Enum.GetValues<WebPermission>())
        {
            if (permission != WebPermission.None && permissions.HasFlag(permission))
            {
                yield return permission;
            }
        }
    }

    private WebSitePermission Find(string site, WebPermission permission) =>
        Array.Find(Volatile.Read(ref answers), answer => answer.Site == site && answer.Permission == permission);

    private void Load()
    {
        if (file == null || !File.Exists(file))
        {
            return;
        }

        try
        {
            var saved = JsonSerializer.Deserialize<List<WebViewSavedPermission>>(File.ReadAllText(file));
            List<WebSitePermission> loaded = [];
            foreach (var answer in saved ?? [])
            {
                // The screen is never remembered: asked every time, whatever a file says.
                if (!string.IsNullOrEmpty(answer.Site) && Each(answer.Permission).Count() == 1 &&
                    answer.Permission != WebPermission.ScreenCapture)
                {
                    loaded.Add(new WebSitePermission(answer.Site, answer.Permission, answer.Allowed));
                }
            }

            answers = [.. loaded];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Serilog.Log.Logger.Warning(exception, "The sites' permissions could not be read from {File}", file);
        }
    }

    private void Save()
    {
        if (file == null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var saved = answers.Select(answer => new WebViewSavedPermission(answer.Site, answer.Permission, answer.IsAllowed))
                .ToList();
            // Whole or not at all: a file cut off midway would lose every answer.
            var writing = file + ".new";
            File.WriteAllText(writing, JsonSerializer.Serialize(saved));
            File.Move(writing, file, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.Logger.Warning(exception, "The sites' permissions could not be written to {File}", file);
        }
    }
}
