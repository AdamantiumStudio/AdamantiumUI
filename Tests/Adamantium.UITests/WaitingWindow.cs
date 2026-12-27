using Adamantium.UI.Controls;

namespace Adamantium.UITests;

/// <summary>A window waiting for its first frame to be shown; it only counts the times it is.</summary>
internal sealed class WaitingWindow : Window
{
    public WaitingWindow() => ShouldDisplayWindow = true;

    /// <summary>How many times it was shown.</summary>
    public int Shows { get; private set; }

    public override void Show()
    {
        Shows++;
        ShouldDisplayWindow = false;
    }

    /// <summary>As hiding or closing it does.</summary>
    public void StopWaiting() => ShouldDisplayWindow = false;
}
