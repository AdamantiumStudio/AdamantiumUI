using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The view the keyboard types into (UITextInput): it lies unseen over what the window draws and lets the
/// fingers through. Main thread.</summary>
internal static unsafe class IOSTextView
{
    private const string Range = "{_NSRange=QQ}";
    private const string Rectangle = "{CGRect={CGPoint=dd}{CGSize=dd}}";
    private const string Tokenizer = "adamantiumTokenizer";
    private const string NoKeyboard = "adamantiumNoKeyboard";

    // UITextLayoutDirection: right 2, left 3, up 4, down 5.
    private const nint ToRight = 2;
    private const nint ToLeft = 3;
    private const nint Up = 4;

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumTextView", "UIView")
        .AddInteger(Tokenizer)
        .AddInteger(NoKeyboard)
        .AddPresses()
        .AddMethod("inputView", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetKeyboard, "@@:")
        .AddMethod("hasText", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&HasText, "B@:")
        .AddMethod("insertText:", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&Insert, "v@:@")
        .AddMethod("deleteBackward", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&DeleteBackward, "v@:")
        .AddMethod("textInRange:", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)&GetText, "@@:@")
        .AddMethod("replaceRange:withText:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Replace, "v@:@@")
        .AddMethod("selectedTextRange", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetSelected, "@@:")
        .AddMethod("setSelectedTextRange:", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&Select, "v@:@")
        .AddMethod("markedTextRange", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetMarked, "@@:")
        .AddMethod("markedTextStyle", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetNothing, "@@:")
        .AddMethod("setMarkedTextStyle:", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&Ignore, "v@:@")
        .AddMethod("setMarkedText:selectedRange:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, NSRange, void>)&Compose, $"v@:@{Range}")
        .AddMethod("unmarkText", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&Commit, "v@:")
        .AddMethod("beginningOfDocument", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetBeginning, "@@:")
        .AddMethod("endOfDocument", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetEnd, "@@:")
        .AddMethod("textRangeFromPosition:toPosition:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&GetRange, "@@:@@")
        .AddMethod("positionFromPosition:offset:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint, IntPtr>)&Move, "@@:@q")
        .AddMethod("positionFromPosition:inDirection:offset:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint, nint, IntPtr>)&MoveInDirection, "@@:@qq")
        .AddMethod("comparePosition:toPosition:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nint>)&Compare, "q@:@@")
        .AddMethod("offsetFromPosition:toPosition:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nint>)&Measure, "q@:@@")
        .AddMethod("inputDelegate", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetDelegate, "@@:")
        .AddMethod("setInputDelegate:", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&SetDelegate, "v@:@")
        .AddMethod("tokenizer", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetTokenizer, "@@:")
        .AddMethod("positionWithinRange:farthestInDirection:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint, IntPtr>)&FindFarthest, "@@:@q")
        .AddMethod("characterRangeByExtendingPosition:inDirection:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint, IntPtr>)&Extend, "@@:@q")
        .AddMethod("baseWritingDirectionForPosition:inDirection:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint, nint>)&GetWritingDirection, "q@:@q")
        .AddMethod("setBaseWritingDirection:forRange:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr, void>)&IgnoreWritingDirection, "v@:q@")
        .AddMethod("firstRectForRange:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGRect>)&GetCaret, $"{Rectangle}@:@")
        .AddMethod("caretRectForPosition:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGRect>)&GetCaret, $"{Rectangle}@:@")
        .AddMethod("selectionRectsForRange:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)&GetSelectionRectangles, "@@:@")
        .AddMethod("closestPositionToPoint:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr>)&FindClosest, "@@:{CGPoint=dd}")
        .AddMethod("closestPositionToPoint:withinRange:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr, IntPtr>)&FindClosestWithin,
            "@@:{CGPoint=dd}@")
        .AddMethod("characterRangeAtPoint:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr>)&FindCharacter, "@@:{CGPoint=dd}")
        .AddMethod("isSecureTextEntry", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&IsSecret, "B@:")
        .AddMethod("autocapitalizationType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNone, "q@:")
        .AddMethod("autocorrectionType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetCorrects, "q@:")
        .AddMethod("spellCheckingType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("smartQuotesType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("smartDashesType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("smartInsertDeleteType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("inlinePredictionType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddProtocol("UITextInput")
        .Register();

    /// <summary>A view of <paramref name="window"/>, owned by the caller.</summary>
    internal static IntPtr Create(IOSWindowWorker window, CGRect frame)
    {
        var view = UIView.Create(Class, frame);
        ObjCManagedObject.Attach(view, window);
        UIView.SetIgnoresTouches(view, true);
        ObjCInteger.Set(view, Tokenizer, UITextInput.CreateTokenizer(view));
        ObjCInteger.Set(view, NoKeyboard, UIView.Create(ObjCRuntime.GetClass("UIView"), default));
        return view;
    }

    /// <summary>Lets go of what the view alone has; it is asked nothing afterwards.</summary>
    internal static void Release(IntPtr view)
    {
        NSObject.Release(ObjCInteger.Get(view, Tokenizer));
        ObjCInteger.Set(view, Tokenizer, IntPtr.Zero);
        NSObject.Release(ObjCInteger.Get(view, NoKeyboard));
        ObjCInteger.Set(view, NoKeyboard, IntPtr.Zero);
        ObjCManagedObject.Release(view);
        NSObject.Release(view);
    }

    // Null while the view is made and let go of: UIKit asks then too.
    private static IOSTextInput InputOf(IntPtr view) => ObjCManagedObject.Get<IOSWindowWorker>(view)?.TextInput;

    private static nint LengthOf(IntPtr view) => InputOf(view)?.Text.Length ?? 0;

    private static IntPtr Between(nint start, nint end) =>
        UITextRange.Create(new NSRange(Math.Min(start, end), Math.Abs(end - start)));

    private static IntPtr PositionIn(IntPtr view, nint offset) =>
        offset < 0 || offset > LengthOf(view) ? IntPtr.Zero : UITextPosition.Create(offset);

    // The view in place of the system's keyboard; null for the system's.
    [UnmanagedCallersOnly]
    private static IntPtr GetKeyboard(IntPtr self, IntPtr selector) =>
        InputOf(self) is { ShowsKeyboard: false } ? ObjCInteger.Get(self, NoKeyboard) : IntPtr.Zero;

    // Backspace is wanted always: the text is longer than the keyboard knows.
    [UnmanagedCallersOnly]
    private static byte HasText(IntPtr self, IntPtr selector) => 1;

    [UnmanagedCallersOnly]
    private static void Insert(IntPtr self, IntPtr selector, IntPtr text) =>
        InputOf(self)?.Insert(NSString.ToManaged(text) ?? string.Empty);

    [UnmanagedCallersOnly]
    private static void DeleteBackward(IntPtr self, IntPtr selector) => InputOf(self)?.Erase();

    [UnmanagedCallersOnly]
    private static IntPtr GetText(IntPtr self, IntPtr selector, IntPtr range) =>
        NSObject.Autorelease(NSString.Create(InputOf(self)?.Part(UITextRange.RangeOf(range))));

    [UnmanagedCallersOnly]
    private static void Replace(IntPtr self, IntPtr selector, IntPtr range, IntPtr text) =>
        InputOf(self)?.Replace(UITextRange.RangeOf(range), NSString.ToManaged(text));

    [UnmanagedCallersOnly]
    private static IntPtr GetSelected(IntPtr self, IntPtr selector) =>
        UITextRange.Create(InputOf(self)?.SelectedRange ?? NSRange.None);

    [UnmanagedCallersOnly]
    private static void Select(IntPtr self, IntPtr selector, IntPtr range) =>
        InputOf(self)?.Select(UITextRange.RangeOf(range));

    [UnmanagedCallersOnly]
    private static IntPtr GetMarked(IntPtr self, IntPtr selector) =>
        UITextRange.Create(InputOf(self)?.MarkedRange ?? NSRange.None);

    [UnmanagedCallersOnly]
    private static IntPtr GetNothing(IntPtr self, IntPtr selector) => IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static void Ignore(IntPtr self, IntPtr selector, IntPtr value)
    {
    }

    [UnmanagedCallersOnly]
    private static void Compose(IntPtr self, IntPtr selector, IntPtr text, NSRange selected) =>
        InputOf(self)?.Compose(NSString.ToManaged(text), selected);

    [UnmanagedCallersOnly]
    private static void Commit(IntPtr self, IntPtr selector) => InputOf(self)?.Commit();

    [UnmanagedCallersOnly]
    private static IntPtr GetBeginning(IntPtr self, IntPtr selector) => UITextPosition.Create(0);

    [UnmanagedCallersOnly]
    private static IntPtr GetEnd(IntPtr self, IntPtr selector) => UITextPosition.Create(LengthOf(self));

    [UnmanagedCallersOnly]
    private static IntPtr GetRange(IntPtr self, IntPtr selector, IntPtr from, IntPtr to) =>
        from == IntPtr.Zero || to == IntPtr.Zero
            ? IntPtr.Zero
            : Between(UITextPosition.OffsetOf(from), UITextPosition.OffsetOf(to));

    [UnmanagedCallersOnly]
    private static IntPtr Move(IntPtr self, IntPtr selector, IntPtr position, nint offset) =>
        PositionIn(self, UITextPosition.OffsetOf(position) + offset);

    // The text is one line to the keyboard.
    [UnmanagedCallersOnly]
    private static IntPtr MoveInDirection(IntPtr self, IntPtr selector, IntPtr position, nint direction, nint offset) =>
        direction switch
        {
            ToRight => PositionIn(self, UITextPosition.OffsetOf(position) + offset),
            ToLeft => PositionIn(self, UITextPosition.OffsetOf(position) - offset),
            Up => UITextPosition.Create(0),
            _ => UITextPosition.Create(LengthOf(self))
        };

    [UnmanagedCallersOnly]
    private static nint Compare(IntPtr self, IntPtr selector, IntPtr position, IntPtr other) =>
        UITextPosition.OffsetOf(position).CompareTo(UITextPosition.OffsetOf(other));

    [UnmanagedCallersOnly]
    private static nint Measure(IntPtr self, IntPtr selector, IntPtr from, IntPtr to) =>
        UITextPosition.OffsetOf(to) - UITextPosition.OffsetOf(from);

    [UnmanagedCallersOnly]
    private static IntPtr GetDelegate(IntPtr self, IntPtr selector) => InputOf(self)?.Delegate ?? IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static void SetDelegate(IntPtr self, IntPtr selector, IntPtr inputDelegate)
    {
        if (InputOf(self) is { } input)
        {
            input.Delegate = inputDelegate;
        }
    }

    [UnmanagedCallersOnly]
    private static IntPtr GetTokenizer(IntPtr self, IntPtr selector) => ObjCInteger.Get(self, Tokenizer);

    [UnmanagedCallersOnly]
    private static IntPtr FindFarthest(IntPtr self, IntPtr selector, IntPtr range, nint direction)
    {
        var characters = UITextRange.RangeOf(range);
        return UITextPosition.Create(direction is ToLeft or Up ? characters.Location : characters.End);
    }

    [UnmanagedCallersOnly]
    private static IntPtr Extend(IntPtr self, IntPtr selector, IntPtr position, nint direction) =>
        Between(UITextPosition.OffsetOf(position), direction is ToLeft or Up ? 0 : LengthOf(self));

    // Left to right.
    [UnmanagedCallersOnly]
    private static nint GetWritingDirection(IntPtr self, IntPtr selector, IntPtr position, nint direction) => 0;

    [UnmanagedCallersOnly]
    private static void IgnoreWritingDirection(IntPtr self, IntPtr selector, nint direction, IntPtr range)
    {
    }

    [UnmanagedCallersOnly]
    private static CGRect GetCaret(IntPtr self, IntPtr selector, IntPtr place) => InputOf(self)?.Caret ?? default;

    [UnmanagedCallersOnly]
    private static IntPtr GetSelectionRectangles(IntPtr self, IntPtr selector, IntPtr range) => NSArray.Create([]);

    [UnmanagedCallersOnly]
    private static IntPtr FindClosest(IntPtr self, IntPtr selector, CGPoint point) =>
        UITextPosition.Create(LengthOf(self));

    [UnmanagedCallersOnly]
    private static IntPtr FindClosestWithin(IntPtr self, IntPtr selector, CGPoint point, IntPtr range) =>
        UITextPosition.Create(UITextRange.RangeOf(range).End);

    [UnmanagedCallersOnly]
    private static IntPtr FindCharacter(IntPtr self, IntPtr selector, CGPoint point) => IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static byte IsSecret(IntPtr self, IntPtr selector) => InputOf(self)?.IsSecret == true ? (byte)1 : (byte)0;

    // In prose, as the user has it in the settings of the system.
    [UnmanagedCallersOnly]
    private static nint GetCorrects(IntPtr self, IntPtr selector) => InputOf(self)?.IsProse == true ? 0 : 1;

    // The box draws its own marks, and what it has written stays as typed: an entry may be for code or numbers.
    [UnmanagedCallersOnly]
    private static nint GetNo(IntPtr self, IntPtr selector) => 1;

    [UnmanagedCallersOnly]
    private static nint GetNone(IntPtr self, IntPtr selector) => 0;
}
