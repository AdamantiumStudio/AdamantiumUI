using System.ComponentModel;
using Adamantium.Core.Collections;

namespace Adamantium.UITests;

// A record that tells when it is opened or shut - by the application, as a debugger opens the value it shows - and counts
// how many times it was told.
internal sealed class ToldExpandedRow : INotifyPropertyChanged
{
    private bool _isExpanded;

    public event PropertyChangedEventHandler PropertyChanged;

    public string Name { get; init; }

    public TrackingCollection<ToldExpandedRow> Children { get; } = [];

    public int TimesSet { get; private set; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
                return;

            _isExpanded = value;
            TimesSet++;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
        }
    }
}
