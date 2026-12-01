using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Audio;
using Adamantium.UI.Sandbox.Radio;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>A station directory that finds nothing: the audio page without the network.</summary>
public sealed class NoRadioDirectory : IRadioBrowserService
{
    public Task<IReadOnlyList<RadioStation>> SearchAsync(string name, string countryCode,
        IReadOnlyCollection<string> codecs, CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyList<RadioStation>>([]);

    public Task<IReadOnlyDictionary<string, string>> CountriesAsync(CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
}
