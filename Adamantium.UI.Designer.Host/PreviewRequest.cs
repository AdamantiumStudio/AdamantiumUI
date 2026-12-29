namespace Adamantium.UI.Designer.Host;

/// <summary>What a preview is to show, and how.</summary>
public sealed class PreviewRequest
{
    /// <summary>The markup.</summary>
    public required string Text { get; init; }

    /// <summary>The file the markup is of, a path or a file URI; empty for a text of no file.</summary>
    public string SourcePath { get; init; } = string.Empty;

    /// <summary>Where the frame is written.</summary>
    public required string OutPath { get; init; }

    /// <summary>The design size of a root that declares none.</summary>
    public uint? Width { get; init; }

    /// <inheritdoc cref="Width"/>
    public uint? Height { get; init; }

    /// <summary>Pixels to a unit of the design size.</summary>
    public double Scale { get; init; } = 1.0;

    /// <summary>Whether animations run and are streamed, instead of the settled state.</summary>
    public bool Live { get; init; }

    /// <summary>Whether a root that is no window stands on nothing: the client paints what is behind it.</summary>
    public bool Transparent { get; init; }

    /// <summary>Whether a root with no size of its own fills the design size, as it does the output it is made for;
    /// else the frame is as large as what it holds.</summary>
    public bool Fill { get; init; }

    /// <summary>Whether <see cref="RenderResult.Movables"/> is to be told.</summary>
    public bool TellsMovables { get; init; }

    /// <summary>The build of the file's project.</summary>
    public PreviewProject Project { get; init; } = new(string.Empty, []);}
