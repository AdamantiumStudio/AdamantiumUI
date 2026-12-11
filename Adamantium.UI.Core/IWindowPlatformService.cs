namespace Adamantium.UI.Core;

public interface IWindowPlatformService
{
    IWindow MainWindow { get; set; }
    
    IWindow ActiveWindow { get; }
    
    IReadOnlyList<IWindow> Windows { get; }
    
    /// <summary>The platform side of a window of <paramref name="uiContext"/>, shown through <paramref name="windowSystem"/>.
    /// </summary>
    IWindowWorkerService GetWindowWorker(IUIContext uiContext, Dispatcher.IWindowSystem windowSystem);
}