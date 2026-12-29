using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Extensions;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Resources.Triggers;

namespace Adamantium.UI.Core.Templates;

public class TemplateResult
{
    private readonly Dictionary<string, IAdamantiumComponent> namesMap;
    private readonly List<TemplateBindingExpression> templateBindings;
    private readonly List<BindingExpression> bindingExpressions;
    private readonly List<FundamentalUIComponent> parts = [];

    internal IReadOnlyList<TemplateBindingExpression> TemplateBindings => templateBindings;

    /// <summary>The parts markup recorded as it built them (<see cref="AddPart"/>).</summary>
    internal IReadOnlyList<FundamentalUIComponent> Parts => parts;

    internal IReadOnlyList<BindingExpressionBase> Bindings => bindingExpressions;
    
    internal readonly List<ITriggerActivator> Activators = [];
    
    public Guid Id { get; }

    public TemplateResult()
    {
        Id = Guid.NewGuid();
        namesMap = new Dictionary<string, IAdamantiumComponent>();
        Triggers = new TriggerCollection();
        templateBindings = new List<TemplateBindingExpression>();
        bindingExpressions = new List<BindingExpression>();
    }
    
    public IUIComponent RootComponent { get; set; }
    
    public IUIComponent HostComponent { get; set; }

    // Accepts any IAdamantiumComponent, not only IUIComponent: a template may x:Name a NON-visual component (e.g. a
    // GradientStop inside a brush) so a trigger/animation can target it. The namesMap and GetComponentByName already
    // work in IAdamantiumComponent terms; only this entry point was narrowed.
    public void RegisterName(string name, IAdamantiumComponent component)
    {
        namesMap[name] = component;
    }
    
    // Same reason as RegisterName: a template binding may target a NON-visual component (a ColumnDefinition width, a
    // GradientStop offset), and the expression has always held its target as IAdamantiumComponent.
    public void AddTemplateBinding(IAdamantiumComponent target, string targetProperty, TemplateBinding binding)
    {
        templateBindings.Add(new TemplateBindingExpression(null, target, targetProperty, binding));
    }

    public void AddBinding(IUIComponent target, string sourceProperty, BindingBase binding)
    {
        bindingExpressions.Add(new BindingExpression(target, sourceProperty, binding));
    }

    /// <summary>Records an element the template built as one of its parts - wherever it ends up. Markup records each one
    /// it makes; a part outside the visual tree when the template is applied (the content of a tab not selected yet) is
    /// still the template's.</summary>
    public void AddPart(FundamentalUIComponent part)
    {
        parts.Add(part);
    }

    /// <summary>Every part of what this template built - each recorded part, then what else its visual tree holds (the
    /// parts of a template built in code, which records none, and what is presented into it). A recorded part the tree
    /// holds too is visited once when the template stamped it as its own; the actions taken here bear a second visit.
    /// </summary>
    internal void EachPart(Action<FundamentalUIComponent> action)
    {
        foreach (var part in parts)
        {
            action(part);
        }

        RootComponent?.TraverseVisualTree(component =>
        {
            var part = (FundamentalUIComponent)component;
            if (parts.Count == 0 || part.OwningTemplateId != Id)
            {
                action(part);
            }
        });
    }

    public IAdamantiumComponent GetComponentByName(string name)
    {
        namesMap.TryGetValue(name, out var component);

        return component;
    }

    /// <summary>The name <paramref name="component"/> is registered under in this template, or null.</summary>
    public string NameOf(IAdamantiumComponent component)
    {
        foreach (var (name, named) in namesMap)
        {
            if (ReferenceEquals(named, component))
            {
                return name;
            }
        }

        return null;
    }
    
    public TriggerCollection Triggers { get; }

    /// <summary>Hands what this template built to another host - a presenter taking up a view another one built and
    /// parked - or to none, while it waits for one. Its parts then name the new host as their templated parent, so a
    /// host that is gone keeps nothing alive through them.</summary>
    public void Rehost(IUIComponent host)
    {
        HostComponent = host;
        EachPart(part =>
        {
            if (part.OwningTemplateId == Id)
            {
                part.TemplatedParent = host;
            }
        });
    }

    public void Destroy()
    {
        EachPart(fundamental =>
        {
            // Its own parts let go of its host - and what else names the host, an items panel: the walk reaches what they
            // present too, a window's content and the parts of the controls in it, and those stay their controls'.
            if (fundamental.OwningTemplateId == Id || ReferenceEquals(fundamental.TemplatedParent, HostComponent))
            {
                fundamental.TemplatedParent = null;
                fundamental.TemplateCanOverride = false;
            }

            // ...and let go of the values that DRAW it. Leaving the tree gives those up (UIComponent's detach), but a
            // template part that was never IN the tree never gets that call - popup content is built eagerly and lives
            // detached - so its brush keeps it, and a theme brush outlives the application. Idempotent: a part that DID
            // leave the tree already released, and releasing again is a no-op.
            fundamental.ReleaseRenderAttachments();
        });

        foreach (var binding in TemplateBindings)
        {
            binding.CloseConnection();
        }

        foreach (var binding in bindingExpressions)
        {
            binding.CloseConnection();
        }

        if (Triggers.Count > 0)
        {
            foreach (var activator in Activators)
            {
                activator.Deactivate();
            }
        }
    }
}