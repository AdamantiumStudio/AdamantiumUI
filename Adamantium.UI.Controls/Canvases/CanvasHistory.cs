using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>The drawing's undo history, held by the application; the canvas opens and closes one step per gesture
/// (<see cref="InfiniteCanvas.BeginEdit"/>). Steps are before/after snapshots, so any item is undoable.</summary>
public sealed class CanvasHistory : System.ComponentModel.INotifyPropertyChanged
{
    private readonly List<ICanvasStep> _done = new();
    private readonly List<ICanvasStep> _undone = new();

    private int _limit = 200;

    /// <summary>How many steps are stored. Drawing is a long session and a step holds a list the size of the scene, so
    /// this is a memory ceiling rather than a rule about what is worth remembering.</summary>
    public int Limit
    {
        get => _limit;
        set
        {
            _limit = Math.Max(1, value);
            Trim();
        }
    }

    /// <summary>Raised whenever there is something new to undo or redo - what a button watches to enable itself.
    /// </summary>
    public event EventHandler Changed;

    /// <summary>...and the same news as a property change, so a button can simply BIND its enabled state to
    /// <see cref="CanUndo"/> instead of being wired to the event by hand.</summary>
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

    // Both, always: the two are the same news said twice, and a raise that told only one of them would leave whichever
    // listener used the other one stale.
    private void Announce()
    {
        Changed?.Invoke(this, EventArgs.Empty);
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CanUndo)));
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CanRedo)));
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(NextUndo)));
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(NextRedo)));
    }

    /// <summary>Whether there is anything left to take back. A button with nothing to undo says so by being off: a
    /// press that does nothing is a press that leaves a person wondering what they missed.</summary>
    public bool CanUndo => _done.Count > 0;

    public bool CanRedo => _undone.Count > 0;

    /// <summary>What the next undo would put back, for a menu that says so. Empty when there is nothing.</summary>
    public string NextUndo => _done.Count > 0 ? _done[^1].Reason : string.Empty;

    public string NextRedo => _undone.Count > 0 ? _undone[^1].Reason : string.Empty;

    /// <summary>The step the next undo takes back, and the one the next redo puts back; null when there is none.
    /// </summary>
    public ICanvasStep StepToUndo => _done.Count > 0 ? _done[^1] : null;

    public ICanvasStep StepToRedo => _undone.Count > 0 ? _undone[^1] : null;

    public int ForgottenSteps { get; private set; }

    /// <summary>The step pushed, undone or redone last - what the latest <see cref="Changed"/> is about, for a listener
    /// that follows what a step touched; null once the history is cleared.</summary>
    public ICanvasStep LastStep { get; private set; }

    /// <summary>What was done with <see cref="LastStep"/>: pushed as a new edit, undone or redone - or the history
    /// cleared.</summary>
    public CanvasHistoryChange LastChange { get; private set; }

    /// <summary>Carries every step over to a plane laid out anew, the newest first; one that cannot follow is forgotten
    /// with everything that leans on it. Announced as <see cref="CanvasHistoryChange.Remapped"/>: nothing was done.
    /// </summary>
    public void Remap(ICanvasRemap remap)
    {
        if (remap == null || (_done.Count == 0 && _undone.Count == 0)) return;

        var last = LastStep;
        LastStep = null;
        var done = _done.Count;
        Carry(_done, remap, last);
        ForgottenSteps += done - _done.Count;
        Carry(_undone, remap, last);
        LastChange = CanvasHistoryChange.Remapped;
        Announce();
    }

    // From the end, which is the next to take back either way: a step that cannot follow takes with it the ones before
    // it in the list - done before it, or to be redone after it.
    private void Carry(List<ICanvasStep> steps, ICanvasRemap remap, ICanvasStep last)
    {
        for (var index = steps.Count - 1; index >= 0; index--)
        {
            var step = steps[index];
            var carried = step.Remapped(remap);
            if (carried == null)
            {
                steps.RemoveRange(0, index + 1);
                return;
            }

            steps[index] = carried;
            if (ReferenceEquals(step, last))
            {
                LastStep = carried;
            }
        }
    }

    /// <summary>Forgets everything - a new drawing, or one just loaded.</summary>
    public void Clear()
    {
        if (_done.Count == 0 && _undone.Count == 0) return;

        _done.Clear();
        _undone.Clear();
        ForgottenSteps = 0;
        LastStep = null;
        LastChange = CanvasHistoryChange.Cleared;
        Announce();
    }

    public bool Undo(ICanvasScene scene)
    {
        if (scene == null || _done.Count == 0) return false;

        var step = _done[^1];
        _done.RemoveAt(_done.Count - 1);
        step.Apply(scene, forward: false);
        _undone.Add(step);
        LastStep = step;
        LastChange = CanvasHistoryChange.Undone;

        Announce();
        return true;
    }

    public bool Redo(ICanvasScene scene)
    {
        if (scene == null || _undone.Count == 0) return false;

        var step = _undone[^1];
        _undone.RemoveAt(_undone.Count - 1);
        step.Apply(scene, forward: true);
        _done.Add(step);
        LastStep = step;
        LastChange = CanvasHistoryChange.Redone;

        Announce();
        return true;
    }

    /// <summary>Records ONE change to the scene as a step. For a change that happens all at once - a clear, a paste, a
    /// line written in a panel; a GESTURE is spread over many events and the canvas opens and closes its own step
    /// around it instead (<see cref="InfiniteCanvas.BeginEdit"/>).</summary>
    public void Record(ICanvasScene scene, string reason, Action change)
    {
        if (scene == null || change == null) return;

        CanvasStep.Snapshot(scene, out var before, out var wasAt);
        change();
        CanvasStep.Snapshot(scene, out var after, out var isAt);

        Push(new CanvasStep(reason, before, after, wasAt, isAt));
    }

    /// <summary>Adds a step. A new one throws away whatever was undone: the drawing has taken a different turn, and a
    /// redo onto it would put back something that no longer follows from anything.
    /// <para>Public, because the canvas is not the only thing that changes a drawing: an inspector writing a color
    /// records its own step, and so may an application with edits of its own.</para></summary>
    public void Push(ICanvasStep step)
    {
        if (step == null) return;
        if (step is CanvasStep { IsSomething: false } or CanvasPropertyStep { IsSomething: false }) return;

        _done.Add(step);
        _undone.Clear();
        LastStep = step;
        LastChange = CanvasHistoryChange.Pushed;
        Trim();

        Announce();
    }

    private void Trim()
    {
        while (_done.Count > _limit)
        {
            _done.RemoveAt(0);
            ForgottenSteps++;
        }
    }
}
