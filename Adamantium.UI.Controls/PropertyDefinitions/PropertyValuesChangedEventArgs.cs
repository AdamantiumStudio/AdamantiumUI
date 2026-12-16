using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls;

/// <summary>What was written, and to what. A null <see cref="Property"/> means every property of that object.</summary>
public class PropertyValuesChangedEventArgs : EventArgs
{
    public PropertyValuesChangedEventArgs(object target = null, PropertyDefinition property = null,
        IReadOnlyList<object> targets = null)
    {
        Target = target;
        Property = property;
        Targets = targets ?? (target == null ? Array.Empty<object>() : new[] { target });
    }

    public object Target { get; }

    public PropertyDefinition Property { get; }

    /// <summary>EVERY object the write goes to. One line of an inspector can be pointed at a whole selection, and
    /// something recording the change - undo - has to know about all of them, not only the first.</summary>
    public IReadOnlyList<object> Targets { get; }

    /// <summary>Whether <see cref="Value"/> is known: a value written through the line's binding, once written. Not for
    /// a value taken back, nor for one written into the parts of the object the property holds.</summary>
    public bool HasValue { get; private set; }

    /// <summary>The value written to every target. Reading the targets back says the same only once they have taken it:
    /// a target living on another thread (<see cref="Binding.WorkOnSourceThread"/>) takes it there, later.</summary>
    public object Value { get; private set; }

    /// <summary>The object each target's write sets a property of, in the order of <see cref="Targets"/>: for
    /// <c>Body.Mass</c>, the body. Null for a target the line writes nothing on.</summary>
    public IReadOnlyList<object> WrittenObjects =>
        _writtenObjects ??= RowStillHere() ? Row.WrittenObjects() : Array.Empty<object>();

    /// <summary>The property of the <see cref="WrittenObjects"/> the write sets: <c>Mass</c> for <c>Body.Mass</c>, the
    /// struct's own for a path into one - <c>Size</c> for <c>Box.Size.X</c>.</summary>
    public string WrittenProperty => _writtenProperty ??= RowStillHere() ? Row.WrittenProperty : null;

    // The row written, which says both when asked: paths are walked only for whoever reads them.
    internal PropertyRow Row { get; init; }

    /// <summary>The line the edited row showed: <see cref="Property"/> itself, or the item's own copy of it in a list, for
    /// words that are the item's. <see cref="Property"/> is what to write back through.</summary>
    public PropertyDefinition Line { get; init; }

    // The row still stands for this line: one reused for another since has nothing to say about it.
    private bool RowStillHere() =>
        Row != null && ReferenceEquals(Row.Definition, Line ?? Property) && ReferenceEquals(Row.Targets, Targets);

    private IReadOnlyList<object> _writtenObjects;
    private string _writtenProperty;

    /// <summary>Whether the value is still being moved - a spinner held, dragged or turned - and another write of the same
    /// line follows; <see cref="PropertyGrid.ValueCommitted"/> says when it is settled.</summary>
    public bool IsInteractive { get; internal set; }

    /// <summary>What the editor gave to be written, told before the write (<see cref="PropertyGrid.ValueChanging"/>) so that
    /// what it names can be readied; conversion may still change it (<see cref="Value"/>). Null for a value taken back.</summary>
    public object ValueToWrite { get; internal set; }

    internal void Wrote(object value)
    {
        Value = value;
        HasValue = true;
    }
}
