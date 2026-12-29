using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.DataGrid;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UITests;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A table writes itself to the file the user names, and says over its rows why it could not.</summary>
[TestFixture]
public class DataGridExportToFileTests
{
    private FakeApp _app;
    private IFileDialogPlatform _platform;
    private string _folder;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void TakeTheDialog()
    {
        _platform = FileDialog.Platform;
        _folder = Directory.CreateTempSubdirectory("grid-export-").FullName;
    }

    [TearDown]
    public void GiveTheDialogBack()
    {
        FileDialog.Platform = _platform;
        Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public async Task ACsv_IsWrittenInUtf8_MarkedForASpreadsheet()
    {
        var path = Path.Combine(_folder, "crew.csv");
        FileDialog.Platform = new OneFileDialog(path);

        var written = await Grid("Fluent").ExportToFileAsync("crew");

        var bytes = File.ReadAllBytes(path);
        Assert.Multiple(() =>
        {
            Assert.That(written, Is.EqualTo(path));
            Assert.That(bytes.Take(3), Is.EqualTo(Encoding.UTF8.GetPreamble()));
            Assert.That(File.ReadAllText(path), Is.EqualTo("Name\r\nЮрий\r\n"));
        });
    }

    [Test]
    public async Task AnythingElse_IsAWorkbook()
    {
        var path = Path.Combine(_folder, "crew.xlsx");
        FileDialog.Platform = new OneFileDialog(path);

        await Grid("Fluent").ExportToFileAsync();

        using var book = ZipFile.OpenRead(path);
        Assert.That(book.GetEntry("xl/worksheets/sheet1.xml"), Is.Not.Null);
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public async Task AFileOpenElsewhere_IsToldOverTheRows_UntilItIsClosedOrWritten(string theme)
    {
        var path = Path.Combine(_folder, "crew.csv");
        FileDialog.Platform = new OneFileDialog(path);
        var grid = Grid(theme);
        var bar = (InfoBar)grid.GetTemplateChild("PART_ExportProblem");
        Assert.That(bar.IsOpen, Is.False);

        string written;
        using (new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            written = await grid.ExportToFileAsync();
        }

        TreeLoop.Flush(grid);
        Assert.Multiple(() =>
        {
            Assert.That(written, Is.Null);
            Assert.That(grid.ExportError, Is.Not.Empty);
            Assert.That(bar.IsOpen, Is.True);
            Assert.That(bar.Message, Is.EqualTo(grid.ExportError));
        });

        bar.Close();
        Assert.That(grid.ExportError, Is.Null);
    }

    [Test]
    public async Task Canceled_NothingIsWritten()
    {
        FileDialog.Platform = new OneFileDialog(null);
        var grid = Grid("Fluent");

        Assert.Multiple(async () =>
        {
            Assert.That(await grid.ExportToFileAsync(), Is.Null);
            Assert.That(grid.ExportError, Is.Null);
        });
    }

    [Test]
    public void TheCommand_IsThereWhereTheDialogIs()
    {
        var grid = Grid("Fluent");

        FileDialog.Platform = null;
        Assert.That(grid.ExportCommand.CanExecute("crew"), Is.False);

        FileDialog.Platform = new OneFileDialog(null);
        Assert.That(grid.ExportCommand.CanExecute("crew"), Is.True);
    }

    private TreeDataGrid Grid(string name)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        Theme theme = name switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        };
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);

        var grid = new TreeDataGrid { ItemsSource = new[] { new ExportedPilot("Юрий") } };
        grid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new Binding(nameof(ExportedPilot.Name)) });
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        TreeLoop.Of(grid);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(grid);
        TreeLoop.Flush(grid);
        grid.Measure(new Size<double>(400, 300));
        grid.Arrange(new Rect(0, 0, 400, 300));
        return grid;
    }
}
