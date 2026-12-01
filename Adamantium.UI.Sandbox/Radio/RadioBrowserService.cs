using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Audio;

namespace Adamantium.UI.Sandbox.Radio;

/// <summary>Radio Browser over its JSON API, through one of its mirrors. The API takes one codec a search, and a catalog
/// asks for several: each is searched, and the stations merged.</summary>
internal sealed class RadioBrowserService : IRadioBrowserService, IDisposable
{
    private const string Api = "https://de1.api.radio-browser.info/json/";
    private const int Listed = 100;
    private const int CountriesListed = 60;

    private readonly HttpClient _http = new() { BaseAddress = new Uri(Api), Timeout = TimeSpan.FromSeconds(15) };

    public RadioBrowserService()
    {
        // A name of the client of its own, as the API asks; nothing of whoever uses it.
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AdamantiumSandbox/1.0");
    }

    // One search a format - the API takes one codec a search -, merged by how much each is listened to.
    public async Task<IReadOnlyList<RadioStation>> SearchAsync(string name, string countryCode,
        IReadOnlyCollection<string> codecs, CancellationToken cancellation)
    {
        var query = $"stations/search?hidebroken=true&order=clickcount&reverse=true&limit={Listed}" +
                    $"&name={Uri.EscapeDataString(name ?? string.Empty)}" +
                    (string.IsNullOrEmpty(countryCode) ? string.Empty : $"&countrycode={Uri.EscapeDataString(countryCode)}");
        var searches = codecs is { Count: > 0 }
            ? codecs.Select(codec => FoundAsync($"{query}&codec={Uri.EscapeDataString(codec)}", cancellation)).ToArray()
            : [FoundAsync(query, cancellation)];
        var found = await Task.WhenAll(searches).ConfigureAwait(false);

        return found.SelectMany(stations => stations)
            .OrderByDescending(listened => listened.Clicks)
            .Take(Listed)
            .Select(listened => listened.Station)
            .ToList();
    }

    private async Task<List<ListenedStation>> FoundAsync(string query, CancellationToken cancellation)
    {
        await using var stream = await _http.GetStreamAsync(query, cancellation).ConfigureAwait(false);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellation).ConfigureAwait(false);

        var stations = new List<ListenedStation>();
        foreach (var entry in json.RootElement.EnumerateArray())
        {
            var address = Text(entry, "url_resolved") ?? Text(entry, "url");
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                continue;
            }

            var station = new RadioStation(Text(entry, "name")?.Trim(), uri)
            {
                Codec = Text(entry, "codec"),
                Kilobits = Number(entry, "bitrate"),
                Country = Text(entry, "countrycode"),
                Genres = string.Join(", ", (Text(entry, "tags") ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
            };
            stations.Add(new ListenedStation(station, Number(entry, "clickcount")));
        }

        return stations;
    }

    public async Task<IReadOnlyDictionary<string, string>> CountriesAsync(CancellationToken cancellation)
    {
        await using var stream = await _http
            .GetStreamAsync($"countries?order=stationcount&reverse=true&limit={CountriesListed}", cancellation)
            .ConfigureAwait(false);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellation).ConfigureAwait(false);

        var countries = new SortedDictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var entry in json.RootElement.EnumerateArray())
        {
            if (Text(entry, "name") is { Length: > 0 } name && Text(entry, "iso_3166_1") is { Length: 2 } code)
            {
                countries[name] = code;
            }
        }

        return countries;
    }

    public void Dispose() => _http.Dispose();

    private static string Text(JsonElement entry, string property) =>
        entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static int Number(JsonElement entry, string property) =>
        entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var number)
            ? number
            : 0;
}
