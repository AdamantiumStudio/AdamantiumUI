using System.Collections.Generic;
using Adamantium.MVVM;

namespace Adamantium.XamlTests;

/// <summary>What an application keeps of a station catalog's choices, bound two-way, and the countries each search it
/// was asked for read of it.</summary>
internal sealed class CatalogChoices
{
    public CatalogChoices()
    {
        Search = new AdamantiumCommand(() => Searched.Add(Country));
    }

    public string Country { get; set; }

    public AdamantiumCommand Search { get; }

    public List<string> Searched { get; } = [];
}
