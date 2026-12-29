using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>The view a window is drawn into as the assistive technologies find their way in it: an element of UIKit for
/// each node of the window's tree, made as it is first asked for. Main thread.</summary>
internal sealed class IOSAccessibleView : IIOSAccessibilityTeller, IDisposable
{
    private readonly IntPtr _view;
    private readonly IWindow _window;
    private readonly IOSPresses _presses;
    private readonly IIOSText _typed;
    private readonly Dictionary<IOSAccessibilityNode, IntPtr> _elements = [];

    public IOSAccessibleView(IntPtr view, IWindow window, IOSPresses presses, IIOSText typed)
    {
        _view = view;
        _window = window;
        _presses = presses;
        _typed = typed;
        Window = new IOSAccessibility(new AccessibleWindow(((IUIComponent)window).GetAutomationPeer),
            new AssistiveAttention(() => UIAccessibility.IsAssistiveTechnologyOn, TimeProvider.System),
            window, this);
    }

    /// <summary>What the window's elements are and do.</summary>
    public IOSAccessibility Window { get; }

    /// <summary>The elements right in the window, an autoreleased array.</summary>
    public IntPtr GetElements() => ArrayOf(Window.Read().Children);

    /// <summary>Those <paramref name="nodes"/> have, an autoreleased array.</summary>
    public IntPtr ArrayOf(IEnumerable<IOSAccessibilityNode> nodes) => NSArray.Create(nodes.Select(ElementOf).ToArray());

    /// <summary>The element of <paramref name="peer"/>, or the nearest around it; null for none.</summary>
    public IntPtr FindElement(AutomationPeer peer) => ElementOf(Window.Read().FindElementAround(peer));

    /// <summary>What the element of <paramref name="node"/> stands in: another element, or the view.</summary>
    public IntPtr ContainerOf(IOSAccessibilityNode node) => node.Parent == null ? _view : ElementOf(node.Parent);

    /// <summary>Where the element of <paramref name="node"/> is on the display, in points.</summary>
    public CGRect FrameOf(IOSAccessibilityNode node)
    {
        var place = Window.FindPlace(node);
        return place.IsEmpty
            ? default
            : UIAccessibility.ConvertToScreen(_view, new CGRect(place.X, place.Y, place.Width, place.Height));
    }

    /// <summary>A UITextInput of the text in a field, owned by the caller; null for one that tells none.</summary>
    public IntPtr CreateText(IOSAccessibilityNode node) =>
        node.TakesText && AccessiblePeers.TextOf(node.Peer) != null && _window is IRootVisualComponent root
            ? new IOSAccessibleText(node.Peer, root, _typed).CreateResponder()
            : IntPtr.Zero;

    /// <summary>The gesture that leaves what is open: a menu, a drop-down, a dialog.</summary>
    public void Escape() => _presses.PressEscape();

    public void Tell(UIAccessibilityNotification notification, IOSAccessibilityNode target) =>
        UIAccessibility.Post(notification, ElementOf(target));

    public void TellScrolled(string place) => UIAccessibility.Post(UIAccessibilityNotification.PageScrolled, place);

    public void LetGoOfOthers(IOSAccessibilityTree tree)
    {
        foreach (var node in _elements.Keys.Where(node => !ReferenceEquals(tree.Find(node.Peer), node)).ToArray())
        {
            IOSAccessibilityElement.Release(_elements[node]);
            _elements.Remove(node);
        }
    }

    /// <summary>Lets go of the elements: one that UIKit still has answers nothing.</summary>
    public void Dispose() => Window.Dispose();

    private IntPtr ElementOf(IOSAccessibilityNode node)
    {
        if (node == null)
        {
            return IntPtr.Zero;
        }

        if (!_elements.TryGetValue(node, out var element))
        {
            element = IOSAccessibilityElement.Create(new IOSAccessibleElement(this, node), _view);
            _elements.Add(node, element);
        }

        return element;
    }
}
