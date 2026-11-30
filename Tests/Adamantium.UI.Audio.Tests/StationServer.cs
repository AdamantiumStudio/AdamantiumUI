using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Adamantium.UI.Audio.Tests;

/// <summary>A station on this computer, as Icecast sends one: over HTTP, the sandbox's MP3 again and again, with ICY's
/// titles every <see cref="Interval"/> bytes where asked for them. It may drop the first connections after so many bytes,
/// refuse every one, send AAC, or answer and send nothing. No network beyond this computer.</summary>
internal sealed class StationServer : IDisposable
{
    private static readonly byte[] Mp3 = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Sounds", "low-drone.mp3"));

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopping = new();
    private readonly List<TcpClient> _clients = [];

    public StationServer()
    {
        _listener.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/stream");
        _ = AcceptAsync();
    }

    public Uri Address { get; }

    public int Interval { get; init; } = 4000;

    public string Name { get; init; } = "Test Radio";

    public string Title { get; init; } = "Artist - Song";

    public string ContentType { get; init; } = "audio/mpeg";

    /// <summary>Of each of the first <see cref="Drops"/> connections, the bytes sent before it is closed.</summary>
    public long DropAfter { get; init; } = long.MaxValue;

    public int Drops { get; init; }

    /// <summary>Every connection from now on is closed at once, as of a station gone away.</summary>
    public bool Refuses { get; set; }

    /// <summary>It answers the connections from now on, and sends no sound: a player waits.</summary>
    public bool SendsNothing { get; set; }

    public void Dispose()
    {
        _stopping.Cancel();
        _listener.Stop();
        lock (_clients)
        {
            foreach (var client in _clients)
            {
                client.Dispose();
            }
        }
    }

    private async Task AcceptAsync()
    {
        var connection = 0;
        while (!_stopping.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stopping.Token);
            }
            catch (Exception)
            {
                return;
            }

            lock (_clients)
            {
                _clients.Add(client);
            }

            _ = SendAsync(client, ++connection);
        }
    }

    private async Task SendAsync(TcpClient client, int connection)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var request = await ReadRequestAsync(stream);
                if (Refuses)
                {
                    return;
                }

                var withTitles = request.Contains("icy-metadata: 1", StringComparison.OrdinalIgnoreCase);
                var headers = $"HTTP/1.1 200 OK\r\nContent-Type: {ContentType}\r\nicy-name: {Name}\r\nicy-br: 128\r\n" +
                    (withTitles ? $"icy-metaint: {Interval}\r\n" : "") + "Connection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), _stopping.Token);
                if (SendsNothing)
                {
                    await Task.Delay(Timeout.Infinite, _stopping.Token);
                }

                await SendSoundAsync(stream, withTitles, connection <= Drops ? DropAfter : long.MaxValue);
            }
            catch (Exception)
            {
                // The player went away, or the station was stopped.
            }
        }
    }

    // The file again and again, the title after every interval's bytes, until the limit or the end of the test.
    private async Task SendSoundAsync(NetworkStream stream, bool withTitles, long limit)
    {
        long sent = 0;
        var untilText = Interval;
        var at = 0;
        while (sent < limit && !_stopping.IsCancellationRequested)
        {
            var run = (int)Math.Min(Math.Min(Mp3.Length - at, withTitles ? untilText : int.MaxValue), limit - sent);
            await stream.WriteAsync(Mp3.AsMemory(at, run), _stopping.Token);
            sent += run;
            at = (at + run) % Mp3.Length;
            untilText -= run;
            if (withTitles && untilText == 0)
            {
                var text = Encoding.UTF8.GetBytes($"StreamTitle='{Title}';");
                var blocks = (text.Length + 15) / 16;
                var block = new byte[1 + blocks * 16];
                block[0] = (byte)blocks;
                text.CopyTo(block, 1);
                await stream.WriteAsync(block, _stopping.Token);
                untilText = Interval;
            }
        }
    }

    private async Task<string> ReadRequestAsync(NetworkStream stream)
    {
        var request = new StringBuilder();
        var buffer = new byte[1024];
        while (!request.ToString().Contains("\r\n\r\n"))
        {
            var read = await stream.ReadAsync(buffer, _stopping.Token);
            if (read == 0)
            {
                break;
            }

            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        return request.ToString();
    }
}
