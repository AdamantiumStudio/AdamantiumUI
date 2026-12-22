using Adamantium.UI.Sandbox.Browser.ViewModels;

namespace Adamantium.UI.Sandbox.Browser;

public class PageApplication : UIApplication
{
    protected override void OnStartup()
    {
        base.OnStartup();
        new FlightWindow { DataContext = new FlightViewModel() }.Show();
        new DrawingsWindow { DataContext = new DrawingsViewModel() }.Show();
    }
}
