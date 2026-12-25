namespace Adamantium.UI.Designer.Host;

/// <summary>One line the host answers with, as <see cref="DesignerHost"/> describes; what is null is left out.</summary>
internal sealed class DesignerResponse
{
    public string[] Frames { get; set; }
    public bool? Animating { get; set; }
    public uint? Width { get; set; }
    public uint? Height { get; set; }
    public uint? DesignWidth { get; set; }
    public uint? DesignHeight { get; set; }
    public double? Scale { get; set; }
    public string Error { get; set; }
    public int? ErrorLine { get; set; }
    public int? ErrorColumn { get; set; }
    public List<string> Diagnostics { get; set; }
    public DesignerHit Hit { get; set; }
    public DesignerMovable[] Movables { get; set; }
    public bool? Restart { get; set; }
    // scroll: whether the preview took the wheel; when not, the client scrolls its own view.
    public bool? Handled { get; set; }
}
