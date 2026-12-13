namespace Adamantium.UI.Core;

public interface IDispatcherComponent
{
    /// <summary>The context of the UI the component belongs to; null for one in no context's tree yet.</summary>
    IUIContext UIContext { get; }

    /// <summary>Brings work to the threads of the component's context; null for one in no context's tree yet.</summary>
    Dispatcher.IDispatcher Dispatcher { get; }

    /// <summary>Queues work for the loop of the component's instance; one in no instance's tree keeps it until it joins one.
    /// </summary>
    void PostToLoop(Action action);

    /// <summary>Runs work on the UI thread of the component's context: at once there, or for one in no context's tree;
    /// queued to it from any other thread.</summary>
    void RunOnUIThread(Action action);

    /// <summary>Asks the loop of the component's instance for a frame; nothing for one in no instance's tree.</summary>
    void RequestFrame();

    /// <summary>Has <paramref name="advance"/> called on each frame of the component's instance with the frame's delta,
    /// until it returns true; one in no instance's tree starts it once it joins one.</summary>
    void AddTicker(Func<double, bool> advance);

    /// <summary>As <see cref="AddTicker"/>, for a ticker that runs until something else ends it (a caret blinking, playback
    /// that loops): the instance counts as idle while it runs. <paramref name="step"/>: how often it changes anything, in
    /// seconds; 0 for every frame.</summary>
    void AddEndlessTicker(Func<double, bool> advance, double step = 0);

    void VerifyAccess();

    bool CheckAccess();
}