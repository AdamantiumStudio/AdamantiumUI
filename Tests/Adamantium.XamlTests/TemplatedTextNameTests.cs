using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>An item that is text shown through a template - a key said in words - is called for automation by what the
/// template shows, not by the key; an item of text with no template, by the text.</summary>
[TestFixture]
public class TemplatedTextNameTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void UseFluent()
    {
        _app.ResourceManager = new ResourceManager();
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static string NameOfRow(ListBox list, int index)
    {
        var window = new Window { Width = 400, Height = 300, Content = list };
        TreeLoop.Of(window);
        window.ApplyCurrentTheme();
        for (var i = 0; i < 5; i++)
        {
            TreeLoop.Of(window);
            WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        return ((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(index)).GetAutomationPeer().Name;
    }

    [Test]
    public void AKeyShownInWords_IsCalledByTheWords()
    {
        var words = new DataTemplate(() =>
        {
            var text = new TextBlock();
            text.SetBinding(TextBlock.TextProperty, new Binding { StringFormat = "Sorted by {0}" });
            return new TemplateResult { RootComponent = text };
        });

        var name = NameOfRow(new ListBox { ItemsSource = new[] { "SortName", "SortDate" }, ItemTemplate = words }, 1);

        Assert.That(name, Is.EqualTo("Sorted by SortDate"));
    }

    [Test]
    public void TextWithNoTemplate_IsCalledByTheText()
    {
        var name = NameOfRow(new ListBox { ItemsSource = new[] { "London", "Paris" } }, 1);

        Assert.That(name, Is.EqualTo("Paris"));
    }
}
