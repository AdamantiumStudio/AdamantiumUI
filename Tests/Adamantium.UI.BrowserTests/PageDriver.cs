using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Adamantium.WebGpu.Tests;

namespace Adamantium.UI.BrowserTests;

/// <summary>A page in a browser out of sight, driven as its user would: the mouse, the keys and the fingers are the
/// browser's own (its DevTools protocol), not events made up on the page.</summary>
internal sealed class PageDriver : IDisposable
{
    private const string MoreArguments = "ADAMANTIUM_WEBGPU_TESTS_BROWSER_ARGUMENTS";
    private const int LongestStart = 100;

    private readonly PageBrowser _browser;
    private readonly ClientWebSocket _socket = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _answers = new();
    private readonly SemaphoreSlim _sending = new(1);
    private int _asked;

    private PageDriver(PageBrowser browser) => _browser = browser;

    /// <summary>Opens the browser, as on a screen of <paramref name="scale"/>.</summary>
    public static async Task<PageDriver> OpenAsync(string program, double scale = 1)
    {
        var port = FindFreePort();
        var given = Environment.GetEnvironmentVariable(MoreArguments);
        PageDriver driver;
        try
        {
            Environment.SetEnvironmentVariable(MoreArguments, string.Create(CultureInfo.InvariantCulture,
                $"{given} --remote-debugging-port={port} --window-size=800,700 --force-device-scale-factor={scale}"));
            driver = new PageDriver(PageBrowser.Open(program, "about:blank"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MoreArguments, given);
        }

        try
        {
            await driver._socket.ConnectAsync(await FindPageAsync(port), default);
            _ = driver.ListenAsync();
            await driver.AskAsync("Page.enable");
            return driver;
        }
        catch
        {
            driver.Dispose();
            throw;
        }
    }

    public Task GoAsync(string address) => AskAsync("Page.navigate", new { url = address });

    /// <summary>Has every page opened from now on run a script before its own.</summary>
    public Task RunBeforeEachPageAsync(string source) =>
        AskAsync("Page.addScriptToEvaluateOnNewDocument", new { source });

    /// <summary>Gives the page a size of its own; the scale stays the browser's, as 0 says.</summary>
    public Task SetSizeAsync(int width, int height) => AskAsync("Emulation.setDeviceMetricsOverride",
        new { width, height, deviceScaleFactor = 0, mobile = false });

    /// <summary>What an expression comes to on the page, as text.</summary>
    public async Task<string> EvaluateAsync(string expression)
    {
        var answer = await AskAsync("Runtime.evaluate", new { expression, returnByValue = true });
        if (answer.TryGetProperty("exceptionDetails", out var details))
        {
            throw new InvalidOperationException(details.ToString());
        }

        return answer.GetProperty("result").TryGetProperty("value", out var value) ? value.ToString() : null;
    }

    /// <summary>The part of the page as the screen would show it, a PNG.</summary>
    public async Task<byte[]> TakePictureAsync(double x, double y, double width, double height)
    {
        var answer = await AskAsync("Page.captureScreenshot",
            new { format = "png", clip = new { x, y, width, height, scale = 1 } });
        return answer.GetProperty("data").GetBytesFromBase64();
    }

    public Task MoveMouseAsync(double x, double y, int held = 0) => AskAsync("Input.dispatchMouseEvent",
        new { type = "mouseMoved", x, y, button = held > 0 ? "left" : "none", buttons = held });

    public Task PressMouseAsync(double x, double y, int clicks = 1) => AskAsync("Input.dispatchMouseEvent",
        new { type = "mousePressed", x, y, button = "left", buttons = 1, clickCount = clicks });

    public Task ReleaseMouseAsync(double x, double y, int clicks = 1) => AskAsync("Input.dispatchMouseEvent",
        new { type = "mouseReleased", x, y, button = "left", buttons = 0, clickCount = clicks });

    public async Task ClickAsync(double x, double y)
    {
        await MoveMouseAsync(x, y);
        await PressMouseAsync(x, y);
        await ReleaseMouseAsync(x, y);
    }

    public Task TurnWheelAsync(double x, double y, double down) => AskAsync("Input.dispatchMouseEvent",
        new { type = "mouseWheel", x, y, deltaX = 0, deltaY = down });

    /// <summary>Presses a key and lets it go; <paramref name="text"/> is what it types, if it does.</summary>
    public async Task PressKeyAsync(string code, string key, int number, string text = null,
        PageKeys held = PageKeys.None)
    {
        await PushKeyAsync(code, key, number, text, held);
        await LetKeyGoAsync(code, key, number, held);
    }

    public Task PushKeyAsync(string code, string key, int number, string text = null, PageKeys held = PageKeys.None)
    {
        var type = text == null ? "rawKeyDown" : "keyDown";
        return AskAsync("Input.dispatchKeyEvent",
            new { type, code, key, windowsVirtualKeyCode = number, text = text ?? "", modifiers = (int)held });
    }

    public Task LetKeyGoAsync(string code, string key, int number, PageKeys held = PageKeys.None) =>
        AskAsync("Input.dispatchKeyEvent",
            new { type = "keyUp", code, key, windowsVirtualKeyCode = number, modifiers = (int)held });

    /// <summary>Has an input method put words together, as for Chinese: they are not final yet.</summary>
    public Task ComposeAsync(string text) => AskAsync("Input.imeSetComposition",
        new { text, selectionStart = text.Length, selectionEnd = text.Length });

    /// <summary>Puts text in as an input method does at its end.</summary>
    public Task InsertTextAsync(string text) => AskAsync("Input.insertText", new { text });

    /// <summary>Puts a finger down, has it go to another place in steps and lifts it.</summary>
    public async Task SwipeAsync(double x, double y, double toX, double toY)
    {
        const int steps = 10;
        await TouchAsync("touchStart", x, y);
        for (var step = 1; step <= steps; step++)
        {
            await TouchAsync("touchMove", x + (toX - x) * step / steps, y + (toY - y) * step / steps);
            await Task.Delay(16);
        }

        await AskAsync("Input.dispatchTouchEvent", new { type = "touchEnd", touchPoints = Array.Empty<object>() });
    }

    public void Dispose()
    {
        _socket.Dispose();
        _browser.Dispose();
    }

    private Task TouchAsync(string type, double x, double y) =>
        AskAsync("Input.dispatchTouchEvent", new { type, touchPoints = new[] { new { x, y } } });

    private async Task<JsonElement> AskAsync(string method, object parameters = null)
    {
        var id = Interlocked.Increment(ref _asked);
        var answer = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _answers[id] = answer;
        var text = JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = parameters ?? new { } });
        await _sending.WaitAsync();
        try
        {
            await _socket.SendAsync(text, WebSocketMessageType.Text, true, default);
        }
        finally
        {
            _sending.Release();
        }

        var told = await answer.Task.WaitAsync(TimeSpan.FromSeconds(30));
        if (told.TryGetProperty("error", out var error)) throw new InvalidOperationException($"{method}: {error}");

        return told.GetProperty("result");
    }

    private async Task ListenAsync()
    {
        var buffer = new byte[1 << 16];
        try
        {
            while (true)
            {
                using var message = new MemoryStream();
                ValueWebSocketReceiveResult part;
                do
                {
                    part = await _socket.ReceiveAsync(buffer.AsMemory(), default);
                    message.Write(buffer, 0, part.Count);
                } while (!part.EndOfMessage);

                var told = JsonDocument.Parse(Encoding.UTF8.GetString(message.ToArray())).RootElement;
                if (told.TryGetProperty("id", out var id) && _answers.TryRemove(id.GetInt32(), out var answer))
                {
                    answer.SetResult(told);
                }
            }
        }
        catch (Exception error)
        {
            foreach (var answer in _answers.Values) answer.TrySetException(error);
        }
    }

    private static async Task<Uri> FindPageAsync(int port)
    {
        using var http = new HttpClient();
        for (var attempt = 0;; attempt++)
        {
            try
            {
                using var pages = JsonDocument.Parse(await http.GetStringAsync($"http://127.0.0.1:{port}/json"));
                foreach (var page in pages.RootElement.EnumerateArray())
                {
                    if (page.GetProperty("type").GetString() == "page")
                    {
                        return new Uri(page.GetProperty("webSocketDebuggerUrl").GetString()!);
                    }
                }
            }
            catch (HttpRequestException) when (attempt < LongestStart)
            {
            }

            if (attempt >= LongestStart) throw new TimeoutException("The browser opened no page to drive.");

            await Task.Delay(100);
        }
    }

    private static int FindFreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
