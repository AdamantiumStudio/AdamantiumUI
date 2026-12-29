namespace Adamantium.UI.Platforms.IOS;

/// <summary>What an object of UIKit with <see cref="IOSTextMethods"/> stands for.</summary>
internal interface IIOSTextHolder
{
    /// <summary>The text UIKit works on.</summary>
    IIOSText Text { get; }
}
