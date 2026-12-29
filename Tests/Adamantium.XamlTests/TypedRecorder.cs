using System;
using System.Collections.Generic;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.UI.Platforms.IOS;

namespace Adamantium.XamlTests;

/// <summary>Writes down what would go to the field with the keyboard.</summary>
internal sealed class TypedRecorder : IIOSText
{
    public List<string> Typed { get; } = [];

    public string Text => string.Empty;

    public NSRange SelectedRange => NSRange.None;

    public NSRange MarkedRange => NSRange.None;

    public IntPtr Delegate { get; set; }

    public string Part(NSRange range) => string.Empty;

    public void Select(NSRange range) => Typed.Add("select");

    public void Insert(string text) => Typed.Add(text);

    public void Replace(NSRange range, string text) => Typed.Add("replace");

    public void Erase() => Typed.Add("erase");

    public void Compose(string text, NSRange selected) => Typed.Add("compose");

    public void Commit() => Typed.Add("commit");

    public CGRect FindPlace(NSRange range) => default;
}
