using System.Text.Json.Serialization;
using Adamantium.UI.Core.Markup;

namespace Adamantium.UI.Designer.Host;

/// <summary>One line the client sends, as <see cref="DesignerHost"/> describes.</summary>
internal sealed class DesignerRequest
{
    public string Op { get; set; }
    public string Text { get; set; }
    public uint? Width { get; set; }
    public uint? Height { get; set; }
    public double? Scale { get; set; }
    public string Uri { get; set; }
    // render: capture design-time animations (live preview) instead of the settled state.
    public bool? Live { get; set; }
    // render: the project's built assembly and the files of those it loads, from a client that builds it itself.
    public string Assembly { get; set; }
    public string[] References { get; set; }
    // render: a root that is no window stands on nothing.
    public bool? Transparent { get; set; }
    // render: a root with no size of its own fills the design size, as it does the output it is made for.
    public bool? Fill { get; set; }
    // render: the elements that can be dragged are told with the frame.
    public bool? Movables { get; set; }
    // hittest: the caret in the markup, 1-based, instead of a point.
    public int? Line { get; set; }
    public int? Column { get; set; }
    // hittest: a point in the last render's design space.
    public double? X { get; set; }
    public double? Y { get; set; }
    // scroll: the wheel's turn, 120 a notch, positive away from the user (up); horizontal for a tilt or Shift.
    public int? Delta { get; set; }
    public bool? Horizontal { get; set; }

    [JsonIgnore]
    public AumlSourceSpan Caret => new(Line ?? 0, Column ?? 0);

    [JsonIgnore]
    public PreviewProject Project => new(Assembly ?? string.Empty, References ?? []);

    public PreviewRequest ToPreview(string outPath) => new()
    {
        Text = Text ?? string.Empty,
        SourcePath = Uri ?? string.Empty,
        OutPath = outPath,
        Width = Width,
        Height = Height,
        Scale = Scale ?? 1.0,
        Live = Live ?? false,
        Transparent = Transparent ?? false,
        Fill = Fill ?? false,
        TellsMovables = Movables ?? false,
        Project = Project
    };
}
