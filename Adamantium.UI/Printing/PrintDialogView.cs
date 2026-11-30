using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Printing;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Printing;

/// <summary>The print dialog's view: the <see cref="PrintDialog"/> control, given what its view model was opened with,
/// and telling it how the dialog was left.</summary>
internal sealed class PrintDialogView : Border
{
    private readonly PrintDialog _dialog = new();
    private PrintDialogViewModel _model;

    public PrintDialogView()
    {
        Name = "PrintDialogView";
        Child = _dialog;
        _dialog.Print += (_, settings) => _model?.Print(settings);
        _dialog.Canceled += (_, _) => _model?.Cancel();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>The control the view holds.</summary>
    internal PrintDialog Dialog => _dialog;

    private void OnDataContextChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        _model = DataContext as PrintDialogViewModel;
        if (_model is not { } model)
        {
            return;
        }

        // On the loop, which owns the tree: the dialog's window is made on the thread pumping the system's messages, and
        // the questions its platform starts here would answer - showing and hiding rows - there.
        LoopSignal.RunOnLoop(() =>
        {
            if (!ReferenceEquals(model, _model))
            {
                return;
            }

            _dialog.CurrentPage = model.CurrentPage;
            _dialog.Document = model.Document;
            _dialog.Platform = model.Platform;
        });
    }
}
