using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Sandbox.Controls;

/// <summary>Rings every finger and pen on <see cref="Source"/>, as big as it presses, and thinly a pen held above it.
/// Lies over the source, takes no input itself and sees the events others handled too.</summary>
public class TouchTrail : InputUIComponent
{
    public static readonly AdamantiumProperty SourceProperty = AdamantiumProperty.Register(nameof(Source),
        typeof(InputUIComponent), typeof(TouchTrail), new PropertyMetadata(null, OnSourceChanged));

    public static readonly AdamantiumProperty StrokeProperty = AdamantiumProperty.Register(nameof(Stroke),
        typeof(Brush), typeof(TouchTrail), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty ContactCountProperty = AdamantiumProperty.Register(nameof(ContactCount),
        typeof(int), typeof(TouchTrail), new PropertyMetadata(0));

    public static readonly AdamantiumProperty MostContactsProperty = AdamantiumProperty.Register(nameof(MostContacts),
        typeof(int), typeof(TouchTrail), new PropertyMetadata(0));

    public static readonly AdamantiumProperty ContactsProperty = AdamantiumProperty.Register(nameof(Contacts),
        typeof(string), typeof(TouchTrail), new PropertyMetadata(string.Empty));

    private const double ShortestTilt = 1;

    private readonly Dictionary<uint, TouchContact> _contacts = new();
    private readonly PointerPressedEventHandler _onPressed;
    private readonly PointerEventHandler _onMoved;
    private readonly PointerReleasedEventHandler _onReleased;
    private readonly PointerEventHandler _onCanceled;
    private readonly PointerEventHandler _onExited;

    public TouchTrail()
    {
        IsHitTestVisible = false;
        _onPressed = Put;
        _onMoved = Move;
        _onReleased = Lift;
        _onCanceled = Lift;
        _onExited = Leave;
    }

    /// <summary>The element whose contacts are drawn; the trail lies over it.</summary>
    public InputUIComponent Source
    {
        get => GetValue<InputUIComponent>(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public Brush Stroke
    {
        get => GetValue<Brush>(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>How many contacts are down now.</summary>
    public int ContactCount
    {
        get => GetValue<int>(ContactCountProperty);
        set => SetValue(ContactCountProperty, value);
    }

    /// <summary>The most contacts that were down at once; set it back to 0 to count again.</summary>
    public int MostContacts
    {
        get => GetValue<int>(MostContactsProperty);
        set => SetValue(MostContactsProperty, value);
    }

    /// <summary>The contacts now, each as its pointer id and pressure, a pen's with how far it leans.</summary>
    public string Contacts
    {
        get => GetValue<string>(ContactsProperty);
        set => SetValue(ContactsProperty, value);
    }

    private static void OnSourceChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not TouchTrail trail) return;

        if (e.OldValue is InputUIComponent old)
        {
            old.RemoveHandler(PointerEvents.PreviewPointerPressedEvent, trail._onPressed);
            old.RemoveHandler(PointerEvents.PreviewPointerMovedEvent, trail._onMoved);
            old.RemoveHandler(PointerEvents.PreviewPointerReleasedEvent, trail._onReleased);
            old.RemoveHandler(PointerEvents.PointerCanceledEvent, trail._onCanceled);
            old.RemoveHandler(PointerEvents.PointerExitedEvent, trail._onExited);
        }

        if (e.NewValue is InputUIComponent source)
        {
            source.AddHandler(PointerEvents.PreviewPointerPressedEvent, trail._onPressed, handledEventsToo: true);
            source.AddHandler(PointerEvents.PreviewPointerMovedEvent, trail._onMoved, handledEventsToo: true);
            source.AddHandler(PointerEvents.PreviewPointerReleasedEvent, trail._onReleased, handledEventsToo: true);
            source.AddHandler(PointerEvents.PointerCanceledEvent, trail._onCanceled, handledEventsToo: true);
            source.AddHandler(PointerEvents.PointerExitedEvent, trail._onExited, handledEventsToo: true);
        }
    }

    private void Put(object sender, PointerPressedEventArgs e)
    {
        var live = (UIContext?.Pointers.Pointers ?? []).Select(pointer => pointer.Id).ToHashSet();
        foreach (var gone in _contacts.Keys.Where(id => !live.Contains(id)).ToList())
        {
            _contacts.Remove(gone);
        }

        _contacts[e.Pointer.Id] = Read(e, isDown: true);
        Changed();
    }

    private void Move(object sender, PointerEventArgs e)
    {
        var isDown = _contacts.TryGetValue(e.Pointer.Id, out var contact) && contact.IsDown;
        if (!isDown && e.Pointer.Type != PointerType.Pen) return;

        _contacts[e.Pointer.Id] = Read(e, isDown);
        Changed();
    }

    private void Lift(object sender, PointerEventArgs e)
    {
        if (_contacts.Remove(e.Pointer.Id)) Changed();
    }

    // What is down is followed until it is lifted.
    private void Leave(object sender, PointerEventArgs e)
    {
        if (_contacts.TryGetValue(e.Pointer.Id, out var contact) && !contact.IsDown) Lift(sender, e);
    }

    private TouchContact Read(PointerEventArgs e, bool isDown) => new(e.GetPosition(this), e.Pointer.Type,
        e.Properties.Pressure, e.Properties.XTilt, e.Properties.YTilt, isDown);

    private void Changed()
    {
        var down = _contacts.Values.Count(contact => contact.IsDown);
        SetCurrentValue(ContactCountProperty, down);
        if (down > MostContacts) SetCurrentValue(MostContactsProperty, down);
        SetCurrentValue(ContactsProperty, string.Join("  ", _contacts.OrderBy(contact => contact.Key)
            .Select(contact => Describe(contact.Key, contact.Value))));
        InvalidateRender(false);
    }

    private static string Describe(uint id, TouchContact contact) => contact.Type == PointerType.Pen
        ? $"#{id} {contact.Pressure:0.00} ({contact.XTilt:0}°, {contact.YTilt:0}°)"
        : $"#{id} {contact.Pressure:0.00}";

    protected override void OnRender(IDrawingContext context)
    {
        if (Stroke == null) return;

        var session = context.ForControl(this);
        foreach (var contact in _contacts.Values)
        {
            var center = contact.Position;
            var pen = new Pen(Stroke, contact.IsDown ? 2.5 : 1);
            var radius = 16 + 24 * contact.Pressure;
            session.DrawEllipse(new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2), null, 0, 360,
                EllipseType.Sector, pen);
            // To where it leans.
            var tilt = new Vector2<double>(contact.XTilt, contact.YTilt);
            if (tilt.Length() > ShortestTilt)
            {
                session.DrawLine(center, center + tilt, pen);
            }
        }
    }
}
