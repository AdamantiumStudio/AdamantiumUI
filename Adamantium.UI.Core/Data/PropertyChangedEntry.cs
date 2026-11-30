using System.ComponentModel;

namespace Adamantium.UI.Core.Data;

/// <summary>A source's <c>PropertyChanged</c>, fanned out to the bindings that watch it.</summary>
internal sealed class PropertyChangedEntry : SharedSourceEntry
{
    private readonly INotifyPropertyChanged _source;

    public PropertyChangedEntry(INotifyPropertyChanged source)
    {
        _source = source;
        source.PropertyChanged += OnSourceChanged;
    }

    public override void Detach() => _source.PropertyChanged -= OnSourceChanged;

    private void OnSourceChanged(object sender, PropertyChangedEventArgs e) =>
        Fire(sender, e, static (binding, s, args) => binding.OnSourcePropertyChanged(s, args));
}
