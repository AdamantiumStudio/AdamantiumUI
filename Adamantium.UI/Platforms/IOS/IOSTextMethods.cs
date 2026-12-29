using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Has a responder take the text of what it stands for (<see cref="IIOSTextHolder"/>) to UIKit by the protocol
/// UITextInput; main thread.</summary>
internal static unsafe class IOSTextMethods
{
    private const string Range = "{_NSRange=QQ}";
    private const string Rectangle = "{CGRect={CGPoint=dd}{CGSize=dd}}";
    private const string Tokenizer = "adamantiumTokenizer";

    // UITextLayoutDirection: right 2, left 3, up 4, down 5.
    private const nint ToRight = 2;
    private const nint ToLeft = 3;
    private const nint Up = 4;

    internal static ObjCClassBuilder AddText(this ObjCClassBuilder responder) => responder
        .AddInteger(Tokenizer)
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
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGRect>)&FindRange, $"{Rectangle}@:@")
        .AddMethod("caretRectForPosition:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGRect>)&FindCaret, $"{Rectangle}@:@")
        .AddMethod("selectionRectsForRange:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)&GetSelectionRectangles, "@@:@")
        .AddMethod("closestPositionToPoint:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr>)&FindClosest, "@@:{CGPoint=dd}")
        .AddMethod("closestPositionToPoint:withinRange:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr, IntPtr>)&FindClosestWithin,
            "@@:{CGPoint=dd}@")
        .AddMethod("characterRangeAtPoint:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr>)&FindCharacter, "@@:{CGPoint=dd}")
        .AddProtocol("UITextInput");

    /// <summary>Has <paramref name="responder"/>, its class made with <see cref="AddText"/>, stand for
    /// <paramref name="holder"/>.</summary>
    internal static void Attach(IntPtr responder, IIOSTextHolder holder)
    {
        ObjCManagedObject.Attach(responder, holder);
        ObjCInteger.Set(responder, Tokenizer, UITextInput.CreateTokenizer(responder));
    }

    /// <summary>Lets go of <paramref name="responder"/>, which is asked nothing afterwards.</summary>
    internal static void Release(IntPtr responder)
    {
        NSObject.Release(ObjCInteger.Get(responder, Tokenizer));
        ObjCInteger.Set(responder, Tokenizer, IntPtr.Zero);
        ObjCManagedObject.Release(responder);
        NSObject.Release(responder);
    }

    // Null while the responder is made and let go of: UIKit asks then too.
    private static IIOSText TextOf(IntPtr responder) => ObjCManagedObject.Get<IIOSTextHolder>(responder)?.Text;

    private static TAnswer Ask<TAnswer>(IntPtr responder, Func<IIOSText, TAnswer> answer, TAnswer none) =>
        IOSQuestion.Ask(TextOf(responder), answer, none);

    private static void Do(IntPtr responder, Action<IIOSText> act) => IOSQuestion.Do(TextOf(responder), act);

    private static nint LengthOf(IntPtr responder) => Ask(responder, text => text.Text.Length, 0);

    private static IntPtr Between(nint start, nint end) =>
        UITextRange.Create(new NSRange(Math.Min(start, end), Math.Abs(end - start)));

    private static IntPtr PositionIn(IntPtr responder, nint offset) =>
        offset < 0 || offset > LengthOf(responder) ? IntPtr.Zero : UITextPosition.Create(offset);

    // Backspace is wanted always: the text is longer than the keyboard knows.
    [UnmanagedCallersOnly]
    private static byte HasText(IntPtr self, IntPtr selector) => 1;

    [UnmanagedCallersOnly]
    private static void Insert(IntPtr self, IntPtr selector, IntPtr text) =>
        Do(self, target => target.Insert(NSString.ToManaged(text) ?? string.Empty));

    [UnmanagedCallersOnly]
    private static void DeleteBackward(IntPtr self, IntPtr selector) => Do(self, target => target.Erase());

    [UnmanagedCallersOnly]
    private static IntPtr GetText(IntPtr self, IntPtr selector, IntPtr range) => NSObject.Autorelease(
        NSString.Create(Ask(self, target => target.Part(UITextRange.RangeOf(range)), string.Empty)));

    [UnmanagedCallersOnly]
    private static void Replace(IntPtr self, IntPtr selector, IntPtr range, IntPtr text) =>
        Do(self, target => target.Replace(UITextRange.RangeOf(range), NSString.ToManaged(text)));

    [UnmanagedCallersOnly]
    private static IntPtr GetSelected(IntPtr self, IntPtr selector) =>
        UITextRange.Create(Ask(self, target => target.SelectedRange, NSRange.None));

    [UnmanagedCallersOnly]
    private static void Select(IntPtr self, IntPtr selector, IntPtr range) =>
        Do(self, target => target.Select(UITextRange.RangeOf(range)));

    [UnmanagedCallersOnly]
    private static IntPtr GetMarked(IntPtr self, IntPtr selector) =>
        UITextRange.Create(Ask(self, target => target.MarkedRange, NSRange.None));

    [UnmanagedCallersOnly]
    private static IntPtr GetNothing(IntPtr self, IntPtr selector) => IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static void Ignore(IntPtr self, IntPtr selector, IntPtr value)
    {
    }

    [UnmanagedCallersOnly]
    private static void Compose(IntPtr self, IntPtr selector, IntPtr text, NSRange selected) =>
        Do(self, target => target.Compose(NSString.ToManaged(text), selected));

    [UnmanagedCallersOnly]
    private static void Commit(IntPtr self, IntPtr selector) => Do(self, target => target.Commit());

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

    // The text is one line to UIKit.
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
    private static IntPtr GetDelegate(IntPtr self, IntPtr selector) => TextOf(self)?.Delegate ?? IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static void SetDelegate(IntPtr self, IntPtr selector, IntPtr inputDelegate)
    {
        if (TextOf(self) is { } text)
        {
            text.Delegate = inputDelegate;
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
    private static CGRect FindRange(IntPtr self, IntPtr selector, IntPtr range) =>
        Ask(self, target => target.FindPlace(UITextRange.RangeOf(range)), default);

    [UnmanagedCallersOnly]
    private static CGRect FindCaret(IntPtr self, IntPtr selector, IntPtr position) =>
        Ask(self, target => target.FindPlace(new NSRange(UITextPosition.OffsetOf(position), 0)), default);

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
}
