using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Automation;

/// <summary>Carries out automation requests inside the application, touching its trees only on the loop thread: the one
/// implementation behind the headless driver and the agent. Every action waits for the application to settle.</summary>
public sealed class AutomationExecutor
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan WaitStep = TimeSpan.FromMilliseconds(20);

    private const int ClosestShown = 5;

    // The option of a touch or pen command that hands the contact to the system instead of the application.
    internal const string SystemInput = "os";

    // The option of a touch or pen tap held past the holding time before it lifts: a long press.
    internal const string HoldGesture = "hold";

    private static readonly TimeSpan HoldMargin = TimeSpan.FromMilliseconds(150);

    private static readonly TimeSpan HoldConfirmation = TimeSpan.FromSeconds(5);

    private const int MostFingers = 10;
    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    private readonly IAutomationHost _host;

    public AutomationExecutor(IAutomationHost host)
    {
        _host = host;
    }

    public async Task<AutomationReply> ExecuteAsync(AutomationRequest request)
    {
        var reply = await RunAsync(request);
        reply.Mark = ErrorJournal.Mark();
        return reply;
    }

    /// <summary>The system's pointer answers again, where the last gesture made inside the application left a simulated
    /// one standing in for it: the client driving the application has gone, a hand may take over.</summary>
    public Task GiveBackPointerAsync() => _host.RunOnLoopAsync(() =>
    {
        SimulatedPointer.GiveBack();
        return true;
    }, DefaultTimeout);

    private async Task<AutomationReply> RunAsync(AutomationRequest request)
    {
        var timeout = request.TimeoutMs > 0 ? TimeSpan.FromMilliseconds(request.TimeoutMs) : DefaultTimeout;
        try
        {
            switch (request.Command)
            {
                case AutomationCommand.WaitIdle:
                    return await IdleAndHealthyAsync(request, timeout);
                case AutomationCommand.WaitFor:
                    return await WaitForAsync(request.Target, timeout);
                case AutomationCommand.WaitStarted:
                    return await WaitStartedAsync(timeout);
                case AutomationCommand.Shutdown:
                    await _host.ShutdownAsync();
                    return AutomationReply.Done();
                case AutomationCommand.Mark:
                    return AutomationReply.Done();
                case AutomationCommand.Errors:
                    return new AutomationReply { Ok = true, Errors = ErrorJournal.Since(request.Since) };
                case AutomationCommand.Shot:
                    return await ShotAsync(request, timeout);
                case AutomationCommand.Memory:
                    return await _host.RunOnLoopAsync(Memory, timeout);
                case AutomationCommand.DeviceMemory:
                    return await _host.RunOnLoopAsync(DeviceMemory, timeout);
                case AutomationCommand.Stats:
                    return await _host.RunOnLoopAsync(Stats, timeout);
                case AutomationCommand.Theme:
                    return await ThemeAsync(request, timeout);
                case AutomationCommand.Touch or AutomationCommand.Pen or AutomationCommand.Touches or AutomationCommand.Pinch
                    when request.Properties?.Contains(SystemInput) == true:
                    return await SystemContactAsync(request, timeout);
                case AutomationCommand.Touch or AutomationCommand.Pen or AutomationCommand.Touches
                    when request.Properties?.Contains(HoldGesture) == true:
                    return await HoldAsync(request, timeout);
                case AutomationCommand.Drag:
                    return await DragAsync(request, timeout);
                case AutomationCommand.Windows:
                case AutomationCommand.Tree:
                case AutomationCommand.Find:
                case AutomationCommand.Get:
                case AutomationCommand.Inspect:
                case AutomationCommand.Visual:
                case AutomationCommand.State:
                case AutomationCommand.Unnamed:
                    return await _host.RunOnLoopAsync(() => Read(request), timeout);
                default:
                    return await ActAsync(request, timeout);
            }
        }
        catch (TimeoutException)
        {
            return AutomationReply.Failed(
                $"The application did not answer within {timeout.TotalSeconds:0.#} s; it may be frozen.");
        }
        catch (Exception e) when (e is AutomationException or FormatException)
        {
            return AutomationReply.Failed(e.Message);
        }
        catch (Exception e)
        {
            return AutomationReply.Failed($"{e.GetType().Name}: {e.Message}");
        }
    }

    private static AutomationReply Memory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);

        using var process = Process.GetCurrentProcess();
        var info = GC.GetGCMemoryInfo();
        var text = FormattableString.Invariant(
            $"managed {GC.GetTotalMemory(false) / 1048576.0:0.0} MB, committed {info.TotalCommittedBytes / 1048576.0:0.0} MB, private {process.PrivateMemorySize64 / 1048576.0:0.0} MB, handles {process.HandleCount}");
        return new AutomationReply { Ok = true, Text = text };
    }

    private long _gpuFramesRead;
    private double _gpuMsRead;

    private AutomationReply Stats()
    {
        long allFrames;
        double allMilliseconds;
        lock (RuntimeStats.WindowGpuLock)
        {
            allFrames = RuntimeStats.WindowGpuFrames;
            allMilliseconds = RuntimeStats.WindowGpuMsTotal;
        }

        var frames = allFrames - _gpuFramesRead;
        var milliseconds = allMilliseconds - _gpuMsRead;
        _gpuFramesRead = allFrames;
        _gpuMsRead = allMilliseconds;
        // The frame rate is counted as frames are drawn: with none, it is that of the last ones.
        var gpu = frames > 0
            ? FormattableString.Invariant(
                $"gpu {milliseconds / frames:0.0} ms a frame over {frames} frames since the last reading, the last {RuntimeStats.LastWindowGpuMs:0.0} ms; {RuntimeStats.WindowFps:0} frames a second")
            : "no frame timed on the gpu since the last reading";
        var text = FormattableString.Invariant(
            $"{gpu}; layout {RuntimeStats.LastLayoutPassMs:0.0} ms, record {RuntimeStats.LastRecordMs:0.0} ms, apply {RuntimeStats.LastApplyMs:0.0} ms");
        return new AutomationReply { Ok = true, Text = text };
    }

    // The census also goes to logs/device-memory.txt beside the application, so a reading outlives the session.
    private AutomationReply DeviceMemory()
    {
        var text = _host.DescribeDeviceMemory() ?? "Nothing is drawn: there is no device memory to count.";
        var logs = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, "device-memory.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{text}");
        return new AutomationReply { Ok = true, Text = text };
    }

    private async Task<AutomationReply> ThemeAsync(AutomationRequest request, TimeSpan timeout)
    {
        var variantName = request.Properties is { Length: > 0 } properties ? properties[0] : null;
        var manager = await _host.RunOnLoopAsync(() =>
        {
            var themes = UIAppContext.Current?.ThemeManager
                         ?? throw new AutomationException("The application has no themes.");
            var theme = themes.CurrentTheme;
            if (!string.IsNullOrWhiteSpace(request.Value))
            {
                theme = themes[request.Value] ?? throw new AutomationException($"No theme '{request.Value}'.");
                if (!ReferenceEquals(theme, themes.CurrentTheme))
                {
                    themes.SetTheme(theme);
                }
            }

            if (!string.IsNullOrWhiteSpace(variantName))
            {
                var variant = ThemeVariant.Parse(variantName);
                if (theme == null || (!variant.FollowsSystem && !theme.VariantsByKey.ContainsKey(variant)))
                {
                    throw new AutomationException($"The theme has no variant '{variantName}'.");
                }

                themes.SetVariant(variant);
            }

            return themes;
        }, timeout);

        var deadline = DateTime.UtcNow + timeout;
        while (await _host.RunOnLoopAsync(() => manager.IsThemeChanging, timeout))
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException();
            }

            await Task.Delay(20);
        }

        await _host.WaitForIdleAsync(timeout);
        return await _host.RunOnLoopAsync(() => new AutomationReply { Ok = true, Text = DescribeThemes(manager) }, timeout);
    }

    private static string DescribeThemes(IThemeManager themes)
    {
        var text = new StringBuilder();
        text.Append(themes.CurrentTheme?.Name).Append(", ").Append((themes.CurrentTheme as Theme)?.CurrentVariant);
        foreach (var theme in themes.Themes)
        {
            text.AppendLine().Append(theme.Name).Append(": ").Append(string.Join(", ", theme.VariantsByKey.Keys));
        }

        return text.ToString();
    }

    private async Task<AutomationReply> ShotAsync(AutomationRequest request, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(request.Value))
        {
            throw new AutomationException("A picture needs a file to go to.");
        }

        // The picture is the window's own frame - what is on screen, popups and all - and an element's is cut from it.
        var (window, area) = await _host.RunOnLoopAsync(() =>
        {
            if (string.IsNullOrWhiteSpace(request.Target))
            {
                return (_host.Windows.FirstOrDefault() ?? throw new AutomationException("No window is open."), (Rect?)null);
            }

            var element = OwnerOf(Resolve(request.Target));
            if (element is IWindow shown)
            {
                return (shown, (Rect?)null);
            }

            var holder = element.RootVisual?.Window ?? throw new AutomationException($"{request.Target} is not in a window.");
            return (holder, InWindow(element));
        }, timeout);

        using var frame = await window.TakeScreenshotAsync().WaitAsync(timeout);
        if (frame is not { PixelBytes: not null })
        {
            throw new AutomationException("The window has drawn nothing to take a picture of.");
        }

        using var cut = area is { } part ? Cut(frame, part) : null;
        var path = Path.GetFullPath(request.Value);
        SnapshotFile.Save(cut ?? frame, path);
        return new AutomationReply { Ok = true, Text = path };
    }

    private static Rect InWindow(UIComponent element)
    {
        // Every corner: a mirrored or turned element has its far corner anywhere.
        var world = element.WorldTransform;
        var width = (float)element.RenderSize.Width;
        var height = (float)element.RenderSize.Height;
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        foreach (var corner in new[] { Vector3F.Zero, new Vector3F(width, 0, 0), new Vector3F(0, height, 0), new Vector3F(width, height, 0) })
        {
            var point = Vector3F.TransformCoordinate(corner, world);
            left = Math.Min(left, point.X);
            top = Math.Min(top, point.Y);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        return new Rect(new Vector2<double>(left, top), new Vector2<double>(right, bottom));
    }

    // The part of the frame the element covers, in the frame's pixels; what lies outside the window is left out.
    private static BitmapSource Cut(BitmapSource frame, Rect area)
    {
        var scaleX = frame.DpiXScale > 0 ? 1.0 / frame.DpiXScale : 1.0;
        var scaleY = frame.DpiYScale > 0 ? 1.0 / frame.DpiYScale : 1.0;
        var left = (int)Math.Clamp(Math.Floor(area.X * scaleX), 0, frame.PixelWidth);
        var top = (int)Math.Clamp(Math.Floor(area.Y * scaleY), 0, frame.PixelHeight);
        var right = (int)Math.Clamp(Math.Ceiling((area.X + area.Width) * scaleX), left, frame.PixelWidth);
        var bottom = (int)Math.Clamp(Math.Ceiling((area.Y + area.Height) * scaleY), top, frame.PixelHeight);
        if (right <= left || bottom <= top)
        {
            throw new AutomationException("The element shows nothing inside its window to take a picture of.");
        }

        var pixelSize = frame.PixelBytes.Length / ((int)frame.PixelWidth * (int)frame.PixelHeight);
        var width = right - left;
        var height = bottom - top;
        var pixels = new byte[width * height * pixelSize];
        for (var row = 0; row < height; row++)
        {
            Buffer.BlockCopy(frame.PixelBytes, ((top + row) * (int)frame.PixelWidth + left) * pixelSize, pixels,
                row * width * pixelSize, width * pixelSize);
        }

        return new BitmapSource((uint)width, (uint)height, frame.DpiXScale, frame.DpiYScale, frame.SurfaceLayout, pixels);
    }

    private async Task<AutomationReply> ActAsync(AutomationRequest request, TimeSpan timeout)
    {
        var mark = ErrorJournal.Mark();
        await _host.RunOnLoopAsync(() => Act(request), timeout);
        return await SettledAsync(request, mark, timeout);
    }

    // A drag as a hand makes it: pressed, moved a step at a time, let go - each on the loop, the hand's time passing
    // between, so what follows the pointer frame by frame, as a universe's tools do, sees the button held as it moves.
    private async Task<AutomationReply> DragAsync(AutomationRequest request, TimeSpan timeout)
    {
        var mark = ErrorJournal.Mark();
        var steps = await _host.RunOnLoopAsync(() =>
        {
            var peer = Enabled(Resolve(request.Target));
            const string byMiddle = " middle";
            var middle = request.Value?.EndsWith(byMiddle, StringComparison.Ordinal) == true;
            var (from, to) = DragPoints(middle ? request.Value[..^byMiddle.Length] : request.Value);
            return InputSimulator.Drag(OwnerOf(peer), Label(peer), from, to, middle).GetEnumerator();
        }, timeout);
        try
        {
            while (await _host.RunOnLoopAsync(steps.MoveNext, timeout))
            {
                await Task.Delay(steps.Current);
            }
        }
        finally
        {
            await _host.RunOnLoopAsync(() =>
            {
                steps.Dispose();
                return true;
            }, timeout);
        }

        return await SettledAsync(request, mark, timeout);
    }

    // Contacts put down, held still past the holding time and lifted. Pressed and let go on the loop with the real hold
    // timers running between, so each hold starts as it would under a hand - on the loop, settled before the lift.
    private async Task<AutomationReply> HoldAsync(AutomationRequest request, TimeSpan timeout)
    {
        var mark = ErrorJournal.Mark();
        var (down, contacts) = await _host.RunOnLoopAsync(() =>
        {
            var (paths, contacts) = Contacts(request);
            return (InputSimulator.PutDown(paths, contacts), contacts);
        }, timeout);

        Task Lift() => _host.RunOnLoopAsync(() =>
        {
            InputSimulator.Lift(down, contacts);
            return true;
        }, timeout);

        try
        {
            await Task.Delay(Gestures.HoldingTime);
            var limit = timeout < HoldConfirmation ? timeout : HoldConfirmation;
            Stopwatch watch = null;
            while (true)
            {
                await _host.WaitForIdleAsync(timeout);
                watch ??= Stopwatch.StartNew();
                if (!await _host.RunOnLoopAsync(() => Waiting(down, contacts), timeout))
                {
                    break;
                }

                if (watch.Elapsed >= limit)
                {
                    throw new AutomationException(
                        $"The contacts were held {Gestures.HoldingTime.TotalMilliseconds:0} ms and more, but the hold never started.");
                }

                await Task.Delay(WaitStep);
            }

            await _host.WaitForIdleAsync(timeout);
            // Held, the finger slides, still down, to what the hold opened, and is lifted there.
            if (request.Command != AutomationCommand.Touches && request.Targets is { Length: 1 } slideTo)
            {
                down = await _host.RunOnLoopAsync(
                    () => InputSimulator.Slide(down, contacts, [TapPoint(Enabled(Resolve(slideTo[0])))]), timeout);
                await _host.WaitForIdleAsync(timeout);
            }
        }
        catch (Exception)
        {
            try
            {
                await Lift();
            }
            catch (Exception)
            {
            }

            throw;
        }

        await Lift();

        return await SettledAsync(request, mark, timeout);
    }

    // Each contact waited on by the pointers of the window it was put down in.
    private static bool Waiting(IReadOnlyList<(IWindow Window, Vector2<double> Point)> down, IReadOnlyList<Contact> contacts)
    {
        for (var i = 0; i < contacts.Count; i++)
        {
            if (down[i].Window.UIContext.Pointers.Holding.IsWaiting(contacts[i].Id))
            {
                return true;
            }
        }

        return false;
    }

    private (ContactPath[] Paths, Contact[] Contacts) Contacts(AutomationRequest request)
    {
        if (request.Command == AutomationCommand.Pinch)
        {
            return (Pinch(Enabled(Resolve(request.Target)), request), [Contact.Finger(0), Contact.Finger(1)]);
        }

        if (request.Command != AutomationCommand.Touches)
        {
            var peer = Enabled(Resolve(request.Target));
            var (element, from, to) = ContactPlace(peer, request);
            var contact = request.Command == AutomationCommand.Touch ? Contact.Finger() : PenOf(request.Properties);
            return ([new ContactPath(element, Label(peer), from, to)], [contact]);
        }

        if (request.Targets is not { Length: > 0 and <= MostFingers })
        {
            throw new AutomationException($"Fingers go on 1 to {MostFingers} elements, not {request.Targets?.Length ?? 0}.");
        }

        Vector2<double>? offset = string.IsNullOrEmpty(request.Value) ? null : Point(request.Value);
        var paths = request.Targets.Select(target =>
        {
            var peer = Enabled(Resolve(target));
            var (element, middle) = TapPoint(peer);
            return new ContactPath(element, Label(peer), middle, middle + offset);
        }).ToArray();
        return (paths, [.. Enumerable.Range(0, paths.Length).Select(Contact.Finger)]);
    }

    // Contacts through the system's own input. The frames are worked out on the loop and played by the system on a
    // worker; the reply waits for every contact to press in the window and to be gone again - the proof that the
    // platform's own pointer path delivered them, a gesture's fingers included, whose lifts reach no element.
    private async Task<AutomationReply> SystemContactAsync(AutomationRequest request, TimeSpan timeout)
    {
        var mark = ErrorJournal.Mark();
        var input = UIApplication.Current?.Container is { } container && container.IsRegistered<ISyntheticPointerInput>()
            ? container.Resolve<ISyntheticPointerInput>()
            : throw new AutomationException("This platform has no synthetic pointer input to hand the contact to.");
        var hold = request.Properties.Contains(HoldGesture) ? Gestures.HoldingTime + HoldMargin : TimeSpan.Zero;

        var type = PointerType.Touch;
        var count = 0;
        var pressed = new HashSet<uint>();
        var onPressed = new PointerPressedEventHandler((_, e) =>
        {
            if (e.Pointer.Type == type) pressed.Add(e.Pointer.Id);
        });

        // Added and taken off on the loop, in its order: should the planning outlast the timeout and run late, the
        // handler is still taken off after it was added rather than left on the window.
        IInputComponent window = null;
        var injected = false;
        try
        {
            var frames = await _host.RunOnLoopAsync(() =>
            {
                // The system's pointer is the one in use now: where the desktop has it, not where the last gesture made
                // inside the application left it.
                SimulatedPointer.GiveBack();
                var (paths, contacts) = Contacts(request);
                var plan = InputSimulator.SystemFrames(paths, contacts, hold);
                type = contacts[0].Type;
                count = contacts.Length;
                window = (IInputComponent)plan.Window;
                window.AddHandler(PointerEvents.PreviewPointerPressedEvent, onPressed, handledEventsToo: true);
                return plan.Frames;
            }, timeout);

            await Task.Run(() => input.Inject((IWindow)window, type, frames));
            injected = true;

            var watch = Stopwatch.StartNew();
            while (!await _host.RunOnLoopAsync(() => pressed.Count >= count &&
                       !window.UIContext.Pointers.Pointers.Any(pointer => pressed.Contains(pointer.Id)), timeout))
            {
                if (watch.Elapsed >= timeout)
                {
                    throw new TimeoutException();
                }

                await Task.Delay(WaitStep);
            }
        }
        catch (TimeoutException) when (injected)
        {
            throw new AutomationException("The system took the contacts, but not every one reached the window and lifted.");
        }
        finally
        {
            // Not awaited: a busy loop must not turn the outcome above into a timeout of its own.
            _ = _host.RunOnLoopAsync(() =>
            {
                window?.RemoveHandler(PointerEvents.PreviewPointerPressedEvent, onPressed);
                return true;
            }, timeout).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        }

        return await SettledAsync(request, mark, timeout);
    }

    // Idle, and then the tree checked for what a settled application must never show.
    private async Task SettleAsync(TimeSpan timeout)
    {
        await _host.WaitForIdleAsync(timeout);
        await _host.RunOnLoopAsync(() =>
        {
            TreeHealth.Check(_host.Windows);
            return true;
        }, timeout);
    }

    // A wait fails on a broken tree or frame too: a test that only waits and reads must not pass over one.
    private async Task<AutomationReply> IdleAndHealthyAsync(AutomationRequest request, TimeSpan timeout)
    {
        var mark = ErrorJournal.Mark();
        await SettleAsync(timeout);
        var broken = ErrorJournal.Since(mark).Where(entry => entry.Kind == "Tree" || entry.Message.StartsWith("Frame verifier")).ToList();
        if (broken.Count == 0 || request.AllowErrors)
        {
            return AutomationReply.Done();
        }

        var reply = AutomationReply.Failed($"The application settled broken:{Environment.NewLine}" +
                                           string.Join(Environment.NewLine, broken.Select(entry => $"  [{entry.Kind}] {entry.Message}")));
        reply.Errors = broken;
        return reply;
    }

    // The application settled after an action, with what the action left in the error journal.
    private async Task<AutomationReply> SettledAsync(AutomationRequest request, long mark, TimeSpan timeout)
    {
        await SettleAsync(timeout);
        var reply = await _host.RunOnLoopAsync(() => Describe(request.Target), timeout);

        var quiet = ErrorJournal.Since(mark);
        if (quiet.Count == 0)
        {
            return reply;
        }

        reply.Errors = quiet;
        if (!request.AllowErrors)
        {
            reply.Ok = false;
            reply.Error = $"{request.Command} left {quiet.Count} error(s) behind:{Environment.NewLine}" +
                          string.Join(Environment.NewLine, quiet.Select(entry => $"  [{entry.Kind}] {entry.Message}"));
        }

        return reply;
    }

    private AutomationReply Read(AutomationRequest request) => request.Command switch
    {
        AutomationCommand.Windows => new AutomationReply { Ok = true, Elements = [.. Roots().Select(Info)] },
        AutomationCommand.Tree => new AutomationReply { Ok = true, Text = Tree(request.Target, request.Depth) },
        AutomationCommand.Find => new AutomationReply { Ok = true, Elements = [.. FindAll(request.Target).Select(Info)] },
        AutomationCommand.Inspect => Inspect(request),
        AutomationCommand.Visual => new AutomationReply
        {
            Ok = true,
            Text = ElementInspector.Visual(OwnerOf(Resolve(request.Target)), request.Depth)
        },
        AutomationCommand.State => new AutomationReply { Ok = true, Text = ElementInspector.State(_host.Windows) },
        AutomationCommand.Unnamed => new AutomationReply
        {
            Ok = true,
            Elements = [.. (string.IsNullOrWhiteSpace(request.Target) ? Roots() : FindAll(request.Target).Take(1))
                .SelectMany(SelfAndDescendants)
                .Distinct()
                .Where(peer => peer.Name.Length == 0 && ActsOn(peer))
                .Select(Info)]
        },
        _ => new AutomationReply { Ok = true, Elements = [Info(Resolve(request.Target))] }
    };

    private AutomationReply Inspect(AutomationRequest request)
    {
        var peer = Resolve(request.Target);
        var details = peer is UIComponentAutomationPeer { Owner: var element }
            ? ElementInspector.Inspect(element, Info(peer), request.Properties)
            : new ElementDetails { Element = Info(peer), Properties = [], Bindings = [] };
        return new AutomationReply { Ok = true, Details = details };
    }

    private bool Act(AutomationRequest request)
    {
        if (request.Command == AutomationCommand.Type && string.IsNullOrEmpty(request.Target))
        {
            InputSimulator.Type(request.Value ?? string.Empty, KeyboardWindow().UIContext.Keyboard);
            return true;
        }

        if (request.Command == AutomationCommand.Key)
        {
            PressKeys(request);
            return true;
        }

        if (request.Command is AutomationCommand.Touch or AutomationCommand.Pen or AutomationCommand.Touches
            or AutomationCommand.Pinch)
        {
            var (paths, contacts) = Contacts(request);
            if (paths[0].To != null)
            {
                InputSimulator.Stroke(paths, contacts);
            }
            else
            {
                InputSimulator.Tap(paths, contacts);
            }

            return true;
        }

        var peer = Enabled(Resolve(request.Target));

        switch (request.Command)
        {
            case AutomationCommand.Invoke:
                Pattern<IInvokeProvider>(peer, PatternId.Invoke).Invoke();
                break;
            case AutomationCommand.Toggle:
                Pattern<IToggleProvider>(peer, PatternId.Toggle).Toggle();
                break;
            case AutomationCommand.SetValue:
                SetValue(peer, request.Value ?? string.Empty);
                break;
            case AutomationCommand.SelectText:
                SelectText(Pattern<ITextProvider>(peer, PatternId.Text), request.Value ?? string.Empty);
                break;
            case AutomationCommand.Scroll:
                var (horizontal, vertical) = ScrollPercents(request.Value);
                Pattern<IScrollProvider>(peer, PatternId.Scroll).SetScrollPercent(horizontal, vertical);
                break;
            case AutomationCommand.SetWindowState:
                if (!Enum.TryParse<WindowState>(request.Value, true, out var state))
                {
                    throw new AutomationException($"'{request.Value}' is not a window state: Normal, Minimized or Maximized.");
                }

                Pattern<IWindowProvider>(peer, PatternId.Window).SetVisualState(state);
                break;
            case AutomationCommand.Close:
                Pattern<IWindowProvider>(peer, PatternId.Window).Close();
                break;
            case AutomationCommand.Hide:
                OnWindowSystemOf(WindowOf(peer), window => window.Hide());
                break;
            case AutomationCommand.Show:
                OnWindowSystemOf(WindowOf(peer), window => window.Show());
                break;
            case AutomationCommand.Select:
                Pattern<ISelectionItemProvider>(peer, PatternId.SelectionItem).Select();
                break;
            case AutomationCommand.AddToSelection:
                Pattern<ISelectionItemProvider>(peer, PatternId.SelectionItem).AddToSelection();
                break;
            case AutomationCommand.RemoveFromSelection:
                Pattern<ISelectionItemProvider>(peer, PatternId.SelectionItem).RemoveFromSelection();
                break;
            case AutomationCommand.Click when !string.IsNullOrEmpty(request.Value):
                InputSimulator.Click(ElementOf(peer), Label(peer), MouseButtons.Left, Point(request.Value));
                break;
            case AutomationCommand.DoubleClick when !string.IsNullOrEmpty(request.Value):
                InputSimulator.DoubleClick(ElementOf(peer), Label(peer), Point(request.Value));
                break;
            case AutomationCommand.DoubleClick when peer is IElementPartPeer part:
                InputSimulator.DoubleClick(part.Element, Label(peer), MiddleOf(part, peer));
                break;
            case AutomationCommand.DoubleClick:
                InputSimulator.DoubleClick(OwnerOf(peer), Label(peer), null);
                break;
            case AutomationCommand.Click when peer is IElementPartPeer part:
                InputSimulator.Click(part.Element, Label(peer), MouseButtons.Left, MiddleOf(part, peer));
                break;
            case AutomationCommand.Click:
                InputSimulator.Click(OwnerOf(peer), Label(peer), MouseButtons.Left);
                break;
            case AutomationCommand.RightClick when peer is IElementPartPeer part:
                InputSimulator.Click(part.Element, Label(peer), MouseButtons.Right, MiddleOf(part, peer));
                break;
            case AutomationCommand.RightClick:
                InputSimulator.Click(OwnerOf(peer), Label(peer), MouseButtons.Right);
                break;
            case AutomationCommand.Hover when request.Value != null:
                InputSimulator.Hover(OwnerOf(peer), Label(peer), Point(request.Value));
                break;
            case AutomationCommand.Hover when peer is IElementPartPeer part:
                InputSimulator.Hover(part.Element, Label(peer), MiddleOf(part, peer));
                break;
            case AutomationCommand.Hover:
                InputSimulator.Hover(OwnerOf(peer), Label(peer));
                break;
            case AutomationCommand.HoverText:
                InputSimulator.Hover(OwnerOf(peer), Label(peer),
                    CharacterMiddle(peer, Pattern<ITextProvider>(peer, PatternId.Text), request.Value ?? string.Empty));
                break;
            case AutomationCommand.DropOnto:
                DropOnto(peer, request);
                break;
            case AutomationCommand.Expand:
                Pattern<IExpandCollapseProvider>(peer, PatternId.ExpandCollapse).Expand();
                break;
            case AutomationCommand.Collapse:
                Pattern<IExpandCollapseProvider>(peer, PatternId.ExpandCollapse).Collapse();
                break;
            case AutomationCommand.ScrollIntoView:
                Pattern<IScrollItemProvider>(peer, PatternId.ScrollItem).ScrollIntoView();
                break;
            case AutomationCommand.Type:
                peer.SetFocus();
                InputSimulator.Type(request.Value ?? string.Empty, OwnerOf(peer).UIContext.Keyboard);
                break;
            case AutomationCommand.Move:
                MoveBy(peer, Point(request.Value));
                break;
            case AutomationCommand.Resize:
                ResizeTo(peer, Point(request.Value));
                break;
            case AutomationCommand.Zoom:
                Zoom(peer, request.Value);
                break;
            case AutomationCommand.Wheel:
                // "notches", or "notches x,y" over a point of it.
                var wheel = (request.Value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                InputSimulator.Wheel(OwnerOf(peer), Label(peer), Notches(wheel.FirstOrDefault()),
                    wheel.Length > 1 ? Point(wheel[1]) : null);
                break;
            case AutomationCommand.Pan:
                var offset = Point(request.Value);
                Pattern<IPanProvider>(peer, PatternId.Pan).Pan(offset.X, offset.Y);
                break;
            case AutomationCommand.ShowContextMenu:
                try
                {
                    peer.ShowContextMenu();
                }
                catch (InvalidOperationException e)
                {
                    throw new AutomationException(e.Message);
                }

                break;
            case AutomationCommand.Connect:
                Pattern<IConnectionProvider>(peer, PatternId.Connection).Connect(Resolve(request.Value));
                break;
            case AutomationCommand.Dock:
                Dock(peer, request);
                break;
            case AutomationCommand.Disconnect:
                Pattern<IConnectionProvider>(peer, PatternId.Connection)
                    .Disconnect(string.IsNullOrWhiteSpace(request.Value) ? null : Resolve(request.Value));
                break;
            default:
                throw new AutomationException($"{request.Command} is not an action.");
        }

        return true;
    }

    private void PressKeys(AutomationRequest request)
    {
        var chords = (request.Value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (chords.Length == 0)
        {
            throw new AutomationException("No keys to press.");
        }

        var window = string.IsNullOrEmpty(request.Target) ? KeyboardWindow() : Focus(Resolve(request.Target));
        foreach (var chord in chords)
        {
            InputSimulator.Press(chord, window);
        }
    }

    // The window the focus of its context is in; the first one when none has it.
    private IInputComponent KeyboardWindow() =>
        _host.Windows.OfType<IInputComponent>().FirstOrDefault(window =>
            window.UIContext?.Focus.Focused is IUIComponent focused && ReferenceEquals(focused.RootVisual?.Window, window))
        ?? _host.Windows.OfType<IInputComponent>().FirstOrDefault()
        ?? throw new AutomationException("No window is open.");

    private static IInputComponent Focus(AutomationPeer peer)
    {
        var element = OwnerOf(peer);
        if (element.RootVisual?.Window is not IInputComponent window)
        {
            throw new AutomationException($"{Label(peer)} is not in a window.");
        }

        if (!ReferenceEquals(element, window) && peer.IsKeyboardFocusable)
        {
            peer.SetFocus();
            return window;
        }

        var focus = window.UIContext.Focus;
        if (focus.Focused is IUIComponent focused && !ReferenceEquals(focused.RootVisual?.Window, window))
        {
            focus.LeaveWindow(focused.RootVisual?.Window);
        }

        if (focus.Focused == null && !focus.TryRestoreFocus(window))
        {
            KeyboardNavigation.MoveInto(window, NavigationMethod.Unspecified);
        }

        return window;
    }

    private static void SelectText(ITextProvider text, string value)
    {
        var ends = value.Split('-');
        if (ends.Length > 2)
        {
            throw new FormatException($"'{value}' is not line[:column] or line[:column]-line[:column].");
        }

        var start = TextIndex(text, ends[0]);
        var end = ends.Length == 2 ? TextIndex(text, ends[1]) : start;
        text.Select(start, end - start);
        text.ScrollIntoView(end);
    }

    // The middle of the character at the text position, in the element's own units - scrolled into view first.
    private static Vector2<double> CharacterMiddle(AutomationPeer peer, ITextProvider text, string position)
    {
        var index = TextIndex(text, position);
        var element = OwnerOf(peer);
        var root = element.RootVisual ?? throw new AutomationException($"{Label(peer)} is not in a window.");
        text.ScrollIntoView(index);
        // Laid out where the scroll put it before it is measured.
        LayoutManager.GetOrCreate((IUIComponent)root).ExecuteLayoutPass();
        var shown = text.Bounds(index, index + 1);
        if (shown.Count == 0 || shown[0].Width <= 0)
        {
            throw new AutomationException($"{Label(peer)} does not show the character at {position}.");
        }

        return element.PointToClient(new PixelPoint((int)Math.Round(shown[0].X + shown[0].Width / 2),
            (int)Math.Round(shown[0].Y + shown[0].Height / 2)));
    }

    private static int TextIndex(ITextProvider text, string position)
    {
        var parts = position.Trim().Split(':');
        var column = 1;
        if (parts.Length > 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var line) ||
            (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out column)))
        {
            throw new FormatException($"'{position}' is not line[:column].");
        }

        var lines = text.LineOf(text.Text.Length) + 1;
        if (line < 1 || line > lines)
        {
            throw new AutomationException($"'{position}': the text has lines 1 .. {lines}.");
        }

        var (start, end) = text.LineRange(line - 1);
        var all = text.Text;
        while (end > start && IsLineBreak(all[end - 1]))
        {
            end--;
        }

        if (column < 1 || column > end - start + 1)
        {
            throw new AutomationException($"'{position}': line {line} has columns 1 .. {end - start + 1}.");
        }

        return start + column - 1;
    }

    private static bool IsLineBreak(char character) => character is '\n' or '\r' or LineSeparator or ParagraphSeparator;

    private static void SetValue(AutomationPeer peer, string value)
    {
        if (peer.GetPattern(PatternId.Value) is IValueProvider text)
        {
            text.SetValue(value);
            return;
        }

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            throw new FormatException($"'{value}' is not a number.");
        }

        Pattern<IRangeValueProvider>(peer, PatternId.RangeValue).SetValue(number);
    }

    private static (Vector2<double> From, Vector2<double> To) DragPoints(string value)
    {
        var points = (value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (points.Length != 2)
        {
            throw new AutomationException($"'{value}': expected two points, x1,y1 x2,y2.");
        }

        return (Point(points[0]), Point(points[1]));
    }

    // Where a contact goes, the same for the application's input and the system's: a tap in the middle - of a part
    // where the part stands - or a stroke between two points in the target's own units.
    private static (UIComponent Element, Vector2<double> From, Vector2<double>? To) ContactPlace(AutomationPeer peer, AutomationRequest request)
    {
        if (!string.IsNullOrEmpty(request.Value))
        {
            var (from, to) = DragPoints(request.Value);
            return (OwnerOf(peer), from, to);
        }

        var (element, middle) = TapPoint(peer);
        return (element, middle, null);
    }

    private static (UIComponent Element, Vector2<double> Middle) TapPoint(AutomationPeer peer)
    {
        if (peer is IElementPartPeer part)
        {
            return (part.Element, MiddleOf(part, peer));
        }

        var owner = OwnerOf(peer);
        return (owner, InputSimulator.Middle(owner));
    }

    private static ContactPath[] Pinch(AutomationPeer peer, AutomationRequest request)
    {
        if (!double.TryParse(request.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) || scale <= 0)
        {
            throw new FormatException($"'{request.Value}' is not a scale above 0, as 2 or 0.5.");
        }

        var turn = 0.0;
        var pan = Vector2<double>.Zero;
        foreach (var option in request.Properties ?? [])
        {
            if (option == SystemInput)
            {
                continue;
            }

            if (option.StartsWith("rotate=", StringComparison.Ordinal) &&
                double.TryParse(option["rotate=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees))
            {
                turn = degrees * Math.PI / 180;
            }
            else if (option.StartsWith("pan=", StringComparison.Ordinal))
            {
                pan = Point(option["pan=".Length..]);
            }
            else
            {
                throw new AutomationException($"'{option}' is not a pinch option: rotate=degrees or pan=dx,dy.");
            }
        }

        var element = OwnerOf(peer);
        var middle = InputSimulator.Middle(element);
        var reach = Math.Min(element.RenderSize.Width, element.RenderSize.Height) / 4;
        return
        [
            .. new[] { -1, 1 }.Select(side => new ContactPath(element, Label(peer), middle + new Vector2<double>(side * reach, 0),
                middle + pan + new Vector2<double>(Math.Cos(turn), Math.Sin(turn)) * (side * reach * scale)))
        ];
    }

    private static AutomationPeer Enabled(AutomationPeer peer) =>
        peer.IsEnabled ? peer : throw new AutomationException($"{Label(peer)} is disabled.");

    private static Contact PenOf(string[] options)
    {
        var pressure = PointerPointProperties.DefaultPressure;
        float? pressureTo = null;
        var barrel = false;
        var eraser = false;
        foreach (var option in options ?? [])
        {
            if (option is SystemInput or HoldGesture)
            {
                continue;
            }

            if (option == "barrel")
            {
                barrel = true;
            }
            else if (option == "eraser")
            {
                eraser = true;
            }
            else if (option.StartsWith("pressure=", StringComparison.Ordinal) &&
                     Pressures(option["pressure=".Length..]) is var (from, to))
            {
                pressure = from;
                pressureTo = to;
            }
            else
            {
                throw new AutomationException(
                    $"'{option}' is not a pen option: pressure=0..1 (or from..to along a stroke), barrel or eraser.");
            }
        }

        return Contact.Pen(pressure, barrel, eraser, pressureTo);
    }

    private static (float From, float? To)? Pressures(string text)
    {
        var ends = text.Split("..");
        if (ends.Length > 2 || !TryPressure(ends[0], out var from))
        {
            return null;
        }

        if (ends.Length == 1)
        {
            return (from, null);
        }

        return TryPressure(ends[1], out var to) ? (from, to) : null;

        static bool TryPressure(string part, out float value) =>
            float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value is >= 0 and <= 1;
    }

    private static int Notches(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var notches) && notches != 0
            ? notches
            : throw new FormatException($"'{text}' is not a number of wheel notches, as -3 or 2.");

    private static Vector2<double> Point(string text)
    {
        var parts = (text ?? string.Empty).Split(',');
        if (parts.Length == 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
        {
            return new Vector2<double>(x, y);
        }

        throw new FormatException($"'{text}' is not a pair: x,y.");
    }

    private static void MoveBy(AutomationPeer peer, Vector2<double> offset)
    {
        var transform = Pattern<ITransformProvider>(peer, PatternId.Transform);
        if (!transform.CanMove)
        {
            throw new AutomationException($"{Label(peer)} cannot be moved.");
        }

        var bounds = peer.BoundingRectangle;
        var pixels = PixelsPerUnit(peer);
        transform.Move(bounds.X + offset.X * pixels.X, bounds.Y + offset.Y * pixels.Y);
    }

    private static void ResizeTo(AutomationPeer peer, Vector2<double> size)
    {
        var transform = Pattern<ITransformProvider>(peer, PatternId.Transform);
        if (!transform.CanResize)
        {
            throw new AutomationException($"{Label(peer)} cannot be resized.");
        }

        var pixels = PixelsPerUnit(peer);
        transform.Resize(size.X * pixels.X, size.Y * pixels.Y);
    }

    private static void Zoom(AutomationPeer peer, string value)
    {
        var transform = Pattern<ITransformProvider>(peer, PatternId.Transform);
        if (!transform.CanZoom)
        {
            throw new AutomationException($"{Label(peer)} cannot be zoomed.");
        }

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
        {
            throw new FormatException($"'{value}' is not a percent.");
        }

        if (percent < transform.ZoomMinimum || percent > transform.ZoomMaximum)
        {
            throw new AutomationException(FormattableString.Invariant(
                $"{Label(peer)} zooms from {transform.ZoomMinimum}% to {transform.ZoomMaximum}%, not to {percent}%."));
        }

        transform.Zoom(percent);
    }

    // Before is the target's leading part; after is the leading part of the one after it, or the far end of the row or
    // column it stands in when it is the last. Read off the neighbors rather than the target's own edge, so it means
    // the same to a list with an insertion caret, to one that opens a gap in a grid of equal cells and to a row of
    // column headers.
    private void DropOnto(AutomationPeer peer, AutomationRequest request)
    {
        var target = Resolve(request.Value);
        var side = request.Properties is [{ } named, ..] ? named.ToLowerInvariant() : null;
        if (side is not (null or "before" or "after"))
        {
            throw new AutomationException($"'{side}' is not a side to drop on: before or after.");
        }

        // A part - a mark drawn in a margin - is taken, and let go, at its own middle in the element it is drawn in.
        if (side == null)
        {
            var onto = ElementOf(target);
            var middle = target is IElementPartPeer part
                ? MiddleOf(part, target)
                : new Vector2<double>(onto.RenderSize.Width / 2, onto.RenderSize.Height / 2);
            InputSimulator.DragOnto(ElementOf(peer), Label(peer), Grip(peer), onto, Label(target), middle, onto);
            return;
        }

        if (target is IElementPartPeer)
        {
            throw new AutomationException($"'{Label(target)}' is a part drawn in an element: it takes no side - drop onto it.");
        }

        var owner = OwnerOf(target);

        var parent = target.GetParent() as UIComponentAutomationPeer;
        var within = parent?.Owner ?? owner;
        var kin = parent?.GetChildren().Where(child => child.ControlType == target.ControlType).ToList() ?? [target];
        var index = kin.IndexOf(target);
        var across = new[] { index - 1, index + 1 }
            .Where(i => i >= 0 && i < kin.Count && kin[i].BoundingRectangle.Width > 0)
            .Any(i => Beside(kin[i].BoundingRectangle, target.BoundingRectangle));

        if (side == "before")
        {
            InputSimulator.DragOnto(ElementOf(peer), Label(peer), Grip(peer), owner, Label(target), Leading(owner, across), within);
        }
        else if (index + 1 < kin.Count && kin[index + 1] is UIComponentAutomationPeer { IsOffscreen: false } next)
        {
            InputSimulator.DragOnto(ElementOf(peer), Label(peer), Grip(peer), next.Owner, Label(target), Leading(next.Owner, across), within);
        }
        else
        {
            // The last: just past it, else the far end of what holds it, else its own trailing part - whichever the
            // pointer can reach. A list that opens a gap reads only the first two as after it.
            var size = owner.RenderSize;
            var end = within.TranslatePoint(new Vector2<double>(within.RenderSize.Width - 3, within.RenderSize.Height - 3), owner);
            Vector2<double>[] points = across
                ? [new(size.Width + 3, size.Height / 2), new(end.X, size.Height / 2), new(size.Width * 0.85, size.Height / 2)]
                : [new(size.Width / 2, size.Height + 3), new(size.Width / 2, end.Y), new(size.Width / 2, size.Height * 0.85)];
            var at = points.FirstOrDefault(point => InputSimulator.Reaches(owner, point, within), points[0]);
            InputSimulator.DragOnto(ElementOf(peer), Label(peer), Grip(peer), owner, Label(target), at, within);
        }
    }

    private static Vector2<double> Leading(UIComponent element, bool across) => across
        ? new Vector2<double>(element.RenderSize.Width * 0.15, element.RenderSize.Height / 2)
        : new Vector2<double>(element.RenderSize.Width / 2, element.RenderSize.Height * 0.15);

    private static bool Beside(Rect neighbor, Rect bounds) =>
        Math.Abs(neighbor.Y + neighbor.Height / 2 - (bounds.Y + bounds.Height / 2)) < bounds.Height / 2;

    // Where a hand takes it: by its grip, when a drag has to start there; else its middle, or along its middle line, off
    // any part of it that acts on a press of its own - a narrow column header is mostly its funnel.
    private static Vector2<double> Grip(AutomationPeer peer)
    {
        if (peer is IElementPartPeer part)
        {
            return MiddleOf(part, peer);
        }

        var owner = OwnerOf(peer);
        if (UI.Input.DragDrop.GetDragHandles(owner).FirstOrDefault() is { } handle)
        {
            var grip = handle.TransformBoundsToVisual(owner);
            return new Vector2<double>(grip.X + grip.Width / 2, grip.Y + grip.Height / 2);
        }

        var size = owner.RenderSize;
        var shown = InputSimulator.Shown(owner);
        var bounds = peer.BoundingRectangle;
        var presses = PressedParts(peer).Select(part => part.BoundingRectangle).ToList();
        foreach (var x in (double[])[0.5, 0.25, 0.75, 0.125, 0.375, 0.625, 0.875])
        {
            var local = shown.X + shown.Width * x;
            var at = new Vector2<double>(bounds.X + bounds.Width * local / size.Width, bounds.Y + bounds.Height / 2);
            if (!presses.Any(part => at.X >= part.X && at.X < part.X + part.Width && at.Y >= part.Y && at.Y < part.Y + part.Height))
            {
                return new Vector2<double>(local, size.Height / 2);
            }
        }

        return InputSimulator.Middle(owner);
    }

    private static IEnumerable<AutomationPeer> PressedParts(AutomationPeer peer) =>
        peer.GetChildren().SelectMany(child =>
            child.GetPattern(PatternId.Invoke) != null || child.GetPattern(PatternId.Toggle) != null ||
            child.GetPattern(PatternId.ExpandCollapse) != null
                ? [child]
                : PressedParts(child));

    private void Dock(AutomationPeer peer, AutomationRequest request)
    {
        if (!Enum.TryParse<DockPosition>(request.Value, true, out var position))
        {
            throw new AutomationException($"'{request.Value}' is not a place to dock: Top, Left, Bottom, Right, Fill or None.");
        }

        var dock = Pattern<IDockProvider>(peer, PatternId.Dock);
        if (request.Properties is [{ Length: > 0 } beside, ..])
        {
            dock.DockBeside(Resolve(beside), position);
        }
        else
        {
            dock.SetDockPosition(position);
        }
    }

    /// <summary>The screen pixels one of the element's own units takes, across and down.</summary>
    private static Vector2<double> PixelsPerUnit(AutomationPeer peer)
    {
        var size = OwnerOf(peer).RenderSize;
        var bounds = peer.BoundingRectangle;
        return new Vector2<double>(size.Width > 0 ? bounds.Width / size.Width : 1, size.Height > 0 ? bounds.Height / size.Height : 1);
    }

    private static (double Horizontal, double Vertical) ScrollPercents(string value)
    {
        var parts = (value ?? string.Empty).Split(',');
        if (parts.Length != 2)
        {
            throw new AutomationException($"'{value}': expected the percents as across,down - either may be empty.");
        }

        return (Percent(parts[0]), Percent(parts[1]));

        static double Percent(string part) => part.Trim().Length == 0
            ? IScrollProvider.NoScroll
            : double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent)
                ? percent
                : throw new FormatException($"'{part}' is not a percent.");
    }

    private async Task<AutomationReply> WaitStartedAsync(TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (_host.IsStarting)
        {
            if (watch.Elapsed >= timeout)
            {
                return AutomationReply.Failed($"The application did not start within {timeout.TotalSeconds:0.#} s: its splash window is still up.");
            }

            await Task.Delay(WaitStep);
        }

        return AutomationReply.Done();
    }

    private async Task<AutomationReply> WaitForAsync(string target, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var found = await _host.RunOnLoopAsync(() => FindAll(target).Select(Info).FirstOrDefault(), timeout);
            if (found != null)
            {
                return new AutomationReply { Ok = true, Elements = [found] };
            }

            if (watch.Elapsed >= timeout)
            {
                return AutomationReply.Failed(
                    await _host.RunOnLoopAsync(() => NotFound(target, $"within {timeout.TotalSeconds:0.#} s"), timeout));
            }

            await _host.WaitForIdleAsync(timeout);
            await Task.Delay(WaitStep);
        }
    }

    private AutomationReply Describe(string target)
    {
        var peer = string.IsNullOrEmpty(target) ? null : FindAll(target).FirstOrDefault();
        return peer == null ? AutomationReply.Done() : new AutomationReply { Ok = true, Elements = [Info(peer)] };
    }

    private IEnumerable<AutomationPeer> Roots() =>
        _host.Windows.OfType<UIComponent>().Select(window => window.GetAutomationPeer()).Where(peer => peer != null);

    private List<AutomationPeer> FindAll(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            throw new AutomationException("No element named: the command needs a selector.");
        }

        var path = By.ParsePath(target);
        var matches = Pick(Roots().SelectMany(SelfAndDescendants).Where(path[0].Matches).ToList(), path[0].Index);
        Dictionary<AutomationPeer, AutomationPeer> parents = null;
        foreach (var step in path.Skip(1))
        {
            IEnumerable<AutomationPeer> found;
            if (step.Relation != null)
            {
                parents ??= Parents();
                found = matches.Select(peer => Related(peer, step.Relation, parents)).Where(peer => peer != null);
            }
            else
            {
                found = matches.SelectMany(peer => step.IsChild ? peer.GetChildren() : SelfAndDescendants(peer).Skip(1)).Where(step.Matches);
            }

            matches = Pick(found.Distinct().ToList(), step.Index);
        }

        return matches;
    }

    private Dictionary<AutomationPeer, AutomationPeer> Parents()
    {
        var parents = new Dictionary<AutomationPeer, AutomationPeer>();
        foreach (var peer in Roots().SelectMany(SelfAndDescendants))
        {
            foreach (var child in peer.GetChildren())
            {
                parents.TryAdd(child, peer);
            }
        }

        return parents;
    }

    private static List<AutomationPeer> Pick(List<AutomationPeer> matches, int? index)
    {
        if (index is not { } at)
        {
            return matches;
        }

        var position = at < 0 ? matches.Count + at : at;
        return position >= 0 && position < matches.Count ? [matches[position]] : [];
    }

    private AutomationPeer Related(AutomationPeer peer, string relation, Dictionary<AutomationPeer, AutomationPeer> parents)
    {
        var parent = parents.GetValueOrDefault(peer);
        if (relation == "parent")
        {
            return parent;
        }

        var siblings = parent?.GetChildren() ?? [.. Roots()];
        var position = siblings.ToList().IndexOf(peer) + (relation == "next" ? 1 : -1);
        return position >= 0 && position < siblings.Count ? siblings[position] : null;
    }

    private AutomationPeer Resolve(string target) =>
        FindAll(target).FirstOrDefault() ?? throw new AutomationException(NotFound(target, "now"));

    private string NotFound(string target, string when)
    {
        var words = By.ParsePath(target).Last().Values().Select(value => value.ToLowerInvariant()).ToList();
        var closest = Roots().SelectMany(SelfAndDescendants)
            .Where(peer => words.Any(word =>
                peer.AutomationId.ToLowerInvariant().Contains(word) || peer.Name.ToLowerInvariant().Contains(word)))
            .Take(ClosestShown)
            .Select(peer => $"  {PathOf(peer)}")
            .ToList();

        return closest.Count == 0
            ? $"Nothing matches '{target}' {when}."
            : $"Nothing matches '{target}' {when}. Closest:{Environment.NewLine}{string.Join(Environment.NewLine, closest)}";
    }

    private string Tree(string target, int depth)
    {
        var text = new StringBuilder();
        var tops = string.IsNullOrWhiteSpace(target) ? Roots() : FindAll(target).Take(1);
        foreach (var top in tops)
        {
            Write(top, 0);
        }

        return text.ToString();

        void Write(AutomationPeer peer, int level)
        {
            text.Append(' ', level * 2).AppendLine(Info(peer).ToString());
            if (depth > 0 && level + 1 >= depth)
            {
                return;
            }

            foreach (var child in peer.GetChildren())
            {
                Write(child, level + 1);
            }
        }
    }

    private static IEnumerable<AutomationPeer> SelfAndDescendants(AutomationPeer peer)
    {
        yield return peer;
        foreach (var child in peer.GetChildren())
        {
            foreach (var below in SelfAndDescendants(child))
            {
                yield return below;
            }
        }
    }

    private static bool ActsOn(AutomationPeer peer) =>
        Enum.GetValues<PatternId>().Any(pattern =>
            pattern is not (PatternId.ScrollItem or PatternId.Scroll) && peer.GetPattern(pattern) != null);

    private static T Pattern<T>(AutomationPeer peer, PatternId pattern) where T : class =>
        peer.GetPattern(pattern) as T ?? throw new AutomationException($"{Label(peer)} cannot {pattern}.");

    private static Vector2<double> MiddleOf(IElementPartPeer part, AutomationPeer peer) =>
        part.Middle ?? throw new AutomationException($"{Label(peer)} is not laid out on screen.");

    // The element a point is given in: of a part - a link in a text, a node of a page -, the element that holds it.
    private static UIComponent ElementOf(AutomationPeer peer) =>
        peer is IElementPartPeer part ? part.Element : OwnerOf(peer);

    private static UIComponent OwnerOf(AutomationPeer peer) =>
        (peer as UIComponentAutomationPeer)?.Owner ?? throw new AutomationException(peer is IScrollItemProvider
            ? $"{Label(peer)} has no element yet; scroll it into view first."
            : $"{Label(peer)} stands for no element of the tree.");

    // Windows are shown and hidden on the thread of the window system each is shown through.
    private static void OnWindowSystemOf(IWindow window, Action<IWindow> action)
    {
        if (window.WindowSystem is { } windowSystem)
        {
            _ = windowSystem.InvokeAsync(() => action(window));
        }
        else
        {
            action(window);
        }
    }

    private static IWindow WindowOf(AutomationPeer peer) =>
        OwnerOf(peer) as IWindow ?? throw new AutomationException($"{Label(peer)} is not a window.");

    private static ElementInfo Info(AutomationPeer peer)
    {
        var bounds = peer.BoundingRectangle;
        var info = new ElementInfo
        {
            RuntimeId = peer.RuntimeId,
            ControlType = peer.ControlType.ToString(),
            Name = peer.Name,
            AutomationId = peer.AutomationId,
            ClassName = peer.ClassName,
            AccessKey = peer.AccessKey,
            Path = PathOf(peer),
            IsEnabled = peer.IsEnabled,
            IsOffscreen = peer.IsOffscreen,
            HasKeyboardFocus = peer.HasKeyboardFocus,
            Bounds = [bounds.X, bounds.Y, bounds.Width, bounds.Height],
            Patterns = [.. Enum.GetValues<PatternId>().Where(pattern => peer.GetPattern(pattern) != null).Select(pattern => pattern.ToString())]
        };

        if (peer.GetPattern(PatternId.Value) is IValueProvider value)
        {
            info.Value = value.Value;
        }

        if (peer.GetPattern(PatternId.Toggle) is IToggleProvider toggle)
        {
            info.ToggleState = toggle.ToggleState.ToString();
        }

        if (peer.GetPattern(PatternId.SelectionItem) is ISelectionItemProvider item)
        {
            info.IsSelected = item.IsSelected;
        }

        if (peer.GetPattern(PatternId.ExpandCollapse) is IExpandCollapseProvider expandable)
        {
            info.ExpandCollapseState = expandable.ExpandCollapseState.ToString();
        }

        if (peer.GetPattern(PatternId.RangeValue) is IRangeValueProvider range)
        {
            info.Value ??= range.Value.ToString(CultureInfo.InvariantCulture);
            info.Minimum = range.Minimum;
            info.Maximum = range.Maximum;
        }

        if (peer.GetPattern(PatternId.Scroll) is IScrollProvider scroll)
        {
            info.HorizontalScroll = Math.Round(scroll.HorizontalScrollPercent, 1);
            info.VerticalScroll = Math.Round(scroll.VerticalScrollPercent, 1);
        }

        if (peer.GetPattern(PatternId.Window) is IWindowProvider window)
        {
            info.WindowState = window.VisualState.ToString();
        }

        if (peer.GetPattern(PatternId.Dock) is IDockProvider docked)
        {
            info.DockPosition = docked.DockPosition.ToString();
        }

        if (peer.GetPattern(PatternId.Transform) is ITransformProvider { CanZoom: true } zoomable)
        {
            info.Zoom = Math.Round(zoomable.ZoomLevel, 1);
        }

        return info;
    }

    private static string PathOf(AutomationPeer peer)
    {
        var labels = new List<string>();
        for (var at = peer; at != null; at = at.GetParent())
        {
            labels.Add(Label(at));
        }

        labels.Reverse();
        return string.Join(" > ", labels);
    }

    private static string Label(AutomationPeer peer)
    {
        var label = new StringBuilder(peer.ControlType.ToString());
        if (peer.Name.Length > 0)
        {
            label.Append(" \"").Append(peer.Name).Append('"');
        }

        if (peer.AutomationId.Length > 0)
        {
            label.Append(" #").Append(peer.AutomationId);
        }

        return label.Append(" [").Append(peer.ClassName).Append(']').ToString();
    }
}
