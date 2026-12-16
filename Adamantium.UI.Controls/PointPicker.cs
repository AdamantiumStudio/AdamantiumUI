using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using Adamantium.Core.Commands;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A picture to point at - a map, a chart, a texture: a press on it chooses <see cref="Point"/> there, a drag
/// moves it, and a double click activates it (<see cref="ActivateCommand"/>). Every point is a share of the picture's
/// width across from its left and of its height down from its top - nought to one. Over the picture stand
/// <see cref="Marks"/> (<see cref="IPointMark"/>), each as <see cref="MarkTemplate"/> shows it, centered on its place, and
/// the point chosen; <see cref="PointerPoint"/> is where the pointer is over it. The arrows move the point too, farther
/// with Shift. As wide as it is given, it is as high as its picture is for that width.</summary>
/// <remarks>The theme's template holds the picture's area, <c>PART_Area</c>, over which the pointer chooses; the canvas
/// the marks stand on, <c>PART_Marks</c>; and the mark of the point chosen, <c>PART_Point</c>, centered on it.</remarks>
public class PointPicker : Control
{
    public static readonly AdamantiumProperty SourceProperty = AdamantiumProperty.Register(nameof(Source),
        typeof(ImageSource), typeof(PointPicker), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure));

    public static readonly AdamantiumProperty PointProperty = AdamantiumProperty.Register(nameof(Point),
        typeof(Vector2<double>?), typeof(PointPicker),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnPointChanged));

    public static readonly AdamantiumProperty PointerPointProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PointerPoint), typeof(Vector2<double>?), typeof(PointPicker), new PropertyMetadata(null));

    public static readonly AdamantiumProperty MarksProperty = AdamantiumProperty.Register(nameof(Marks),
        typeof(IEnumerable), typeof(PointPicker), new PropertyMetadata(null, OnMarksChanged));

    public static readonly AdamantiumProperty MarkTemplateProperty = AdamantiumProperty.Register(nameof(MarkTemplate),
        typeof(DataTemplate), typeof(PointPicker), new PropertyMetadata(null, OnMarkTemplateChanged));

    public static readonly AdamantiumProperty ActivateCommandProperty = AdamantiumProperty.Register(
        nameof(ActivateCommand), typeof(ICommand), typeof(PointPicker), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PictureZoomProperty = AdamantiumProperty.Register(nameof(PictureZoom),
        typeof(double), typeof(PointPicker), new PropertyMetadata(1.0, OnPictureZoomChanged));

    // How far an arrow moves the point, a share of the picture, and with Shift.
    private const double Step = 0.01;
    private const double FarStep = 0.1;
    private const InputModifiers Shift = InputModifiers.LeftShift | InputModifiers.RightShift;

    // The parts of the template, and the marks shown on its canvas, each by its item.
    private InputUIComponent _area;
    private Panel _marksCanvas;
    private MeasurableUIComponent _pointMark;
    private readonly List<ContentPresenter> _shownMarks = [];
    private INotifyCollectionChanged _followedMarks;
    private bool _dragging;

    /// <summary>The picture pointed at; none, an empty area.</summary>
    public ImageSource Source
    {
        get => GetValue<ImageSource>(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>The point chosen, a share of the picture's width and height; none - the default - shows no mark. Chosen by
    /// a press on the picture and moved by a drag; two-way.</summary>
    public Vector2<double>? Point
    {
        get => GetValue<Vector2<double>?>(PointProperty);
        set => SetValue(PointProperty, value);
    }

    /// <summary>Where the pointer is over the picture, a share of its width and height; none while it is elsewhere.
    /// </summary>
    public Vector2<double>? PointerPoint
    {
        get => GetValue<Vector2<double>?>(PointerPointProperty);
        private set => SetReadOnlyValue(PointerPointProperty, value);
    }

    /// <summary>The marks over the picture, each an <see cref="IPointMark"/>: an item that is none is not shown. A
    /// collection that tells its changes is followed.</summary>
    public IEnumerable Marks
    {
        get => GetValue<IEnumerable>(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    /// <summary>How each mark is shown, centered on its place.</summary>
    public DataTemplate MarkTemplate
    {
        get => GetValue<DataTemplate>(MarkTemplateProperty);
        set => SetValue(MarkTemplateProperty, value);
    }

    /// <summary>Run with <see cref="Point"/> on a double click on the picture - the point under it chosen first - and by
    /// automation's invoke.</summary>
    public ICommand ActivateCommand
    {
        get => GetValue<ICommand>(ActivateCommandProperty);
        set => SetValue(ActivateCommandProperty, value);
    }

    /// <summary>How much the picker is zoomed where it is shown - by a <see cref="ZoomBox"/> it stands in, its
    /// <see cref="ZoomBox.Zoom"/>: the marks and the point's mark are shown that much smaller, so they keep their size on
    /// the screen. One by default.</summary>
    public double PictureZoom
    {
        get => GetValue<double>(PictureZoomProperty);
        set => SetValue(PictureZoomProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PointPickerAutomationPeer(this);

    /// <summary>As wide as it is given, and as high as its picture is for that width - narrower where it is given less
    /// height than that; all it is given where it has no picture.</summary>
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        if (Source is { Width: > 0, Height: > 0 } picture && double.IsFinite(availableSize.Width))
        {
            var scale = Math.Min(availableSize.Width / picture.Width, availableSize.Height / picture.Height);
            var size = new Size<double>(picture.Width * scale, picture.Height * scale);
            base.MeasureOverride(size);
            return size;
        }

        return base.MeasureOverride(availableSize);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        LetPartsGo();
        _area = GetTemplateChild("PART_Area") as InputUIComponent;
        _marksCanvas = GetTemplateChild("PART_Marks") as Panel;
        _pointMark = GetTemplateChild("PART_Point") as MeasurableUIComponent;
        if (_area != null)
            _area.SizeChanged += OnLaidOut;
        if (_pointMark != null)
        {
            _pointMark.SizeChanged += OnLaidOut;
            Unzoom(_pointMark);
        }

        ShowMarks();
        PlacePoint();
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        LetPartsGo();
    }

    /// <summary>Activates <see cref="Point"/>: <see cref="ActivateCommand"/> run with it, where there is one and it can.
    /// </summary>
    public void Activate()
    {
        if (Point is { } point && ActivateCommand is { } command && command.CanExecute(point))
            command.Execute(point);
    }

    /// <summary>Where <paramref name="position"/>, on the picture's area, is as a share of its width and height - held
    /// to the picture; none while the area has no size.</summary>
    internal Vector2<double>? PointAt(Vector2<double> position)
    {
        if (_area is not { ActualWidth: > 0, ActualHeight: > 0 } area)
            return null;

        return new Vector2<double>(Math.Clamp(position.X / area.ActualWidth, 0, 1),
            Math.Clamp(position.Y / area.ActualHeight, 0, 1));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ChangedButton != MouseButtons.Left || _area == null || !IsOver(e))
            return;

        Focus();
        ChooseUnder(e);
        if (e.ClickCount == 2)
        {
            Activate();
        }
        else
        {
            _dragging = true;
            e.Pointer.Capture(this);
        }

        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_area == null)
            return;

        PointerPoint = IsOver(e) ? PointAt(e.GetPosition(_area)) : null;
        if (_dragging && ReferenceEquals(e.Pointer.Captured, this))
            ChooseUnder(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.ChangedButton != MouseButtons.Left || !_dragging)
            return;

        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PointerPoint = null;
    }

    /// <summary>The arrows move <see cref="Point"/> - from the middle where there is none - held to the picture.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEnabled || DirectionOf(e.Key) is not { } direction)
            return;

        var moved = (Point ?? new Vector2<double>(0.5, 0.5)) + direction * ((e.Modifiers & Shift) != 0 ? FarStep : Step);
        SetCurrentValue(PointProperty, new Vector2<double>(Math.Clamp(moved.X, 0, 1), Math.Clamp(moved.Y, 0, 1)));
        e.Handled = true;
    }

    private static Vector2<double>? DirectionOf(Key key) => key switch
    {
        Key.LeftArrow => new Vector2<double>(-1, 0),
        Key.RightArrow => new Vector2<double>(1, 0),
        Key.UpArrow => new Vector2<double>(0, -1),
        Key.DownArrow => new Vector2<double>(0, 1),
        _ => null
    };

    private bool IsOver(PointerEventArgs e)
    {
        var position = e.GetPosition(_area);
        return position.X >= 0 && position.Y >= 0 && position.X <= _area.ActualWidth && position.Y <= _area.ActualHeight;
    }

    private void ChooseUnder(PointerEventArgs e)
    {
        if (PointAt(e.GetPosition(_area)) is { } point)
            SetCurrentValue(PointProperty, point);
    }

    private static void OnPointChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((PointPicker)component).PlacePoint();

    private static void OnMarksChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var picker = (PointPicker)component;
        picker.Follow(e.NewValue as IEnumerable);
        picker.ShowMarks();
    }

    private static void OnMarkTemplateChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((PointPicker)component).ShowMarks();

    private static void OnPictureZoomChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var picker = (PointPicker)component;
        foreach (var shown in picker._shownMarks)
            picker.Unzoom(shown);
        if (picker._pointMark != null)
            picker.Unzoom(picker._pointMark);
    }

    // Shown as much smaller as the picture is zoomed, about its center - where it is placed.
    private void Unzoom(MeasurableUIComponent shown)
    {
        var scale = PictureZoom > 0 && double.IsFinite(PictureZoom) ? 1 / PictureZoom : 1;
        shown.RenderTransformOrigin = new Vector2<double>(0.5, 0.5);
        if (shown.RenderTransform is { } turn)
        {
            turn.ScaleX = scale;
            turn.ScaleY = scale;
        }
        else
        {
            shown.RenderTransform = new Core.Media.Transform { ScaleX = scale, ScaleY = scale };
        }
    }

    private void Follow(IEnumerable marks)
    {
        if (_followedMarks != null)
            _followedMarks.CollectionChanged -= OnMarksCollectionChanged;

        _followedMarks = marks as INotifyCollectionChanged;
        if (_followedMarks != null)
            _followedMarks.CollectionChanged += OnMarksCollectionChanged;
    }

    private void OnMarksCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => ShowMarks();

    // A presenter a mark on the canvas, in the marks' order: those there before kept for marks now, the rest let go.
    private void ShowMarks()
    {
        var marks = new List<IPointMark>();
        if (Marks != null)
        {
            foreach (var item in Marks)
            {
                if (item is IPointMark mark)
                    marks.Add(mark);
            }
        }

        while (_shownMarks.Count > marks.Count)
        {
            var gone = _shownMarks[^1];
            _shownMarks.RemoveAt(_shownMarks.Count - 1);
            Forget(gone);
            _marksCanvas?.Children.Remove(gone);
        }

        for (var i = 0; i < marks.Count; i++)
        {
            if (i == _shownMarks.Count)
            {
                var presenter = new ContentPresenter();
                presenter.SizeChanged += OnLaidOut;
                Unzoom(presenter);
                _shownMarks.Add(presenter);
                _marksCanvas?.Children.Add(presenter);
            }

            var shown = _shownMarks[i];
            if (!ReferenceEquals(shown.Content, marks[i]))
            {
                Forget(shown);
                shown.Content = marks[i];
                if (marks[i] is INotifyPropertyChanged told)
                    told.PropertyChanged += OnMarkChanged;
            }

            shown.ContentTemplate = MarkTemplate;
        }

        PlaceMarks();
    }

    private void Forget(ContentPresenter presenter)
    {
        if (presenter.Content is INotifyPropertyChanged told)
            told.PropertyChanged -= OnMarkChanged;
    }

    private void OnMarkChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or "" or nameof(IPointMark.Position))
            PlaceMarks();
    }

    private void OnLaidOut(object sender, SizeChangedEventArgs e)
    {
        PlaceMarks();
        PlacePoint();
    }

    // Each mark centered on its place on the picture's area.
    private void PlaceMarks()
    {
        if (_area == null)
            return;

        foreach (var shown in _shownMarks)
        {
            if (shown.Content is IPointMark mark)
                Center(shown, mark.Position);
        }
    }

    private void PlacePoint()
    {
        if (_pointMark == null)
            return;

        _pointMark.Visibility = Point.HasValue ? Visibility.Visible : Visibility.Collapsed;
        if (Point is { } point && _area != null)
            Center(_pointMark, point);
    }

    private void Center(MeasurableUIComponent shown, Vector2<double> at)
    {
        Canvas.SetLeft(shown, at.X * _area.ActualWidth - shown.DesiredSize.Width / 2);
        Canvas.SetTop(shown, at.Y * _area.ActualHeight - shown.DesiredSize.Height / 2);
    }

    private void LetPartsGo()
    {
        if (_area != null)
            _area.SizeChanged -= OnLaidOut;
        if (_pointMark != null)
            _pointMark.SizeChanged -= OnLaidOut;

        foreach (var shown in _shownMarks)
        {
            Forget(shown);
            shown.SizeChanged -= OnLaidOut;
            _marksCanvas?.Children.Remove(shown);
        }

        _shownMarks.Clear();
        _area = null;
        _marksCanvas = null;
        _pointMark = null;
    }
}
