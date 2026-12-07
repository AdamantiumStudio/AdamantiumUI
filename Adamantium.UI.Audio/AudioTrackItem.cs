using Adamantium.Pulsar;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Audio;

/// <summary>An item of an <see cref="AudioPlayerControl"/>'s list: its <see cref="Track"/> as the player has read it - its
/// number, title, format and length, or of a station its bitrate -, whether it can not be played, and whether it is the
/// current one. The control it is in tells it; its look is its theme's.</summary>
public class AudioTrackItem : Control
{
    public static readonly AdamantiumProperty TrackProperty = AdamantiumProperty.Register(nameof(Track),
        typeof(AudioTrack), typeof(AudioTrackItem),
        new PropertyMetadata(null, static (item, _) => ((AudioTrackItem)item).Show()));

    public static readonly AdamantiumProperty NumberProperty = AdamantiumProperty.RegisterReadOnly(nameof(Number),
        typeof(int), typeof(AudioTrackItem), new PropertyMetadata(0));

    public static readonly AdamantiumProperty TitleProperty = AdamantiumProperty.RegisterReadOnly(nameof(Title),
        typeof(string), typeof(AudioTrackItem), new PropertyMetadata(null));

    public static readonly AdamantiumProperty CodecProperty = AdamantiumProperty.RegisterReadOnly(nameof(Codec),
        typeof(string), typeof(AudioTrackItem), new PropertyMetadata(null));

    public static readonly AdamantiumProperty DurationProperty = AdamantiumProperty.RegisterReadOnly(nameof(Duration),
        typeof(TimeSpan), typeof(AudioTrackItem), new PropertyMetadata(TimeSpan.Zero));

    public static readonly AdamantiumProperty IsLiveProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsLive),
        typeof(bool), typeof(AudioTrackItem), new PropertyMetadata(false));

    public static readonly AdamantiumProperty KilobitsProperty = AdamantiumProperty.RegisterReadOnly(nameof(Kilobits),
        typeof(int), typeof(AudioTrackItem), new PropertyMetadata(0));

    public static readonly AdamantiumProperty CannotBeReadProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(CannotBeRead), typeof(bool), typeof(AudioTrackItem), new PropertyMetadata(false));

    public static readonly AdamantiumProperty IsCurrentProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsCurrent),
        typeof(bool), typeof(AudioTrackItem), new PropertyMetadata(false));

    private AudioPlayerControl _control;

    static AudioTrackItem()
    {
        AddStyleSetToThemes<Themes.AudioTrackItemStyleSet>();
    }

    public AudioTrack Track
    {
        get => GetValue<AudioTrack>(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    /// <summary>Its place in the player's list, from 1; 0 out of one.</summary>
    public int Number
    {
        get => GetValue<int>(NumberProperty);
        private set => SetReadOnlyValue(NumberProperty, value);
    }

    /// <summary>Of its tags; the track's name where they do not say, or until they are read.</summary>
    public string Title
    {
        get => GetValue<string>(TitleProperty);
        private set => SetReadOnlyValue(TitleProperty, value);
    }

    /// <summary>Null until read.</summary>
    public string Codec
    {
        get => GetValue<string>(CodecProperty);
        private set => SetReadOnlyValue(CodecProperty, value);
    }

    /// <summary>Zero until read.</summary>
    public TimeSpan Duration
    {
        get => GetValue<TimeSpan>(DurationProperty);
        private set => SetReadOnlyValue(DurationProperty, value);
    }

    /// <summary>A station's: of no length.</summary>
    public bool IsLive
    {
        get => GetValue<bool>(IsLiveProperty);
        private set => SetReadOnlyValue(IsLiveProperty, value);
    }

    /// <summary>The bitrate, in kilobits a second, as a station says it and a file is of its length; zero until read.
    /// </summary>
    public int Kilobits
    {
        get => GetValue<int>(KilobitsProperty);
        private set => SetReadOnlyValue(KilobitsProperty, value);
    }

    /// <summary>It is no sound file, or one that can not be read: the player passes it by.</summary>
    public bool CannotBeRead
    {
        get => GetValue<bool>(CannotBeReadProperty);
        private set => SetReadOnlyValue(CannotBeReadProperty, value);
    }

    /// <summary>Its track is the player's current one: what plays, or will once played. The row chosen in the list is
    /// another thing - a double click or Enter plays it.</summary>
    public bool IsCurrent
    {
        get => GetValue<bool>(IsCurrentProperty);
        private set => SetReadOnlyValue(IsCurrentProperty, value);
    }

    // The content of a list item, which answers for it.
    protected override AutomationPeer OnCreateAutomationPeer() => null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Join(FindControl());
    }

    /// <summary>Out of the tree it holds on to nothing of the control's.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _control?.Unfollow(this);
        _control = null;
    }

    /// <summary>Told by this control from now on.</summary>
    internal void Join(AudioPlayerControl control)
    {
        _control?.Unfollow(this);
        _control = control;
        _control?.Follow(this);
        Show();
    }

    /// <summary>Shows its track as the control's player has it now.</summary>
    internal void Show()
    {
        var track = Track;
        var player = _control?.Player;
        var info = player?.InfoOf(track);
        Number = player?.NumberOf(track) ?? 0;
        Title = player?.TitleOf(track) ?? track?.Name;
        Codec = info?.Codec;
        Duration = info?.Duration ?? TimeSpan.Zero;
        IsLive = track?.IsLive ?? false;
        Kilobits = (int)Math.Round((info?.Bitrate ?? 0) / 1000.0);
        CannotBeRead = player?.CannotRead(track) ?? false;
        IsCurrent = track != null && track == _control?.CurrentTrack;
    }

    private AudioPlayerControl FindControl()
    {
        for (var at = VisualParent; at != null; at = at.VisualParent)
        {
            if (at is AudioPlayerControl control)
                return control;
        }

        return null;
    }
}
