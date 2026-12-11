using System.Threading.Tasks;
using Adamantium.UI.Core;

namespace Adamantium.UITests;

/// <summary>A platform's file dialog of an application's own that knows one file at a time: it says nothing of several.
/// </summary>
internal sealed class OneFileDialog(string chosen) : IFileDialogPlatform
{
    public Task<string> SaveAsync(SaveFileRequest request) => Task.FromResult(chosen);

    public Task<string> OpenAsync(OpenFileRequest request) => Task.FromResult(chosen);

    public Task<string> OpenFolderAsync(OpenFolderRequest request) => Task.FromResult(chosen);
}
