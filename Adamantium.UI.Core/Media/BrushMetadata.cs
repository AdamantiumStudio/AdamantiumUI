using System;

namespace Adamantium.UI.Core.Media;

/// <summary>The metadata of a brush's property: a frozen brush refuses a value written to it, however it is written - code,
/// markup, a style, a binding, an animation or an inspector alike.</summary>
public class BrushMetadata : PropertyMetadata
{
    public BrushMetadata(object defaultValue)
        : base(defaultValue)
    {
        WriteCheckCallback = KeptWhenFrozen;
    }

    public BrushMetadata(object defaultValue, PropertyChangedCallback propertyChangedCallback)
        : base(defaultValue, propertyChangedCallback)
    {
        WriteCheckCallback = KeptWhenFrozen;
    }

    public BrushMetadata(object defaultValue, PropertyMetadataOptions options)
        : base(defaultValue, options)
    {
        WriteCheckCallback = KeptWhenFrozen;
    }

    public BrushMetadata(object defaultValue, PropertyChangedCallback propertyChangedCallback,
        CoerceValueCallback coerceValueCallback)
        : base(defaultValue, propertyChangedCallback, coerceValueCallback)
    {
        WriteCheckCallback = KeptWhenFrozen;
    }

    public BrushMetadata(object defaultValue, PropertyMetadataOptions options, PropertyChangedCallback propertyChangedCallback)
        : base(defaultValue, options, propertyChangedCallback)
    {
        WriteCheckCallback = KeptWhenFrozen;
    }

    public BrushMetadata(object defaultValue, PropertyMetadataOptions options, CoerceValueCallback coerceValueCallback)
        : base(defaultValue, options, coerceValueCallback)
    {
        WriteCheckCallback = KeptWhenFrozen;
    }

    public BrushMetadata(object defaultValue, PropertyMetadataOptions options, PropertyChangedCallback propertyChangedCallback,
        CoerceValueCallback coerceValueCallback)
        : base(defaultValue, options, propertyChangedCallback, coerceValueCallback)
    {
        WriteCheckCallback = KeptWhenFrozen;
    }

    // A frozen brush is shared - a named color, a theme's, a render snapshot: a value written to it would change every
    // place that paints with it.
    private static void KeptWhenFrozen(AdamantiumComponent component, object value)
    {
        if (component is Brush { IsFrozen: true })
        {
            throw new InvalidOperationException("The brush is frozen: copy it to change it.");
        }
    }
}
