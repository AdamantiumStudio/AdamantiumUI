using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Exceptions;
using Adamantium.UI.Platforms;

namespace Adamantium.UI.Threading;

public sealed class Dispatcher : IDispatcher
{
    private CancellationToken cancellationToken = new(true);
    private IApplicationPlatform appPlatform;
    private DispatcherOperationExecutor executor;
    private Thread uiThread;

    private static object collectionLocker = new object();
    private static Dictionary<DispatcherContext, Dispatcher> dispatchers;
        
    public static Dispatcher CurrentDispatcher { get; private set; }
    
    public static bool Initialized { get; private set; }
        
    internal static void Initialize(Adamantium.Core.DependencyInjection.IDependencyResolver services)
    {
        if (Initialized) return;
        
        dispatchers = new Dictionary<DispatcherContext, Dispatcher>();
        CurrentDispatcher = new Dispatcher(services.Resolve<IApplicationPlatform>());
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(CurrentDispatcher));
        
        Initialized = true;
    }

    private void SetContext()
    {
        Context = CreateContext();
    }

    private DispatcherContext CreateContext()
    {
        return new(appPlatform, MainThread);
    }

    private static void AddToDict(Dispatcher dispatcher)
    {
        lock (collectionLocker)
        {
            dispatchers[dispatcher.Context] = dispatcher;
        }
    }
        
    public DispatcherContext Context { get; private set; }

    /// <param name="appPlatform">The platform whose messages this dispatcher answers.</param>
    /// <param name="loop">The loop its windows' trees are of; a loop of its own when null.</param>
    public Dispatcher(IApplicationPlatform appPlatform, DispatcherLoop loop = null)
    {
        Loop = loop ?? new DispatcherLoop();
        MainThread = Thread.CurrentThread;
        this.appPlatform = appPlatform;
        executor = new DispatcherOperationExecutor(appPlatform);
        appPlatform.Signaled += OnPlatformSignaled;
        SetContext();
        AddToDict(this);
    }

    private void OnPlatformSignaled()
    {
        executor.Execute();
    }

    public Thread MainThread { get; }

    /// <summary>Whether work invoked on this dispatcher is still queued or running.</summary>
    public bool HasPendingOperations => executor.HasPending;

    public Thread UIThread
    {
        get => uiThread;
        set => uiThread = value;
    }

    public bool IsRunning => !cancellationToken.IsCancellationRequested;
        
    public void Run(CancellationToken token)
    {
        cancellationToken = token;
        try
        {
            appPlatform.Run(token);
        }
        finally
        {
            cancellationToken = new CancellationToken(true);
        }
    }

    public bool CheckAccess()
    {
        lock (collectionLocker)
        {
            if (dispatchers.Count == 1)
            {
                return CheckAccessInternal();
            }
                
            bool access = false;
            foreach (var dispatcher in dispatchers)
            {
                access = dispatcher.Value.CheckAccessInternal();
                if (access) break;
            }

            return access;
        }
    }

    private bool CheckAccessInternal()
    {
        return MainThread == Thread.CurrentThread;
    }

    public void VerifyAccess()
    {
        if (!CheckAccess())
        {
            throw new DispatcherException($"You are accessing object from non-ui or main thread");
        }
    }

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        executor.Invoke(action, priority);
    }

    public void Invoke(Delegate action, object args)
    {
        action?.DynamicInvoke(args);
    }

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        return executor.InvokeAsync(action, priority);
    }

    public Task InvokeAsync(Delegate action, object args)
    {
        return executor.InvokeAsync(action, args, 1);
    }

    public static void Attach(Dispatcher dispatcher)
    {
        AddToDict(dispatcher);
    }

    /// <summary>Forgets a dispatcher whose loop has ended, so its thread no longer passes <see cref="CheckAccess"/>.
    /// </summary>
    internal void Detach()
    {
        appPlatform.Signaled -= OnPlatformSignaled;
        lock (collectionLocker)
        {
            dispatchers.Remove(Context);
        }
    }

    /// <summary>
    /// Queues <paramref name="action"/> for the UI loop thread (next Update, before layout), waking the loop; runs inline
    /// when already on it.
    /// </summary>
    public void Post(Action action)
    {
        if (action == null) return;
        var loop = uiThread;
        if (loop == null || Thread.CurrentThread == loop)
        {
            action();
            return;
        }
        Loop.Post(action);
    }

    /// <summary>This dispatcher's loop: the channel its windows' work is posted to, its wakes and its thread.</summary>
    public DispatcherLoop Loop { get; }

    /// <summary>Runs every queued action in order. MUST be called only from the UI loop thread (start of Update).</summary>
    public void DrainPending() => Loop.Drain();
}