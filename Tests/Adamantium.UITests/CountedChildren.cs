using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using Adamantium.Core.Collections;

namespace Adamantium.UITests;

/// <summary>A node's children telling how many follow their changes.</summary>
internal sealed class CountedChildren : IEnumerable<SearchedNode>, INotifyCollectionChanged
{
    private readonly TrackingCollection<SearchedNode> _items = [];

    public int Followers { get; private set; }

    public event NotifyCollectionChangedEventHandler CollectionChanged
    {
        add
        {
            _items.CollectionChanged += value;
            Followers++;
        }
        remove
        {
            _items.CollectionChanged -= value;
            Followers--;
        }
    }

    public void Add(SearchedNode node) => _items.Add(node);

    public bool Remove(SearchedNode node) => _items.Remove(node);

    public IEnumerator<SearchedNode> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
