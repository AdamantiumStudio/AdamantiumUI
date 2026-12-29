using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Platforms.Apple;
using Adamantium.UI.Themes.Localization;
using static Adamantium.UI.Platforms.IOS.IOSQuestion;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>The elements UIKit asks what a node of a window's tree is and has do what the user wants
/// (UIAccessibilityElement); main thread.</summary>
internal static unsafe class IOSAccessibilityElement
{
    private const string Text = "adamantiumText";
    private const string ShowMenuAction = "adamantiumShowMenu:";
    private const string SwitchExpandedAction = "adamantiumSwitchExpanded:";
    private const string Name = "AdamantiumAccessibilityElement";

    private static readonly IntPtr Class = UIAccessibilityElement.BuildClass(Name)
        .AddInteger(Text)
        .AddMethod("isAccessibilityElement", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&IsElement, "B@:")
        .AddMethod("accessibilityContainer", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetContainer, "@@:")
        .AddMethod("accessibilityContainerType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetType, "q@:")
        .AddMethod("accessibilityElements", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetElements, "@@:")
        .AddMethod("accessibilityLabel", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetLabel, "@@:")
        .AddMethod("accessibilityHint", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetHint, "@@:")
        .AddMethod("accessibilityValue", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetValue, "@@:")
        .AddMethod("accessibilityTraits", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, ulong>)&GetTraits, "Q@:")
        .AddMethod("accessibilityFrame", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, CGRect>)&GetFrame,
            "{CGRect={CGPoint=dd}{CGSize=dd}}@:")
        .AddMethod("accessibilityExpandedStatus", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetExpanded,
            "q@:")
        .AddMethod("accessibilityCustomActions", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetActions,
            "@@:")
        .AddMethod("accessibilityTextInputResponder", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetText,
            "@@:")
        .AddMethod("accessibilityActivate", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&Activate, "B@:")
        .AddMethod(UIAccessibilityElement.IncrementMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&Increment, "v@:")
        .AddMethod("accessibilityDecrement", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&Decrement, "v@:")
        .AddMethod("accessibilityScroll:", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint, byte>)&Scroll, "B@:q")
        .AddMethod("accessibilityPerformEscape", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&Escape, "B@:")
        .AddMethod("accessibilityElementDidBecomeFocused",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&OnFocused, "v@:")
        .AddMethod("accessibilityElementDidLoseFocus",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&OnFocusLost, "v@:")
        .AddMethod(ShowMenuAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, byte>)&ShowMenu, "B@:@")
        .AddMethod(SwitchExpandedAction,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, byte>)&SwitchExpanded, "B@:@")
        .Register();

    private static readonly IntPtr TableClass = new ObjCClassBuilder("AdamantiumAccessibilityTable", Name)
        .AddMethod("accessibilityRowCount", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nuint>)&CountRows, "Q@:")
        .AddMethod("accessibilityColumnCount", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nuint>)&CountColumns, "Q@:")
        .AddMethod("accessibilityDataTableCellElementForRow:column:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nuint, nuint, IntPtr>)&GetCell, "@@:QQ")
        .AddMethod("accessibilityHeaderElementsForColumn:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nuint, IntPtr>)&GetHeaders, "@@:Q")
        .AddProtocol(UIAccessibilityElement.TableProtocol)
        .Register();

    private static readonly IntPtr CellClass = new ObjCClassBuilder("AdamantiumAccessibilityCell", Name)
        .AddMethod("accessibilityRowRange", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, NSRange>)&GetRows,
            "{_NSRange=QQ}@:")
        .AddMethod("accessibilityColumnRange", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, NSRange>)&GetColumns,
            "{_NSRange=QQ}@:")
        .AddProtocol(UIAccessibilityElement.CellProtocol)
        .Register();

    private static readonly IntPtr ShowMenuSelector = ObjCRuntime.RegisterSelector(ShowMenuAction);
    private static readonly IntPtr SwitchExpandedSelector = ObjCRuntime.RegisterSelector(SwitchExpandedAction);
    private static readonly UIAccessibilityTraits TextTraits = ReadTextTraits(isSecret: false);
    private static readonly UIAccessibilityTraits SecretTraits = ReadTextTraits(isSecret: true);

    /// <summary>An element for <paramref name="target"/> in <paramref name="view"/>, owned by the caller.</summary>
    internal static IntPtr Create(IOSAccessibleElement target, IntPtr view)
    {
        var element = UIAccessibilityElement.Create(FindClass(target.Node.Peer), view);
        ObjCManagedObject.Attach(element, target);
        return element;
    }

    /// <summary>Lets go of <paramref name="element"/>: one UIKit still has answers nothing.</summary>
    internal static void Release(IntPtr element)
    {
        if (ObjCInteger.Get(element, Text) is var text && text != IntPtr.Zero)
        {
            ObjCInteger.Set(element, Text, IntPtr.Zero);
            IOSTextMethods.Release(text);
        }

        ObjCManagedObject.Release(element);
        NSObject.Release(element);
    }

    private static IntPtr FindClass(AutomationPeer peer)
    {
        if (peer.GetPattern(PatternId.Grid) != null)
        {
            return TableClass;
        }

        return AccessiblePeers.IsCell(peer) || peer.ControlType == AutomationControlType.HeaderItem ? CellClass : Class;
    }

    private static UIAccessibilityTraits ReadTextTraits(bool isSecret)
    {
        var field = UITextField.Create(isSecret);
        var traits = UIAccessibility.TraitsOf(field);
        NSObject.Release(field);
        return traits;
    }

    private static IOSAccessibleElement TargetOf(IntPtr element) =>
        ObjCManagedObject.Get<IOSAccessibleElement>(element);

    // Null for none: VoiceOver says nothing of it then.
    private static IntPtr Tell(IntPtr element, Func<IOSAccessibilityNode, string> read) =>
        Ask(TargetOf(element), target => read(target.Node), string.Empty) is { Length: > 0 } told
            ? NSObject.Autorelease(NSString.Create(told))
            : IntPtr.Zero;

    private static byte Do(IntPtr element, Func<IOSAccessibleElement, bool> act) =>
        Ask(TargetOf(element), act, false) ? (byte)1 : (byte)0;

    private static byte Do(IntPtr element, Action<IOSAccessibleElement> act) => Do(element, target =>
    {
        act(target);
        return true;
    });

    [UnmanagedCallersOnly]
    private static byte IsElement(IntPtr self, IntPtr selector) => Do(self, target => target.Node.IsElement);

    [UnmanagedCallersOnly]
    private static IntPtr GetContainer(IntPtr self, IntPtr selector) =>
        Ask(TargetOf(self), target => target.View.ContainerOf(target.Node), IntPtr.Zero);

    [UnmanagedCallersOnly]
    private static nint GetType(IntPtr self, IntPtr selector) =>
        (nint)Ask(TargetOf(self), target => target.Node.ContainerType, UIAccessibilityContainerType.None);

    [UnmanagedCallersOnly]
    private static IntPtr GetElements(IntPtr self, IntPtr selector) => Ask(TargetOf(self),
        target => target.Node.IsElement ? IntPtr.Zero : target.View.ArrayOf(target.Node.Children), IntPtr.Zero);

    [UnmanagedCallersOnly]
    private static IntPtr GetLabel(IntPtr self, IntPtr selector) => Tell(self, node => node.Label);

    [UnmanagedCallersOnly]
    private static IntPtr GetHint(IntPtr self, IntPtr selector) => Tell(self, node => node.Hint);

    [UnmanagedCallersOnly]
    private static IntPtr GetValue(IntPtr self, IntPtr selector) => Tell(self, node => node.Value);

    [UnmanagedCallersOnly]
    private static ulong GetTraits(IntPtr self, IntPtr selector) => (ulong)Ask(TargetOf(self), target =>
    {
        var traits = target.Node.Traits;
        return target.Node.TakesText ? traits | (target.Node.Peer.IsPassword ? SecretTraits : TextTraits) : traits;
    }, UIAccessibilityTraits.None);

    [UnmanagedCallersOnly]
    private static CGRect GetFrame(IntPtr self, IntPtr selector) =>
        Ask(TargetOf(self), target => target.View.FrameOf(target.Node), default);

    [UnmanagedCallersOnly]
    private static nint GetExpanded(IntPtr self, IntPtr selector) =>
        (nint)Ask(TargetOf(self), target => target.Node.ExpandedStatus, UIAccessibilityExpandedStatus.Unsupported);

    [UnmanagedCallersOnly]
    private static IntPtr GetActions(IntPtr self, IntPtr selector) => Ask(TargetOf(self), target =>
    {
        var actions = new List<IntPtr>();
        if (target.Node.OpensApart)
        {
            var isOpen = target.Node.ExpandedStatus == UIAccessibilityExpandedStatus.Expanded;
            actions.Add(UIAccessibilityCustomAction.Create(
                isOpen ? AccessibilityStrings.Collapse : AccessibilityStrings.Expand, self, SwitchExpandedSelector));
        }

        if (target.Node.HasMenu)
        {
            actions.Add(UIAccessibilityCustomAction.Create(AccessibilityStrings.ShowMenu, self, ShowMenuSelector));
        }

        return NSArray.Create([.. actions]);
    }, IntPtr.Zero);

    // Made as it is first asked for, and let go of with the element.
    [UnmanagedCallersOnly]
    private static IntPtr GetText(IntPtr self, IntPtr selector) => Ask(TargetOf(self), target =>
    {
        if (ObjCInteger.Get(self, Text) == IntPtr.Zero)
        {
            ObjCInteger.Set(self, Text, target.View.CreateText(target.Node));
        }

        return ObjCInteger.Get(self, Text);
    }, IntPtr.Zero);

    // Refused, VoiceOver touches the middle of the element.
    [UnmanagedCallersOnly]
    private static byte Activate(IntPtr self, IntPtr selector) =>
        Do(self, target => target.View.Window.Press(target.Node));

    [UnmanagedCallersOnly]
    private static void Increment(IntPtr self, IntPtr selector) =>
        Do(self, target => target.View.Window.Step(target.Node, 1));

    [UnmanagedCallersOnly]
    private static void Decrement(IntPtr self, IntPtr selector) =>
        Do(self, target => target.View.Window.Step(target.Node, -1));

    [UnmanagedCallersOnly]
    private static byte Scroll(IntPtr self, IntPtr selector, nint direction) =>
        Do(self, target => target.View.Window.Scroll(target.Node, (UIAccessibilityScrollDirection)direction));

    [UnmanagedCallersOnly]
    private static byte Escape(IntPtr self, IntPtr selector) => Do(self, target => target.View.Escape());

    [UnmanagedCallersOnly]
    private static void OnFocused(IntPtr self, IntPtr selector) =>
        Do(self, target => target.View.Window.Enter(target.Node));

    [UnmanagedCallersOnly]
    private static void OnFocusLost(IntPtr self, IntPtr selector) =>
        Do(self, target => target.View.Window.Leave(target.Node));

    [UnmanagedCallersOnly]
    private static byte ShowMenu(IntPtr self, IntPtr selector, IntPtr action) =>
        Do(self, target => target.View.Window.ShowMenu(target.Node));

    [UnmanagedCallersOnly]
    private static byte SwitchExpanded(IntPtr self, IntPtr selector, IntPtr action) =>
        Do(self, target => target.View.Window.SwitchExpanded(target.Node));

    private static nuint Count(IntPtr table, Func<IGridProvider, int> count) => (nuint)Ask(TargetOf(table),
        target => target.Node.Peer.GetPattern(PatternId.Grid) is IGridProvider grid ? Math.Max(0, count(grid)) : 0, 0);

    [UnmanagedCallersOnly]
    private static nuint CountRows(IntPtr self, IntPtr selector) => Count(self, grid => grid.RowCount);

    [UnmanagedCallersOnly]
    private static nuint CountColumns(IntPtr self, IntPtr selector) => Count(self, grid => grid.ColumnCount);

    // Null for a cell out of sight, which the grid has no element for.
    [UnmanagedCallersOnly]
    private static IntPtr GetCell(IntPtr self, IntPtr selector, nuint row, nuint column) => Ask(TargetOf(self),
        target => target.Node.Peer.GetPattern(PatternId.Grid) is IGridProvider grid
            ? target.View.FindElement(grid.GetItem((int)row, (int)column))
            : IntPtr.Zero, IntPtr.Zero);

    [UnmanagedCallersOnly]
    private static IntPtr GetHeaders(IntPtr self, IntPtr selector, nuint column) => Ask(TargetOf(self), target =>
    {
        var headers = (target.Node.Peer.GetPattern(PatternId.Table) as ITableProvider)?.GetColumnHeaders() ?? [];
        var header = (int)column < headers.Count ? target.View.FindElement(headers[(int)column]) : IntPtr.Zero;
        return header == IntPtr.Zero ? NSArray.Create([]) : NSArray.Create([header]);
    }, IntPtr.Zero);

    [UnmanagedCallersOnly]
    private static NSRange GetRows(IntPtr self, IntPtr selector) => Ask(TargetOf(self),
        target => target.Node.Peer.GetPattern(PatternId.GridItem) is IGridItemProvider { Row: >= 0 } cell
            ? new NSRange(cell.Row, cell.RowSpan)
            : NSRange.None, NSRange.None);

    [UnmanagedCallersOnly]
    private static NSRange GetColumns(IntPtr self, IntPtr selector) => Ask(TargetOf(self),
        target => target.Node.Peer.GetPattern(PatternId.GridItem) is IGridItemProvider { Column: >= 0 } cell
            ? new NSRange(cell.Column, cell.ColumnSpan)
            : NSRange.None, NSRange.None);
}
