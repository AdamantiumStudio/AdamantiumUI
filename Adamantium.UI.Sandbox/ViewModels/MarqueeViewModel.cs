using System;
using Adamantium.MVVM;
using Adamantium.UI.Controls;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Marquee tab: running text too long for its place and text that fits; what a template shows - a song with
/// its station's mark, a row of tags; and headlines running up as credits do - round and round or to the end and back,
/// at a speed, with a gap and a pause chosen.</summary>
[ViewModel]
public partial class MarqueeViewModel : TabPageViewModel
{
    [Bindable] private MarqueeBehavior _behavior = MarqueeBehavior.Loop;
    [Bindable] private double _speed = 30;
    [Bindable] private double _gap = 40;
    [Bindable] private TimeSpan _pause = TimeSpan.FromSeconds(1.5);

    public MarqueeViewModel() : base("Marquee")
    {
    }

    public MarqueeBehavior[] Behaviors { get; } = Enum.GetValues<MarqueeBehavior>();

    public NowPlayingSample NowPlaying { get; } = new("SomaFM", "Shine On You Crazy Diamond", "Pink Floyd");

    /// <summary>Keys of the page's strings: the template says them in the language chosen.</summary>
    public string[] Tags { get; } = ["TagAmbient", "TagChillout", "TagDowntempo", "TagElectronic", "TagLounge", "TagJazz"];

    /// <inheritdoc cref="Tags"/>
    public string[] Headlines { get; } = ["Headline1", "Headline2", "Headline3", "Headline4"];
}
