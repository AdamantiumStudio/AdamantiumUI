using Adamantium.UI.Audio;

namespace Adamantium.UI.Sandbox.Radio;

/// <summary>A station found, with how many times it was listened to: what stations of several searches are merged by.
/// </summary>
internal sealed record ListenedStation(RadioStation Station, int Clicks);
