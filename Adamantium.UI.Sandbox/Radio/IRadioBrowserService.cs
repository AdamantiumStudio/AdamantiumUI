using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Audio;

namespace Adamantium.UI.Sandbox.Radio;

/// <summary>Radio Browser (radio-browser.info), the open directory of internet radio stations: what a station catalog
/// lists. It needs no key.</summary>
public interface IRadioBrowserService
{
    /// <summary>The stations whose name has <paramref name="name"/>, of the country, in the formats - the most listened
    /// first; any where a filter is null or empty. Those whose stream was found broken are left out.</summary>
    /// <param name="countryCode">Two letters, as "DE"; null for any.</param>
    /// <param name="codecs">As the directory names them: "MP3", "OGG"; none for any.</param>
    Task<IReadOnlyList<RadioStation>> SearchAsync(string name, string countryCode, IReadOnlyCollection<string> codecs,
        CancellationToken cancellation);

    /// <summary>The countries with the most stations, by name, each with its two-letter code.</summary>
    Task<IReadOnlyDictionary<string, string>> CountriesAsync(CancellationToken cancellation);
}
