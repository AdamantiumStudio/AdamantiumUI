using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Threading;

namespace Adamantium.UITests;

/// <summary>A source that makes and announces its changes under its SyncRoot, as the engine's TrackingCollection does,
/// and tells whether it was read outside that lock.</summary>
internal sealed class CollectionWithALock : ICollection, INotifyCollectionChanged
{
    private readonly List<object> _items = [];

    public bool ReadOutsideTheLock { get; private set; }

    public object SyncRoot { get; } = new();

    public bool IsSynchronized => true;

    public int Count => _items.Count;

    public event NotifyCollectionChangedEventHandler CollectionChanged;

    public void Add(object item)
    {
        lock (SyncRoot)
        {
            _items.Add(item);
            CollectionChanged?.Invoke(this,
                new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, _items.Count - 1));
        }
    }

    public IEnumerator GetEnumerator()
    {
        ReadOutsideTheLock |= !Monitor.IsEntered(SyncRoot);
        return _items.GetEnumerator();
    }

    public void CopyTo(Array array, int index)
    {
        ReadOutsideTheLock |= !Monitor.IsEntered(SyncRoot);
        ((ICollection)_items).CopyTo(array, index);
    }
}
