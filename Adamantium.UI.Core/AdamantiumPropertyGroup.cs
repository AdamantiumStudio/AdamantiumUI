namespace Adamantium.UI.Core;

/// <summary>
/// Registers a class's properties that share their owner and how a change of theirs is told, so each is registered by
/// its name, type and default alone. Declare the group above the properties it registers: statics start in order.
/// </summary>
public sealed class AdamantiumPropertyGroup
{
   private readonly Type ownerType;
   private readonly Func<object, PropertyMetadata> makeMetadata;

   public AdamantiumPropertyGroup(Type ownerType)
      : this(ownerType, defaultValue => new PropertyMetadata(defaultValue))
   {
   }

   public AdamantiumPropertyGroup(Type ownerType, PropertyChangedCallback propertyChangedCallback)
      : this(ownerType, defaultValue => new PropertyMetadata(defaultValue, propertyChangedCallback))
   {
   }

   public AdamantiumPropertyGroup(Type ownerType, PropertyMetadataOptions options,
      PropertyChangedCallback propertyChangedCallback)
      : this(ownerType, defaultValue => new PropertyMetadata(defaultValue, options, propertyChangedCallback))
   {
   }

   private AdamantiumPropertyGroup(Type ownerType, Func<object, PropertyMetadata> makeMetadata)
   {
      this.ownerType = ownerType;
      this.makeMetadata = makeMetadata;
   }

   public AdamantiumProperty RegisterProperty(string name, Type propertyType, object defaultValue) =>
      AdamantiumProperty.Register(name, propertyType, ownerType, makeMetadata(defaultValue));

   /// <summary>Registers a property only the component itself writes, by
   /// <see cref="AdamantiumComponent.SetReadOnlyValue"/>.</summary>
   public AdamantiumProperty RegisterReadOnlyProperty(string name, Type propertyType, object defaultValue) =>
      AdamantiumProperty.RegisterReadOnly(name, propertyType, ownerType, makeMetadata(defaultValue));
}
