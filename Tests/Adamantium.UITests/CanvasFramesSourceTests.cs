using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core;
using Adamantium.UITests.Graph;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Frames as the application's own collection, as nodes are: what is in it is drawn, what is done to a frame
/// on the plane is written back, and what stands inside one is a question of where things are.</summary>
public class CanvasFramesSourceTests
{
    private TestLoop _loop;

    [SetUp]
    public void BeOnALoop() => _loop = new TestLoop();

    [TearDown]
    public void LeaveTheLoop() => _loop.Dispose();

    private sealed class Sort : ICanvasFrameKind
    {
        public Sort(string kind, Color? color = null)
        {
            Kind = kind;
            Color = color;
        }

        public string Kind { get; }

        public string Title => Kind;

        public Color? Color { get; }

        public ICanvasFrame Make() => new GraphFrame { Kind = Kind };
    }

    private sealed class NodeSort : ICanvasNodeKind
    {
        public string Kind => "Add";

        public string Title => Kind;

        public Color? Accent => null;

        public ICanvasNodeSpecialization Create() => null;

        public ICanvasNode Make() => new GraphNode { Kind = Kind, Title = Kind };
    }

    private (NodeGraph canvas, CanvasScene scene, TrackingCollection<ICanvasNode> nodes,
        TrackingCollection<ICanvasFrame> frames) Stage()
    {
        var canvas = new NodeGraph { UIContext = _loop.UIContext, History = new CanvasHistory() };
        canvas.Measure(new Size<double>(800, 600), force: true);
        canvas.Arrange(new Rect(0, 0, 800, 600));

        var scene = new CanvasScene();
        canvas.Scene = scene;

        var nodes = new TrackingCollection<ICanvasNode>();
        var frames = new TrackingCollection<ICanvasFrame>();
        canvas.Nodes = nodes;
        canvas.FrameKinds = new TrackingCollection<ICanvasFrameKind> { new Sort("Comment"), new Sort("Voices", Colors.Red) };
        canvas.Frames = frames;

        return (canvas, scene, nodes, frames);
    }

    private static GraphFrame Framed(double x, double y, double width, double height, string kind = "Comment") =>
        new() { Left = x, Top = y, Width = width, Height = height, Kind = kind, Title = "Around" };

    // A frame in the collection is drawn, under everything, and its color comes from its sort when it has none.
    [Test]
    public void AFrameInTheCollectionIsDrawnBehindTheNodes()
    {
        var (canvas, scene, nodes, frames) = Stage();
        nodes.Add(new GraphNode { Kind = "Add", Title = "Add", Left = 20, Top = 40 });

        var model = Framed(0, 0, 300, 200, "Voices");
        frames.Add(model);

        var item = canvas.ItemOf(model);

        Assert.Multiple(() =>
        {
            Assert.That(item, Is.Not.Null, "the collection has a frame and the plane has none");
            Assert.That(scene.Items[0], Is.SameAs(item), "the frame is drawn over the node");
            Assert.That(item.World, Is.EqualTo(new Rect(0, 0, 300, 200)));
            Assert.That(item.Title, Is.EqualTo("Around"));
            Assert.That(((Adamantium.UI.Core.Media.SolidColorBrush)item.Stroke).Color, Is.EqualTo(Colors.Red),
                "the frame does not wear its sort's color");
        });
    }

    // Moved and stretched on the plane, the application's frame follows; changed in the application, the plane does.
    [Test]
    public void AFrameIsKeptInStepBothWays()
    {
        var (canvas, _, _, frames) = Stage();
        var model = Framed(0, 0, 300, 200);
        frames.Add(model);
        var item = canvas.ItemOf(model);

        item.Move(new Vector2<double>(40, 10));
        item.Resize(new Rect(40, 10, 500, 260));
        item.Title = "Renamed";

        Assert.Multiple(() =>
        {
            Assert.That(model.Left, Is.EqualTo(40));
            Assert.That(model.Top, Is.EqualTo(10));
            Assert.That(model.Width, Is.EqualTo(500));
            Assert.That(model.Height, Is.EqualTo(260));
            Assert.That(model.Title, Is.EqualTo("Renamed"), "a rename on the plane never reached the application");
        });

        model.Left = 100;
        model.Accent = Colors.Blue;

        Assert.Multiple(() =>
        {
            Assert.That(item.World.X, Is.EqualTo(100), "moved in the application, the frame stayed");
            Assert.That(((Adamantium.UI.Core.Media.SolidColorBrush)item.Stroke).Color, Is.EqualTo(Colors.Blue));
        });
    }

    // A frame drawn round the selection is the application's: made by the sort asked for, the first when none is.
    [Test]
    public void AFrameDrawnRoundTheSelectionJoinsTheCollection()
    {
        var (canvas, _, nodes, frames) = Stage();
        var node = new GraphNode { Kind = "Add", Title = "Add", Left = 20, Top = 40 };
        nodes.Add(node);
        canvas.SelectMany([canvas.ItemOf(node)], false);

        var drawn = canvas.FrameSelection(kind: "Voices");

        Assert.Multiple(() =>
        {
            Assert.That(frames, Has.Count.EqualTo(1), "the frame drawn is not the application's");
            Assert.That(frames[0].Kind, Is.EqualTo("Voices"));
            Assert.That(frames[0].Title, Is.EqualTo("Voices"), "a frame given no title does not say its sort's");
            Assert.That(drawn.Model, Is.SameAs(frames[0]));
            Assert.That(frames[0].Left, Is.EqualTo(drawn.World.X));
            Assert.That(canvas.NodesIn(frames[0]), Is.EqualTo(new[] { node }), "the node it was drawn round is not inside");
        });

        canvas.Undo();

        Assert.That(frames, Is.Empty, "the frame was undone and the application kept it");

        canvas.Redo();

        Assert.That(frames, Is.EqualTo(new[] { drawn.Model }), "the frame was redone as another frame");
    }

    // Deleted on the plane, a frame leaves the collection; the undo puts the same frame back.
    [Test]
    public void AFrameDeletedOnThePlaneLeavesAndComesBackWithUndo()
    {
        var (canvas, _, _, frames) = Stage();
        var model = Framed(0, 0, 300, 200);
        frames.Add(model);

        canvas.SelectMany([canvas.ItemOf(model)], false);
        canvas.DeleteSelection();

        Assert.That(frames, Is.Empty, "deleted on the plane, the frame is still the application's");

        canvas.Undo();

        Assert.Multiple(() =>
        {
            Assert.That(frames, Is.EqualTo(new[] { model }), "the undo did not give the frame back");
            Assert.That(canvas.ItemOf(model), Is.Not.Null);
        });
    }

    // WHO IS INSIDE is where things are: a node pulled out of the frame is no longer in it.
    [Test]
    public void WhatIsInsideAFrameIsWhereThingsAre()
    {
        var (canvas, _, nodes, frames) = Stage();
        var inside = new GraphNode { Kind = "Add", Title = "In", Left = 20, Top = 40 };
        var outside = new GraphNode { Kind = "Add", Title = "Out", Left = 600, Top = 40 };
        nodes.Add(inside);
        nodes.Add(outside);
        var model = Framed(0, 0, 400, 300);
        frames.Add(model);

        Assert.That(canvas.NodesIn(model), Is.EqualTo(new[] { inside }));

        inside.Left = 700;

        Assert.That(canvas.NodesIn(model), Is.Empty, "a node moved out of the frame is still counted in it");
    }

    // A NODE deleted on the plane leaves the application's collection too, and the undo puts it back with its wire.
    [Test]
    public void ANodeDeletedOnThePlaneLeavesTheCollectionAndComesBackWithUndo()
    {
        var (canvas, _, nodes, _) = Stage();
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new NodeSort() };

        var source = new GraphNode { Kind = "Add", Title = "Source" };
        source.Outputs.Add(new GraphSocket(GraphNode.Branches) { Name = "Out" });
        var sink = new GraphNode { Kind = "Add", Title = "Sink", Left = 300 };
        sink.Inputs.Add(new GraphSocket { Name = "In" });
        nodes.Add(source);
        nodes.Add(sink);
        _ = new CanvasConnection(source.Outputs[0], sink.Inputs[0]);

        canvas.SelectMany([canvas.ItemOf(source)], false);
        canvas.DeleteSelection();

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Is.EqualTo(new[] { sink }), "deleted on the plane, the node is still the application's");
            Assert.That(sink.Inputs[0].Connections, Is.Empty, "the deleted node's wire stayed in the graph");
        });

        canvas.Undo();

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Does.Contain(source), "the undo did not give the node back");
            Assert.That(sink.Inputs[0].Connections, Has.Count.EqualTo(1), "the undo did not give the wire back");
            Assert.That(sink.Inputs[0].Connections.Single().From, Is.SameAs(source.Outputs[0]));
        });
    }
}
