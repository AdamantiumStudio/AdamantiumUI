using Adamantium.MVVM;
using Adamantium.UI.Core;

namespace Adamantium.UI.BrowserTests.Page.ViewModels;

/// <summary>Has the application wear another theme.</summary>
[ViewModel]
public partial class ThemesViewModel
{
    [Command]
    private void ChangeTheme()
    {
        var themes = UIAppContext.Current.ThemeManager;
        themes.SetTheme(themes[themes.CurrentTheme.Name == "Fluent" ? "Graphite" : "Fluent"]);
    }
}
