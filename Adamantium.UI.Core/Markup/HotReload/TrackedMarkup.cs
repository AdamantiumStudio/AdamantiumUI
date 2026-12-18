using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Adamantium.UI.Markup;
using Adamantium.UI.Markup.Building;
using Adamantium.UI.Core.Markup.HotReload;

namespace Adamantium.UI.Core.Markup;

/// <summary>A markup file as one load of its code has it: the instances built from it there and the edits they took. It
/// goes with that code; the code loaded again has one of its own.</summary>
internal sealed class TrackedMarkup(string path, string builtText, string builtHash, AssemblyLoadContext code)
{
    private readonly object _sync = new();
    private readonly List<TrackedInstance> _instances = [];
    private readonly ConditionalWeakTable<object, BuildPlan> _planOf = new();
    private LoweredDocument _built;
    private LoweredDocument _current;
    private string _currentHash;

    // Once an edit, or a part of one, could not be patched in: a later apply finds nothing more to change, yet lacks it.
    private bool _missedEdits;

    public string Path { get; } = path;

    /// <summary>The context the code built from the file is loaded in.</summary>
    public AssemblyLoadContext Code { get; } = code;

    /// <summary>The hash of the file's text as last taken: built from, or taken to apply. A save is told apart by what it
    /// says: two within one tick of the file clock share a write time.</summary>
    public string TakenHash { get; set; }

    public SemaphoreSlim Gate { get; } = new(1, 1);

    public bool KnowsWhatWasBuilt => builtText != null;

    /// <summary>Whether its instances lack a part of an edit, which only its code loaded anew shows.</summary>
    public bool MissedEdits
    {
        get
        {
            lock (_sync)
            {
                return _missedEdits;
            }
        }
    }

    /// <summary>Reads <paramref name="text"/> against the types its code sees: its own and those never unloaded, not the
    /// same types of the code before or after it.</summary>
    public LoweredDocument Lower(string text, List<string> diagnostics) =>
        AumlLoader.Lower(text, FindAssemblies(), new ListDiagnosticSink(diagnostics), Path);

    public void Track(object instance, string hash, List<string> diagnostics)
    {
        lock (_sync)
        {
            _instances.RemoveAll(tracked => !tracked.Instance.TryGetTarget(out _));
            var builtIn = IUIContext.OfThisThread;
            if (_current == null || hash == builtHash)
            {
                _instances.Add(new TrackedInstance(new WeakReference<object>(instance), builtIn));
                if (_current != null)
                {
                    ReconcileGuarded(instance, _current, diagnostics);
                }

                return;
            }

            if (hash == _currentHash)
            {
                _instances.Add(new TrackedInstance(new WeakReference<object>(instance), builtIn));
                _planOf.AddOrUpdate(instance, _current.Plan);
                return;
            }

            _missedEdits = true;
            diagnostics.Add($"{System.IO.Path.GetFileName(Path)}: an instance was built from a version this run has not seen; it is not followed");
        }
    }

    public bool EnsureBuiltPlan()
    {
        lock (_sync)
        {
            _built ??= Lower(builtText, []);
            return _built?.Plan != null;
        }
    }

    /// <summary>The edit is what the file is now - an instance made from here on takes it - and the live instances made
    /// before, to take it each in its context: the one it is in, an element's, else the one it was built in; null for
    /// those built in none. In one step, so no instance falls between.</summary>
    public List<InstancesOfAContext> CommitAndTakeByContext(LoweredDocument edited, string hash)
    {
        lock (_sync)
        {
            _instances.RemoveAll(tracked => !tracked.Instance.TryGetTarget(out _));
            _current = edited;
            _currentHash = hash;
            var groups = new List<InstancesOfAContext>();
            foreach (var tracked in _instances)
            {
                if (!tracked.Instance.TryGetTarget(out var instance))
                    continue;

                var context = (instance as FundamentalUIComponent)?.UIContext ?? tracked.BuiltIn;
                var group = groups.Find(each => ReferenceEquals(each.Context, context));
                if (group == null)
                {
                    group = new InstancesOfAContext(context, []);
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

    private IEnumerable<Assembly> FindAssemblies() => AppDomain.CurrentDomain.GetAssemblies()
        .Where(assembly => !assembly.IsCollectible || AssemblyLoadContext.GetLoadContext(assembly) == Code);

    private bool ReconcileGuarded(object instance, LoweredDocument edited, List<string> diagnostics)
    {
        var problems = new List<string>();
        var isApplied = false;
        try
        {
            isApplied = edited.EntityType switch
            {
                EntityType.StyleSet or EntityType.ResourceDictionary or EntityType.ThemeVariant => Rebuild(instance, edited, problems),
                EntityType.Theme => Refuse(problems, "a theme's own file changed - restart the application to see it"),
                EntityType.MarkupSingleton => Refuse(problems, "it is read once, as its code is loaded - build it again to see the change"),
                _ => Reconcile(instance, edited, problems),
            };
        }
        catch (Exception exception)
        {
            problems.Add($"{instance.GetType().Name}: {exception.Message}");
        }

        _missedEdits |= problems.Any(ListDiagnosticSink.IsError);
        diagnostics.AddRange(problems);
        return isApplied;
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
        var reconciler = new BuildPlanReconciler(executor, edited.Resolver, diagnostics, instance);
        if (instance is IMarkupEdited root)
        {
            ReconcileTold(root, reconciler, oldRoot, newRoot);
        }
        else
        {
            reconciler.Reconcile(instance, oldRoot, newRoot);
        }

        _planOf.AddOrUpdate(instance, edited.Plan);
        return true;
    }

    private static void ReconcileTold(IMarkupEdited root, BuildPlanReconciler reconciler, ElementStep oldRoot, ElementStep newRoot)
    {
        root.BeginMarkupEdit();
        try
        {
            reconciler.Reconcile(root, oldRoot, newRoot);
        }
        finally
        {
            root.EndMarkupEdit();
        }
    }
}
