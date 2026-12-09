using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Printing;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The print dialog's margins list under its theme: it shows the margins the dialog holds, however the
/// document that decides them comes - before the page shows, or after.</summary>
[TestFixture]
public class PrintDialogMarginsListTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void Fresh()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Of(window);
            window.ApplyCurrentTheme();
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }
    }

    private static DropDown MarginsList(Window window) =>
        window.GetVisualDescendants().OfType<DropDown>().Single(list => list.Name == "PART_Margins");

    // A list the template feeds follows its templated parent, though it answered the parent's first value itself.
    [Test]
    public void TheMarginsChosen_AreShownInTheList()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintMarginsDocument(false) };
        var window = new Window { Width = 1000, Height = 700, ClientWidth = 1000, ClientHeight = 700, Content = dialog };
        Settle(window);

        dialog.Margins = PrintMargins.Wide;
        Settle(window);

        Assert.That(MarginsList(window).SelectedValue, Is.EqualTo(PrintMargins.Wide));
    }

    [TestCase(true, PrintMargins.Document)]
    [TestCase(false, PrintMargins.Normal)]
    public void ADocumentComingAfterThePageShows_IsShownInTheList(bool hasOwnMargins, PrintMargins expected)
    {
        var dialog = new PrintDialog { IsInline = true };
        var window = new Window { Width = 1000, Height = 700, ClientWidth = 1000, ClientHeight = 700, Content = dialog };
        Settle(window);

        dialog.Document = new PrintMarginsDocument(hasOwnMargins);
        Settle(window);

        var list = MarginsList(window);
        Assert.Multiple(() =>
        {
            Assert.That(dialog.Margins, Is.EqualTo(expected));
            Assert.That(list.SelectedValue, Is.EqualTo(expected), "the list shows what the dialog holds");
        });
    }
}
