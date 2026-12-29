using System.Collections;
using Adamantium.Core.Reflection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A choice from a list: an enum, or whatever the application offers. An enum fills the list by itself.</summary>
public class SelectorDefinition : PropertyDefinition
{
    public static readonly AdamantiumProperty ItemsSourceProperty = AdamantiumProperty.Register(nameof(ItemsSource),
        typeof(IEnumerable), typeof(SelectorDefinition), new PropertyMetadata(null, OnChoicesChanged));

    public static readonly AdamantiumProperty EnumTypeProperty = AdamantiumProperty.Register(nameof(EnumType),
        typeof(Type), typeof(SelectorDefinition), new PropertyMetadata(null, OnChoicesChanged));

    /// <summary>The property of an item that IS the value, when the list is of objects and the line binds one of their
    /// fields. Empty means the item itself is the value, which is the ordinary case.</summary>
    public static readonly AdamantiumProperty ValuePathProperty = AdamantiumProperty.Register(nameof(ValuePath),
        typeof(String), typeof(SelectorDefinition), new PropertyMetadata(null, OnChoicesChanged));

    /// <summary>What the list shows of each choice; null shows the choice as text. An enum's values named in the
    /// application's language: <c>{Localize Strings, Key={Binding StringFormat='Alpha{0}'}}</c>.</summary>
    public static readonly AdamantiumProperty ItemTemplateProperty = AdamantiumProperty.Register(nameof(ItemTemplate),
        typeof(DataTemplate), typeof(SelectorDefinition), new PropertyMetadata(null, OnChoicesChanged));

    // The list a line offers ARRIVES, by a binding pushed after the panel was built: a row made over an empty list would
    // go on offering nothing, and stand blank beside an object that has a value.
    private static void OnChoicesChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as SelectorDefinition)?.Relayout();

    public String ValuePath
    {
        get => GetValue<String>(ValuePathProperty);
        set => SetValue(ValuePathProperty, value);
    }

    private DataTemplate _editor;

    public IEnumerable ItemsSource
    {
        get => GetValue<IEnumerable>(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    /// <summary>Fills the list from an enum's values, so an enum property needs no list of its own.</summary>
    public Type EnumType
    {
        get => GetValue<Type>(EnumTypeProperty);
        set => SetValue(EnumTypeProperty, value);
    }

    public DataTemplate ItemTemplate
    {
        get => GetValue<DataTemplate>(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Choice() });

    // Read only, the value is shown as the list shows it - when the value is the choice itself.
    protected internal override DataTemplate DefaultValueTemplate =>
        String.IsNullOrEmpty(ValuePath) ? ItemTemplate : null;

    /// <summary>The choices for this property: the explicit list, else the enum's values, else nothing. The same list
    /// each time while the enum stays, so an editor refilled with it keeps its items.</summary>
    public IEnumerable GetChoices()
    {
        if (ItemsSource != null) return ItemsSource;
        if (EnumType is not { IsEnum: true } type) return null;

        if (_enumValuesOf != type)
        {
            _enumValues = EnumValues.Get(type);
            _enumValuesOf = type;
        }

        return _enumValues;
    }

    private object[] _enumValues;
    private Type _enumValuesOf;

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is not DropDown drop) return;

        if (ItemTemplate != null)
        {
            drop.ItemTemplate = ItemTemplate;
        }

        drop.ItemsSource = GetChoices();
        ShowIn(drop, value);
    }

    protected internal override object ReadEditor(IUIComponent editor) => ReadFrom(editor as Selector);

    // The selector finds the item whose ValuePath reads as the value; an editor that brings its own choices keeps them.
    private protected void ShowIn(Selector selector, object value)
    {
        if (!String.IsNullOrEmpty(ValuePath))
        {
            selector.SelectedValuePath = ValuePath;
        }

        selector.SelectedValue = value;
        selector.SelectValue(value);
    }

    private protected static object ReadFrom(Selector selector) =>
        selector?.SelectedItem == null ? null : selector.SelectedValue;
}
