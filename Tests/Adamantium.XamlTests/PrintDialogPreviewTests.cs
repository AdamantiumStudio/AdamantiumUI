using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Printing;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The print dialog's preview under each theme: the sheets one at a time, the way through them reaching the
/// dialog; or the document's own preview in their place, made from the document - and the sheets' not made at all
/// meanwhile.</summary>
[TestFixture("Fluent")]
[TestFixture("Graphite")]
[TestFixture("MacOs")]
public class PrintDialogPreviewTests(string themeName)
{
    private FakeApp _app;

    private sealed class Pages(int count) : IPrintDocument
    {
        public string Title => "Pages";

        public int Paginate(PrintPage page) => count;

        public void DrawPage(int index, IDrawingSession session)
        {
        }
    }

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
        var themes = new ThemeManager(new AdamantiumDependencyContainer());
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        Theme theme = themeName switch
        {
            "Fluent" => new Fluent(),
            "Graphite" => new Graphite(),
            _ => new MacOs(),
        };
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static Window Shown(PrintDialog dialog)
    {
        var window = new Window { Width = 1000, Height = 700, ClientWidth = 1000, ClientHeight = 700, Content = dialog };
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            window.ApplyCurrentTheme();
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            BindingUpdateQueue.Flush();
        }
    }

    private static DataTemplate OwnPreview() => new(() => new TemplateResult
    {
        RootComponent = new TextBlock { Name = "OwnPreview" },
    });

    private static TextBlock SheetNumber(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "PART_SheetNumber");

    // The sheets' preview is the dialog's: its sheets, its number, its way on.
    [Test]
    public void WithoutAPreviewOfItsOwn_TheSheetsShow_TheWayThroughThemTheDialogs()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new Pages(3) };
        var window = Shown(dialog);
        var preview = window.GetVisualDescendants().OfType<PrintPreview>().Single();
        var first = SheetNumber(window).Text;

        dialog.NextSheetCommand.Execute(null);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(preview.Sheets, Is.SameAs(dialog.Sheets).And.Not.Null);
            Assert.That(first, Does.Contain("1").And.Contain("3"));
            Assert.That(SheetNumber(window).Text, Does.Contain("2"));
            Assert.That(preview.Sheet, Is.EqualTo(1));
        });
    }

    [Test]
    public void APreviewOfItsOwn_ShowsInPlaceOfTheSheets_MadeFromTheDocument()
    {
        var document = new Pages(3);
        var dialog = new PrintDialog { IsInline = true, Document = document, PreviewTemplate = OwnPreview() };
        var window = Shown(dialog);

        var parts = window.GetVisualDescendants().ToArray();
        var own = parts.OfType<TextBlock>().SingleOrDefault(text => text.Name == "OwnPreview");
        Assert.Multiple(() =>
        {
            Assert.That(dialog.ShownPreviewTemplate, Is.SameAs(dialog.PreviewTemplate));
            Assert.That(own, Is.Not.Null);
            Assert.That(own?.DataContext, Is.SameAs(document), "made from the document");
            Assert.That(parts.OfType<PrintPreview>(), Is.Empty, "the sheets' preview is not made");
        });
    }

    [Test]
    public void APreviewOfItsOwn_TakenAway_GivesTheSheetsBack()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new Pages(3), PreviewTemplate = OwnPreview() };
        var window = Shown(dialog);

        dialog.PreviewTemplate = null;
        Settle(window);

        var parts = window.GetVisualDescendants().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(parts.OfType<TextBlock>().Where(text => text.Name == "OwnPreview"), Is.Empty);
            Assert.That(parts.OfType<PrintPreview>(), Has.Exactly(1).Items);
        });
    }
}
