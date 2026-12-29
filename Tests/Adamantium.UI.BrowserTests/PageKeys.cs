namespace Adamantium.UI.BrowserTests;

/// <summary>The keys held along with another, by the browser's own numbers.</summary>
[Flags]
internal enum PageKeys
{
    None = 0,
    Alt = 1,
    Control = 2,
    Command = 4,
    Shift = 8
}
