using System.Collections.Generic;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Platforms.IOS.Accessibility;

namespace Adamantium.XamlTests;

/// <summary>Writes down what VoiceOver would be told.</summary>
internal sealed class TellerRecorder : IIOSAccessibilityTeller
{
    public List<string> Told { get; } = [];

    public IOSAccessibilityNode Target { get; private set; }

    public IOSAccessibilityTree Tree { get; private set; }

    public void Tell(UIAccessibilityNotification notification, IOSAccessibilityNode target)
    {
        Told.Add(notification.ToString());
        Target = target;
    }

    public void TellScrolled(string place) => Told.Add(place);

    public void LetGoOfOthers(IOSAccessibilityTree tree) => Tree = tree;
}
