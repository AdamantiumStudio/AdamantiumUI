using System.Text;
using Adamantium.Core.Commands;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.DataGrid;

/// <summary>Writing the table to a file the user names: the dialog, the file and what goes wrong with either.</summary>
public partial class TreeDataGrid
{
    private const string ExportKey = "Adamantium.TreeDataGrid.Export";
    private const string DefaultExportName = "table";

    private InfoBar _exportProblem;

    /// <summary>Asks where to write the table and writes it: a workbook or CSV, as the user picks. Its parameter is the
    /// file name to suggest, without an extension. Not available where the platform has no file dialog.</summary>
    public static readonly AdamantiumProperty ExportCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ExportCommand), typeof(ICommand), typeof(TreeDataGrid), new PropertyMetadata(null));

    /// <summary>Why the last export was not written - a file open elsewhere, a folder that can't be written to; null when
    /// it was. The theme shows it in a bar over the rows until it is closed.</summary>
    public static readonly AdamantiumProperty ExportErrorProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ExportError), typeof(string), typeof(TreeDataGrid), new PropertyMetadata(null, OnExportErrorChanged));

    public ICommand ExportCommand
    {
        get => GetValue<ICommand>(ExportCommandProperty);
        private set => SetReadOnlyValue(ExportCommandProperty, value);
    }

    public string ExportError
    {
        get => GetValue<string>(ExportErrorProperty);
        private set => SetReadOnlyValue(ExportErrorProperty, value);
    }

    /// <summary>Asks for a file, <paramref name="name"/> suggested, and writes the table into it: what
    /// <see cref="ExportXlsx"/> writes, or for a .csv what <see cref="ExportCsv"/> does, in UTF-8 marked for a spreadsheet.
    /// Ends with the file's path, or null when nothing was written: canceled, or <see cref="ExportError"/> says why.</summary>
    public async Task<string> ExportToFileAsync(string name = null)
    {
        var path = await FileDialog.SaveAsync(new SaveFileRequest
        {
            FileName = (string.IsNullOrWhiteSpace(name) ? DefaultExportName : name) + ".xlsx",
            DefaultExtension = "xlsx",
            FileTypes = [new FileType("Excel", "xlsx"), new FileType("CSV", "csv")],
            Key = ExportKey,
            Owner = GetWindow()?.Handle ?? IntPtr.Zero
        });
        if (path == null)
        {
            return null;
        }

        try
        {
            using var file = File.Create(path);
            if (System.IO.Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            {
                using var writer = new StreamWriter(file, new UTF8Encoding(true));
                ExportCsv(writer);
            }
            else
            {
                ExportXlsx(file);
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            ExportError = problem.Message;
            return null;
        }

        ExportError = null;
        return path;
    }

    private static void OnExportErrorChanged(AdamantiumComponent sender, AdamantiumPropertyChangedEventArgs e) =>
        ((TreeDataGrid)sender).ShowExportProblem();

    private void TakeExportProblem(InfoBar bar)
    {
        if (_exportProblem != null)
        {
            _exportProblem.Closed -= OnExportProblemClosed;
        }

        _exportProblem = bar;
        if (bar != null)
        {
            bar.Closed += OnExportProblemClosed;
            ShowExportProblem();
        }
    }

    private void ShowExportProblem()
    {
        if (_exportProblem != null)
        {
            _exportProblem.IsOpen = ExportError != null;
        }
    }

    private void OnExportProblemClosed(object sender, EventArgs e) => ExportError = null;
}
