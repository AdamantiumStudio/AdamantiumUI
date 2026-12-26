using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Adamantium.Core.Shared.Fonts;
using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Text;

/// <summary>The formatting a named text style sets for the text it is set on, as InDesign's styles: what it leaves
/// unset it takes from the style it is based on, and what an inline sets itself wins over it. A style lives as a
/// resource; changing it lays out again every text it is set on.</summary>
public abstract class TextFormat : AdamantiumComponent
{
    public static readonly AdamantiumProperty FontSizeProperty = AdamantiumProperty.Register(nameof(FontSize),
        typeof(double), typeof(TextFormat), new PropertyMetadata(double.NaN));

    public static readonly AdamantiumProperty FontWeightProperty = AdamantiumProperty.Register(nameof(FontWeight),
        typeof(FontWeight?), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty FontStyleProperty = AdamantiumProperty.Register(nameof(FontStyle),
        typeof(FontStyle?), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty FontStretchProperty = AdamantiumProperty.Register(nameof(FontStretch),
        typeof(FontStretch?), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ForegroundProperty = AdamantiumProperty.Register(nameof(Foreground),
        typeof(Brush), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty BackgroundProperty = AdamantiumProperty.Register(nameof(Background),
        typeof(Brush), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TextDecorationsProperty = AdamantiumProperty.Register(
        nameof(TextDecorations), typeof(TextDecorations?), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TrackingProperty = AdamantiumProperty.Register(nameof(Tracking),
        typeof(double?), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty KerningProperty = AdamantiumProperty.Register(nameof(Kerning),
        typeof(TextKerning?), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty LanguageProperty = AdamantiumProperty.Register(nameof(Language),
        typeof(string), typeof(TextFormat), new PropertyMetadata(null));

    public static readonly AdamantiumProperty BaselineShiftProperty = AdamantiumProperty.Register(
        nameof(BaselineShift), typeof(double?), typeof(TextFormat), new PropertyMetadata(null));

    // Whoever lays out by this style: inlines, and the styles based on it. Held weakly, so a style stored in a theme
    // keeps none of them alive; written from any thread.
    private readonly ConditionalWeakTable<ITextStyleUser, object> _users = new();
    private readonly object _usersLock = new();
    private List<ITextStyleUser> _told;

    /// <summary>The style's name, as the resource key it is stored under usually says.</summary>
    public string Name { get; set; }

    /// <summary>The text's size; NaN sets none.</summary>
    public double FontSize
    {
        get => GetValue<double>(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    /// <summary>The text's weight; null sets none.</summary>
    public FontWeight? FontWeight
    {
        get => GetValue<FontWeight?>(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    /// <summary>The text's slant; null sets none.</summary>
    public FontStyle? FontStyle
    {
        get => GetValue<FontStyle?>(FontStyleProperty);
        set => SetValue(FontStyleProperty, value);
    }

    /// <summary>The text's width; null sets none.</summary>
    public FontStretch? FontStretch
    {
        get => GetValue<FontStretch?>(FontStretchProperty);
        set => SetValue(FontStretchProperty, value);
    }

    /// <summary>The text's color; null sets none.</summary>
    public Brush Foreground
    {
        get => GetValue<Brush>(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>What is drawn behind the text; null sets none.</summary>
    public Brush Background
    {
        get => GetValue<Brush>(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>The lines through, under or over the text; null sets none.</summary>
    public TextDecorations? TextDecorations
    {
        get => GetValue<TextDecorations?>(TextDecorationsProperty);
        set => SetValue(TextDecorationsProperty, value);
    }

    /// <summary>Space after each character, in thousandths of an em; null sets none.</summary>
    public double? Tracking
    {
        get => GetValue<double?>(TrackingProperty);
        set => SetValue(TrackingProperty, value);
    }

    /// <summary>Where the space between two letters comes from; null sets none.</summary>
    public TextKerning? Kerning
    {
        get => GetValue<TextKerning?>(KerningProperty);
        set => SetValue(KerningProperty, value);
    }

    /// <summary>The text's language, as a BCP 47 tag; null sets none.</summary>
    public string Language
    {
        get => GetValue<string>(LanguageProperty);
        set => SetValue(LanguageProperty, value);
    }

    /// <summary>How far the text is raised from the baseline; null sets none.</summary>
    public double? BaselineShift
    {
        get => GetValue<double?>(BaselineShiftProperty);
        set => SetValue(BaselineShiftProperty, value);
    }

    // The style this one is based on, as its BasedOn says.
    private protected abstract TextFormat BaseFormat { get; }

    // What this style or the ones it is based on set, for the text in scope: the font to resolve, the brushes to hold
    // and what an inline's own defaults yield to. A chain set in a loop through markup ends where it comes round.
    internal FontWeight? ResolvedWeight(IUIComponent scope) => Resolved<FontWeight?>(FontWeightProperty, scope);

    internal FontStyle? ResolvedStyle(IUIComponent scope) => Resolved<FontStyle?>(FontStyleProperty, scope);

    internal FontStretch? ResolvedStretch(IUIComponent scope) => Resolved<FontStretch?>(FontStretchProperty, scope);

    internal Brush ResolvedForeground(IUIComponent scope) => Resolved<Brush>(ForegroundProperty, scope);

    internal Brush ResolvedBackground(IUIComponent scope) => Resolved<Brush>(BackgroundProperty, scope);

    internal TextDecorations? ResolvedDecorations(IUIComponent scope) =>
        Resolved<TextDecorations?>(TextDecorationsProperty, scope);

    internal double? ResolvedBaselineShift(IUIComponent scope) => Resolved<double?>(BaselineShiftProperty, scope);

    internal double? ResolvedFontSize(IUIComponent scope)
    {
        for (var format = this; format != null; format = format.Base)
        {
            var size = format.Scoped<double>(FontSizeProperty, scope);
            if (!double.IsNaN(size))
            {
                return size;
            }
        }

        return null;
    }

    private T Resolved<T>(AdamantiumProperty property, IUIComponent scope)
    {
        for (var format = this; format != null; format = format.Base)
        {
            var found = format.Scoped<T>(property, scope);
            if (found != null)
            {
                return found;
            }
        }

        return default;
    }

    // A value this style sets as the text in scope sees it: a {ResourceReference} on it is answered from where that text
    // stands, and written nowhere - a style shared by texts in different theme scopes gives each its own answer.
    internal T Scoped<T>(AdamantiumProperty property, IUIComponent scope) =>
        ResourceResolver.TryAnswer(this, property.Name, scope, out var answer) && answer is T value
            ? value
            : GetValue<T>(property);

    // The style this one is based on, unless the chain from there comes back round to it: then, as for the engine's
    // style, none.
    internal TextFormat Base => BaseFormat is { } based && !based.Reaches(this) ? based : null;

    // The attributes of the text this style itself sets, as the text in scope sees them; the engine's style takes the
    // rest from the one it is based on, and the font is the block's to resolve.
    internal TextAttributes OwnTextAttributes(IUIComponent scope)
    {
        var size = Scoped<double>(FontSizeProperty, scope);
        var foreground = Scoped<Brush>(ForegroundProperty, scope);
        return new TextAttributes
        {
            FontSize = double.IsNaN(size) ? null : size,
            Foreground = (foreground as SolidColorBrush)?.Color,
            Paint = foreground.AsTextPaint(),
            Background = (Scoped<Brush>(BackgroundProperty, scope) as SolidColorBrush)?.Color,
            Decorations = Scoped<TextDecorations?>(TextDecorationsProperty, scope),
            Tracking = Scoped<double?>(TrackingProperty, scope),
            Kerning = Scoped<TextKerning?>(KerningProperty, scope),
            Language = Scoped<string>(LanguageProperty, scope),
            BaselineShift = Scoped<double?>(BaselineShiftProperty, scope),
        };
    }

    internal void Use(ITextStyleUser user)
    {
        lock (_usersLock)
        {
            _users.AddOrUpdate(user, null);
        }
    }

    internal void Unuse(ITextStyleUser user)
    {
        lock (_usersLock)
        {
            _users.Remove(user);
        }
    }

    // What lays out by this style lays out again, told outside the lock, every one of them even if one throws; once,
    // when a chain set in a loop brings the news back round - telling holds the styles the news has passed.
    private protected void NotifyUsers(bool rebased, HashSet<TextFormat> telling)
    {
        var told = Interlocked.Exchange(ref _told, null) ?? [];
        lock (_usersLock)
        {
            foreach (var (user, _) in _users)
            {
                told.Add(user);
            }
        }

        if (told.Count == 0 || telling?.Contains(this) == true)
        {
            told.Clear();
            Volatile.Write(ref _told, told);
            return;
        }

        telling ??= new HashSet<TextFormat>(ReferenceEqualityComparer.Instance);
        telling.Add(this);
        Exception failed = null;
        try
        {
            foreach (var user in told)
            {
                try
                {
                    user.TextStyleChanged(rebased, telling);
                }
                catch (Exception e)
                {
                    failed ??= e;
                }
            }
        }
        finally
        {
            told.Clear();
            Volatile.Write(ref _told, told);
            telling.Remove(this);
        }

        if (failed != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failed);
        }
    }

    // A style's BasedOn, however it is written - code, markup, a binding - refuses a base whose chain comes round to it.
    internal static void RefuseBasingOnItself(AdamantiumComponent style, object value)
    {
        if (value is TextFormat based && style is TextFormat format && based.Reaches(format))
        {
            throw new ArgumentException("A style cannot be based on itself.", nameof(value));
        }
    }

    // Whether basing a style on this one would bring the chain round to the style itself: followed to its end, or to a
    // loop that does not hold the style.
    internal bool Reaches(TextFormat style)
    {
        var slow = this;
        var fast = this;
        while (fast != null)
        {
            if (ReferenceEquals(fast, style) || ReferenceEquals(fast.BaseFormat, style))
            {
                return true;
            }

            fast = fast.BaseFormat?.BaseFormat;
            slow = slow.BaseFormat;
            if (fast != null && ReferenceEquals(fast, slow))
            {
                return false;
            }
        }

        return false;
    }

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        NotifyUsers(e.Property == CharacterStyle.BasedOnProperty || e.Property == ParagraphStyle.BasedOnProperty, null);
    }
}

// What lays out by a text style, and hears when it changes; rebased when a style in its chain took another base.
internal interface ITextStyleUser
{
    /// <summary>The style this lays out by changed; <paramref name="telling"/> holds the styles the news has passed, for a
    /// style to pass it on.</summary>
    void TextStyleChanged(bool rebased, HashSet<TextFormat> telling);
}

/// <summary>A named character style, as InDesign's: formatting a range of inlines takes over its paragraph's style
/// and under what the inlines set themselves.</summary>
public class CharacterStyle : TextFormat, ITextStyleUser
{
    public static readonly AdamantiumProperty BasedOnProperty = AdamantiumProperty.Register(nameof(BasedOn),
        typeof(CharacterStyle), typeof(CharacterStyle),
        new PropertyMetadata(null) { WriteCheckCallback = TextFormat.RefuseBasingOnItself });

    /// <summary>The style this one starts from: it sets over that one. Never one based on this.</summary>
    public CharacterStyle BasedOn
    {
        get => GetValue<CharacterStyle>(BasedOnProperty);
        set => SetValue(BasedOnProperty, value);
    }

    private protected override TextFormat BaseFormat => BasedOn;

    void ITextStyleUser.TextStyleChanged(bool rebased, HashSet<TextFormat> telling) => NotifyUsers(rebased, telling);

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == BasedOnProperty)
        {
            (e.OldValue as CharacterStyle)?.Unuse(this);
            (e.NewValue as CharacterStyle)?.Use(this);
        }

        base.OnPropertyChanged(e);
    }
}

/// <summary>A named paragraph style, as InDesign's: how a paragraph stands and the formatting its inlines take, under
/// their character styles and what they set themselves; what the paragraph sets itself wins over it.</summary>
public class ParagraphStyle : TextFormat, ITextStyleUser
{
    public static readonly AdamantiumProperty BasedOnProperty = AdamantiumProperty.Register(nameof(BasedOn),
        typeof(ParagraphStyle), typeof(ParagraphStyle),
        new PropertyMetadata(null) { WriteCheckCallback = TextFormat.RefuseBasingOnItself });

    public static readonly AdamantiumProperty HorizontalTextAlignmentProperty = AdamantiumProperty.Register(
        nameof(HorizontalTextAlignment), typeof(HorizontalTextAlignment?), typeof(ParagraphStyle), new PropertyMetadata(null));

    public static readonly AdamantiumProperty MarginProperty = AdamantiumProperty.Register(nameof(Margin),
        typeof(Thickness?), typeof(ParagraphStyle), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TextIndentProperty = AdamantiumProperty.Register(nameof(TextIndent),
        typeof(double), typeof(ParagraphStyle), new PropertyMetadata(double.NaN));

    public static readonly AdamantiumProperty LineHeightProperty = AdamantiumProperty.Register(nameof(LineHeight),
        typeof(double), typeof(ParagraphStyle), new PropertyMetadata(double.NaN));

    /// <summary>The style this one starts from: it sets over that one. Never one based on this.</summary>
    public ParagraphStyle BasedOn
    {
        get => GetValue<ParagraphStyle>(BasedOnProperty);
        set => SetValue(BasedOnProperty, value);
    }

    /// <summary>How the paragraph's lines stand between its edges; null sets none.</summary>
    public HorizontalTextAlignment? HorizontalTextAlignment
    {
        get => GetValue<HorizontalTextAlignment?>(HorizontalTextAlignmentProperty);
        set => SetValue(HorizontalTextAlignmentProperty, value);
    }

    /// <summary>The paragraph's room, as <see cref="Paragraph.Margin"/>; null sets none.</summary>
    public Thickness? Margin
    {
        get => GetValue<Thickness?>(MarginProperty);
        set => SetValue(MarginProperty, value);
    }

    /// <summary>How much further its first line starts, as <see cref="Paragraph.TextIndent"/>; NaN sets none.</summary>
    public double TextIndent
    {
        get => GetValue<double>(TextIndentProperty);
        set => SetValue(TextIndentProperty, value);
    }

    /// <summary>The height of its lines, as <see cref="Paragraph.LineHeight"/>; NaN sets none.</summary>
    public double LineHeight
    {
        get => GetValue<double>(LineHeightProperty);
        set => SetValue(LineHeightProperty, value);
    }

    private protected override TextFormat BaseFormat => BasedOn;

    // How the paragraph stands by what this style itself sets, as the text in scope sees it.
    internal ParagraphAttributes OwnParagraphAttributes(IUIComponent scope)
    {
        var attributes = new ParagraphAttributes
        {
            Alignment = Scoped<HorizontalTextAlignment?>(HorizontalTextAlignmentProperty, scope),
        };
        if (Scoped<Thickness?>(MarginProperty, scope) is { } margin)
        {
            attributes = attributes.With(new ParagraphAttributes
            {
                MarginLeft = margin.Left, MarginRight = margin.Right, SpaceBefore = margin.Top, SpaceAfter = margin.Bottom,
            });
        }

        var indent = Scoped<double>(TextIndentProperty, scope);
        if (!double.IsNaN(indent))
        {
            attributes = attributes.With(new ParagraphAttributes { TextIndent = indent });
        }

        var lineHeight = Scoped<double>(LineHeightProperty, scope);
        if (!double.IsNaN(lineHeight))
        {
            attributes = attributes.With(new ParagraphAttributes { LineHeight = lineHeight });
        }

        return attributes;
    }

    void ITextStyleUser.TextStyleChanged(bool rebased, HashSet<TextFormat> telling) => NotifyUsers(rebased, telling);

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == BasedOnProperty)
        {
            (e.OldValue as ParagraphStyle)?.Unuse(this);
            (e.NewValue as ParagraphStyle)?.Use(this);
        }

        base.OnPropertyChanged(e);
    }
}
