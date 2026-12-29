using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>A text as UIKit reads it, puts its caret and types into it (UITextInput). Main thread.</summary>
internal interface IIOSText
{
    string Text { get; }

    NSRange SelectedRange { get; }

    /// <summary>What is composed; none while nothing is.</summary>
    NSRange MarkedRange { get; }

    /// <summary>Whom UIKit wants told of changes it did not make; null for no one.</summary>
    IntPtr Delegate { get; set; }

    string Part(NSRange range);

    void Select(NSRange range);

    void Insert(string text);

    void Replace(NSRange range, string text);

    void Erase();

    void Compose(string text, NSRange selected);

    void Commit();

    /// <summary>Where <paramref name="range"/> is on the window's view: the caret, of an empty one.</summary>
    CGRect FindPlace(NSRange range);
}
