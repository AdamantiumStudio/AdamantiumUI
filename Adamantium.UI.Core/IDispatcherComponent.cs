namespace Adamantium.UI.Core;

public interface IDispatcherComponent
{
    /// <summary>The dispatcher of the UI instance the component belongs to; null for one in no instance's tree yet.
    /// </summary>
    Dispatcher.IDispatcher Dispatcher { get; }

    void VerifyAccess();

    bool CheckAccess();
}