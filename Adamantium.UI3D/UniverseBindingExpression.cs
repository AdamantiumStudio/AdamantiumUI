using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI3D;

/// <summary>A live <see cref="UniverseBinding"/>: its source is the entity of the nearest plate above its target, or the
/// entity's component of the binding's type - else of the plate's (<see cref="UIRoot3D.Component"/>) -, resolved again
/// when the plate moves to another entity, the plate's component type changes, or a component of that type comes or
/// goes. Watches only its own plate and entity.</summary>
internal sealed class UniverseBindingExpression : BindingExpression
{
    // The component type the binding names; the one in force is it, else the plate's.
    private readonly Type _named;
    private readonly EventHandler<OwnerChangedEventArgs> _ownerChanged;
    private readonly EventHandler _plateComponentChanged;
    private readonly EventHandler<EntityComponentEventArgs> _componentsChanged;
    private readonly EventHandler<LogicalTreeAttachmentEventArgs> _joinedParent;
    private UIRoot3D _plate;
    private Entity _entity;
    private volatile Type _component;
    // The target waited on to take a parent, while no plate stands above it: a plate's markup binds its controls before
    // it makes them its content.
    private FundamentalUIComponent _awaitingParent;

    public UniverseBindingExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty, UniverseBinding binding)
        : base(target, targetProperty, binding)
    {
        _named = binding.Component;
        _ownerChanged = OnOwnerChanged;
        _plateComponentChanged = OnPlateComponentChanged;
        _componentsChanged = OnComponentsChanged;
        _joinedParent = OnJoinedParent;
    }

    public override void CloseConnection()
    {
        base.CloseConnection();
        Watch(null);
        StopAwaitingParent();
    }

    protected override object SourceRoot()
    {
        Watch(PlateAbove());
        _component = _named ?? _plate?.Component;
        if (_plate != null)
        {
            StopAwaitingParent();
        }

        if (_entity == null)
        {
            // In a tree with no plate above it: written outside the scene's controls.
            if (_plate == null)
            {
                AwaitParent();
                if (!ReconnectOnceInTree())
                {
                    Fail($"{Place}: no UIRoot3D above it - a UniverseBinding binds the controls of a plate to its entity.");
                }
            }

            return null;
        }

        return _component == null ? _entity : ComponentOf(_entity);
    }

    // In the designer a plate stands over no entity: its text says what is bound there. A trigger or a converter waits
    // for a value of its own kind and gets the fallback, as a number or a brush does.
    protected override object ReadWithoutSource(Type targetType)
    {
        return Design.IsDesignMode && _entity == null && TargetProperty != null
               && targetType.IsAssignableFrom(typeof(string)) && Binding.Path?.Path is { Length: > 0 } path
            ? $"{{{path}}}"
            : base.ReadWithoutSource(targetType);
    }

    private IComponent ComponentOf(Entity entity)
    {
        var type = _component;
        foreach (var component in entity.Components)
        {
            if (type.IsInstanceOfType(component))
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
                _plate.ComponentChanged -= _plateComponentChanged;
            }

            _plate = plate;
            if (_plate != null)
            {
                _plate.OwnerChanged += _ownerChanged;
                _plate.ComponentChanged += _plateComponentChanged;
            }
        }

        if (ReferenceEquals(entity, _entity))
        {
            return;
        }

        if (_entity != null)
        {
            _entity.ComponentsChanged -= _componentsChanged;
        }

        _entity = entity;
        if (_entity != null)
        {
            _entity.ComponentsChanged += _componentsChanged;
        }
    }

    private void OnOwnerChanged(object sender, OwnerChangedEventArgs change) => Reconnect();

    private void OnComponentsChanged(object sender, EntityComponentEventArgs change)
    {
        var type = _component;
        if (type != null && (type.IsInstanceOfType(change.OldComponent) || type.IsInstanceOfType(change.NewComponent)))
        {
            Reconnect();
        }
    }

    private void OnPlateComponentChanged(object sender, EventArgs change)
    {
        if (_named == null)
        {
            Reconnect();
        }
    }

    private void AwaitParent()
    {
        if (_awaitingParent != null || Target is not FundamentalUIComponent element)
        {
            return;
        }

        _awaitingParent = element;
        element.AttachedToLogicalTree += _joinedParent;
    }

    private void StopAwaitingParent()
    {
        if (_awaitingParent == null)
        {
            return;
        }

        _awaitingParent.AttachedToLogicalTree -= _joinedParent;
        _awaitingParent = null;
    }

    private void OnJoinedParent(object sender, LogicalTreeAttachmentEventArgs joined) => Reconnect();
}
