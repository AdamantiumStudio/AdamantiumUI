using System;
using System.IO;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls.Navigation;
using Adamantium.UI.Core.Input;
using Adamantium.UI.WebView;

namespace Adamantium.UI.Sandbox;

// The first window, the module icons and the ribbon shell's styles are stated in AppBlueprint.auml; the build writes
// the entry point from it. Graphics debug (Vulkan validation layers) stays off unless ADAM_VK_DEBUG=1: it costs about
// three quarters of the frame time, so it is a tool for chasing a GPU bug, not a default. ADAM_EVENT_TRACE=<file>
// attaches the routed event trace. ADAM_DRIVEN_BY_HOST=1 runs it a frame at a time through RunOnce, as a page drives it.
public class SandboxApplication : Adamantium.UI.Universes.MultiverseApplication
{
    private static readonly TimeSpan HostTick = TimeSpan.FromSeconds(1.0 / 60);

    public SandboxApplication()
    {
        // A dragged picture should also travel as a file: many targets (Paint 3D, packaged apps) ask for a file list
        // and never look at a bitmap. Off by default in the engine because it writes to disk - an application opts in.
        DragDropOptions.OfferImagesAsFiles = true;

        IsFixedTimeStep = false;
        EnableGraphicsDebug = Environment.GetEnvironmentVariable("ADAM_VK_DEBUG") == "1";
        DesiredFPS = 300;
        this.UseAutomationAgent();
        AddTrayIcon();
        if (Environment.GetEnvironmentVariable("ADAM_EVENT_TRACE") is { Length: > 0 } eventTrace)
        {
            try
            {
                Container.Resolve<UI.Diagnostics.IApplicationDiagnostics>()
                    .AttachDebugTool(new Diagnostics.EventTraceTool(eventTrace));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                                          or NotSupportedException)
            {
                Serilog.Log.Logger.Warning(e, "ADAM_EVENT_TRACE: cannot write {Path}", eventTrace);
            }
        }
    }

    public override void Run()
    {
        if (Environment.GetEnvironmentVariable("ADAM_DRIVEN_BY_HOST") != "1")
        {
            base.Run();
            return;
        }

        var due = System.Diagnostics.Stopwatch.GetTimestamp();
        do
        {
            RunOnce(default);
            due += (long)(HostTick.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
            var wait = System.Diagnostics.Stopwatch.GetElapsedTime(System.Diagnostics.Stopwatch.GetTimestamp(), due);
            if (wait > TimeSpan.Zero)
            {
                System.Threading.Thread.Sleep(wait);
            }
            else
            {
                due = System.Diagnostics.Stopwatch.GetTimestamp();
            }
        }
        while (IsRunning);

        // Once more: a stop asked from another thread is done by the call that sees it.
        RunOnce(default);
    }

    // An icon in the notification area: a click brings the window to the front, its menu does the same or ends the
    // application.
    private void AddTrayIcon()
    {
        var bringToFront = new MVVM.AdamantiumCommand(() => MainWindow?.Activate());
        var menu = new UI.Controls.ContextMenu();
        menu.Items.Add(new UI.Controls.Primitives.MenuItem { Header = "Show the sandbox", Command = bringToFront });
        menu.Items.Add(new UI.Controls.Primitives.MenuItem
        {
            Header = "Exit", Command = new MVVM.AdamantiumCommand(ShutDown)
        });
        TrayIcons.Add(new UI.Controls.TrayIcon
        {
            ToolTip = "Adamantium UI Sandbox", Command = bringToFront, ContextMenu = menu
        });
    }

    protected override Adamantium.Graphics.Core.GraphicsSettings CreateGraphicsSettings()
    {
        var settings = base.CreateGraphicsSettings();
        var chosen = DescriptorModelChoice.Read();
        settings.DescriptorModel = chosen == Adamantium.Graphics.Core.DescriptorModel.Heap
            ? Adamantium.Graphics.Core.DescriptorModel.Auto
            : chosen;
        return settings;
    }

    protected override void RegisterServices(IContainerRegistry containerRegistry)
    {
        base.RegisterServices(containerRegistry);
        containerRegistry.AddWebView(options =>
        {
            options.ColorScheme = WebViewColorScheme.Light;
            // The web page plays what sites protect too, besides the components every web view has.
            options.Components |= WebViewComponents.Widevine;
        });
        // Register the app's own window shell under "workspace"; the Workspace command opens the second window in it.
        Container.Resolve<IWindowShellRegistry>().Register<WorkspaceWindow>("workspace");
        // A dedicated shell for the drag-drop cross-window demo, so items can be dragged between it and the main window.
        Container.Resolve<IWindowShellRegistry>().Register<DragDropWindow>("dragdrop");
        // Its caption carries the quick-access bar, so it needs a window of its own.
        Container.Resolve<IWindowShellRegistry>().Register<RibbonWindow>("ribbon");
        Container.Resolve<IWindowShellRegistry>().Register<ClickThroughWindow>("clickthrough");
        // Shared demo setting (single instance) so the title-bar command and the Navigation-tab toggle see the same flag.
        containerRegistry.RegisterInstance<ViewModels.WindowDemoSettings>(new ViewModels.WindowDemoSettings());
        // The audio page's station catalog is filled from the Radio Browser directory, one client for the application.
        containerRegistry.RegisterSingleton<Radio.IRadioBrowserService, Radio.RadioBrowserService>();
        // One audio page for the application: its playback goes on while another tab is shown, and ends with it.
        containerRegistry.RegisterSingleton<ViewModels.AudioPlayerViewModel>();
        ShuttingDown += (_, _) => Container.Resolve<ViewModels.AudioPlayerViewModel>().Dispose();
        // The brushes tab keeps ONE view-model behind a region: the stands are separate views navigated into it, and
        // every one of them binds to this same object. Resolved rather than constructed here so it still gets its own
        // dependencies, and a singleton so navigating between stands does not build a second copy of the tab's state.
        containerRegistry.RegisterSingleton<ViewModels.BrushesViewModel>();

        // ...and its stands are VIEWS of that one view-model, named by key. This is what the keyed locator is for: the
        // convention maps a view-model to ONE view, and a tab that reads the same object through several files needs
        // several - without inventing an empty view-model per file just to have something to navigate to.
        var views = Container.Resolve<IViewLocator>();
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.GradientStandView>(nameof(ViewModels.LiveStand.Gradients));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.MeshStandView>(nameof(ViewModels.LiveStand.Mesh));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.PatternStandView>(nameof(ViewModels.LiveStand.Pattern));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.NineSliceStandView>(nameof(ViewModels.LiveStand.NineSlice));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.NoiseStandView>(nameof(ViewModels.LiveStand.Noise));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.FractalStandView>(nameof(ViewModels.LiveStand.Fractal));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.ImageStandView>(nameof(ViewModels.LiveStand.Image));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.DrawingStandView>(nameof(ViewModels.LiveStand.Drawing));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.VisualStandView>(nameof(ViewModels.LiveStand.Visual));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.MaterialStandView>(nameof(ViewModels.LiveStand.Material));
        views.RegisterView<ViewModels.BrushesViewModel, Views.Brushes.AuraStandView>(nameof(ViewModels.LiveStand.Aura));

        // The printing tab the same way: one view-model, a view per stand. Its paints are the brushes tab's.
        containerRegistry.RegisterSingleton<ViewModels.PrintingViewModel>();
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintDocumentStandView>(
            nameof(ViewModels.PrintStand.Document));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintCardStandView>(
            nameof(ViewModels.PrintStand.Card));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintSolidStandView>(
            nameof(ViewModels.PrintStand.Solid));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintGradientStandView>(
            nameof(ViewModels.PrintStand.Gradient));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintMeshStandView>(
            nameof(ViewModels.PrintStand.Mesh));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintPatternStandView>(
            nameof(ViewModels.PrintStand.Pattern));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintNoiseStandView>(
            nameof(ViewModels.PrintStand.Noise));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintFractalStandView>(
            nameof(ViewModels.PrintStand.Fractal));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintImageStandView>(
            nameof(ViewModels.PrintStand.Image));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintNineSliceStandView>(
            nameof(ViewModels.PrintStand.NineSlice));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintDrawingStandView>(
            nameof(ViewModels.PrintStand.Drawing));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintVisualStandView>(
            nameof(ViewModels.PrintStand.Visual));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintStrokeStandView>(
            nameof(ViewModels.PrintStand.Stroke));
        views.RegisterView<ViewModels.PrintingViewModel, Views.Printing.PrintMaterialStandView>(
            nameof(ViewModels.PrintStand.Material));

        // The text tab the same way: one view-model, a view per topic.
        containerRegistry.RegisterSingleton<ViewModels.TextViewModel>();
        views.RegisterView<ViewModels.TextViewModel, Views.Text.BasicsStandView>(nameof(ViewModels.TextStand.Basics));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.DecorationsStandView>(
            nameof(ViewModels.TextStand.Decorations));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.EditingStandView>(nameof(ViewModels.TextStand.Editing));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.FacesStandView>(nameof(ViewModels.TextStand.Faces));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.ColorStandView>(nameof(ViewModels.TextStand.Color));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.OpenTypeStandView>(nameof(ViewModels.TextStand.OpenType));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.VariableStandView>(nameof(ViewModels.TextStand.Variable));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.ScriptsStandView>(nameof(ViewModels.TextStand.Scripts));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.ParagraphStandView>(nameof(ViewModels.TextStand.Paragraph));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.VerticalStandView>(nameof(ViewModels.TextStand.Vertical));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.FinishingStandView>(nameof(ViewModels.TextStand.Finishing));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.TypesettingStandView>(
            nameof(ViewModels.TextStand.Typesetting));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.PathStandView>(nameof(ViewModels.TextStand.Path));
        views.RegisterView<ViewModels.TextViewModel, Views.Text.ShapeStandView>(nameof(ViewModels.TextStand.Shape));

        // The layout tab the same way: the tiles, the skeleton cards and the expanders, views of one view-model.
        containerRegistry.RegisterSingleton<ViewModels.LayoutViewModel>();
        views.RegisterView<ViewModels.LayoutViewModel, Views.Layout.TilesStandView>(nameof(ViewModels.LayoutStand.Tiles));
        views.RegisterView<ViewModels.LayoutViewModel, Views.Layout.SkeletonsStandView>(nameof(ViewModels.LayoutStand.Skeletons));
        views.RegisterView<ViewModels.LayoutViewModel, Views.Layout.ExpandersStandView>(nameof(ViewModels.LayoutStand.Expanders));
        views.RegisterView<ViewModels.LayoutViewModel, Views.Layout.TiledPanelStandView>(nameof(ViewModels.LayoutStand.TiledPanel));
    }

    protected override void OnStartup()
    {
        base.OnStartup();
        var engine = Container.Resolve<WebViewEngine>();
        Dispatcher.Post(engine.StartAhead);
    }
}
