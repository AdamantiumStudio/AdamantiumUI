using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Canvases;

namespace Adamantium.UITests.Graph;

/// <summary>AN APPLICATION'S FRAME, as a test has to supply one - the canvas has no frame type of its own to keep in
/// the application's collection, as it has no node type.</summary>
public class GraphFrame : ICanvasFrame
{
    private double _left;
    private double _top;
    private double _width;
    private double _height;
    private string _kind = string.Empty;
    private string _title = string.Empty;
    private string _comment = string.Empty;
    private Color? _accent;

    public event PropertyChangedEventHandler PropertyChanged;

    public double Left
    {
        get => _left;
        set => Set(ref _left, value);
    }

    public double Top
    {
        get => _top;
        set => Set(ref _top, value);
    }

    public double Width
    {
        get => _width;
        set => Set(ref _width, value);
    }

    public double Height
    {
        get => _height;
        set => Set(ref _height, value);
    }

    public string Kind
    {
        get => _kind;
        set => Set(ref _kind, value);
    }

    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    public string Comment
    {
        get => _comment;
        set => Set(ref _comment, value);
    }

    public Color? Accent
    {
        get => _accent;
        set => Set(ref _accent, value);
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
