using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI3D;

/// <summary>A live <see cref="UniverseBinding"/>: its source is the entity of the nearest plate above its target, or the
/// entity's component of the binding's type, resolved again when the plate moves to another entity or a component of
/// that type comes or goes. Watches only its own plate and entity.</summary>
internal sealed class UniverseBindingExpression : BindingExpression
{
    private readonly Type _component;
    private readonly EventHandler<OwnerChangedEventArgs> _ownerChanged;
    private readonly EventHandler<EntityComponentEventArgs> _componentsChanged;
    private UIRoot3D _plate;
    private Entity _entity;

    public UniverseBindingExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty, UniverseBinding binding)
        : base(target, targetProperty, binding)
    {
        _component = binding.Component;
        _ownerChanged = OnOwnerChanged;
        _componentsChanged = OnComponentsChanged;
    }

    public override void CloseConnection()
    {
        base.CloseConnection();
        Watch(null);
    }

    protected override object SourceRoot()
    {
        Watch(PlateAbove());
        if (_entity == null)
        {
            // In a tree with no plate above it: written outside the scene's controls.
            if (_plate == null && !ReconnectOnceInTree())
            {
                Fail($"{Place}: no UIRoot3D above it - a UniverseBinding binds the controls of a plate to its entity.");
            }

            return null;
        }

        return _component == null ? _entity : ComponentOf(_entity);
    }

    private IComponent ComponentOf(Entity entity)
    {
        foreach (var component in entity.Components)
        {
            if (_component.IsInstanceOfType(component))
            {
                return component;
            }
        }

        return null;
    }

    // The nearest plate up the target's tree - through the templates it stands in.
    private UIRoot3D PlateAbove()
    {
        for (var node = Target as IAdamantiumComponent; node != null; node = node.InheritanceParent)
        {
            if (node is not IFundamentalUIComponent element)
            {
                continue;
            }

            for (IFundamentalUIComponent up = element; up != null; up = up.GetLogicalParentOrBridge() ?? (up as IUIComponent)?.VisualParent)
            {
                if (up is UIRoot3D plate)
                {
                    return plate;
                }
            }

            return null;
        }

        return null;
    }

    // Watches the plate and the entity it stands over, letting go of those watched before.
    private void Watch(UIRoot3D plate)
    {
        var entity = plate?.Owner;
        if (!ReferenceEquals(plate, _plate))
        {
            if (_plate != null)
            {
                _plate.OwnerChanged -= _ownerChanged;
            }

            _plate = plate;
            if (_plate != null)
            {
                _plate.OwnerChanged += _ownerChanged;
            }
        }

        if (ReferenceEquals(entity, _entity))
        {
            return;
        }

        if (_entity != null && _component != null)
        {
            _entity.ComponentsChanged -= _componentsChanged;
        }

        _entity = entity;
        if (_entity != null && _component != null)
        {
            _entity.ComponentsChanged += _componentsChanged;
        }
    }

    private void OnOwnerChanged(object sender, OwnerChangedEventArgs change) => Reconnect();

    private void OnComponentsChanged(object sender, EntityComponentEventArgs change)
    {
        if (_component.IsInstanceOfType(change.OldComponent) || _component.IsInstanceOfType(change.NewComponent))
        {
            Reconnect();
        }
    }
}
