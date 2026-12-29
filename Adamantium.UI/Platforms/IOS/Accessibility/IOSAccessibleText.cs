using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>All the text of a field, for VoiceOver to read by letters and words and to put the caret in, where the
/// keyboard knows but of what it typed. What is typed goes the way the keyboard's goes. Main thread.</summary>
internal sealed unsafe class IOSAccessibleText(AutomationPeer field, IRootVisualComponent window, IIOSText typed)
    : IIOSText, IIOSTextHolder
{
    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumAccessibleText", "UIResponder")
        .AddText()
        .Register();

    public string Text => Find()?.Text ?? string.Empty;

    public NSRange SelectedRange => Find() is { } text ? AccessiblePeers.SelectionOf(text) : new NSRange(0, 0);

    public NSRange MarkedRange => NSRange.None;

    public IntPtr Delegate { get; set; }

    IIOSText IIOSTextHolder.Text => this;

    /// <summary>A UITextInput of the text, owned by the caller and let go of by <see cref="IOSTextMethods.Release"/>.
    /// </summary>
    public IntPtr CreateResponder()
    {
        var responder = NSObject.New(Class);
        IOSTextMethods.Attach(responder, this);
        return responder;
    }

    public string Part(NSRange range)
    {
        var text = Text;
        var start = (int)Math.Clamp(range.Location, 0, text.Length);
        return text.Substring(start, (int)Math.Clamp(range.Length, 0, text.Length - start));
    }

    public void Select(NSRange range)
    {
        if (range.IsFound && Find() is { } text)
        {
            text.Select((int)range.Location, (int)range.Length);
            text.ScrollIntoView((int)Math.Clamp(range.End, 0, text.Text.Length));
        }
    }

    public void Insert(string text)
    {
        if (field.HasKeyboardFocus)
        {
            typed.Insert(text);
        }
    }

    public void Replace(NSRange range, string text)
    {
        Select(range);
        Insert(text);
    }

    public void Erase()
    {
        if (field.HasKeyboardFocus)
        {
            typed.Erase();
        }
    }

    public void Compose(string text, NSRange selected)
    {
        if (field.HasKeyboardFocus)
        {
            typed.Compose(text, selected);
        }
    }

    public void Commit()
    {
        if (field.HasKeyboardFocus)
        {
            typed.Commit();
        }
    }

    public CGRect FindPlace(NSRange range)
    {
        if (!range.IsFound || Find() is not { } text ||
            text.Bounds((int)range.Location, (int)range.End) is not { Count: > 0 } lines)
        {
            return default;
        }

        var place = IOSAccessiblePlace.FindPart(lines[0], window);
        return new CGRect(place.X, place.Y, place.Width, place.Height);
    }

    // Null for a password, whose text is told to no one.
    private ITextProvider Find() => AccessiblePeers.TextOf(field);
}
