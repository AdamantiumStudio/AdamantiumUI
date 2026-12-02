using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Printing;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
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
public partial class PrintDialogPreviewTests(string themeName)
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

    private static Window Shown(PrintDialog dialog, double width = 1000, double height = 700)
    {
        var window = new Window
        {
            Width = width, Height = height, ClientWidth = width, ClientHeight = height, Content = dialog,
        };
        Settle(window);
        return window;
    }

    private static ScrollViewer Page(Window window) =>
        window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "PART_Page");

    // In place or in its own window, the page fills the room it is given; given less than its least size, it keeps
    // that size and scrolls whole - its options and its sheets never crowd over each other.
    [TestCase(true, 1000, 700, false)]
    [TestCase(true, 560, 400, true)]
    [TestCase(false, 1000, 700, false)]
    [TestCase(false, 560, 400, true)]
    public void ThePage_FillsItsRoom_AndScrollsWholeBelowItsLeastSize(bool inline, double width, double height,
        bool scrolls)
    {
        var dialog = new PrintDialog { IsInline = inline, Document = new PrintPagesDocument(3) };
        var window = Shown(dialog, width, height);
        var page = Page(window);
        var viewport = page.ViewportSize;
        var extent = page.ExtentSize;

        Assert.Multiple(() =>
        {
            Assert.That(page.ViewportWidth, Is.EqualTo(viewport.Width));
            Assert.That(page.ViewportHeight, Is.EqualTo(viewport.Height));
            Assert.That(extent.Width > viewport.Width + 1, Is.EqualTo(scrolls), "scrolls across");
            Assert.That(extent.Height > viewport.Height + 1, Is.EqualTo(scrolls), "scrolls down");
            if (!scrolls)
            {
                Assert.That(extent.Width, Is.EqualTo(viewport.Width).Within(1), "fills its room across");
                Assert.That(extent.Height, Is.EqualTo(viewport.Height).Within(1), "fills its room down");
            }
        });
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

    // The sheet's number in the card the status bar's sheet opens.
    private static NumericUpDown SheetNumber(Window window)
    {
        var dialog = window.GetVisualDescendants().OfType<PrintDialog>().Single();
        dialog.IsGoToCardOpen = true;
        Settle(window);
        var card = window.GetVisualDescendants().OfType<Popup>().Single(popup => popup.Name == "PART_GoToCard");
        return ((IUIComponent)card.Child).GetVisualDescendants().OfType<NumericUpDown>()
            .Single(box => box.Name == "PART_SheetNumber");
    }

    // The sheets' preview is the dialog's: its sheets, its number, its way on.
    [Test]
    public void WithoutAPreviewOfItsOwn_TheSheetsShow_TheWayThroughThemTheDialogs()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3) };
        var window = Shown(dialog);
        var preview = window.GetVisualDescendants().OfType<PrintPreview>().Single();
        var first = SheetNumber(window).Value;

        dialog.NextSheetCommand.Execute(null);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(preview.Sheets, Is.SameAs(dialog.Sheets).And.Not.Null);
            Assert.That(first, Is.EqualTo(1));
            Assert.That(StatusSheet(window).Content, Is.EqualTo("Sheet 2 of 3"));
            Assert.That(SheetNumber(window).Value, Is.EqualTo(2));
            Assert.That(SheetNumber(window).Maximum, Is.EqualTo(3));
            Assert.That(preview.Sheet, Is.EqualTo(1));
        });
    }

    // A page taken out of its window - a tab hidden - and changed meanwhile comes back at the sheet it was at.
    [Test]
    public void APageTakenOut_AndChanged_ComesBackAtItsSheet()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3) };
        var window = Shown(dialog);
        dialog.SheetNumber = 3;
        Settle(window);

        window.Content = null;
        Settle(window);
        dialog.Margins = PrintMargins.Narrow;
        Settle(window);
        window.Content = dialog;
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(dialog.Sheet, Is.EqualTo(2));
            Assert.That(SheetNumber(window).Value, Is.EqualTo(3));
        });
    }

    // A number typed goes straight to that sheet; one past the last goes to the last.
    [Test]
    public void ASheetNumberTyped_GoesToThatSheet()
    {
        var dialog = new PrintDialog { IsInline = true, Document = new PrintPagesDocument(3) };
        var window = Shown(dialog);
        var preview = window.GetVisualDescendants().OfType<PrintPreview>().Single();

        SheetNumber(window).Value = 3;
        Settle(window);
        var typed = preview.Sheet;
        dialog.SheetNumber = 9;
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(typed, Is.EqualTo(2));
            Assert.That(dialog.Sheet, Is.EqualTo(2), "one past the last goes to the last");
            Assert.That(dialog.SheetNumber, Is.EqualTo(3));
            Assert.That(dialog.NextSheetCommand.CanExecute(null), Is.False);
        });
    }

    [Test]
    public void APreviewOfItsOwn_ShowsInPlaceOfTheSheets_MadeFromTheDocument()
    {
        var document = new PrintPagesDocument(3);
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
        var dialog = new PrintDialog
        {
            IsInline = true, Document = new PrintPagesDocument(3), PreviewTemplate = OwnPreview(),
        };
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
