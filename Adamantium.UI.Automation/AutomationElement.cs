using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Automation;

/// <summary>A handle on an element: the selector path that finds it, looked up afresh on every use, so it works the
/// same in the process and through a pipe and never keeps a control alive.</summary>
public sealed class AutomationElement
{
    private static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan WaitStep = TimeSpan.FromMilliseconds(20);

    private readonly AutomationSession _session;
    private readonly IReadOnlyList<By> _path;

    internal AutomationElement(AutomationSession session, IReadOnlyList<By> path)
    {
        _session = session;
        _path = path;
    }

    /// <summary>The selector path that finds this element.</summary>
    public string Selector => By.FormatPath(_path);

    /// <summary>The element <paramref name="by"/> finds somewhere below this one.</summary>
    public AutomationElement Find(By by) => new(_session, [.. _path, by]);

    /// <summary>The element <paramref name="by"/> finds among this one's children only.</summary>
    public AutomationElement Child(By by) => new(_session, [.. _path, by.AsChild()]);

    /// <summary>The <paramref name="index"/>-th of the elements this path finds, from 0; -1 for the last.</summary>
    public AutomationElement At(int index) => new(_session, [.. _path.Take(_path.Count - 1), _path[^1].At(index)]);

    /// <summary>The element that holds this one.</summary>
    public AutomationElement Parent() => new(_session, [.. _path, By.Parent]);

    /// <summary>The sibling after this one: the next item of a list, the next button of a row.</summary>
    public AutomationElement Next() => new(_session, [.. _path, By.Next]);

    /// <summary>The sibling before this one.</summary>
    public AutomationElement Previous() => new(_session, [.. _path, By.Previous]);

    public async Task<ElementInfo> GetAsync() => (await RunAsync(AutomationCommand.Get)).Elements[0];

    public async Task<string> NameAsync() => (await GetAsync()).Name;

    /// <summary>The named properties with where each value comes from - every property something has set when none is
    /// named - and the element's bindings, layout and parents.</summary>
    public async Task<ElementDetails> InspectAsync(params string[] properties) =>
        (await _session.RunAsync(new AutomationRequest
        {
            Command = AutomationCommand.Inspect,
            Target = Selector,
            Properties = properties
        })).Details;

    /// <summary>The visual tree under the element with every node's layout, as text; <paramref name="depth"/> 0 for all.</summary>
    public async Task<string> VisualAsync(int depth = 0) =>
        (await _session.RunAsync(new AutomationRequest { Command = AutomationCommand.Visual, Target = Selector, Depth = depth })).Text;

    /// <summary>The automation tree under the element as indented text; <paramref name="depth"/> 0 for all of it.</summary>
    public async Task<string> TreeAsync(int depth = 0) =>
        (await _session.RunAsync(new AutomationRequest { Command = AutomationCommand.Tree, Target = Selector, Depth = depth })).Text;

    /// <summary>Every element the path finds, not only the first.</summary>
    public async Task<IReadOnlyList<ElementInfo>> FindAllAsync() => (await RunAsync(AutomationCommand.Find)).Elements;

    public async Task<bool> ExistsAsync() => (await RunAsync(AutomationCommand.Find)).Elements.Count > 0;

    /// <summary>Waits until the element is there, for <paramref name="timeout"/> at most.</summary>
    public async Task<ElementInfo> WaitForAsync(TimeSpan? timeout = null) =>
        (await _session.RunAsync(new AutomationRequest
        {
            Command = AutomationCommand.WaitFor,
            Target = Selector,
            TimeoutMs = (int)(timeout?.TotalMilliseconds ?? 0)
        })).Elements[0];

    /// <summary>Waits until the element is there and <paramref name="condition"/> holds for it - its value became 40, it
    /// turned on - checking each time the application settles, for <paramref name="timeout"/> at most (ten seconds).</summary>
    /// <exception cref="AutomationException">It did not come to that in time; the message says how it was last seen.</exception>
    public async Task<ElementInfo> WaitUntilAsync(Func<ElementInfo, bool> condition, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultWait;
        var clock = Stopwatch.StartNew();
        ElementInfo last = null;
        while (true)
        {
            var found = await _session.SendAsync(new AutomationRequest { Command = AutomationCommand.Find, Target = Selector });
            last = found.Ok && found.Elements.Count > 0 ? found.Elements[0] : null;
            if (last != null && condition(last))
            {
                return last;
            }

            if (clock.Elapsed > limit)
            {
                throw new AutomationException($"'{Selector}' did not come to what was waited for within " +
                                              $"{limit.TotalSeconds:0.#} s; last seen: {(object)last ?? "not there"}.");
            }

            await _session.WaitForIdleAsync();
            await Task.Delay(WaitStep);
        }
    }

    /// <summary>Checks that the element reads as <paramref name="expected"/> says: each key - <c>name</c>, <c>value</c>,
    /// <c>zoom</c>... or a property of its control - with the text it should show.</summary>
    /// <exception cref="AutomationException">Something differs; the message lists what was expected and what was there.</exception>
    public async Task<ElementDetails> ExpectAsync(params Expectation[] expected)
    {
        var (details, misses) = await CompareAsync(expected);
        return misses.Count == 0
            ? details
            : throw new AutomationException($"{details.Element} does not match:{Environment.NewLine}{string.Join(Environment.NewLine, misses)}");
    }

    /// <summary>Waits until the element is there and reads as <paramref name="expected"/> says, checking each time the
    /// application settles, for <paramref name="timeout"/> at most (ten seconds).</summary>
    /// <exception cref="AutomationException">It did not come to that in time; the message says how it was last seen.</exception>
    public async Task<ElementDetails> WaitUntilAsync(Expectation[] expected, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultWait;
        var clock = Stopwatch.StartNew();
        var last = "it never appeared";
        while (true)
        {
            if (await ExistsAsync())
            {
                var (details, misses) = await CompareAsync(expected);
                if (misses.Count == 0)
                {
                    return details;
                }

                last = $"{details.Element}{Environment.NewLine}{string.Join(Environment.NewLine, misses)}";
            }

            if (clock.Elapsed > limit)
            {
                throw new AutomationException(
                    $"'{Selector}' did not come to that within {limit.TotalSeconds:0.#} s; last seen: {last}");
            }

            await _session.WaitForIdleAsync();
            await Task.Delay(WaitStep);
        }
    }

    /// <summary>Waits until nothing matches the element's selector - a tab closing once its file is saved - checking each
    /// time the application settles, for <paramref name="timeout"/> at most (ten seconds).</summary>
    /// <exception cref="AutomationException">Something still did then; the message lists where.</exception>
    public async Task WaitForAbsentAsync(TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultWait;
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var found = await RunAsync(AutomationCommand.Find);
            if (found.Elements.Count == 0)
            {
                return;
            }

            if (clock.Elapsed > limit)
            {
                throw new AutomationException($"'{Selector}' still matches after {limit.TotalSeconds:0.#} s:" +
                                              Environment.NewLine +
                                              string.Join(Environment.NewLine, found.Elements.Select(element => $"  {element.Path}")));
            }

            await _session.WaitForIdleAsync();
            await Task.Delay(WaitStep);
        }
    }

    /// <summary>Checks that nothing matches the element's selector.</summary>
    /// <exception cref="AutomationException">Something does; the message lists where.</exception>
    public async Task ExpectAbsentAsync()
    {
        var found = await RunAsync(AutomationCommand.Find);
        if (found.Elements.Count > 0)
        {
            throw new AutomationException($"'{Selector}' should match nothing, and matches:{Environment.NewLine}" +
                                          string.Join(Environment.NewLine, found.Elements.Select(element => $"  {element.Path}")));
        }
    }

    private async Task<(ElementDetails Details, List<string> Misses)> CompareAsync(IEnumerable<Expectation> expected)
    {
        var all = expected.ToList();
        var shown = all.Where(expectation => expectation.Key == Expectation.BrightnessKey).ToList();
        var read = all.Where(expectation => expectation.Key != Expectation.BrightnessKey).ToList();
        var details = await InspectAsync([.. read.Select(expectation => expectation.Key).Where(key => !Expectation.IsElementKey(key))]);
        var misses = Expectation.Misses(details, read);
        // The picture is measured last, and only while the rest matches: it costs a frame read back from the window.
        if (shown.Count > 0 && misses.Count == 0)
        {
            var brightness = await BrightnessAsync();
            misses.AddRange(shown.Select(expectation => Expectation.Miss(expectation, brightness)).Where(miss => miss != null));
        }

        return (details, misses);
    }

    // How bright the brightest hundredth of the element's pixels are, as the window's frame has them: a pixel's
    // brightness the mean of its red, green and blue. What is lit reads high however much dark space is round it. NaN
    // while the window has drawn no frame to read - a miss a wait tries again.
    private async Task<double> BrightnessAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), "adam-auto-brightness-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            try
            {
                await ShotAsync(path);
            }
            catch (AutomationException)
            {
                return double.NaN;
            }

            using var image = Adamantium.Imaging.Image.Load(path);
            var pixels = image.GetPixelBuffer(0, 0).GetPixels<byte>();
            Span<int> counts = stackalloc int[256];
            for (var index = 0; index + 3 < pixels.Length; index += 4)
            {
                counts[(pixels[index] + pixels[index + 1] + pixels[index + 2]) / 3]++;
            }

            var brightest = Math.Max(1, pixels.Length / 4 / 100);
            var taken = 0;
            var sum = 0L;
            for (var level = 255; level >= 0 && taken < brightest; level--)
            {
                var take = Math.Min(counts[level], brightest - taken);
                taken += take;
                sum += (long)take * level;
            }

            return taken == 0 ? 0 : (double)sum / taken;
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>A picture of the element, drawn by the application's renderer and written to <paramref name="path"/> as
    /// PNG - to look at, and what the <c>brightness</c> expectation measures; never compared pixel by pixel. Not in a
    /// headless session, which draws nothing.</summary>
    public async Task<string> ShotAsync(string path) => (await RunAsync(AutomationCommand.Shot, path)).Text;

    public Task InvokeAsync() => RunAsync(AutomationCommand.Invoke);

    public Task ToggleAsync() => RunAsync(AutomationCommand.Toggle);

    /// <summary>Makes it the one selected item of its container.</summary>
    public Task SelectAsync() => RunAsync(AutomationCommand.Select);

    /// <summary>Adds it to what its container has selected, leaving the rest - where the container selects many.</summary>
    public Task AddToSelectionAsync() => RunAsync(AutomationCommand.AddToSelection);

    /// <summary>Takes it out of what its container has selected, leaving the rest.</summary>
    public Task RemoveFromSelectionAsync() => RunAsync(AutomationCommand.RemoveFromSelection);

    /// <summary>Writes its text, or its number in the invariant culture.</summary>
    public Task SetValueAsync(string value) => RunAsync(AutomationCommand.SetValue, value);

    /// <summary>Puts the caret in its text at <paramref name="line"/> and <paramref name="column"/>, both from 1, and
    /// scrolls it there.</summary>
    public Task PlaceCaretAsync(int line, int column = 1) =>
        RunAsync(AutomationCommand.SelectText, string.Create(CultureInfo.InvariantCulture, $"{line}:{column}"));

    /// <summary>Selects its text from one line and column to another, all from 1.</summary>
    public Task SelectTextAsync(int fromLine, int fromColumn, int toLine, int toColumn) =>
        RunAsync(AutomationCommand.SelectText,
            string.Create(CultureInfo.InvariantCulture, $"{fromLine}:{fromColumn}-{toLine}:{toColumn}"));

    /// <summary>Scrolls it to the given percents; null leaves an axis where it is.</summary>
    public Task ScrollToAsync(double? horizontal, double? vertical) =>
        RunAsync(AutomationCommand.Scroll, $"{Percent(horizontal)},{Percent(vertical)}");

    /// <summary>Minimizes, maximizes or restores it, as the title bar's buttons do.</summary>
    public Task SetWindowStateAsync(WindowState state) => RunAsync(AutomationCommand.SetWindowState, state.ToString());

    /// <summary>Closes it, when it is a window.</summary>
    public Task CloseAsync() => RunAsync(AutomationCommand.Close);

    /// <summary>Hides it, when it is a window, which stays open.</summary>
    public Task HideAsync() => RunAsync(AutomationCommand.Hide);

    /// <summary>Shows it again, when it is a hidden window.</summary>
    public Task ShowAsync() => RunAsync(AutomationCommand.Show);

    /// <summary>Opens what it holds: a drop-down's list, a submenu, a branch.</summary>
    public Task ExpandAsync() => RunAsync(AutomationCommand.Expand);

    public Task CollapseAsync() => RunAsync(AutomationCommand.Collapse);

    /// <summary>Scrolls its list until it is in view, making its element if it had none.</summary>
    public Task ScrollIntoViewAsync() => RunAsync(AutomationCommand.ScrollIntoView);

    /// <summary>Moves it by an offset of its own units, without input: a splitter along its axis, a node across its
    /// canvas.</summary>
    public Task MoveByAsync(double dx, double dy) => RunAsync(AutomationCommand.Move, FormattableString.Invariant($"{dx},{dy}"));

    /// <summary>Resizes it to a size in its own units, without input.</summary>
    public Task ResizeAsync(double width, double height) =>
        RunAsync(AutomationCommand.Resize, FormattableString.Invariant($"{width},{height}"));

    /// <summary>Docks it - a pane, a panel - against an edge, into the documents (<see cref="DockPosition.Fill"/>) or out
    /// into a window of its own (<see cref="DockPosition.None"/>); beside <paramref name="beside"/>'s panel when given,
    /// or into it as a tab for Fill.</summary>
    public Task DockAsync(DockPosition position, AutomationElement beside = null) =>
        _session.RunAsync(new AutomationRequest
        {
            Command = AutomationCommand.Dock,
            Target = Selector,
            Value = position.ToString(),
            Properties = beside == null ? null : [beside.Selector]
        });

    /// <summary>Joins it - a socket of a node - to <paramref name="other"/>, as a wire pulled by hand would.</summary>
    public Task ConnectAsync(AutomationElement other) => RunAsync(AutomationCommand.Connect, other.Selector);

    /// <summary>Parts it from <paramref name="other"/>, or from every socket it is joined to when that is null.</summary>
    public Task DisconnectAsync(AutomationElement other = null) => RunAsync(AutomationCommand.Disconnect, other?.Selector);

    /// <summary>Zooms it to <paramref name="percent"/>; 100 shows the content at its own size.</summary>
    public Task ZoomAsync(double percent) => RunAsync(AutomationCommand.Zoom, percent.ToString(CultureInfo.InvariantCulture));

    /// <summary>Drags what it - a view of a plane, a canvas - shows by an offset of its own units, without input.</summary>
    public Task PanAsync(double dx, double dy) => RunAsync(AutomationCommand.Pan, FormattableString.Invariant($"{dx},{dy}"));

    /// <summary>Turns the mouse wheel over its middle by <paramref name="notches"/>, inside the application: positive away
    /// from the user, scrolling up.</summary>
    public Task WheelAsync(int notches) =>
        RunAsync(AutomationCommand.Wheel, notches.ToString(CultureInfo.InvariantCulture));

    /// <summary>Turns the mouse wheel by <paramref name="notches"/> over a point of it, in its own units from its top
    /// left - what zooms to the pointer zooms there.</summary>
    public Task WheelAsync(int notches, double x, double y) =>
        RunAsync(AutomationCommand.Wheel, FormattableString.Invariant($"{notches} {x},{y}"));

    /// <summary>Opens its context menu - its own, or the nearest one above it - as the menu key would, without the mouse.</summary>
    public Task ShowContextMenuAsync() => RunAsync(AutomationCommand.ShowContextMenu);

    /// <summary>Carries it onto <paramref name="target"/> and lets it go there, as a hand would: over the target's middle,
    /// or just before or after it - a row among rows, a column among columns.</summary>
    public Task DropOntoAsync(AutomationElement target, DropSide side = DropSide.Onto) =>
        _session.RunAsync(new AutomationRequest
        {
            Command = AutomationCommand.DropOnto,
            Target = Selector,
            Value = target.Selector,
            Properties = side == DropSide.Onto ? null : [side.ToString()]
        });

    /// <summary>Moves the pointer over its middle, by input simulated inside the application.</summary>
    public Task HoverAsync() => RunAsync(AutomationCommand.Hover);

    /// <summary>Moves the pointer over a point of it, in its own units, by input simulated inside the application.</summary>
    public Task HoverAsync(double x, double y) =>
        RunAsync(AutomationCommand.Hover, FormattableString.Invariant($"{x},{y}"));

    /// <summary>Moves the pointer over the character of its text at <paramref name="line"/> and <paramref name="column"/>,
    /// both from 1, scrolled into view first - as a hand rests it on a word - by input simulated inside the application.
    /// </summary>
    public Task HoverTextAsync(int line, int column = 1) =>
        RunAsync(AutomationCommand.HoverText, string.Create(CultureInfo.InvariantCulture, $"{line}:{column}"));

    /// <summary>A drag across it from one point to another, in its own units, by input simulated inside the application:
    /// with the left button, or with the <paramref name="middle"/> one.</summary>
    public Task DragAsync(double fromX, double fromY, double toX, double toY, bool middle = false) =>
        RunAsync(AutomationCommand.Drag, FormattableString.Invariant($"{fromX},{fromY} {toX},{toY}{(middle ? " middle" : "")}"));

    /// <summary>A finger tapped in its middle, by input simulated inside the application - or, with
    /// <paramref name="throughSystem"/>, handed to the system's own pointer input, which presses whatever is on top of
    /// the desktop there; refused unless that is this element's window.</summary>
    public Task TapAsync(bool throughSystem = false) => ContactAsync(AutomationCommand.Touch, null, [], throughSystem);

    /// <summary>A finger drawn across it from one point to another, in its own units, as <see cref="TapAsync"/> puts it
    /// down.</summary>
    public Task TouchDragAsync(double fromX, double fromY, double toX, double toY, bool throughSystem = false) =>
        ContactAsync(AutomationCommand.Touch, Stroke(fromX, fromY, toX, toY), [], throughSystem);

    /// <summary>A pen tapped in its middle, as <see cref="TapAsync"/> puts a finger there: pressed as hard as
    /// <paramref name="pressure"/> (0 to 1), with its side button held when <paramref name="barrel"/> - the right
    /// button - or upside down when <paramref name="eraser"/>.</summary>
    public Task PenTapAsync(float pressure = 0.5f, bool barrel = false, bool eraser = false, bool throughSystem = false) =>
        ContactAsync(AutomationCommand.Pen, null, PenOptions(pressure, barrel, eraser), throughSystem);

    /// <summary>A pen drawn across it from one point to another, in its own units, as <see cref="PenTapAsync"/> puts it
    /// down.</summary>
    public Task PenDragAsync(double fromX, double fromY, double toX, double toY, float pressure = 0.5f, bool barrel = false,
        bool eraser = false, bool throughSystem = false) =>
        ContactAsync(AutomationCommand.Pen, Stroke(fromX, fromY, toX, toY), PenOptions(pressure, barrel, eraser), throughSystem);

    /// <summary>A pen drawn across it as <see cref="PenDragAsync(double, double, double, double, float, bool, bool, bool)"/>
    /// draws it, pressing from <paramref name="pressureFrom"/> to <paramref name="pressureTo"/> along the stroke.</summary>
    public Task PenDragAsync(double fromX, double fromY, double toX, double toY, float pressureFrom, float pressureTo,
        bool barrel = false, bool eraser = false, bool throughSystem = false) =>
        ContactAsync(AutomationCommand.Pen, Stroke(fromX, fromY, toX, toY),
            [FormattableString.Invariant($"pressure={pressureFrom}..{pressureTo}"), .. PenOptions(barrel, eraser)], throughSystem);

    /// <summary>A finger held still in its middle past the holding time and lifted: a long press, the touch way of a
    /// right click.</summary>
    public Task HoldAsync(bool throughSystem = false) =>
        ContactAsync(AutomationCommand.Touch, null, [AutomationExecutor.HoldGesture], throughSystem);

    /// <summary>A finger held still in its middle past the holding time, then drawn without lifting to the middle of
    /// <paramref name="destination"/> and lifted there: a long press that slides to a choice it opened - a key's
    /// alternates, a list over a key. The destination is found once the hold has started, so it may be one the hold
    /// opened.</summary>
    public Task HoldAndSlideToAsync(AutomationElement destination) =>
        _session.RunAsync(new AutomationRequest
        {
            Command = AutomationCommand.Touch,
            Target = Selector,
            Targets = [destination.Selector],
            Properties = [AutomationExecutor.HoldGesture]
        });

    /// <summary>A pen held still in its middle past the holding time, then drawn to <paramref name="destination"/> and
    /// lifted there, as <see cref="HoldAndSlideToAsync"/> draws a finger.</summary>
    public Task PenHoldAndSlideToAsync(AutomationElement destination, float pressure = 0.5f) =>
        _session.RunAsync(new AutomationRequest
        {
            Command = AutomationCommand.Pen,
            Target = Selector,
            Targets = [destination.Selector],
            Properties = [.. PenOptions(pressure, false, false), AutomationExecutor.HoldGesture]
        });

    /// <summary>A pen held still in its middle past the holding time and lifted, as <see cref="HoldAsync"/> holds a
    /// finger.</summary>
    public Task PenHoldAsync(float pressure = 0.5f, bool throughSystem = false) =>
        ContactAsync(AutomationCommand.Pen, null, [.. PenOptions(pressure, false, false), AutomationExecutor.HoldGesture],
            throughSystem);

    /// <summary>Two fingers either side of its middle drawn until they are <paramref name="scale"/> times as far apart,
    /// turned by <paramref name="rotate"/> degrees and their middle moved by <paramref name="panX"/>,
    /// <paramref name="panY"/> of its own units, as <see cref="TapAsync"/> puts a finger down.</summary>
    public Task PinchAsync(double scale, double rotate = 0, double panX = 0, double panY = 0, bool throughSystem = false) =>
        _session.RunAsync(new AutomationRequest
        {
            Command = AutomationCommand.Pinch,
            Target = Selector,
            Value = scale.ToString(CultureInfo.InvariantCulture),
            Properties =
            [
                FormattableString.Invariant($"rotate={rotate}"),
                FormattableString.Invariant($"pan={panX},{panY}"),
                .. throughSystem ? [AutomationExecutor.SystemInput] : Array.Empty<string>()
            ]
        });

    private Task ContactAsync(AutomationCommand command, string stroke, string[] options, bool throughSystem) =>
        _session.RunAsync(new AutomationRequest
        {
            Command = command,
            Target = Selector,
            Value = stroke,
            Properties = [.. options, .. throughSystem ? [AutomationExecutor.SystemInput] : Array.Empty<string>()]
        });

    private static string Stroke(double fromX, double fromY, double toX, double toY) =>
        FormattableString.Invariant($"{fromX},{fromY} {toX},{toY}");

    private static string[] PenOptions(float pressure, bool barrel, bool eraser) =>
        [FormattableString.Invariant($"pressure={pressure}"), .. PenOptions(barrel, eraser)];

    private static string[] PenOptions(bool barrel, bool eraser) =>
    [
        .. barrel ? ["barrel"] : Array.Empty<string>(),
        .. eraser ? ["eraser"] : Array.Empty<string>()
    ];

    /// <summary>A right click in its middle, by input simulated inside the application.</summary>
    public Task RightClickAsync() => RunAsync(AutomationCommand.RightClick);

    /// <summary>A left click in its middle, by input simulated inside the application; refused if something covers it.</summary>
    public Task ClickAsync() => RunAsync(AutomationCommand.Click);

    /// <summary>A left click at a point of it, in its own units - of a part such as a link in a text, in the units of the
    /// element that holds it -, by input simulated inside the application; refused if something covers it there.</summary>
    public Task ClickAsync(double x, double y) =>
        RunAsync(AutomationCommand.Click, FormattableString.Invariant($"{x},{y}"));

    /// <summary>A left double click in its middle - both clicks at once, well within the system's double-click time -, by
    /// input simulated inside the application; refused if something covers it.</summary>
    public Task DoubleClickAsync() => RunAsync(AutomationCommand.DoubleClick);

    /// <summary>A left double click at a point of it, in its own units as <see cref="ClickAsync(double, double)"/> takes
    /// them - both clicks at once, well within the system's double-click time -, by input simulated inside the
    /// application; refused if something covers it there.</summary>
    public Task DoubleClickAsync(double x, double y) =>
        RunAsync(AutomationCommand.DoubleClick, FormattableString.Invariant($"{x},{y}"));

    /// <summary>Presses <paramref name="keys"/> - chords apart by spaces, <c>Alt</c>, <c>Ctrl+S</c>, <c>Alt H</c> - in
    /// its window, focusing it first if it takes the keyboard; by input simulated inside the application.</summary>
    public Task PressKeysAsync(string keys) => RunAsync(AutomationCommand.Key, keys);

    /// <summary>Focuses it and types <paramref name="text"/>, by input simulated inside the application.</summary>
    public Task TypeAsync(string text) => RunAsync(AutomationCommand.Type, text);

    public override string ToString() => Selector;

    private static string Percent(double? percent) => percent?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private Task<AutomationReply> RunAsync(AutomationCommand command, string value = null) =>
        _session.RunAsync(new AutomationRequest { Command = command, Target = Selector, Value = value });
}
