using System;
using System.Collections.Generic;
using Adamantium.UI.Sandbox.Canvases.ViewModels;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core.Media;
using static Adamantium.UI.Sandbox.Canvases.Models.GraphWords;

namespace Adamantium.UI.Sandbox.Canvases.Models;

/// <summary>What a node of each kind is MADE of - its sockets, its color, the section it stands in and what it does -
/// and the ONE place that says so. The palette, the inspector's drop-down and the loader all read this list.</summary>
public sealed class GraphNodeKind : ICanvasNodeKind
{
    private readonly Func<NodeSpecialization> _make;

    public GraphNodeKind(string kind, Func<NodeSpecialization> make,
        (string Name, string Kind)[] inputs, (string Name, string Kind)[] outputs,
        Brush accent = null, string group = "", int takes = 1, string icon = null)
    {
        Icon = icon;
        Kind = kind;
        _make = make;
        In = inputs;
        Out = outputs;
        Accent = accent;
        Group = group;
        Takes = takes;
    }

    public string Kind { get; }

    /// <summary>The same word: these kinds have nothing prettier to be called, and a title that merely repeats the kind
    /// is not a second thing to keep in step.</summary>
    public string Title => Kind;

    /// <summary>Which section of the palette it stands in.</summary>
    public string Group { get; }

    /// <summary>What a node of this kind wears until it is given a color of its own - a brush, so a family may be a
    /// gradient.</summary>
    public Brush Accent { get; }

    /// <summary>Its mark on the strip and in the palette: path data, 12 by 12.</summary>
    public object Icon { get; }

    public (string Name, string Kind)[] In { get; }

    public (string Name, string Kind)[] Out { get; }

    /// <summary>How many wires each input takes. Zero means as many as come - which is what a merge is.</summary>
    public int Takes { get; }

    public ICanvasNodeSpecialization Create()
    {
        var made = _make();

        made.In = In;
        made.Out = Out;
        made.Takes = Takes;

        return made;
    }

    /// <summary>A WHOLE NODE of this kind, which is what the canvas asks for when it needs one - from the palette, from
    /// the tool that places one, from a wire let go over nothing. The node is this page's object; the canvas only says
    /// where it goes.</summary>
    public ICanvasNode Make()
    {
        // NO COLOR OF ITS OWN: the canvas dresses it in its kind's brush until somebody picks one.
        var made = new CanvasNodeViewModel { Kind = Kind, Title = Title };

        // The specialization LAST: installing it shapes the node, and what it shapes must be a node that is otherwise
        // finished.
        made.Specialization = Create();

        return made;
    }

    /// <summary>Shown in the palette and in the drop-down, which take the item itself.</summary>
    public override string ToString() => Title;

    /// <summary>The kinds this page offers, and the set they belong to: a small shading graph - colors in, one color
    /// out - which is a graph that DOES something rather than a picture of one.</summary>
    public static GraphNodeSet Set { get; } = new("Shading",
    [
        new GraphNodeKind(Kinds.Color, () => new ColorSpecialization(),
            [], [(Sockets.Out, Flows.Color)], Source, Groups.Source,
            icon: "M6,1 C8,4 10,6 10,8 A4,4 0 0 1 2,8 C2,6 4,4 6,1 Z"),

        new GraphNodeKind(Kinds.Number, () => new NumberSpecialization(),
            [], [(Sockets.Out, Flows.Number)], Source, Groups.Source,
            icon: "M4,1 L3,11 M9,1 L8,11 M1,4 L11,4 M1,8 L11,8"),

        new GraphNodeKind(Kinds.Mix, () => new MixSpecialization(),
            [(Sockets.A, Flows.Color), (Sockets.B, Flows.Color), (Sockets.Amount, Flows.Number)],
            [(Sockets.Out, Flows.Color)], Maths, Groups.Blend,
            icon: "M1,6 A3.5,3.5 0 1 1 8,6 A3.5,3.5 0 1 1 1,6 Z M4,6 A3.5,3.5 0 1 1 11,6 A3.5,3.5 0 1 1 4,6 Z"),

        new GraphNodeKind(Kinds.Add, () => new AddSpecialization(),
            [(Sockets.A, Flows.Color), (Sockets.B, Flows.Color)], [(Sockets.Out, Flows.Color)], Maths, Groups.Blend,
            icon: "M6,1 L6,11 M1,6 L11,6"),

        new GraphNodeKind(Kinds.Scale, () => new ScaleSpecialization(),
            [(Sockets.Color, Flows.Color), (Sockets.By, Flows.Number)], [(Sockets.Out, Flows.Color)], Maths,
            Groups.Blend, icon: "M2,2 L10,10 M10,2 L2,10"),

        new GraphNodeKind(Kinds.Gray, () => new GraySpecialization(),
            [(Sockets.Color, Flows.Color)], [(Sockets.Out, Flows.Color)], Maths, Groups.Blend,
            icon: "M1,6 A5,5 0 1 1 11,6 A5,5 0 1 1 1,6 Z M6,1 L6,11"),

        // A MERGE: its one input takes as many wires as anybody brings, which is the many-to-one case a graph has to be
        // able to say - and here it MEANS something, the average of everything that arrives.
        new GraphNodeKind(Kinds.Merge, () => new MergeSpecialization(),
            [(Sockets.Colors, Flows.Color)], [(Sockets.Out, Flows.Color)], Maths, Groups.Blend, takes: 0,
            icon: "M1,2 L6,6 L1,10 M6,6 L11,6"),

        new GraphNodeKind(Kinds.Output, () => new OutputSpecialization(),
            [(Sockets.Color, Flows.Color)], [], Sink, Groups.Result,
            icon: "M1,6 A5,5 0 1 1 11,6 A5,5 0 1 1 1,6 Z M4,6 A2,2 0 1 1 8,6 A2,2 0 1 1 4,6 Z")
    ]);

    public static IReadOnlyList<ICanvasNodeKind> All => Set.Kinds;

    // ONE COLOR PER FAMILY OF WORK - where a value comes from, what is done to it, where it ends. What makes a
    // screenful of nodes readable without reading a single title.
    private static Brush Maths => new SolidColorBrush(Color.FromRgba(58, 120, 210, 255));

    private static Brush Source => new SolidColorBrush(Color.FromRgba(58, 160, 110, 255));

    // A GRADIENT, because a kind's color is a brush: where the work ends glows from ember to gold.
    private static Brush Sink => new LinearGradientBrush(new GradientStopCollection(
        [new GradientStop(Color.FromRgba(190, 90, 60, 255), 0), new GradientStop(Color.FromRgba(220, 170, 60, 255), 1)]))
    { StartPoint = new Vector2<double>(0, 0), EndPoint = new Vector2<double>(1, 0) };

    /// <summary>The entry for a word, or null when this page offers no such kind.</summary>
    public static ICanvasNodeKind Named(string kind) => Set.Named(kind);
}
