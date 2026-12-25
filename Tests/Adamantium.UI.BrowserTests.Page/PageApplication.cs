using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Adamantium.UI.BrowserTests.Page.ViewModels;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;

namespace Adamantium.UI.BrowserTests.Page;

public partial class PageApplication : UIApplication
{
    /// <summary>Opens one window more, fitted to its text, as the application's own code would.</summary>
    [JSExport]
    [SupportedOSPlatform("browser")]
    internal static void OpenAnother() => Current.Dispatcher.Post(() => new Window
    {
        SizeToContent = SizeToContent.WidthAndHeight,
        Content = new TextBlock { Text = "Ready to dock", Margin = new Thickness(20) }
    }.Show());

    /// <summary>Shows the splash window for so many milliseconds, as an application at work does.</summary>
    [JSExport]
    [SupportedOSPlatform("browser")]
    internal static void ShowSplashFor(int milliseconds) => Current.Dispatcher.Post(async () =>
    {
        using var splash = Current.ShowSplash("Fueling");
        await splash.Shown;
        await Task.Delay(milliseconds);
    });

    protected override void OnStartup()
    {
        SplashType = typeof(SplashWindow);
        base.OnStartup();
        new FlightWindow { DataContext = new FlightViewModel() }.Show();
        new DrawingsWindow { DataContext = new DrawingsViewModel() }.Show();
        new CalendarsWindow().Show();
        new ThemesWindow { DataContext = new ThemesViewModel() }.Show();
    }
}
