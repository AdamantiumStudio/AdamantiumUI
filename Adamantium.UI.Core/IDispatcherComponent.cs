namespace Adamantium.UI.Core;

public interface IDispatcherComponent
{
    /// <summary>The dispatcher of the UI instance the component belongs to; null for one in no instance's tree yet.
    /// </summary>
    Dispatcher.IDispatcher Dispatcher { get; }

    /// <summary>Queues work for the loop of the component's instance; one in no instance's tree keeps it until it joins one.
    /// </summary>
    void PostToLoop(Action action);

    /// <summary>Runs work on the loop thread of the component's instance: at once there, or for one in no instance's tree;
    /// posted to it from any other thread.</summary>
    void RunOnLoop(Action action);

    /// <summary>Asks the loop of the component's instance for a frame; nothing for one in no instance's tree.</summary>
    void RequestFrame();

    void VerifyAccess();

    bool CheckAccess();
}