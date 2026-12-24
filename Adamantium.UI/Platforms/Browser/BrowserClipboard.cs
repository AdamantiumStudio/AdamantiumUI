using System.Runtime.Versioning;
using System.Threading.Tasks;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The clipboard of a page: read at once within a press of the paste keys, and asked of the browser at any other
/// time.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserClipboard : IClipboard
{
    private IDataPackage _own;
    private string _ownText;

    public string GetText() => BrowserPage.GetClipboardText();

    public Task<string> GetTextAsync() =>
        BrowserPage.IsPasteTold() ? Task.FromResult(GetText()) : BrowserPage.ReadClipboardAsync();

    /// <summary>Always: the page is not told, and pasting asks.</summary>
    public bool HasText() => true;

    public void SetText(string text)
    {
        _own = null;
        BrowserPage.SetClipboard(text, string.Empty);
    }

    public void SetData(IDataPackage package)
    {
        var text = package?.Get(DataFormats.Text) as string;
        var html = package?.Get(DataFormats.Html) as string;
        if (text == null && html == null)
        {
            return;
        }

        _own = package;
        _ownText = text ?? string.Empty;
        BrowserPage.SetClipboard(_ownText, html ?? string.Empty);
    }

    public bool Contains(string format) => format switch
    {
        DataFormats.Text => HasText(),
        DataFormats.Html => BrowserPage.GetClipboardHtml().Length > 0,
        _ => FindOwn()?.Contains(format) == true
    };

    public object GetData(string format) => format switch
    {
        DataFormats.Text => GetText(),
        DataFormats.Html => BrowserPage.GetClipboardHtml() is { Length: > 0 } html ? html : null,
        _ => FindOwn()?.Get(format)
    };

    private IDataPackage FindOwn() =>
        // A page's clipboard takes text and HTML alone: other formats stay here while the text beside them is there still.
        _own != null && GetText() == _ownText ? _own : null;
}
