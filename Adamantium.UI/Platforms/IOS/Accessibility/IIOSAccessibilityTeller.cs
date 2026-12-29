using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>What hands to the system what changes in the elements of a window.</summary>
internal interface IIOSAccessibilityTeller
{
    /// <summary>Tells that the elements are others or elsewhere: VoiceOver goes to <paramref name="target"/>, or stays
    /// where it is, if it can, for null.</summary>
    void Tell(UIAccessibilityNotification notification, IOSAccessibilityNode target);

    /// <summary>Tells how far the view was scrolled.</summary>
    void TellScrolled(string place);

    /// <summary>The nodes in <paramref name="tree"/> are all there are: no other is asked anything more.</summary>
    void LetGoOfOthers(IOSAccessibilityTree tree);
}
