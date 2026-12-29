using System;
using System.IO;
using System.Reflection;

namespace Adamantium.UI;

/// <summary>Where the application keeps what it remembers between runs: window places, layouts, settings.</summary>
public static class ApplicationData
{
    /// <summary>The environment variable that moves <see cref="Folder"/> elsewhere for one run - a test gives each run a
    /// fresh folder, so nothing one run leaves behind reaches the next.</summary>
    public const string FolderVariable = "ADAMANTIUM_APP_DATA";

    /// <summary>The environment variable that, set to 1, keeps the keys the application encrypts what it remembers with
    /// in its own folder instead of the system's store (the macOS Keychain, the Secret Service on Linux), which asks the
    /// user for a password over everything: for tests and automated runs nobody watches.</summary>
    public const string SecretsInFolderVariable = "ADAMANTIUM_SECRETS_IN_FOLDER";

    /// <summary>The runtime configuration's property (<c>configProperties</c> of the application's runtimeconfig.json)
    /// naming an installed application: <see cref="Folder"/> takes this name, not the program's - one program runs many
    /// games - and the logs go there too, as the application's own folder is signed or read-only.</summary>
    public const string InstalledNameProperty = "Adamantium.InstalledApplicationName";

    /// <summary>The name the installed application goes by (<see cref="InstalledNameProperty"/>); null for one run from
    /// where it was built.</summary>
    public static string InstalledName { get; } =
        AppContext.GetData(InstalledNameProperty) as string is { Length: > 0 } name ? name : null;

    /// <summary>The user's local application data, in a folder named after the application, unless
    /// <see cref="FolderVariable"/> names another.</summary>
    public static string Folder { get; } = Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder
        ? folder
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            InstalledName ?? Assembly.GetEntryAssembly()?.GetName().Name ?? "Adamantium");
}
