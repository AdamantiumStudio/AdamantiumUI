using System;
using System.ComponentModel;

namespace Adamantium.UITests;

/// <summary>A model reached through its own Settings, running a given change while its name is read.</summary>
internal sealed class NameChangedWhileReadModel : INotifyPropertyChanged
{
    private string _name = "A";
    private Action _whileRead;

    public NameChangedWhileReadModel Settings => this;

    public string Name
    {
        get
        {
            var read = _name;
            var change = _whileRead;
            _whileRead = null;
            change?.Invoke();
            return read;
        }
        set
        {
            _name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
    }

    /// <summary>Runs <paramref name="change"/> during the next read of <see cref="Name"/>.</summary>
    public void ChangeWhileRead(Action change) => _whileRead = change;

    public event PropertyChangedEventHandler PropertyChanged;
}
