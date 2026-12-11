using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.UI.Core;

namespace Adamantium.UI.WebView.Tests;

/// <summary>A platform's file dialog a test answers for: the file it was made with, and what it was offered.</summary>
internal sealed class ChoosingFileDialog : IFileDialogPlatform
{
    private readonly string chosen;

    public ChoosingFileDialog(string chosen)
    {
        this.chosen = chosen;
    }

    /// <summary>The kinds of file the last request offered.</summary>
    public IReadOnlyList<FileType> Offered { get; private set; }

    public Task<string> SaveAsync(SaveFileRequest request)
    {
        Offered = request.FileTypes;
        return Task.FromResult(chosen);
    }

    public Task<string> OpenAsync(OpenFileRequest request)
    {
        Offered = request.FileTypes;
        return Task.FromResult(chosen);
    }

    public Task<string> OpenFolderAsync(OpenFolderRequest request) => Task.FromResult(chosen);
}
