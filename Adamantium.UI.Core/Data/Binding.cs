using System.Collections.ObjectModel;
using Adamantium.UI.Core.MarkupExtensions;

namespace Adamantium.UI.Core.Data;

public class Binding : BindingBase
{
   public Binding()
   {
   }

   public Binding(string path)
   {
      Path = new PropertyPath(path);
   }

   internal bool PropertyPathChanged;
   private PropertyPath path;

   // The positional argument of {Binding <path>} maps here (the markup-extension default property).
   [DefaultProperty]
   public PropertyPath Path
   {
      get => path;
      set
      {
         path = value;
         PropertyPathChanged = true;
      }
   }
   
   public override object Clone() => CopiedBindingInto(new Binding());

   /// <summary>Gives <paramref name="binding"/> all this binding says - its path, source, mode, conversion and what every
   /// binding says of its value: what a binding deriving from this one clones itself with.</summary>
   protected T CopiedBindingInto<T>(T binding) where T : Binding
   {
      binding.Mode = Mode;
      binding.Source = Source;
      binding.Converter = Converter;
      binding.ConverterParameter = ConverterParameter;
      binding.UpdateSourceTrigger = UpdateSourceTrigger;
      binding.Path = Path;
      binding.ElementName = ElementName;
      binding.WorkOnSourceThread = WorkOnSourceThread;
      return CopiedInto(binding);
   }

   /// <summary>Whether the source lives on another thread and is written there: a value written back is not set at once
   /// but handed to the <see cref="ISourceThread"/> of the target's <see cref="BindingEngine.SourceThreadProperty"/>,
   /// only the latest of the values written meanwhile. Without one in the tree, or with one that does not hold the
   /// source, the source is written at once, as by any binding.</summary>
   public bool WorkOnSourceThread { get; set; }

   public override BindingExpressionBase CreateExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty) =>
      new BindingExpression(target, targetProperty, this);

   public BindingMode Mode { get; set; }
   public object Source { get; set; }

   /// <summary>Binds to a property on the element with this x:Name (resolved in the target's tree), instead of the
   /// DataContext - the WPF {Binding Path, ElementName=X} model. Ignored when <see cref="Source"/> is set.</summary>
   public string ElementName { get; set; }
   public IValueConverter Converter { get; set; }
   public object ConverterParameter { get; set; }
   public UpdateSourceTrigger UpdateSourceTrigger { get; set; }
}