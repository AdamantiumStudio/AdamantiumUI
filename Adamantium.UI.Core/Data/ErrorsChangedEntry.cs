using System.ComponentModel;

namespace Adamantium.UI.Core.Data;

/// <summary>A source's <c>ErrorsChanged</c>, fanned out to the bindings that watch it.</summary>
internal sealed class ErrorsChangedEntry : SharedSourceEntry
{
    private readonly INotifyDataErrorInfo _source;

    public ErrorsChangedEntry(INotifyDataErrorInfo source)
    {
        _source = source;
        source.ErrorsChanged += OnErrorsChanged;
    }

    public override void Detach() => _source.ErrorsChanged -= OnErrorsChanged;

    private void OnErrorsChanged(object sender, DataErrorsChangedEventArgs e) =>
        Fire(sender, e, static (binding, s, args) => binding.OnSourceErrorsChanged(s, args));
}
