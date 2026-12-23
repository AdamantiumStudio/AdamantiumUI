using Adamantium.UI.BrowserTests.Page.ViewModels;

namespace Adamantium.UI.BrowserTests.Page;

public class PageApplication : UIApplication
{
    protected override void OnStartup()
    {
        base.OnStartup();
        new FlightWindow { DataContext = new FlightViewModel() }.Show();
        new DrawingsWindow { DataContext = new DrawingsViewModel() }.Show();
        new ThemesWindow { DataContext = new ThemesViewModel() }.Show();
    }
}
