namespace Adamantium.UI.Core;

/// <summary>What a platform implements to answer <see cref="FileDialog"/>.</summary>
public interface IFileDialogPlatform
{
    /// <summary>Shows the platform's save dialog, modal to the window the user pressed from, and ends with the chosen
    /// path, or null when the user canceled. The application may have access to that file alone, not to its folder, and
    /// an empty file may be there already, in place of the one the user chose to replace.</summary>
    Task<string> SaveAsync(SaveFileRequest request);

    /// <summary>The same for opening: the path of an EXISTING file, or null when the user canceled.</summary>
    Task<string> OpenAsync(OpenFileRequest request);

    /// <summary>The same, letting several files be chosen at once: their paths, none when the user canceled. A platform
    /// that does not say otherwise asks for one.</summary>
    async Task<IReadOnlyList<string>> OpenManyAsync(OpenFileRequest request) =>
        await OpenAsync(request) is { } path ? [path] : [];

    /// <summary>The same for choosing a folder: the path of an EXISTING folder, or null when the user canceled.</summary>
    Task<string> OpenFolderAsync(OpenFolderRequest request);
}
