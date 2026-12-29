namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>What VoiceOver does as it comes to an automation peer.</summary>
internal enum IOSAccessibleKind
{
    /// <summary>It passes by, and what is in it too.</summary>
    Skipped,

    /// <summary>It goes on to what is in it, as if that stood in its place.</summary>
    LookedThrough,

    /// <summary>It tells what it enters, then goes on to what is in it.</summary>
    Container,

    /// <summary>It stops there; what can be acted on in it comes next.</summary>
    Stop,

    /// <summary>It stops there, and what is in it belongs to it.</summary>
    LastStop
}
