using System;
using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Core;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Particles tab: one live stand whose every setting is bound to a control, started from a preset chosen; and
/// bursts round buttons on their clicks.</summary>
[ViewModel]
public partial class ParticlesViewModel : TabPageViewModel
{
    /// <summary>The plate the live particles are drawn over, in DIPs.</summary>
    public const double PlateWidth = 560;
    public const double PlateHeight = 440;

    [Bindable] private ParticlePreset _preset;
    [Bindable] private bool _isPlaying = true;
    [Bindable] private double _rate;
    [Bindable] private double _capacity;
    [Bindable] private ParticleShape _shape;
    [Bindable] private double _emitterWidth;
    [Bindable] private double _emitterHeight;
    [Bindable] private double _emitterTop;
    [Bindable] private double _direction;
    [Bindable] private double _spread;
    [Bindable] private double _speedMin;
    [Bindable] private double _speedMax;
    [Bindable] private double _lifeMin;
    [Bindable] private double _lifeMax;
    [Bindable] private double _spinMin;
    [Bindable] private double _spinMax;
    [Bindable] private double _gravityX;
    [Bindable] private double _gravityY;
    [Bindable] private double _drag;
    [Bindable] private double _turbulence;
    [Bindable] private double _turbulenceScale;
    [Bindable] private ParticleLook _look;
    [Bindable] private double _sizeStart;
    [Bindable] private double _sizeMiddle;
    [Bindable] private double _sizeEnd;
    [Bindable] private double _sizeSpread;
    [Bindable] private Color _colorStart;
    [Bindable] private Color _colorMiddle;
    [Bindable] private Color _colorEnd;
    [Bindable] private double _opacityStart;
    [Bindable] private double _opacityMiddle;
    [Bindable] private double _opacityEnd;
    [Bindable] private double _middle;
    [Bindable] private double _softness;
    [Bindable] private bool _isAdditive;
    [Bindable] private double _seed;

    public ParticlesViewModel() : base("Particles")
    {
        ApplyPreset(Preset);
    }

    public ParticleShape[] Shapes { get; } = Enum.GetValues<ParticleShape>();

    public ParticleLook[] Looks { get; } = Enum.GetValues<ParticleLook>();

    public Vector2<double> Gravity => new(GravityX, GravityY);

    /// <summary>Where the emitter's box starts across the plate: always centered on it.</summary>
    public double EmitterLeft => (PlateWidth - EmitterWidth) / 2;

    public int CapacityCount => (int)Capacity;

    public int SeedNumber => (int)Seed;

    partial void OnPresetChanged(ParticlePreset value) => ApplyPreset(value);
    partial void OnGravityXChanged(double value) => RaisePropertyChanged(nameof(Gravity));
    partial void OnGravityYChanged(double value) => RaisePropertyChanged(nameof(Gravity));
    partial void OnEmitterWidthChanged(double value) => RaisePropertyChanged(nameof(EmitterLeft));
    partial void OnCapacityChanged(double value) => RaisePropertyChanged(nameof(CapacityCount));
    partial void OnSeedChanged(double value) => RaisePropertyChanged(nameof(SeedNumber));

    // Every setting the preset does not name keeps the view's own default.
    private void ApplyPreset(ParticlePreset preset)
    {
        ApplyDefaults();
        switch (preset)
        {
            case ParticlePreset.Fire:
                // Many large soft tongues overlapping: their light sums to a white-yellow body that reddens as it rises.
                Rate = 260; Capacity = 1024; Shape = ParticleShape.Line; EmitterWidth = 70; EmitterHeight = 6;
                EmitterTop = 400; Spread = 8; SpeedMin = 60; SpeedMax = 120; LifeMin = 0.8; LifeMax = 1.4;
                GravityY = -160; Drag = 1.2; Turbulence = 60; TurbulenceScale = 0.03; SizeStart = 48; SizeMiddle = 36;
                SizeEnd = 10; SizeSpread = 0.3; OpacityStart = 0; OpacityMiddle = 0.35; Middle = 0.25;
                ColorStart = Color.FromRgba(255, 224, 140); ColorMiddle = Color.FromRgba(255, 110, 20);
                ColorEnd = Color.FromRgba(120, 20, 5); IsAdditive = true; Look = ParticleLook.Flame; Softness = 0.85;
                break;
            case ParticlePreset.Sparks:
                // Hot streaks thrown up and falling back, cooling from white through orange to red.
                Rate = 120; Capacity = 1024; EmitterWidth = 40; EmitterHeight = 6; EmitterTop = 320; SpeedMin = 180;
                SpeedMax = 420; Spread = 40; LifeMin = 0.5; LifeMax = 1.1; GravityY = 520; Drag = 0.8; SizeStart = 22;
                SizeMiddle = 16; SizeEnd = 6; SizeSpread = 0.4; OpacityMiddle = 1; Middle = 0.2; IsAdditive = true;
                Look = ParticleLook.Streak; Softness = 0.6; ColorStart = Color.FromRgba(255, 246, 208);
                ColorMiddle = Color.FromRgba(255, 176, 48); ColorEnd = Color.FromRgba(192, 48, 0);
                break;
            case ParticlePreset.Stars:
                Rate = 30; Shape = ParticleShape.Circle; EmitterWidth = 120; EmitterHeight = 120; EmitterTop = 160;
                SpeedMin = 40; SpeedMax = 140; Drag = 1.5; LifeMin = 0.8; LifeMax = 1.6; SizeStart = 10; SizeMiddle = 6;
                SizeSpread = 0.5;
                IsAdditive = true; ColorStart = Color.FromRgba(255, 255, 255); ColorMiddle = Color.FromRgba(128, 192, 255);
                ColorEnd = Color.FromRgba(32, 64, 255);
                break;
            case ParticlePreset.Confetti:
                Rate = 60; Capacity = 512; Shape = ParticleShape.Line; EmitterWidth = 540; EmitterHeight = 4; EmitterTop = 0;
                Direction = 90; Spread = 20; SpeedMin = 30; SpeedMax = 90; Drag = 0.8; GravityY = 60; LifeMin = 4;
                LifeMax = 6; SpinMin = -180; SpinMax = 180; Turbulence = 30; SizeStart = 12; SizeMiddle = 12;
                SizeEnd = 12; SizeSpread = 0.3; OpacityMiddle = 1; OpacityEnd = 0.8; Middle = 0.5; Softness = 0.15;
                Look = ParticleLook.Paper;
                ColorStart = Color.FromRgba(255, 60, 140); ColorMiddle = Color.FromRgba(255, 210, 60);
                ColorEnd = Color.FromRgba(60, 200, 255);
                break;
            case ParticlePreset.Fireworks:
                Rate = 0; Shape = ParticleShape.Point; EmitterWidth = 10; EmitterHeight = 10; EmitterTop = 160;
                SpeedMin = 160; SpeedMax = 420; Drag = 2.4; GravityY = 90; LifeMin = 0.9; LifeMax = 1.8; SizeStart = 5;
                SizeMiddle = 3; IsAdditive = true; Capacity = 1024;
                ColorStart = Color.FromRgba(255, 255, 255); ColorMiddle = Color.FromRgba(255, 96, 224);
                ColorEnd = Color.FromRgba(96, 32, 255);
                break;
            case ParticlePreset.Snow:
                // Flakes near and far: their sizes spread wide, fading in under the top and swayed by a broad swirl.
                Rate = 90; Capacity = 1024; Shape = ParticleShape.Line; EmitterWidth = 560; EmitterHeight = 4;
                EmitterTop = 0; Direction = 90; Spread = 20; SpeedMin = 20; SpeedMax = 55; GravityY = 6; Drag = 0.1;
                LifeMin = 7; LifeMax = 10; Turbulence = 25; TurbulenceScale = 0.008; SizeStart = 7; SizeMiddle = 7;
                SizeEnd = 6; SizeSpread = 0.65; OpacityStart = 0; OpacityMiddle = 0.85; Middle = 0.15; Softness = 0.9;
                ColorStart = Color.FromRgba(255, 255, 255); ColorMiddle = Color.FromRgba(240, 246, 255);
                ColorEnd = Color.FromRgba(216, 230, 255);
                break;
            case ParticlePreset.Smoke:
                // A thin column widening as it rises, curled by a broad swirl and drifting with the air.
                Rate = 40; Capacity = 1024; EmitterWidth = 20; EmitterHeight = 4; EmitterTop = 420; Spread = 6;
                SpeedMin = 40; SpeedMax = 60; GravityX = 6; GravityY = -30; Drag = 0.35; LifeMin = 6; LifeMax = 8;
                Turbulence = 55; TurbulenceScale = 0.006; SizeStart = 10; SizeMiddle = 45; SizeEnd = 110;
                SizeSpread = 0.45; SpinMin = -20; SpinMax = 20; OpacityStart = 0; OpacityMiddle = 0.12; Middle = 0.15;
                Softness = 1; ColorStart = Color.FromRgba(180, 180, 188); ColorMiddle = Color.FromRgba(138, 138, 148);
                ColorEnd = Color.FromRgba(106, 106, 116);
                break;
            case ParticlePreset.Fountain:
                // A dense jet of drops drawn out by their speed, opening into a dome and falling back past its foot.
                Rate = 420; Capacity = 2048; EmitterWidth = 10; EmitterHeight = 2; EmitterTop = 420; Spread = 14;
                SpeedMin = 360; SpeedMax = 400; GravityY = 520; Drag = 0.05; LifeMin = 1.6; LifeMax = 2; SizeStart = 10;
                SizeMiddle = 9; SizeEnd = 6; SizeSpread = 0.4; OpacityStart = 0.9; OpacityMiddle = 0.6; Middle = 0.6;
                IsAdditive = true; Look = ParticleLook.Streak; Softness = 0.6;
                ColorStart = Color.FromRgba(232, 246, 255); ColorMiddle = Color.FromRgba(120, 192, 255);
                ColorEnd = Color.FromRgba(32, 96, 192);
                break;
            case ParticlePreset.Sand:
                // A thin dense stream of grains of many sizes, pouring as from an hourglass and loosening as it falls.
                Rate = 1200; Capacity = 4096; Shape = ParticleShape.Line; EmitterWidth = 12; EmitterHeight = 2;
                EmitterTop = 0; Direction = 90; Spread = 1.5; SpeedMin = 30; SpeedMax = 50; GravityY = 700; Drag = 0.1;
                LifeMin = 1; LifeMax = 1.2; SizeStart = 3; SizeMiddle = 3; SizeEnd = 3; SizeSpread = 0.5;
                OpacityMiddle = 1; Softness = 0.4; ColorStart = Color.FromRgba(238, 210, 160);
                ColorMiddle = Color.FromRgba(216, 176, 120); ColorEnd = Color.FromRgba(184, 144, 88);
                break;
            case ParticlePreset.Magic:
                Rate = 90; Shape = ParticleShape.Point; EmitterWidth = 20; EmitterHeight = 20; EmitterTop = 210;
                SpeedMin = 10; SpeedMax = 50; Drag = 0.3; LifeMin = 1.8; LifeMax = 3; Turbulence = 160;
                TurbulenceScale = 0.025; SizeStart = 8; SizeMiddle = 5; SizeEnd = 0; SizeSpread = 0.5; IsAdditive = true;
                ColorStart = Color.FromRgba(255, 255, 255); ColorMiddle = Color.FromRgba(192, 128, 255);
                ColorEnd = Color.FromRgba(64, 16, 160);
                break;
        }
    }

    // ParticleView's own defaults, a burst of warm sparks.
    private void ApplyDefaults()
    {
        IsPlaying = true; Rate = 0; Capacity = 256; Shape = ParticleShape.Rectangle;
        Direction = -90; Spread = 180; SpeedMin = 60; SpeedMax = 180; LifeMin = 0.4; LifeMax = 0.8; SpinMin = 0;
        SpinMax = 0; GravityX = 0; GravityY = 300; Drag = 2; Turbulence = 0; TurbulenceScale = 0.02;
        Look = ParticleLook.Disc; SizeStart = 6; SizeMiddle = 4; SizeEnd = 1; SizeSpread = 0;
        ColorStart = Color.FromRgba(255, 246, 192); ColorMiddle = Color.FromRgba(255, 160, 32);
        ColorEnd = Color.FromRgba(192, 32, 0); OpacityStart = 1; OpacityMiddle = 0.9; OpacityEnd = 0; Middle = 0.3;
        Softness = 0.6; IsAdditive = false; Seed = 1;
    }
}
