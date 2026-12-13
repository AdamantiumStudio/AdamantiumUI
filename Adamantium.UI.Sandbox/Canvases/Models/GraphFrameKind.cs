using System.Collections.Generic;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Sandbox.Canvases.ViewModels;

namespace Adamantium.UI.Sandbox.Canvases.Models;

/// <summary>A sort of frame this page offers. One: a comment, in the theme's color.</summary>
public sealed class GraphFrameKind : ICanvasFrameKind
{
    public GraphFrameKind(string kind, string title, Brush color = null)
    {
        Kind = kind;
        Title = title;
        Color = color;
    }

    public string Kind { get; }

    public string Title { get; }

    public Brush Color { get; }

    public ICanvasFrame Make() => new CanvasFrameViewModel { Kind = Kind, Title = Title };

    public static IReadOnlyList<ICanvasFrameKind> All { get; } = [new GraphFrameKind("Comment", "Comment")];
}
