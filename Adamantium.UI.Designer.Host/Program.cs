using System.Globalization;
using Adamantium.Graphics.Effects;

namespace Adamantium.UI.Designer.Host;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "serve")
            return DesignerHost.Run();

        if (args.Length >= 3 && args[0] == "render")
            return RenderToFile(args);

        if (args.Length >= 4 && args[0] == "hittest")
            return HitTestToConsole(args);

        if (args.Length >= 5 && args[0] == "select")
            return SelectToFile(args);

        if (args.Length >= 5 && args[0] == "hover")
            return HoverToFile(args);

        if (args.Length >= 6 && args[0] == "scroll")
            return ScrollToFile(args);

        if (args.Length >= 4 && args[0] == "play")
            return PlayToFile(args);

        Console.Error.WriteLine(
            "usage:\n" +
            "  host serve                                    long-running JSON/stdio protocol (live preview)\n" +
            "  host render <file.auml> <out.png> [scale]     one-shot render at the window's design size x scale\n" +
            "  host hittest <file.auml> <x> <y>              render then map a design-space point to its markup line/col\n" +
            "  host select <file.auml> <out.bgra> <x> <y>    render, select the element at the point (framework frame), write it\n" +
            "  host hover <file.auml> <out.bgra> <x> <y>     render, hover the element at the point (framework frame), write it\n" +
            "  host scroll <file.auml> <out.bgra> <x> <y> <delta>  render, turn the wheel at the point (120 a notch, up), write it\n" +
            "  host play <file.auml> <out.bgra> <seconds>    render live, stream frames as the client does for that long, write the last");
        return 2;
    }

    private static PreviewRequest ReadPreview(string aumlPath, string outPath, double scale) =>
        new() { Text = File.ReadAllText(aumlPath), SourcePath = aumlPath, OutPath = outPath, Scale = scale };

    private static int RenderToFile(string[] args)
    {
        var aumlPath = args[1];
        var outPath = args[2];
        var scale = args.Length > 3 ? double.Parse(args[3], CultureInfo.InvariantCulture) : 1.0;

        using var session = new DesignerSession();
        var result = session.Render(ReadPreview(aumlPath, outPath, scale));

        foreach (var d in result.Diagnostics ?? Enumerable.Empty<string>())
            Console.Error.WriteLine($"[auml] {d}");

        if (!result.Success)
        {
            Console.Error.WriteLine($"[auml] {result.Error}");
            return 1;
        }

        Console.Error.WriteLine($"[auml] wrote {outPath} ({result.Width}x{result.Height})");
        return 0;
    }

    // Headless check for the designer hit-test (go-to-source / hover frame): render the file, then map a
    // design-space point to its authored element's markup line/column + rect.
    private static int HitTestToConsole(string[] args)
    {
        var aumlPath = args[1];
        var x = double.Parse(args[2], CultureInfo.InvariantCulture);
        var y = double.Parse(args[3], CultureInfo.InvariantCulture);

        using var session = new DesignerSession();
        var tmp = Path.Combine(Path.GetTempPath(), "auml-hittest.png");
        var result = session.Render(ReadPreview(aumlPath, tmp, 1.0));
        if (!result.Success)
        {
            Console.Error.WriteLine($"[auml] render failed: {result.Error}");
            return 1;
        }

        var hit = session.HitTest(x, y);
        if (!hit.IsFound)
            Console.Error.WriteLine($"[auml] hittest ({x},{y}): nothing authored there");
        else
            Console.Error.WriteLine($"[auml] hittest ({x},{y}): {hit.File ?? "this file"} line {hit.Line} col {hit.Position} rect [{hit.X},{hit.Y} {hit.Width}x{hit.Height}]");
        return 0;
    }

    // Headless check for the designer selection: render the file (establishes the live session), then select the
    // authored element at a design-space point - the framework draws the selection frame via the window's AdornerLayer
    // - and write the resulting raw BGRA frame.
    private static int SelectToFile(string[] args)
    {
        var aumlPath = args[1];
        var outPath = args[2];
        var x = double.Parse(args[3], CultureInfo.InvariantCulture);
        var y = double.Parse(args[4], CultureInfo.InvariantCulture);

        using var session = new DesignerSession();
        var tmp = Path.Combine(Path.GetTempPath(), "auml-select-base.bgra");
        var baseResult = session.Render(ReadPreview(aumlPath, tmp, 1.0));
        if (!baseResult.Success)
        {
            Console.Error.WriteLine($"[auml] render failed: {baseResult.Error}");
            return 1;
        }

        var result = session.SelectAt(x, y, outPath);
        if (!result.Success)
        {
            Console.Error.WriteLine($"[auml] select failed: {result.Error}");
            return 1;
        }

        if (!result.Hit.IsFound)
            Console.Error.WriteLine($"[auml] select ({x},{y}): nothing authored there (cleared); wrote {outPath} ({result.Width}x{result.Height})");
        else
            Console.Error.WriteLine($"[auml] select ({x},{y}): {result.Hit.File ?? "this file"} line {result.Hit.Line} col {result.Hit.Position}; wrote {outPath} ({result.Width}x{result.Height})");
        return 0;
    }

    // Headless check for the designer hover frame: render the file, then hover the authored element at a design-space
    // point - the framework draws the thin hover frame via the window's AdornerLayer - and write the raw BGRA frame.
    private static int HoverToFile(string[] args)
    {
        var aumlPath = args[1];
        var outPath = args[2];
        var x = double.Parse(args[3], CultureInfo.InvariantCulture);
        var y = double.Parse(args[4], CultureInfo.InvariantCulture);

        using var session = new DesignerSession();
        var tmp = Path.Combine(Path.GetTempPath(), "auml-hover-base.bgra");
        var baseResult = session.Render(ReadPreview(aumlPath, tmp, 1.0));
        if (!baseResult.Success)
        {
            Console.Error.WriteLine($"[auml] render failed: {baseResult.Error}");
            return 1;
        }

        var result = session.Hover(x, y, outPath);
        if (!result.Success)
        {
            Console.Error.WriteLine($"[auml] hover failed: {result.Error}");
            return 1;
        }
        Console.Error.WriteLine($"[auml] hover ({x},{y}): wrote {outPath} ({result.Width}x{result.Height})");
        return 0;
    }

    // Headless check for the designer wheel: render the file, turn the wheel at a design-space point, play the smooth
    // scroll out as the client streams it, and write the raw BGRA frame it settles on.
    private static int ScrollToFile(string[] args)
    {
        var aumlPath = args[1];
        var outPath = args[2];
        var x = double.Parse(args[3], CultureInfo.InvariantCulture);
        var y = double.Parse(args[4], CultureInfo.InvariantCulture);
        var delta = int.Parse(args[5], CultureInfo.InvariantCulture);

        using var session = new DesignerSession();
        var tmp = Path.Combine(Path.GetTempPath(), "auml-scroll-base.bgra");
        var baseResult = session.Render(ReadPreview(aumlPath, tmp, 1.0));
        if (!baseResult.Success)
        {
            Console.Error.WriteLine($"[auml] render failed: {baseResult.Error}");
            return 1;
        }

        var result = session.ScrollAt(x, y, delta, false, outPath);
        if (result.Success && !result.Handled)
        {
            Console.Error.WriteLine($"[auml] scroll ({x},{y}): nothing there takes the wheel");
            return 1;
        }

        for (var frame = 0; result.Success && result.Animating && frame < 600; frame++)
        {
            result = session.RenderNextFrame(outPath);
        }

        if (!result.Success)
        {
            Console.Error.WriteLine($"[auml] scroll failed: {result.Error}");
            return 1;
        }
        Console.Error.WriteLine($"[auml] scroll ({x},{y}) by {delta}: wrote {outPath} ({result.Width}x{result.Height})");
        return 0;
    }

    // Headless check for the live preview: render live, then stream frames at the client's pace for a while - what runs
    // by the clock (a clock's hands and figures) should have moved in the frame written last.
    private static int PlayToFile(string[] args)
    {
        var aumlPath = args[1];
        var outPath = args[2];
        var seconds = double.Parse(args[3], CultureInfo.InvariantCulture);

        using var session = new DesignerSession();
        var result = session.Render(new PreviewRequest
        {
            Text = File.ReadAllText(aumlPath), SourcePath = aumlPath, OutPath = outPath, Live = true
        });
        var frames = 0;
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (result.Success && result.Animating && DateTime.UtcNow < until)
        {
            Thread.Sleep(16);
            result = session.RenderNextFrame(outPath);
            frames++;
        }

        if (!result.Success)
        {
            Console.Error.WriteLine($"[auml] play failed: {result.Error}");
            return 1;
        }
        Console.Error.WriteLine($"[auml] play: {frames} frames, animating {result.Animating}; wrote {outPath} ({result.Width}x{result.Height})");
        return 0;
    }
}
