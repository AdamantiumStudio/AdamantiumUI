using System.Runtime.CompilerServices;
using Adamantium.UI.Markup;
using Adamantium.UI.Markup.Building;

namespace Adamantium.UI.Core.Markup;

/// <summary>An instance built from a markup file, with the loop it was built on: one of no element is followed there.
/// </summary>
internal sealed record TrackedInstance(WeakReference<object> Instance, Dispatcher.DispatcherLoop BuiltOn);

/// <summary>The instances of a markup file that take a save on one loop - the loop of the UI instance they are in; null
/// for those built on none.</summary>
internal sealed record InstancesOfALoop(Dispatcher.DispatcherLoop Loop, List<object> Instances);

internal sealed class TrackedMarkup(string path, string builtText, string builtHash)
{
    private readonly object _sync = new();
    private readonly List<TrackedInstance> _instances = [];
    private readonly ConditionalWeakTable<object, BuildPlan> _planOf = new();
    private LoweredDocument _built;
    private LoweredDocument _current;
    private string _currentHash;

    public string Path { get; } = path;

    public SemaphoreSlim Gate { get; } = new(1, 1);

    public bool KnowsWhatWasBuilt => builtText != null;

    public void Track(object instance, string hash, List<string> diagnostics)
    {
        lock (_sync)
        {
            _instances.RemoveAll(tracked => !tracked.Instance.TryGetTarget(out _));
            var builtOn = Dispatcher.DispatcherLoop.OfThisThread;
            if (_current == null || hash == builtHash)
            {
                _instances.Add(new TrackedInstance(new WeakReference<object>(instance), builtOn));
                if (_current != null)
                {
                    ReconcileGuarded(instance, _current, diagnostics);
                }

                return;
            }

            if (hash == _currentHash)
            {
                _instances.Add(new TrackedInstance(new WeakReference<object>(instance), builtOn));
                _planOf.AddOrUpdate(instance, _current.Plan);
                return;
            }

            diagnostics.Add($"{System.IO.Path.GetFileName(Path)}: an instance was built from a version this run has not seen; it is not followed");
        }
    }

    public bool EnsureBuiltPlan()
    {
        lock (_sync)
        {
            _built ??= AumlLoader.Lower(builtText, null, [], Path);
            return _built?.Plan != null;
        }
    }

    /// <summary>The edit is what the file is now - an instance made from here on takes it - and the live instances made
    /// before, to take it each on its loop: the loop of the UI instance it is in, an element's, else the loop it was built
    /// on; null for those built on none. In one step, so no instance falls between.</summary>
    public List<InstancesOfALoop> CommitAndTakeByLoop(LoweredDocument edited, string hash)
    {
        lock (_sync)
        {
            _instances.RemoveAll(tracked => !tracked.Instance.TryGetTarget(out _));
            _current = edited;
            _currentHash = hash;
            var groups = new List<InstancesOfALoop>();
            foreach (var tracked in _instances)
            {
                if (!tracked.Instance.TryGetTarget(out var instance)) continue;

                var loop = (instance as FundamentalUIComponent)?.Dispatcher?.Loop ?? tracked.BuiltOn;
                var group = groups.Find(each => ReferenceEquals(each.Loop, loop));
                if (group == null)
                {
                    group = new InstancesOfALoop(loop, []);
                    groups.Add(group);
                }

                group.Instances.Add(instance);
            }

            return groups;
        }
    }

    /// <summary>Applies <paramref name="edited"/> to <paramref name="instances"/>, on the loop they are of; how many took
    /// it.</summary>
    public int Apply(IEnumerable<object> instances, LoweredDocument edited, List<string> diagnostics)
    {
        lock (_sync)
        {
            var applied = 0;
            foreach (var instance in instances)
            {
                if (ReconcileGuarded(instance, edited, diagnostics))
                {
                    applied++;
                }
            }

            return applied;
        }
    }


    private bool ReconcileGuarded(object instance, LoweredDocument edited, List<string> diagnostics)
    {
        try
        {
            return edited.EntityType switch
            {
                EntityType.StyleSet or EntityType.ResourceDictionary or EntityType.ThemeVariant => Rebuild(instance, edited, diagnostics),
                EntityType.Theme => Refuse(diagnostics, "a theme's own file changed - restart the application to see it"),
                _ => Reconcile(instance, edited, diagnostics),
            };
        }
        catch (Exception exception)
        {
            diagnostics.Add($"{instance.GetType().Name}: {exception.Message}");
            return false;
        }
    }

    private bool Rebuild(object instance, LoweredDocument edited, List<string> diagnostics)
    {
        if (instance is not IMarkupContent content)
        {
            return Refuse(diagnostics, $"{instance.GetType().Name} cannot be built again in place");
        }

        content.ClearMarkupContent();
        new BuildPlanExecutor(edited.Resolver, edited.Assemblies, null, diagnostics).Run(edited.Plan, instance);
        _planOf.AddOrUpdate(instance, edited.Plan);
        return true;
    }

    private bool Refuse(List<string> diagnostics, string why)
    {
        diagnostics.Add($"{System.IO.Path.GetFileName(Path)}: {why}");
        return false;
    }

    private bool Reconcile(object instance, LoweredDocument edited, List<string> diagnostics)
    {
        var from = _planOf.TryGetValue(instance, out var plan) ? plan : _built.Plan;
        var oldRoot = from.Steps.OfType<ElementStep>().FirstOrDefault();
        var newRoot = edited.Plan.Steps.OfType<ElementStep>().FirstOrDefault();
        if (oldRoot == null || newRoot == null
            || !string.Equals(oldRoot.Node.TypeReference?.Name, newRoot.Node.TypeReference?.Name, StringComparison.Ordinal))
        {
            diagnostics.Add($"{System.IO.Path.GetFileName(Path)}: the root element changed - restart the application to see it");
            return false;
        }

        var executor = new BuildPlanExecutor(edited.Resolver, edited.Assemblies, null, diagnostics);
        new BuildPlanReconciler(executor, edited.Resolver, diagnostics, instance).Reconcile(instance, oldRoot, newRoot);
        _planOf.AddOrUpdate(instance, edited.Plan);
        return true;
    }
}
