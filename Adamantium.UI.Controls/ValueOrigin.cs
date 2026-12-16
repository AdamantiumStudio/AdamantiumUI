namespace Adamantium.UI.Controls;

/// <summary>Where an inspected element's value comes from, as an inspector row tells it beside the value.</summary>
public enum ValueOrigin
{
    /// <summary>Nothing to tell: the line is not an element's registered property.</summary>
    None,

    /// <summary>Written on the element itself.</summary>
    Local,

    /// <summary>Given by a binding.</summary>
    Binding,

    /// <summary>Set by a style.</summary>
    Style,

    /// <summary>Given by the template that made the element.</summary>
    Template,

    /// <summary>Set by a trigger.</summary>
    Trigger,

    /// <summary>Moved by an animation.</summary>
    Animation,

    /// <summary>Handed down by an ancestor.</summary>
    Inherited,

    /// <summary>The property's own default: nothing gave it a value.</summary>
    Default,

    /// <summary>Worked out by the element, never written: an actual size.</summary>
    ReadOnly
}
