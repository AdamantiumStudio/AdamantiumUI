using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Adamantium.UI.Designer.Host;

/// <summary>
/// Long-running designer host: reads line-delimited JSON requests from stdin and writes line-delimited JSON
/// responses to stdout, reusing a single warm <see cref="DesignerSession"/> across requests. This is what the
/// Rider preview plugin and the Adamantium editor talk to for live, rebuild-free updates.
///
/// Protocol (one JSON object per line):
///   -&gt; {"op":"render","text":"&lt;auml&gt;","scale":1.0,"width":1280,"height":720,"uri":"&lt;optional&gt;","live":true}
///        (width/height are an optional design-size hint; scale (default 1) zooms the render. The window is laid out
///         at its design size and the render target is design × scale. live=true lets animations run.)
///        Also optional: "assembly" - the built assembly of the file's project - with "references", the files of those it
///        loads, from a client that builds the project itself; without them the host looks for the last build.
///        "transparent":true - a root that is no window stands on nothing.
///        "fill":true - a root with no size of its own fills the design size, not shown as large as its content.
///        "movables":true - the answer tells the elements that can be dragged, those a grid or a canvas of the file
///        holds, all in the panel's units, "origin" and "scale" taking them to the design space:
///        "movables":[{"line":..,"column":..,"type":"Button","bounds":[x,y,width,height],"slot":[x,y,width,height],
///        "margin":[left,top,right,bottom],"origin":[x,y],"scale":[x,y],"horizontal":"Left","vertical":"Top",
///        "canvas":false}]
///   &lt;- {"frames":["&lt;path&gt;"],"animating":false,"width":1280,"height":720,"scale":1.0,"diagnostics":[...]}
///        or {"error":"&lt;message&gt;","diagnostics":[...]}; either with "errorLine" and "errorColumn" when the markup has
///        an error with a known place,
///        or {"restart":true} when the previewed project was rebuilt since the host loaded it: the host exits, and the
///        client starts a fresh one and sends the render again. A frame is RAW B8G8R8A8 (width*height*4 bytes, no encode).
///   -&gt; {"op":"frame"}   &lt;- as for render: the next frame, asked for while the previous answer said animating
///   -&gt; {"op":"hittest","x":..,"y":..}  or, for the element the caret is in,  {"op":"hittest","line":..,"column":..}
///   &lt;- {"hit":{"line":..,"column":..,"x":..,"y":..,"width":..,"height":..,"type":"Button","file":..}}
///        (maps a design-space point to the authored element's markup position + rect; for hover / go-to-source. "file"
///         names the markup of an element a nested view built and is absent for one of the previewed file)
///   -&gt; {"op":"select","x":..,"y":..}   &lt;- {"frames":[..],"hit":{..},..}
///        (selects the authored element at the point - the FRAMEWORK draws the selection frame - and returns the
///         updated frame plus the element, for editor caret sync; a miss clears the selection; a click on a tab header
///         also shows that tab, and one on a section's header opens or folds it)
///   -&gt; {"op":"hover","x":..,"y":..}   &lt;- {"frames":[..],..}
///        (the transient hover frame, also drawn by the FRAMEWORK; returns the updated frame. Omit x/y to clear it)
///   -&gt; {"op":"scroll","x":..,"y":..,"delta":..,"horizontal":false}   &lt;- {"frames":[..],"animating":..,"handled":..,..}
///        (turns the wheel at the point - delta 120 a notch, positive up - as the platform does, so the content the design
///         size cuts off can be scrolled to; a smooth scroll answers animating=true and plays through "frame"; when
///         nothing takes the wheel: handled=false and no frame, and the client scrolls its own view)
///   -&gt; {"op":"shutdown"}   (exits the process)
/// </summary>
public static class DesignerHost
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static string _logPath;

    // A render failure must tell the user WHAT broke, not a bare "render failed". Format the exception chain (type +
    // message for the exception and every InnerException), the first stack frames (where it threw), and the path to the
    // full per-PID host log - everything the IDE's error badge needs to be actionable.
    private static string Describe(Exception e)
    {
        var sb = new StringBuilder();
        for (var cur = e; cur != null; cur = cur.InnerException)
        {
            if (sb.Length > 0) sb.Append("\n caused by ");
            sb.Append(cur.GetType().Name).Append(": ").Append(cur.Message);
        }
        if (!string.IsNullOrEmpty(e.StackTrace))
        {
            var frames = e.StackTrace.Split('\n');
            sb.Append('\n');
            for (var i = 0; i < frames.Length && i < 8; i++)
                sb.Append('\n').Append(frames[i].TrimEnd());
        }
        if (_logPath != null)
            sb.Append("\n\nFull host log: ").Append(_logPath);
        return sb.ToString();
    }

    public static int Run()
    {
        // Read/write the protocol as UTF-8 without a BOM so it round-trips cleanly with the plugin.
        TrySetUtf8Console();

        // Keep stdout strictly for the JSON protocol; route any stray engine chatter to stderr so it can't
        // corrupt the stream the plugin parses.
        var protocol = Console.Out;
        Console.SetOut(Console.Error);

        // Also mirror all engine chatter + any crash/exception output to a log file, so a designer failure is
        // diagnosable even when the IDE swallows the host's stderr. The protocol stays on the real stdout (saved above).
        try
        {
            // Per-PID file so a crash + respawn doesn't clobber the failing session's log.
            var logPath = Path.Combine(Path.GetTempPath(), $"adamantium-designer-host-{Environment.ProcessId}.log");
            _logPath = logPath;
            var fileLog = new StreamWriter(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
            var sink = TextWriter.Synchronized(fileLog);
            Console.SetError(sink);
            Console.SetOut(sink);
        }
        catch { /* logging is best-effort; never block the host on it */ }

        DesignerSession session;
        try
        {
            session = new DesignerSession();
        }
        catch (Exception e)
        {
            WriteResponse(protocol, new DesignerResponse { Error = $"init failed: {Describe(e)}" });
            return 1;
        }

        // A folder of this host's own: several clients run one each at the same time.
        var frames = Directory.CreateTempSubdirectory("adamantium-designer-").FullName;
        try
        {
            Serve(session, protocol, frames);
        }
        finally
        {
            session.Dispose();
            Directory.Delete(frames, recursive: true);
        }

        return 0;
    }

    // Answers the requests until the client shuts the host down, closes its end, or needs a fresh host.
    private static void Serve(DesignerSession session, TextWriter protocol, string framesFolder)
    {
        long counter = 0;
        var previousFrames = new List<string>();

        string line;
        while ((line = Console.In.ReadLine()) != null)
        {
            line = line.TrimStart((char)0xFEFF).Trim(); // tolerate a leading BOM / surrounding whitespace
            if (line.Length == 0) continue;

            DesignerRequest request;
            try { request = JsonSerializer.Deserialize<DesignerRequest>(line, JsonOptions); }
            catch (Exception e) { WriteResponse(protocol, new DesignerResponse { Error = $"bad request: {e.Message}" }); continue; }

            // Log everything except the high-frequency streaming "frame" op (would flood the log 60x/s).
            if (request?.Op != "frame")
                Console.Error.WriteLine($"[req] op={request?.Op} scale={request?.Scale} x={request?.X} y={request?.Y}");

            if (request?.Op == "shutdown")
            {
                return;
            }

            if (request?.Op == "render" && session.NeedsRestartFor(request.Project))
            {
                WriteResponse(protocol, new DesignerResponse { Restart = true });
                return;
            }

            // Each frame is a file of its own: the client may still be reading the one before.
            var outPath = Path.Combine(framesFolder, $"preview-{counter++}.bgra");
            WriteResponse(protocol, Answer(session, request, outPath, previousFrames));
        }
    }

    private static DesignerResponse Answer(DesignerSession session, DesignerRequest request, string outPath, List<string> previousFrames)
    {
        try
        {
            return request?.Op switch
            {
                "render" => SendFrame(session.Render(request.ToPreview(outPath)), previousFrames),
                "frame" => SendFrame(session.RenderNextFrame(outPath), previousFrames),
                "hittest" when request.Caret != default => new DesignerResponse { Hit = DesignerHit.From(session.HitTest(request.Caret)) },
                "hittest" => new DesignerResponse { Hit = DesignerHit.From(session.HitTest(request.X ?? 0, request.Y ?? 0)) },
                "select" => SendFrame(session.SelectAt(request.X ?? 0, request.Y ?? 0, outPath), previousFrames),
                "hover" => SendFrame(session.Hover(request.X, request.Y, outPath), previousFrames),
                "scroll" => SendScrolled(session.ScrollAt(request.X ?? 0, request.Y ?? 0, request.Delta ?? 0,
                    request.Horizontal ?? false, outPath), previousFrames),
                _ => new DesignerResponse { Error = $"unknown op '{request?.Op}'" }
            };
        }
        catch (Exception e)
        {
            return new DesignerResponse { Error = Describe(e) };
        }
    }

    private static void TrySetUtf8Console()
    {
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        try { Console.InputEncoding = utf8NoBom; } catch { /* stdin may be redirected */ }
        try { Console.OutputEncoding = utf8NoBom; } catch { /* stdout may be redirected */ }
    }

    // A frame, or why there is none. The client has read the frames of the answer before by now: they are let go.
    private static DesignerResponse SendFrame(RenderResult result, List<string> previousFrames)
    {
        var errorAt = result.FirstErrorAt;
        var response = new DesignerResponse
        {
            Error = result.Error,
            Diagnostics = result.Diagnostics is { Count: > 0 } ? result.Diagnostics : null,
            ErrorLine = errorAt == default ? null : errorAt.Line,
            ErrorColumn = errorAt == default ? null : errorAt.Position
        };
        if (!result.Success)
        {
            return response;
        }

        previousFrames.RemoveAll(TryDelete);
        previousFrames.AddRange(result.Frames);

        response.Frames = result.Frames.ToArray();
        response.Animating = result.Animating;
        response.Width = result.Width;
        response.Height = result.Height;
        response.DesignWidth = result.DesignWidth;
        response.DesignHeight = result.DesignHeight;
        response.Scale = result.Scale;
        response.Hit = DesignerHit.From(result.Hit);
        response.Movables = result.Movables?.Select(DesignerMovable.From).ToArray();
        return response;
    }

    // A frame another program still has open stays listed, and is tried again after the next.
    private static bool TryDelete(string frame)
    {
        try
        {
            File.Delete(frame);
            return true;
        }
        catch (IOException exception)
        {
            Console.Error.WriteLine($"[frames] {frame} could not be deleted: {exception.Message}");
            return false;
        }
    }

    // A wheel nothing took leaves the frame as it is.
    private static DesignerResponse SendScrolled(RenderResult result, List<string> previousFrames)
    {
        if (result.Success && !result.Handled)
        {
            return new DesignerResponse { Frames = [], Handled = false };
        }

        var response = SendFrame(result, previousFrames);
        response.Handled = result.Success ? true : null;
        return response;
    }

    private static void WriteResponse(TextWriter protocol, DesignerResponse response)
    {
        if (response.Error != null) Console.Error.WriteLine($"[resp] ERROR: {response.Error}");
        protocol.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
        protocol.Flush();
    }

}
