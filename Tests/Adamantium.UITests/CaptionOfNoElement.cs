using Adamantium.UI.Core;

namespace Adamantium.UITests;

/// <summary>A header, a word of a dictionary: written in the language's culture, on no element.</summary>
internal sealed class CaptionOfNoElement : AdamantiumComponent
{
    public static readonly AdamantiumProperty TextProperty = AdamantiumProperty.Register(nameof(Text), typeof(string),
        typeof(CaptionOfNoElement), new PropertyMetadata(null));

    public string Text => GetValue<string>(TextProperty);
}
