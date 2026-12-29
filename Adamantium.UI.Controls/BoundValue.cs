using System;
using System.Globalization;
using Adamantium.UI.Core;
using Adamantium.Localization;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>One value produced by a real <see cref="BindingBase"/> against one object - how an inspector row or grid cell
/// reads and writes, with converters and validation included. Joins the row's logical tree.</summary>
internal sealed class BoundValue : FundamentalUIComponent
{
    /// <summary>Two-way by default, so an editor writing here reaches the object without every binding in every
    /// inspector having to spell <c>Mode=TwoWay</c>.</summary>
    public static readonly AdamantiumProperty ValueProperty = AdamantiumProperty.Register(nameof(Value),
        typeof(object), typeof(BoundValue),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    private bool _writing;
    private bool _writable;
    private BindingExpressionBase _expression;
    private Binding _converting;

    /// <summary>What <paramref name="binding"/> answers on <paramref name="target"/>, asked once; null for either
    /// missing.</summary>
    public static object ReadOnce(object target, BindingBase binding)
    {
        if (target == null || binding == null)
            return null;

        var probe = new BoundValue();
        probe.PointAt(target, binding);
        var value = probe.Value;
        probe.Release();
        return value;
    }

    /// <summary>Reads once what <paramref name="binding"/> answers on <paramref name="target"/>, and of what type that
    /// is; false where it has no such member.</summary>
    public static bool TryReadOnce(object target, BindingBase binding, out object value, out Type type)
    {
        value = null;
        type = null;
        if (target == null || binding == null)
            return false;

        var probe = new BoundValue();
        probe.PointAt(target, binding);
        var reads = probe.Reads;
        if (reads)
        {
            value = probe.Value;
            type = probe.SourceType;
        }

        probe.Release();
        return reads;
    }

    /// <summary>Writes <paramref name="value"/> to <paramref name="target"/> through <paramref name="binding"/>, once - on
    /// <paramref name="sourceThread"/> when one is given, the target living on another thread; false for either
    /// missing.</summary>
    public static bool WriteOnce(object target, BindingBase binding, object value, ISourceThread sourceThread)
    {
        if (target == null || binding == null)
            return false;

        var probe = new BoundValue();
        BindingEngine.SetSourceThread(probe, sourceThread);
        probe.PointAt(target, binding);

        // A write may still wait on the source's thread: holding this value already, the target soon would not.
        if (sourceThread != null && Equals(probe.Value, value))
            probe._expression?.UpdateSource();
        else
            probe.Value = value;

        probe.Release();
        return true;
    }

    /// <summary>Takes away what was written to <paramref name="target"/> where <paramref name="binding"/> points, once;
    /// false when nothing was.</summary>
    public static bool ResetOnce(object target, BindingBase binding)
    {
        var probe = new BoundValue();
        probe.PointAt(target, binding);
        var dropped = probe.Reset();
        probe.Release();
        return dropped;
    }

    /// <summary>Whether the object this was pointed at HAS what the binding asks for. False is not "the value is
    /// empty" - it is "this is not one of the objects the line is about", which is what a wire is to a line about
    /// nodes.</summary>
    public bool Reads { get; private set; }

    /// <summary>Whether what the object holds was WRITTEN there, as against inherited from a style or a theme. What
    /// tells an edit from the way the object always looked.</summary>
    public bool IsEdited => _expression?.IsSourceEdited ?? false;

    /// <summary>Whether a value written here reaches the object: not through a one-way binding, nor into a property
    /// whose setter is the object's own.</summary>
    public bool Writes => _writable && (_expression?.IsSourceWritable ?? false);

    public Type SourceType => _expression?.SourceType ?? Value?.GetType();

    /// <summary>The object a value written here sets a property of; null where there is none.</summary>
    public object WrittenObject => _expression?.WrittenObject;

    /// <summary>The property of <see cref="WrittenObject"/> a value written here sets.</summary>
    public string WrittenProperty => _expression?.WrittenProperty;

    internal Type DeclaredType =>
        _converting == null && _expression?.SourceType is { } type && type != typeof(object) ? type : null;

    /// <summary>Runs a change made inside the value held - an item added to a list - where the object lives, as a value
    /// written here would go.</summary>
    internal void ChangeSource(Action change)
    {
        if (_expression == null)
        {
            change();
            return;
        }

        _expression.ChangeSource(change);
    }

    internal int Slot { get; set; }

    internal bool Agrees { get; set; }

    internal bool WasEdited { get; set; }

    /// <summary>Raised when the SOURCE moved the value - not when we wrote it ourselves.</summary>
    public event EventHandler Changed;

    public object Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Points this at one object through the declared binding. The binding is CLONED: the same declaration
    /// serves every selected object and every row of a table at once, and one shared expression could not.</summary>
    public void PointAt(object source, BindingBase declared)
    {
        BindingEngine.ClearBindings(this);

        // CLEARED, not assigned null: a written value is LOCAL and outranks the binding's slot, so it would shadow
        // every value the new binding produces. BOTH slots - a binding whose source value is null leaves the target
        // alone rather than clobbering it, so a reused carrier keeps what the LAST object produced.
        ClearValue(ValueProperty);
        ClearValue(ValueProperty, ValuePriority.Binding);
        _writable = false;
        _expression = null;
        _converting = null;
        Reads = false;

        if (declared == null || source == null) return;

        var binding = (BindingBase)declared.Clone();

        // A plain {Binding Member} means "off the object being inspected". One that names its own source, element or
        // ancestor said where to look, and is left exactly as written. The object being inspected may live on another
        // thread - a game world's - and is written there when the tree names that thread.
        if (binding is Binding { Source: null, ElementName: null } plain)
        {
            plain.Source = source;
            plain.WorkOnSourceThread = true;
        }

        // A binding written OneWay is a value to look at - Default is two-way here, because this property says so. Saying
        // "written" when nothing was written would leave the inspector showing a number the object never took.
        _writable = binding is not Binding { Mode: BindingMode.OneWay or BindingMode.OneTime };

        // Synchronous, unlike an ordinary target binding: a source change is normally coalesced to once per frame, and
        // the frame-final value is exactly right for something being DRAWN. This is not being drawn - it is what a row
        // is asked for, in the same breath it is pointed at an object, with no frame in between.
        binding.IsImmediate = true;
        _converting = binding is Binding { Converter: not null } converted ? converted : null;

        _expression = BindingEngine.SetBinding(this, ValueProperty, binding);
        Reads = _expression?.IsResolved ?? false;
    }

    /// <summary>Writes through the binding to the object. False when the binding cannot write, or when what an editor
    /// produced will not fit what the object holds - a refusal, which is what validation looks like from here.</summary>
    public bool Write(object value)
    {
        if (!Writes || ReferenceEquals(value, AdamantiumProperty.UnsetValue)) return false;

        // WHAT THE PROPERTY TAKES, and only failing that what is in it now. A property typed Brush holding a solid
        // color takes a picture just as well, and asking the value being replaced what fits refused every kind but
        // the one already there - a row could put a color over a color for ever and never put a picture there once.
        // Through a converter the editor's value is the converter's to take: a color picked for a vector the object
        // keeps fits once converted back, and was refused for not being a vector already.
        var sourceType = SourceType;
        var held = sourceType == typeof(object) ? Value?.GetType() : sourceType;
        if (_converting == null && held != null && DateTimeValues.IsDate(held))
        {
            if (value is DateTime picked) value = DateTimeValues.FromDateTime(picked, held, Value);
            else if (value is DateTimeOffset moment) value = DateTimeValues.FromMoment(moment, held, Value);
        }

        if (_converting != null)
        {
            if (!ConvertsBack(value, sourceType)) return false;
        }
        else if (!TryConvert(value, sourceType, out value))
        {
            return false;
        }

        _writing = true;
        try
        {
            SetCurrentValue(ValueProperty, value);
            _expression.ShowWhatWasTaken();
        }
        finally
        {
            _writing = false;
        }

        return true;
    }

    /// <summary>Takes the written value away, so whatever the object would hold without it comes back. False when
    /// there is nothing written to take away - a plain object's property knows no such thing.</summary>
    public bool Reset() => _expression?.ResetSource() ?? false;

    public void Release() => BindingEngine.ClearBindings(this);

    private bool ConvertsBack(object value, Type sourceType)
    {
        var back = _converting.Converter.ConvertBack(value, sourceType, _converting.ConverterParameter, CultureInfo.CurrentCulture);
        if (ReferenceEquals(back, AdamantiumProperty.UnsetValue)) return false;
        return sourceType == null || back == null || sourceType.IsInstanceOfType(back) || TryConvert(back, sourceType, out _);
    }

    /// <summary>Turns what an editor produced into what the object will take - a string into a number, a chosen item
    /// into its underlying value. False refuses, and refusing is the point: a value that will not fit must not be
    /// reported as written.</summary>
    internal static bool TryConvert(object edited, Type target, out object value) => TryConvert(edited, target, false, out value);

    internal static bool TryConvert(object edited, Type target, bool invariant, out object value)
    {
        value = edited;
        if (target == null) return true;
        if (edited == null) return !target.IsValueType || Nullable.GetUnderlyingType(target) != null;
        if (target.IsInstanceOfType(edited)) return true;

        var underlying = Nullable.GetUnderlyingType(target) ?? target;

        if (underlying.IsEnum)
        {
            if (!Enum.TryParse(underlying, edited.ToString(), ignoreCase: true, out var parsed)) return false;

            value = parsed;
            return true;
        }

        // The USER'S culture first - "2,5" is what a Russian keyboard produces and what the editor showed him - and the
        // invariant one after it, because a value that came from a file or from code is written "2.5" whatever the
        // machine is set to. Trying only one of the two makes half the sources unparsable.
        return !invariant && Convert(edited, underlying, Languages.Culture, out value)
               || Convert(edited, underlying, CultureInfo.InvariantCulture, out value);
    }

    private static bool Convert(object edited, Type target, IFormatProvider culture, out object value)
    {
        try
        {
            value = System.Convert.ChangeType(edited, target, culture);
            return true;
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            value = edited;
            return false;
        }
    }

    private static void OnValueChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is BoundValue { _writing: false } bound) bound.Changed?.Invoke(bound, EventArgs.Empty);
    }
}
