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

    protected override void OnStartup()
    {
        base.OnStartup();
        new FlightWindow { DataContext = new FlightViewModel() }.Show();
        new DrawingsWindow { DataContext = new DrawingsViewModel() }.Show();
        new CalendarsWindow().Show();
        new ThemesWindow { DataContext = new ThemesViewModel() }.Show();
    }
}
