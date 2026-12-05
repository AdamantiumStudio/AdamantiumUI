namespace Adamantium.UI.WebView.Tests;

/// <summary>A page shown in a test: the path its frames came by, how many came, whether the view refused them, and the
/// pixel read from the last, as BGRA.</summary>
public readonly record struct ShownPage(WebViewFramePath Path, int Frames, bool Refused, byte[] Pixel);
