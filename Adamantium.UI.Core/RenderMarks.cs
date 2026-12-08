using System.Collections.Generic;
using System.Threading;

namespace Adamantium.UI.Core;

/// <summary>The render marks of one UI instance: the scope its elements mark into until a stage claims them, every scope
/// its stages record from, and the instance's frame, which tells a scope what its clears may drop. Another instance's
/// marks are never cleared, woken or forced from here.</summary>
public sealed class RenderMarks
{
    private readonly Dispatcher.DispatcherLoop _loop;

    // The scopes of this instance, for its once-per-frame clear: one per stage and window, never per component.
    private readonly List<RenderDirtyScope> _scopes = [];

    private long _frame;

    internal RenderMarks(Dispatcher.DispatcherLoop loop)
    {
        _loop = loop;
        Default = new RenderDirtyScope { Loop = loop };
        Add(Default);
    }

    /// <summary>The scope this instance's elements mark into until a stage claims them.</summary>
    public RenderDirtyScope Default { get; }

    /// <summary>The instance's frame, moved on as each of its frames ends: a mark taken while a scope records outlives the
    /// clears of the frame it was taken in.</summary>
    public long Frame => Interlocked.Read(ref _frame);

    /// <summary>A frame of this instance has been drawn.</summary>
    public void EndFrame() => Interlocked.Increment(ref _frame);

    /// <summary>Makes <paramref name="scope"/> one of this instance's - what a root claiming it for its stage does - and
    /// takes it from the instance it was of.</summary>
    public void Add(RenderDirtyScope scope)
    {
        if (ReferenceEquals(scope.Marks, this)) return;

        scope.Marks?.Remove(scope);
        lock (_scopes) _scopes.Add(scope);
        scope.Marks = this;
        scope.Loop ??= _loop;
    }

    internal void Remove(RenderDirtyScope scope)
    {
        lock (_scopes) _scopes.Remove(scope);
    }

    /// <summary>Every scope of this instance.</summary>
    public IReadOnlyList<RenderDirtyScope> All()
    {
        lock (_scopes) return _scopes.ToArray();
    }

    /// <summary>Whether any stage of this instance has work - the content, the popups, the adorners: a menu whose item
    /// just lit up marks its own scope, and a loop that asked only the content would sleep with that frame owed.</summary>
    public bool AnyHasWork
    {
        get
        {
            foreach (var scope in All())
                if (scope.HasWork) return true;

            return false;
        }
    }

    /// <summary>Clears every scope of this instance - after its windows and stages have recorded.</summary>
    public void Clear()
    {
        foreach (var scope in All()) scope.Clear();
    }

    /// <summary>A structural change nobody can name: no scope of this instance can be ruled out.</summary>
    public void MarkStructural()
    {
        foreach (var scope in All()) scope.MarkStructural();
    }

    /// <summary>A move nobody can place - a transform a drawing holds: every scope of this instance re-captures.
    /// </summary>
    public void MarkTransform()
    {
        foreach (var scope in All()) scope.MarkTransform(null);
    }

    /// <summary>A state swap has begun in this instance (a theme, a DPI change): every scope walks in full until its
    /// cascade drains, or a window would keep replaying what it recorded before.</summary>
    public void ForceStructuralUntilSettled()
    {
        foreach (var scope in All()) scope.ForceStructuralUntilSettled();
    }

    /// <summary>A layout pass of this instance found nothing to do: the cascade has drained.</summary>
    public void NotifyLayoutSettled()
    {
        foreach (var scope in All()) scope.NotifyLayoutSettled();
    }
}
