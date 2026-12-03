using System.Collections.Generic;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Resources.Triggers;

/// <summary>The conditions of a style's selector that tests the host's properties ("TabControl[TabStripPlacement=Left]"),
/// for the style's triggers on one host: one watch of the host for all of them. A trigger stays live - subscribed to
/// what it watches - and is in force only while the conditions <see cref="Hold"/>; as they come to hold or stop, each
/// applies what its own condition says again, its setters taken back when they stop.</summary>
internal sealed class SelectorConditionActivator : ITriggerActivator
{
    private readonly IFundamentalUIComponent _host;
    private readonly (AdamantiumProperty Property, object TypedValue)[] _conditions;
    // The triggers of the style on this host, made after this and in force through it.
    private readonly List<TriggerActivatorBase> _followers = [];
    private bool _isActive;

    public SelectorConditionActivator(IFundamentalUIComponent host, List<Condition> conditions)
    {
        _host = host;

        // A condition on a property this host has not - the selector names another kind of control too - never holds.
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

    /// <summary>Whether the selector's conditions hold now.</summary>
    public bool Hold { get; private set; }

    // It reads the host alone: a template rebuild leaves it be.
    public bool TargetsTemplateParts => false;

    /// <summary>A trigger of the style takes its conditions into account.</summary>
    public void Follow(TriggerActivatorBase trigger) => _followers.Add(trigger);

    public void Activate()
    {
        if (_conditions == null || _isActive)
        {
            return;
        }

        _isActive = true;
        _host.PropertyChanged += OnPropertyChanged;
        Hold = AllHold();
    }

    // The triggers are let go beside it, with the style: they take their own setters back.
    public void Deactivate()
    {
        if (!_isActive)
        {
            return;
        }

        _isActive = false;
        _host.PropertyChanged -= OnPropertyChanged;
        Hold = false;
    }

    public void SuspendActions()
    {
    }

    public void ResumeActions()
    {
    }

    private void OnPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        foreach (var condition in _conditions)
        {
            if (e.Property != condition.Property)
            {
                continue;
            }

            var hold = AllHold();
            if (hold != Hold)
            {
                Hold = hold;
                // By index: a setter of one may restyle the host and let this style go meanwhile.
                for (var index = 0; index < _followers.Count && _isActive; index++)
                {
                    _followers[index].ApplyInForce();
                }
            }

            return;
        }
    }

    private bool AllHold()
    {
        foreach (var condition in _conditions)
        {
            if (!Equals(_host.GetValue(condition.Property), condition.TypedValue))
            {
                return false;
            }
        }

        return true;
    }
}
