using Adamantium.Core.Commands;
using Adamantium.MVVM;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.WebView.Cef;

namespace Adamantium.UI.WebView;

/// <summary>The view's print page: in place of the page, the print dialog's options beside the page as it prints - laid
/// out by the browser, in the page's print style, on the sheet chosen. Opened by Ctrl+P and by the page's own
/// <c>window.print()</c>, closed by its "Back" or Esc.</summary>
public partial class WebView
{
    public static readonly AdamantiumProperty PrintCommandProperty = AdamantiumProperty.Register(nameof(PrintCommand),
        typeof(ICommand), typeof(WebView), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PrintPlatformProperty = AdamantiumProperty.Register(nameof(PrintPlatform),
        typeof(IPrintPlatform), typeof(WebView), new PropertyMetadata(null));

    public static readonly AdamantiumProperty IsPrintPageOpenProperty = AdamantiumProperty.Register(
        nameof(IsPrintPageOpen), typeof(bool), typeof(WebView),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnPrintPageOpenChanged));

    public static readonly AdamantiumProperty PrintDocumentProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PrintDocument), typeof(IPrintDocument), typeof(WebView), new PropertyMetadata(null));

    public static readonly AdamantiumProperty OpenPrintPageCommandProperty = PrintPageCommand(nameof(OpenPrintPageCommand));
    public static readonly AdamantiumProperty ClosePrintPageCommandProperty = PrintPageCommand(nameof(ClosePrintPageCommand));
    public static readonly AdamantiumProperty PrintFromPageCommandProperty = PrintPageCommand(nameof(PrintFromPageCommand));

    /// <summary>The view model's print, run with the print page's <see cref="PrintRequest"/> - to hand to its print
    /// service. The view prints nothing itself; without one there is no print page, and Ctrl+P goes on to the page.
    /// </summary>
    public ICommand PrintCommand
    {
        get => GetValue<ICommand>(PrintCommandProperty);
        set => SetValue(PrintCommandProperty, value);
    }

    /// <summary>The system's printers the print page offers - the print service's; only the PDF file without.</summary>
    public IPrintPlatform PrintPlatform
    {
        get => GetValue<IPrintPlatform>(PrintPlatformProperty);
        set => SetValue(PrintPlatformProperty, value);
    }

    /// <summary>Whether the print page shows in place of the page. It opens only on a page there to print, with a
    /// <see cref="PrintCommand"/>; while it is open the page takes no input.</summary>
    public bool IsPrintPageOpen
    {
        get => GetValue<bool>(IsPrintPageOpenProperty);
        set => SetValue(IsPrintPageOpenProperty, value);
    }

    /// <summary>What the print page prints and previews: the page laid out by the browser on the sheet chosen, made as
    /// the print page opens; null while it is closed.</summary>
    public IPrintDocument PrintDocument
    {
        get => GetValue<IPrintDocument>(PrintDocumentProperty);
        private set => SetReadOnlyValue(PrintDocumentProperty, value);
    }

    /// <summary>Opens the print page, as Ctrl+P does.</summary>
    public ICommand OpenPrintPageCommand => GetValue<ICommand>(OpenPrintPageCommandProperty);

    /// <summary>Closes the print page.</summary>
    public ICommand ClosePrintPageCommand => GetValue<ICommand>(ClosePrintPageCommandProperty);

    /// <summary>The print page's "Print": hands its <see cref="PrintRequest"/> to <see cref="PrintCommand"/>, with a
    /// copy of the page of its own to print.</summary>
    public ICommand PrintFromPageCommand => GetValue<ICommand>(PrintFromPageCommandProperty);

    private bool CanOpenPrintPage => PrintCommand != null && browser != null;

    private static AdamantiumProperty PrintPageCommand(string name) =>
        AdamantiumProperty.RegisterReadOnly(name, typeof(ICommand), typeof(WebView), new PropertyMetadata(null));

    private void MakePrintCommands()
    {
        SetReadOnlyValue(OpenPrintPageCommandProperty,
            new AdamantiumCommand(() => SetCurrentValue(IsPrintPageOpenProperty, true)));
        SetReadOnlyValue(ClosePrintPageCommandProperty,
            new AdamantiumCommand(() => SetCurrentValue(IsPrintPageOpenProperty, false)));
        SetReadOnlyValue(PrintFromPageCommandProperty,
            new AdamantiumAsyncCommand<object>((request, _) => PrintFromPageAsync(request), allowsConcurrentRuns: true));
    }

    // A view that does not print leaves window.print() to the browser, as it was before the page was asked.
    void IWebViewBrowserView.PrintAsked(WebViewBrowser from)
    {
        if (!ReferenceEquals(browser, from))
        {
            return;
        }

        if (CanOpenPrintPage)
        {
            SetCurrentValue(IsPrintPageOpenProperty, true);
            return;
        }

        _ = from.EvaluateAsync("window.adamantium&&window.adamantium.__print&&window.adamantium.__print()")
            .ContinueWith(static evaluated => _ = evaluated.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }

    // Ctrl+P opens the print page; a view that does not print lets it go on to the page.
    private bool PrintsByKey(KeyEventArgs e)
    {
        var control = (e.Modifiers & (InputModifiers.LeftControl | InputModifiers.RightControl)) != 0;
        var shift = (e.Modifiers & (InputModifiers.LeftShift | InputModifiers.RightShift)) != 0;
        var alt = (e.Modifiers & (InputModifiers.LeftAlt | InputModifiers.RightAlt)) != 0;
        if (e.Key != Key.P || !control || shift || alt || !CanOpenPrintPage)
        {
            return false;
        }

        SetCurrentValue(IsPrintPageOpenProperty, true);
        return true;
    }

    private static void OnPrintPageOpenChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is WebView view)
        {
            view.OnPrintPageOpenChanged(e.NewValue is true);
        }
    }

    private void OnPrintPageOpenChanged(bool open)
    {
        if (!open)
        {
            PrintDocument = null;
            Focus();
            return;
        }

        if (!CanOpenPrintPage)
        {
            SetCurrentValue(IsPrintPageOpenProperty, false);
            return;
        }

        PrintDocument = new WebPrintDocument(browser, Title);
    }

    // Esc closes the print page from the page, and from the view itself while the page is first laid out and has not
    // taken the keyboard yet.
    private bool ClosesPrintPageByKey(KeyEventArgs e)
    {
        const InputModifiers held = InputModifiers.LeftControl | InputModifiers.RightControl | InputModifiers.LeftShift |
                                    InputModifiers.RightShift | InputModifiers.LeftAlt | InputModifiers.RightAlt;
        if (!IsPrintPageOpen || e.Key != Key.Escape || (e.Modifiers & held) != 0)
        {
            return false;
        }

        ClosePrintPageCommand.Execute(null);
        return true;
    }

    // Each job a copy of the page of its own, read by nothing else - not the preview, nor another job.
    private async Task PrintFromPageAsync(object request)
    {
        if (request is not PrintRequest asked || PrintCommand is not { } print ||
            asked.Document is not WebPrintDocument shown)
        {
            return;
        }

        var printed = asked with { Document = shown.Copy() };
        if (print is IAsyncCommand running)
        {
            await running.ExecuteAsync(printed);
        }
        else if (print.CanExecute(printed))
        {
            print.Execute(printed);
        }
    }
}
