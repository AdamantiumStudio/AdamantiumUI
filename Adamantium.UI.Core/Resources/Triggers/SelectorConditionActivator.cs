using System.Collections.Generic;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Resources.Triggers;

/// <summary>A trigger of a style whose selector tests the host's properties ("TabControl[TabStripPlacement=Left]"): live only while
/// the selector's conditions hold, as the style's setters are. It is applied when they come to hold, and taken down -
/// its setters with it - when they stop.</summary>
internal sealed class SelectorConditionActivator : ITriggerActivator
{
    private readonly ITriggerExecutionContext _context;
    private readonly ITrigger _trigger;
    private readonly (AdamantiumProperty Property, object TypedValue)[] _conditions;
    // The trigger's own activator, while the conditions hold.
    private ITriggerActivator _applied;
    private bool _isActive;

    public SelectorConditionActivator(ITriggerExecutionContext context, ITrigger trigger, List<Condition> conditions)
    {
        _context = context;
        _trigger = trigger;
        TargetsTemplateParts = trigger is TriggerBase triggerBase && TriggerActivatorBase.ReachesTemplateParts(triggerBase);

        // A condition on a property this host has not - the selector names another kind of control too - never holds.
        var host = context.HostComponent;
        List<(AdamantiumProperty, object)> resolved = [];
        foreach (var condition in conditions)
        {
            var property = string.IsNullOrEmpty(condition.Property) ? null : host.GetProperty(condition.Property);
            if (property == null)
            {
                return;
            }

            resolved.Add((property, TypeCastFactory.CastFromString(condition.Value, property.PropertyType)));
        }

        _conditions = resolved.ToArray();
    }

    public bool TargetsTemplateParts { get; }

    public void Activate()
    {
        if (_conditions == null || _isActive)
        {
            return;
        }

        _isActive = true;
        _context.HostComponent.PropertyChanged += OnPropertyChanged;
        Evaluate();
    }

    public void Deactivate()
    {
        if (!_isActive)
        {
            return;
        }

        _isActive = false;
        _context.HostComponent.PropertyChanged -= OnPropertyChanged;
        TakeDown();
    }

    public void SuspendActions() => _applied?.SuspendActions();

    public void ResumeActions() => _applied?.ResumeActions();

    private void OnPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        foreach (var condition in _conditions)
        {
            if (e.Property == condition.Property)
            {
                Evaluate();
                return;
            }
        }
    }

    private void Evaluate()
    {
        var host = _context.HostComponent;
        foreach (var condition in _conditions)
        {
            if (!Equals(host.GetValue(condition.Property), condition.TypedValue))
            {
                TakeDown();
                return;
            }
        }

        _applied ??= _trigger.Apply(_context);
    }

    private void TakeDown()
    {
        var applied = _applied;
        _applied = null;
        applied?.Deactivate();
    }
}
