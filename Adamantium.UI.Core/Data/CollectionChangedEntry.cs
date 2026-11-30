using System.Collections.Specialized;

namespace Adamantium.UI.Core.Data;

/// <summary>A collection's <c>CollectionChanged</c>, fanned out to the bindings whose path indexes it.</summary>
internal sealed class CollectionChangedEntry : SharedSourceEntry
{
    private readonly INotifyCollectionChanged _items;

    public CollectionChangedEntry(INotifyCollectionChanged items)
    {
        _items = items;
        items.CollectionChanged += OnItemsChanged;
    }

    public override void Detach() => _items.CollectionChanged -= OnItemsChanged;

    private void OnItemsChanged(object sender, NotifyCollectionChangedEventArgs e) =>
        Fire(sender, e, static (binding, s, args) => binding.OnItemsChanged(s, args));
}
