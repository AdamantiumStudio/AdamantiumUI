using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.XamlTests;

/// <summary>What <see cref="GroupDefinitionTests"/> inspects: a flag with values under it, and parts like it.</summary>
public sealed class LampModel : AdamantiumViewModel
{
    private bool _isOn = true;
    private double _power = 60;
    private Color _tint = Colors.Orange;

    public bool IsOn
    {
        get => _isOn;
        set => SetProperty(ref _isOn, value);
    }

    public double Power
    {
        get => _power;
        set => SetProperty(ref _power, value);
    }

    public Color Tint
    {
        get => _tint;
        set => SetProperty(ref _tint, value);
    }

    public TrackingCollection<LampModel> Parts { get; } = [];
}
