using System.Runtime.InteropServices;

namespace Adamantium.UI.Core;

public class Configuration
{
    public static Platform Platform { get; }

    /// <summary>Whether windows are placed and sized by what they are shown in, a browser's page or an iPad: they have
    /// no frame to drag, and none is minimized or maximized.</summary>
    public static bool AreWindowsPlacedBySystem => Platform is Platform.Browser or Platform.IOS;

    /// <summary>Whether this is one of Apple's systems, which share their fonts and their look.</summary>
    public static bool IsApple => Platform is Platform.OSX or Platform.IOS;
        
    static Configuration()
    {
        if (RuntimeInformation.IsOSPlatform((OSPlatform.Windows)))
        {
            Platform = Platform.Windows;
        }
        else if (RuntimeInformation.IsOSPlatform((OSPlatform.OSX)))
        {
            Platform = Platform.OSX;
        }
        else if (RuntimeInformation.IsOSPlatform((OSPlatform.Linux)))
        {
            Platform = Platform.Linux;
        }
        else if (RuntimeInformation.IsOSPlatform((OSPlatform.FreeBSD)))
        {
            Platform = Platform.FreeBSD;
        }
        else if (OperatingSystem.IsBrowser())
        {
            Platform = Platform.Browser;
        }
        else if (OperatingSystem.IsIOS())
        {
            Platform = Platform.IOS;
        }
    }
}