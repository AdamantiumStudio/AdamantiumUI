using Adamantium.Pulsar;

namespace Adamantium.UI.Audio;

/// <summary>A station as a catalog lists it - its name, address, codec, bitrate, country and genres - for a
/// <see cref="StationCatalog"/> to show, and to be added to a player's list as a track (<see cref="ToTrack"/>). Where the
/// stations come from - a directory service, a file - is the application's.</summary>
public sealed class RadioStation
{
    /// <param name="name">As the catalog names it; its address's host where it names it not.</param>
    /// <param name="address">Its stream, over http or https.</param>
    /// <exception cref="ArgumentException">It is no http or https address.</exception>
    public RadioStation(string name, Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("A station is at an http or https address.", nameof(address));
        }

        Name = string.IsNullOrWhiteSpace(name) ? address.Host : name;
        Address = address;
    }

    public string Name { get; }

    public Uri Address { get; }

    /// <summary>As the catalog names it: "MP3", "OGG", "AAC"; null where it does not say.</summary>
    public string Codec { get; init; }

    /// <summary>In kilobits a second, as the catalog says it; 0 where it does not.</summary>
    public int Kilobits { get; init; }

    /// <summary>Its country's two-letter code, as "US"; null where the catalog does not say.</summary>
    public string Country { get; init; }

    /// <summary>Its genres, as the catalog tags it: "jazz, smooth"; null where it does not.</summary>
    public string Genres { get; init; }

    /// <summary>The player plays its stream: MP3, or Ogg - Vorbis or Opus. AAC it does not.</summary>
    public bool IsPlayable => IsPlayableCodec(Codec);

    /// <summary>Whether the player plays a stream of <paramref name="codec"/>, as a catalog names it.</summary>
    public static bool IsPlayableCodec(string codec) =>
        codec is not null && (codec.Equals("MP3", StringComparison.OrdinalIgnoreCase) ||
                              codec.Equals("OGG", StringComparison.OrdinalIgnoreCase) ||
                              codec.Equals("OPUS", StringComparison.OrdinalIgnoreCase) ||
                              codec.Equals("VORBIS", StringComparison.OrdinalIgnoreCase));

    /// <summary>A track of the player's list playing it, named as the catalog names it.</summary>
    public AudioTrack ToTrack() => new(Address, Name);

    public override string ToString() => Name;
}
