using System.Collections.Generic;
using System.Collections.Specialized;

namespace Adamantium.XamlTests;

/// <summary>A view-model's list that counts who listens to it: a view that let it go listens no more.</summary>
internal sealed class ListenedList : List<object>, INotifyCollectionChanged
{
    private NotifyCollectionChangedEventHandler _changed;

    public int Listeners { get; private set; }

    public event NotifyCollectionChangedEventHandler CollectionChanged
    {
        add
        {
            _changed += value;
            Listeners++;
        }
        remove
        {
            _changed -= value;
            Listeners--;
        }
    }

    public void Tell() => _changed?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
}
