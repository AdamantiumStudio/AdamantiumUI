using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core;
using Adamantium.UITests.Graph;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>The graph is the application's own collection of nodes, and the canvas keeps no second account of it:
/// what appears in the collection appears on the plane, what moves on the plane is written back.</summary>
public class CanvasNodesSourceTests
{
    private TestLoop _loop;

    [SetUp]
    public void BeOnALoop() => _loop = new TestLoop();

    [TearDown]
    public void LeaveTheLoop() => _loop.Dispose();

    private (NodeGraph canvas, CanvasScene scene, TrackingCollection<ICanvasNode> nodes) Stage()
    {
        var canvas = new NodeGraph { UIContext = _loop.UIContext };
        canvas.Measure(new Size<double>(800, 600), force: true);
        canvas.Arrange(new Rect(0, 0, 800, 600));

        var scene = new CanvasScene();
        canvas.Scene = scene;

        var nodes = new TrackingCollection<ICanvasNode>();
        canvas.Nodes = nodes;

        return (canvas, scene, nodes);
    }

    private static GraphNode Made(string kind, double x, double y, int inputs = 1, int outputs = 1)
    {
        var node = new GraphNode { Kind = kind, Title = kind, Left = x, Top = y };

        for (var i = 0; i < inputs; i++) node.Inputs.Add(new GraphSocket { Name = $"In {i + 1}" });

        // An output BRANCHES - one value can feed several inputs - which is what says so.
        for (var i = 0; i < outputs; i++)
        {
            node.Outputs.Add(new GraphSocket(GraphNode.Branches) { Name = $"Out {i + 1}" });
        }

        return node;
    }

    // What an application's catalog of kinds is: a word, and something that makes the inside of a node of that sort.
    private sealed class Sort : ICanvasNodeKind
    {
        private readonly int _inputs;
        private readonly int _outputs;

        public Sort(string kind, int inputs = 1, int outputs = 1)
        {
            Kind = kind;
            _inputs = inputs;
            _outputs = outputs;
        }

        public string Kind { get; }

        public string Title => Kind;

        public CanvasPaint Accent { get; init; }

        public object Icon { get; init; }

        public ICanvasNodeSpecialization Create() => new Body(Kind, _inputs, _outputs);

        // A WHOLE NODE of this kind: the canvas has no node type of its own, so whoever offers kinds offers the nodes.
        public ICanvasNode Make()
        {
            var made = new GraphNode { Kind = Kind, Title = Title };

            made.Specialization = Create();

            return made;
        }
    }

    private sealed class Body : ICanvasNodeSpecialization
    {
        private readonly int _inputs;
        private readonly int _outputs;

        public Body(string of, int inputs, int outputs)
        {
            Of = of;
            _inputs = inputs;
            _outputs = outputs;
        }

        public string Of { get; }

        public void Shape(ICanvasNode node)
        {
            GraphNode.Fit(node.Inputs, _inputs, "In");
            GraphNode.Fit(node.Outputs, _outputs, "Out");
        }
    }

    private static CanvasNode Shown(InfiniteCanvas canvas, ICanvasNode model) =>
        canvas.ItemsHere().OfType<ElementItem>()
            .Select(item => item.Element as CanvasNode)
            .FirstOrDefault(node => node != null && Equals(node.Title, model.Title ?? string.Empty));

    // A node put in the collection appears on the plane, wearing what the model says about it.
    [Test]
    public void ANodeAddedToTheCollectionAppearsOnThePlane()
    {
        var (canvas, _, nodes) = Stage();

        nodes.Add(Made("Lerp", 120, 40, inputs: 3, outputs: 1));

        var shown = Shown(canvas, nodes[0]);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.Not.Null, "the collection has a node and the plane has none");
            Assert.That(shown.Kind, Is.EqualTo("Lerp"));
            Assert.That(shown.InputPins, Has.Count.EqualTo(3), "the sockets the model describes");
            Assert.That(shown.InputPins[0].Name, Is.EqualTo("In 1"));
        });
    }

    // ...and one taken out of it leaves.
    [Test]
    public void ANodeRemovedFromTheCollectionLeavesThePlane()
    {
        var (canvas, _, nodes) = Stage();
        var model = Made("Lerp", 0, 0);

        nodes.Add(model);
        Assert.That(Shown(canvas, model), Is.Not.Null, "it never arrived, so this proves nothing");

        nodes.Remove(model);

        Assert.That(canvas.ItemsHere().OfType<ElementItem>(), Is.Empty, "the node is gone from the data and still shown");
    }

    // The MODEL is where the place is kept: moved on the plane, it is written back - otherwise the collection is a
    // display and not the account of the graph.
    [Test]
    public void DraggingANodeWritesItsPlaceBackIntoTheModel()
    {
        var (canvas, scene, nodes) = Stage();
        var model = Made("Lerp", 10, 20);
        nodes.Add(model);

        var item = canvas.ItemsHere().OfType<ElementItem>().Single();
        item.Move(new Vector2<double>(40, 15));
        scene.Touch();

        Assert.Multiple(() =>
        {
            Assert.That(model.Left, Is.EqualTo(50).Within(0.01),
                "the node was dragged and the graph still says it is where it was");
            Assert.That(model.Top, Is.EqualTo(35).Within(0.01));
        });
    }

    // ...and the other way round: moved in the model, it moves on the plane.
    [Test]
    public void MovingANodeInTheModelMovesItOnThePlane()
    {
        var (canvas, _, nodes) = Stage();
        var model = Made("Lerp", 10, 20);
        nodes.Add(model);

        model.Left = 300;
        model.Top = 200;

        var item = canvas.ItemsHere().OfType<ElementItem>().Single();

        Assert.Multiple(() =>
        {
            Assert.That(item.World.X, Is.EqualTo(300).Within(0.01));
            Assert.That(item.World.Y, Is.EqualTo(200).Within(0.01));
        });
    }

    // A node made ON THE PLANE joins the graph by joining the COLLECTION - that is the only way anything gets onto it.
    [Test]
    public void ANodeMadeOnThePlaneJoinsTheCollection()
    {
        var (canvas, _, nodes) = Stage();

        // A CANVAS TOLD NOTHING ABOUT KINDS MAKES NOTHING: a node is the application's object, and the control has none
        // of its own to reach for - the same way an items control has no item type.
        Assert.That(canvas.AddNode("Lerp", new Vector2<double>(120, 80)), Is.Null,
            "the canvas invented a node of its own");
        Assert.That(nodes, Is.Empty);

        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new Sort("Lerp") };

        var made = canvas.AddNode("Lerp", new Vector2<double>(120, 80));

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Has.Count.EqualTo(1), "the node was put on the plane and the graph does not have it");
            Assert.That(nodes[0], Is.SameAs(made));
            Assert.That(made.Kind, Is.EqualTo("Lerp"));
            Assert.That(made.Left, Is.EqualTo(120).Within(0.01));
            Assert.That(Shown(canvas, made), Is.Not.Null, "it is in the graph and not on the plane");
        });
    }

    // ...and what it is MADE of comes from the catalog the application handed over - the shell is the engine's, the
    // inside is the kind's. No factory is given to the control: the kinds are data.
    [Test]
    public void TheCatalogSaysWhatANodeIsMadeOf()
    {
        var (canvas, _, nodes) = Stage();
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new Sort("Lerp", 3, 1) };

        canvas.AddNode("Lerp", Vector2<double>.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(nodes[0].Specialization, Is.TypeOf<Body>(), "the node has no inside");
            Assert.That(nodes[0].Inputs, Has.Count.EqualTo(3), "the specialization never shaped it");
        });
    }

    // A GRAPH FILLED node by node, a wire to each: the plane takes each node and each wire once - not every wire again
    // for every node, which made filling a graph of two thousand nodes take a minute.
    [Test]
    public void AGraphFilledNodeByNode_PutsEachNodeAndWireOnce()
    {
        var (_, scene, nodes) = Stage();
        var changes = 0;
        scene.Changed += (_, _) => changes++;

        GraphNode last = null;
        for (var i = 0; i < 50; i++)
        {
            var node = Made("Add", i * 120, 0);
            nodes.Add(node);
            if (last != null) _ = new CanvasConnection(last.Outputs[0], node.Inputs[0]);
            last = node;
        }

        Assert.Multiple(() =>
        {
            Assert.That(scene.Items, Has.Count.EqualTo(50 + 49), "fifty nodes and the wires between them");
            Assert.That(changes, Is.EqualTo(50 + 49), "the plane was changed again for what it already held");
            Assert.That(last.Inputs[0].Connections, Has.Count.EqualTo(1));
        });
    }

    // THE WIRES OVER THE NODES, as a graph is drawn: filled node by node, the plane is put in that order once the edits
    // of the moment are done - not a node over the wires drawn before it, a layer for every one.
    [Test]
    public void AGraphFilledNodeByNode_DrawsItsWiresOverItsNodes()
    {
        var (_, scene, nodes) = Stage();
        GraphNode last = null;
        for (var i = 0; i < 10; i++)
        {
            var node = Made("Add", i * 120, 0);
            nodes.Add(node);
            if (last != null) _ = new CanvasConnection(last.Outputs[0], node.Inputs[0]);
            last = node;
        }

        _loop.Drain();

        var firstLine = scene.Items.ToList().FindIndex(item => item is ConnectionItem);
        Assert.Multiple(() =>
        {
            Assert.That(firstLine, Is.EqualTo(10), "a node stands over a wire");
            Assert.That(scene.Items.Skip(10).All(item => item is ConnectionItem), Is.True);
        });
    }

    // A collection telling of many put in at once, in one event - as many applications' do.
    private sealed class Batched : System.Collections.ObjectModel.ObservableCollection<ICanvasNode>
    {
        public void AddMany(params ICanvasNode[] added)
        {
            var at = Count;
            foreach (var node in added) Items.Add(node);

            OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
                System.Collections.Specialized.NotifyCollectionChangedAction.Add, added, at));
        }
    }

    // MANY NODES PUT IN AT ONCE over a graph drawn already go under its wires too.
    [Test]
    public void NodesPutInAtOnce_OverAGraph_GoUnderItsWires()
    {
        var (canvas, scene, _) = Stage();
        var nodes = new Batched();
        canvas.Nodes = nodes;
        var left = Made("Add", 0, 0);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        _ = new CanvasConnection(left.Outputs[0], right.Inputs[0]);

        nodes.AddMany(Made("Add", 400, 0), Made("Add", 600, 0));
        _loop.Drain();

        Assert.That(scene.Items[^1], Is.InstanceOf<ConnectionItem>(), "a node put in stands over the wire");
    }

    // A NOTE PUT OVER A WIRE stays over it when the graph's nodes are put back under its wires.
    [Test]
    public void ANoteOverAWire_StaysOverIt_WhenNodesGoUnderTheWires()
    {
        var (_, scene, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        _ = new CanvasConnection(left.Outputs[0], right.Inputs[0]);
        var note = new TextItem(new Vector2<double>(0, 100), "note", Adamantium.UI.Core.Media.Brushes.White, 12);
        scene.Add(note);

        nodes.Add(Made("Add", 400, 0));
        _loop.Drain();

        var items = scene.Items.ToList();
        Assert.Multiple(() =>
        {
            Assert.That(items.IndexOf(note), Is.GreaterThan(items.FindIndex(item => item is ConnectionItem)),
                "the note went under the wire");
            Assert.That(items.FindLastIndex(item => item is ElementItem),
                Is.LessThan(items.FindIndex(item => item is ConnectionItem)), "a node stands over the wire");
        });
    }

    // A NODE MOVED in the application's list is the same node, wires and all.
    [Test]
    public void ANodeMovedInTheList_KeepsItsWires()
    {
        var (_, scene, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        _ = new CanvasConnection(left.Outputs[0], right.Inputs[0]);

        nodes.Move(0, 1);

        Assert.Multiple(() =>
        {
            Assert.That(right.Inputs[0].Connections, Has.Count.EqualTo(1), "the move cut the wire out of the graph");
            Assert.That(scene.Items.OfType<ConnectionItem>().Count(), Is.EqualTo(1));
        });
    }

    // A SOCKET PUT ON A NODE draws that node's wires again, not every wire of the graph.
    [Test]
    public void ASocketPutOnANode_DrawsOnlyItsWiresAgain()
    {
        var (_, scene, nodes) = Stage();
        var a = Made("Add", 0, 0);
        var b = Made("Add", 200, 0);
        var c = Made("Add", 400, 0);
        var d = Made("Add", 600, 0);
        nodes.Add(a);
        nodes.Add(b);
        nodes.Add(c);
        nodes.Add(d);
        _ = new CanvasConnection(a.Outputs[0], b.Inputs[0]);
        _ = new CanvasConnection(c.Outputs[0], d.Inputs[0]);
        var other = scene.Items.OfType<ConnectionItem>().ToList();

        b.Inputs.Add(new GraphSocket { Name = "In 2" });

        var after = scene.Items.OfType<ConnectionItem>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(after, Has.Count.EqualTo(2));
            Assert.That(after, Does.Contain(other[1]), "the wire of nodes not touched was drawn anew");
        });
    }

    // A NODE PUT BACK whose item and wire line an undo has put back on the plane already: the line is the graph's again.
    [Test]
    public void ANodePutBack_WithItsLineOnThePlane_HasItsWireAgain()
    {
        var (canvas, scene, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        _ = new CanvasConnection(left.Outputs[0], right.Inputs[0]);
        var item = canvas.ItemOf(right);
        var line = scene.Items.OfType<ConnectionItem>().Single();

        nodes.Remove(right);
        scene.Add(item);
        scene.Add(line);
        nodes.Add(right);
        _loop.Drain();

        Assert.That(right.Inputs[0].Connections, Has.Count.EqualTo(1), "the line standing again is not in the graph");
    }

    // A WIRE DRAWN into a full socket takes the place of the oldest there - and that wire's line goes with it.
    [Test]
    public void AWireDrawnIntoAFullSocket_TakesTheOldLineOff()
    {
        var (canvas, scene, nodes) = Stage();
        var source = new GraphNode { Kind = "One", Title = "One", Left = 0 };
        source.Outputs.Add(new GraphSocket { Name = "Out", Capacity = 1 });
        var first = Made("Add", 200, 0);
        var second = Made("Add", 400, 0);
        nodes.Add(source);
        nodes.Add(first);
        nodes.Add(second);
        _ = new CanvasConnection(source.Outputs[0], first.Inputs[0]);
        var old = scene.Items.OfType<ConnectionItem>().Single();
        var from = canvas.ItemOf(source);
        var to = canvas.ItemOf(second);

        scene.Add(new ConnectionItem(from, ((CanvasNode)from.Element).OutputPins[0], to,
            ((CanvasNode)to.Element).InputPins[0]));
        _loop.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(source.Outputs[0].Connections.Single().To, Is.SameAs(second.Inputs[0]));
            Assert.That(scene.Items, Does.Not.Contain(old), "the line of the wire given up stayed");
            Assert.That(((CanvasNode)canvas.ItemOf(first).Element).InputPins[0].IsConnected, Is.False);
        });
    }

    // THE LINE OF A WIRE THE GRAPH STILL HAS, put back by an undo with its nodes: that wire's line again, not a second
    // wire beside it - and the nodes back in the collection, put there by the plane holding them again.
    [Test]
    public void ALinePutBackWithItsNodes_IsTheGraphsWire_NotASecond()
    {
        var canvas = new NodeGraph { UIContext = _loop.UIContext };
        canvas.Measure(new Size<double>(800, 600), force: true);
        canvas.Arrange(new Rect(0, 0, 800, 600));
        var scene = new CanvasScene();
        canvas.Scene = scene;
        var nodes = new System.Collections.ObjectModel.ObservableCollection<ICanvasNode>();
        canvas.Nodes = nodes;
        var left = Made("Add", 0, 0);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        var wire = new CanvasConnection(left.Outputs[0], right.Inputs[0]);
        var standing = new System.Collections.Generic.List<ICanvasItem>(scene.Items);

        nodes.Clear();

        // In ONE change, as an undo puts a scene back.
        scene.Reset(standing);
        _loop.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Is.EquivalentTo(new[] { left, right }), "the nodes are on the plane and not in the graph");
            Assert.That(right.Inputs[0].Connections, Is.EqualTo(new[] { wire }), "another wire was made for the line");
            Assert.That(scene.Items.OfType<ConnectionItem>().Count(), Is.EqualTo(1), "a second line was drawn");
        });
    }

    // A SOCKET PUT BEFORE THE OTHERS is one change of the plane, however many wires the node has - and its lines keep
    // the width they were drawn with.
    [Test]
    public void ASocketPutFirstOnANode_ChangesThePlaneOnce()
    {
        var (_, scene, nodes) = Stage();
        var hub = Made("Hub", 0, 0, inputs: 0, outputs: 1);
        nodes.Add(hub);
        for (var i = 0; i < 5; i++)
        {
            var leaf = Made("Add", 200, i * 100);
            nodes.Add(leaf);
            _ = new CanvasConnection(hub.Outputs[0], leaf.Inputs[0]);
        }

        foreach (var line in scene.Items.OfType<ConnectionItem>())
        {
            line.Thickness = 5;
            line.Stroke = Adamantium.UI.Core.Media.Brushes.Red;
        }
        var changes = 0;
        scene.Changed += (_, _) => changes++;

        hub.Outputs.Insert(0, new GraphSocket(GraphNode.Branches) { Name = "Out 0" });

        var lines = scene.Items.OfType<ConnectionItem>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(lines, Has.Count.EqualTo(5));
            Assert.That(lines.All(line => line.Thickness == 5 && ReferenceEquals(line.Stroke,
                Adamantium.UI.Core.Media.Brushes.Red)), Is.True, "a line drawn again lost its look");
        });
    }

    // AN UNDO PUTTING BACK the old line of a wire whose line was drawn anew: the same wire, not cut and made again.
    [Test]
    public void AnOldLinePutBackForItsWire_KeepsThatWire()
    {
        var (_, scene, nodes) = Stage();
        var left = Made("Add", 0, 0, outputs: 2);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        var wire = new CanvasConnection(left.Outputs[0], right.Inputs[0]);
        var old = scene.Items.OfType<ConnectionItem>().Single();
        left.Outputs.RemoveAt(1);
        var anew = scene.Items.OfType<ConnectionItem>().Single();
        Assume.That(anew, Is.Not.SameAs(old), "the line was not drawn anew");

        var items = scene.Items.Where(item => !ReferenceEquals(item, anew)).ToList();
        items.Add(old);
        scene.Reset(items);

        Assert.That(right.Inputs[0].Connections, Is.EqualTo(new[] { wire }), "the wire was cut and made again");
    }

    // A SOCKET PUT AFTER THE OTHERS moves no pin: the node's lines stay as they are.
    [Test]
    public void ASocketPutLastOnANode_LeavesItsLines()
    {
        var (_, scene, nodes) = Stage();
        var hub = Made("Hub", 0, 0, inputs: 0, outputs: 1);
        var leaf = Made("Add", 200, 0);
        nodes.Add(hub);
        nodes.Add(leaf);
        _ = new CanvasConnection(hub.Outputs[0], leaf.Inputs[0]);
        var line = scene.Items.OfType<ConnectionItem>().Single();

        hub.Outputs.Add(new GraphSocket(GraphNode.Branches) { Name = "Out 2" });

        Assert.That(scene.Items.OfType<ConnectionItem>().Single(), Is.SameAs(line), "the line was drawn anew");
    }

    // A NODE THE PLANE NO LONGER HOLDS, taken out of the collection, leaves the plane as it is.
    [Test]
    public void ANodeDeletedOnThePlane_TakenOutOfTheList_ChangesNothingMore()
    {
        var (canvas, scene, nodes) = Stage();
        var node = Made("Add", 0, 0);
        nodes.Add(node);
        canvas.SelectMany([canvas.ItemOf(node)], false);
        canvas.DeleteSelection();
        var changes = 0;
        scene.Changed += (_, _) => changes++;

        nodes.Remove(node);

        Assert.That(changes, Is.Zero);
    }

    // A NODE DUPLICATED is the application's node's copy, in the graph and wired as the originals were between them -
    // not a strip the graph does not hold. Undone, it leaves the graph again.
    [Test]
    public void NodesDuplicated_JoinTheGraph_WiredAsTheyWere()
    {
        var (canvas, _, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        _ = new CanvasConnection(left.Outputs[0], right.Inputs[0]);
        canvas.SelectMany([canvas.ItemOf(left), canvas.ItemOf(right)], false);

        canvas.Duplicate();
        _loop.Drain();

        var copies = nodes.OfType<GraphNode>().Where(node => node != left && node != right).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(copies, Has.Count.EqualTo(2));
            Assert.That(copies.Select(copy => canvas.ItemOf(copy)), Has.None.Null, "a copy is not on the plane");
            Assert.That(copies.Select(copy => copy.Left), Is.EquivalentTo(new[] { canvas.CopyOffset, 200 + canvas.CopyOffset }));
            var wire = copies.SelectMany(copy => copy.Outputs[0].Connections).SingleOrDefault();
            Assert.That(wire?.To.Node, Is.Not.Null.And.Not.SameAs(right), "the copies were not wired between them");
        });

        canvas.Undo();
        _loop.Drain();

        Assert.That(nodes, Is.EquivalentTo(new[] { left, right }));
    }

    // Copied and pasted twice, each paste is a node of its own.
    [Test]
    public void ANodePastedTwice_IsTwoNodes()
    {
        var (canvas, _, nodes) = Stage();
        var node = Made("Add", 0, 0);
        nodes.Add(node);
        canvas.SelectMany([canvas.ItemOf(node)], false);

        canvas.Copy();
        canvas.Paste();
        canvas.Paste();
        _loop.Drain();

        Assert.That(nodes.Distinct().Count(), Is.EqualTo(3));
    }

    // A GROUP of nodes duplicated: its copies join the graph and stand in the new group only - not on the plane as well.
    [Test]
    public void AGroupOfNodesDuplicated_StandsInItsGroupOnly()
    {
        var (canvas, scene, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var right = Made("Add", 200, 0);
        nodes.Add(left);
        nodes.Add(right);
        canvas.SelectMany([canvas.ItemOf(left), canvas.ItemOf(right)], false);
        canvas.GroupSelection();

        canvas.Duplicate();
        _loop.Drain();

        var groups = scene.Items.OfType<GroupItem>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(nodes.Distinct().Count(), Is.EqualTo(4));
            Assert.That(groups, Has.Count.EqualTo(2));
            Assert.That(scene.Items.OfType<ElementItem>(), Is.Empty, "a node in a group stands on the plane as well");
        });
    }

    // A node the application gives no copy of is left out of what is duplicated.
    [Test]
    public void ANodeGivingNoCopy_IsNotDuplicated()
    {
        var (canvas, scene, nodes) = Stage();
        var node = Made("Add", 0, 0);
        node.GivesCopies = false;
        nodes.Add(node);
        canvas.SelectMany([canvas.ItemOf(node)], false);

        canvas.Duplicate();
        _loop.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Is.EqualTo(new[] { node }));
            Assert.That(scene.Items.OfType<ElementItem>().Count(), Is.EqualTo(1));
        });
    }

    // A GRAPH EMPTIED from the application leaves the plane in one change, its wires cut out of the graph with it.
    [Test]
    public void AGraphEmptiedByTheApplication_LeavesThePlaneAtOnce()
    {
        var (_, scene, nodes) = Stage();
        var models = new System.Collections.Generic.List<GraphNode>();
        for (var i = 0; i < 30; i++)
        {
            var node = Made("Add", i * 120, 0);
            nodes.Add(node);
            if (models.Count > 0) _ = new CanvasConnection(models[^1].Outputs[0], node.Inputs[0]);
            models.Add(node);
        }

        var changes = 0;
        scene.Changed += (_, _) => changes++;

        nodes.Clear();

        Assert.Multiple(() =>
        {
            Assert.That(scene.Items, Is.Empty);
            Assert.That(changes, Is.EqualTo(1), "the plane was changed once for each node and wire");
            Assert.That(models.All(model => model.Inputs[0].Connections.Count == 0), Is.True, "a wire stayed in the graph");
        });
    }

    // A NODE TAKEN OUT takes its wires off with it, and the sockets they held on the nodes beside it are free again.
    [Test]
    public void ANodeTakenOut_FreesTheSocketsItsWiresHeld()
    {
        var (canvas, scene, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var middle = Made("Add", 200, 0);
        var right = Made("Add", 400, 0);
        nodes.Add(left);
        nodes.Add(middle);
        nodes.Add(right);
        _ = new CanvasConnection(left.Outputs[0], middle.Inputs[0]);
        _ = new CanvasConnection(middle.Outputs[0], right.Inputs[0]);

        nodes.Remove(middle);

        Assert.Multiple(() =>
        {
            Assert.That(scene.Items.OfType<ConnectionItem>(), Is.Empty, "a wire of the node taken out stayed");
            Assert.That(((CanvasNode)canvas.ItemOf(left).Element).OutputPins[0].IsConnected, Is.False);
            Assert.That(((CanvasNode)canvas.ItemOf(right).Element).InputPins[0].IsConnected, Is.False);
        });
    }

    // A WIRE CUT by the application takes its line off, and its sockets are free again - without the others redrawn.
    [Test]
    public void AWireCutByTheApplication_TakesOnlyItsLineOff_AndFreesItsSockets()
    {
        var (canvas, scene, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var middle = Made("Add", 200, 0);
        var right = Made("Add", 400, 0);
        nodes.Add(left);
        nodes.Add(middle);
        nodes.Add(right);
        var kept = new CanvasConnection(left.Outputs[0], middle.Inputs[0]);
        var cut = new CanvasConnection(middle.Outputs[0], right.Inputs[0]);
        var keptLine = scene.Items.OfType<ConnectionItem>().Single(line => line.ToItem == canvas.ItemOf(middle));
        var changes = 0;
        scene.Changed += (_, _) => changes++;

        cut.Disconnect();

        var rightPins = ((CanvasNode)canvas.ItemOf(right).Element).InputPins;
        Assert.Multiple(() =>
        {
            Assert.That(scene.Items.OfType<ConnectionItem>().ToList(), Is.EqualTo(new[] { keptLine }),
                "the cut wire's line stayed, or the kept one was drawn anew");
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(rightPins[0].IsConnected, Is.False, "the socket of the cut wire is still taken");
            Assert.That(kept.To.Connections, Has.Count.EqualTo(1));
        });
    }

    // The scene and the graph are the application's and outlive the page; the node controls and the wires drawn for them
    // are the canvas's. A canvas thrown away takes its own items off the scene - or the scene keeps the canvas and its
    // page, and a canvas shown on it again lays a second set beside the first - and leaves the graph exactly as it was.
    [Test]
    public void ADiscardedCanvas_TakesItsItemsOffTheScene_AndLeavesTheGraphAlone()
    {
        var (canvas, scene, nodes) = Stage();
        var left = Made("Add", 0, 0);
        var right = Made("Lerp", 300, 0, inputs: 2);
        nodes.Add(left);
        nodes.Add(right);
        _ = new CanvasConnection(left.Outputs[0], right.Inputs[1]);
        Assume.That(scene.Items.Count, Is.GreaterThan(0), "the canvas put its nodes and the wire on the scene");

        DiscardedVisuals.Publish(canvas);
        _loop.UIContext.Discards.Drain(int.MaxValue);

        Assert.Multiple(() =>
        {
            Assert.That(scene.Items, Is.Empty, "the canvas's own items are off the scene");
            Assert.That(nodes, Has.Count.EqualTo(2));
            Assert.That(right.Inputs[1].Connections, Has.Count.EqualTo(1), "the wire is still in the graph");
        });
    }

    // The node controls are bound to the application's nodes, which outlive the canvas. A thrown-away canvas lets go of
    // those bindings, or every node it ever showed keeps its control - and through it the canvas and its page.
    [Test]
    public void ADiscardedCanvas_LeavesTheNodesItShowed()
    {
        var (canvas, _, nodes) = Stage();
        var model = Made("Add", 0, 0);
        nodes.Add(model);
        var control = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Single().Element;

        DiscardedVisuals.Publish(canvas);
        _loop.UIContext.Discards.Drain(int.MaxValue);
        _loop.UIContext.Discards.Drain(int.MaxValue);
        model.Title = "Lerp";
        TreeLoop.Flush(canvas);

        Assert.That(control.Title, Is.EqualTo("Add"), "the control still follows the node");
    }

    // A wire made between two sockets is a wire on the plane. Nothing is added to a collection: joining the sockets IS
    // making it.
    [Test]
    public void AWireBetweenTwoSocketsIsDrawnBetweenThem()
    {
        var (canvas, _, nodes) = Stage();

        var left = Made("Add", 0, 0);
        var right = Made("Lerp", 300, 0, inputs: 2);
        nodes.Add(left);
        nodes.Add(right);

        _ = new CanvasConnection(left.Outputs[0], right.Inputs[1]);

        var drawn = canvas.ItemsHere().OfType<ConnectionItem>().SingleOrDefault();

        Assert.Multiple(() =>
        {
            Assert.That(drawn, Is.Not.Null, "the graph has a wire and the plane has none");
            Assert.That(drawn.ToPin.Name, Is.EqualTo("In 2"), "it landed on the wrong socket");
        });
    }

    // A SOCKET ADDED AFTER ONE WAS TAKEN OUT OF THE MIDDLE GETS A NAME NOBODY HAS. Counting what is there and adding
    // one repeats a name the moment a middle socket goes - two sockets called "In 5", which no graph can be read from
    // and no file can say which of them a wire sat on.
    [Test]
    public void ASocketAddedAfterOneWasTakenOutGetsAFreeName()
    {
        var node = Made("Mix", 0, 0, inputs: 5);

        node.Inputs.RemoveAt(2);
        GraphNode.Fit(node.Inputs, 5, "In");

        var names = new System.Collections.Generic.List<string>();
        foreach (var socket in node.Inputs) names.Add(socket.Name);

        Assert.That(names, Is.Unique, "two sockets on one side answer to the same name");
    }

    // A NODE ARRIVING LEAVES THE OTHERS ALONE. The layer that holds the controls used to be emptied and filled again
    // whenever the set changed, so every node that was staying was taken off the plane and put back - detached,
    // re-attached, recorded from nothing. What is drawn does not survive that round trip: one node added blanked every
    // node already there until something walked the whole scene again.
    [Test]
    public void AddingANodeDoesNotTakeTheOthersOffThePlane()
    {
        var layer = new CanvasElementLayer { Owner = new InfiniteCanvas() };

        var first = new ElementItem(new CanvasNode(), new Rect(0, 0, 190, 110));
        var second = new ElementItem(new CanvasNode(), new Rect(300, 0, 190, 110));

        layer.Sync([first, second]);

        var left = Watch(layer, out var count);

        layer.Sync([first, second, new ElementItem(new CanvasNode(), new Rect(600, 0, 190, 110))]);

        Assert.Multiple(() =>
        {
            Assert.That(left.Count, Is.Zero, "the nodes already on the plane were taken off it and put back");
            Assert.That(count(), Is.EqualTo(3), "the new node never arrived");
        });
    }

    // ...and one LEAVING takes only itself.
    [Test]
    public void RemovingANodeLeavesTheOthersWhereTheyAre()
    {
        var layer = new CanvasElementLayer { Owner = new InfiniteCanvas() };

        var going = new ElementItem(new CanvasNode(), new Rect(0, 0, 190, 110));
        var staying = new ElementItem(new CanvasNode(), new Rect(300, 0, 190, 110));

        layer.Sync([going, staying]);

        var left = Watch(layer, out var count);

        layer.Sync([staying]);

        Assert.Multiple(() =>
        {
            Assert.That(left, Has.Count.EqualTo(1), "what left the plane was not exactly the node that went");
            Assert.That(left, Does.Contain(going.Element), "the node that was staying was taken off the plane");
            Assert.That(count(), Is.EqualTo(1));
        });
    }

    // ...and one that only changes PLACE in the drawn order moves, while the rest stay as they are.
    [Test]
    public void ReorderingTouchesOnlyWhatMoved()
    {
        var layer = new CanvasElementLayer { Owner = new InfiniteCanvas() };

        var first = new ElementItem(new CanvasNode(), new Rect(0, 0, 190, 110));
        var second = new ElementItem(new CanvasNode(), new Rect(300, 0, 190, 110));
        var third = new ElementItem(new CanvasNode(), new Rect(600, 0, 190, 110));

        layer.Sync([first, second, third]);

        var left = Watch(layer, out var count);

        // The last one brought to the front, which is what raising a node does.
        layer.Sync([third, first, second]);

        Assert.Multiple(() =>
        {
            Assert.That(left, Is.EqualTo(new[] { third.Element }), "more than the node that moved was taken off");
            Assert.That(count(), Is.EqualTo(3));
            Assert.That(layer.Children[0], Is.SameAs(third.Element), "the node did not end up where it was put");
        });
    }

    // What LEAVES the layer, in the order it leaves - and how many are left at the end.
    private static System.Collections.Generic.List<object> Watch(CanvasElementLayer layer, out System.Func<int> count)
    {
        var left = new System.Collections.Generic.List<object>();

        layer.Children.CollectionChanged += (_, e) =>
        {
            if (e.OldItems == null) return;

            foreach (var gone in e.OldItems) left.Add(gone);
        };

        var children = layer.Children;
        count = () => children.Count;

        return left;
    }

    // A SOCKET KEEPS ITS OWN NAME WHEN IT MOVES. The pins are fitted to the sockets by position and each is BOUND to
    // the one it stands for - both ways, so a name typed into a pin reaches the socket. Which makes the default name a
    // pin is born with dangerous: written where a binding writes, the pin hands it back to whatever socket it is next
    // fitted to, and a node whose sockets are called A, B, Amount comes back from a move called In 1, In 2, In 3.
    [Test]
    public void MovingASocketDoesNotRenameAnything()
    {
        var (canvas, _, nodes) = Stage();

        var model = Made("Mix", 0, 0, inputs: 4);
        model.Inputs[0].Name = "A";
        model.Inputs[1].Name = "B";
        model.Inputs[2].Name = "Amount";
        nodes.Add(model);

        TreeLoop.Flush(canvas);

        var node = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Single().Element;

        var before = new System.Collections.Generic.List<string>();
        foreach (var socket in model.Inputs) before.Add(socket.Name);
        foreach (var pin in node.InputPins) before.Add("/" + pin.Name);

        model.Inputs.Move(3, 0);

        TreeLoop.Flush(canvas);

        var sockets = new System.Collections.Generic.List<string>();
        foreach (var socket in model.Inputs) sockets.Add(socket.Name);

        var pins = new System.Collections.Generic.List<string>();
        foreach (var pin in node.InputPins) pins.Add(pin.Name);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(new[] { "A", "B", "Amount", "In 4", "/A", "/B", "/Amount", "/In 4" }),
                "the sockets and their pins do not even agree before the move");
            Assert.That(sockets, Is.EqualTo(new[] { "In 4", "A", "B", "Amount" }), "the sockets were renamed by a move");
            Assert.That(pins, Is.EqualTo(sockets), "the pins say something other than the sockets they stand for");
        });
    }

    // A SOCKET WITH A WIRE ON IT IS FILLED IN, and one with none is hollow - which is the only way to tell, on a node
    // with eight sockets, which of them are in use. Not a flag anybody sets: it is read off the socket's own wires, so
    // cutting one empties it again.
    [Test]
    public void ASocketWithAWireOnItIsFilledIn()
    {
        var (canvas, _, nodes) = Stage();

        var left = Made("Add", 0, 0);
        var right = Made("Lerp", 300, 0, inputs: 2);
        nodes.Add(left);
        nodes.Add(right);

        var wire = new CanvasConnection(left.Outputs[0], right.Inputs[1]);

        var from = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().First().Element;
        var to = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Last().Element;

        Assert.Multiple(() =>
        {
            Assert.That(from.OutputPins[0].IsConnected, Is.True, "the end the wire leaves was left hollow");
            Assert.That(to.InputPins[1].IsConnected, Is.True, "the end it arrives at was left hollow");
            Assert.That(to.InputPins[0].IsConnected, Is.False, "an empty socket was filled in");
        });

        // ...and what a taken socket is filled WITH is its own color, which is the pin's own doing.
        to.InputPins[1].Color = Adamantium.UI.Core.Media.Brushes.Red;
        Assert.That(to.InputPins[1].Fill, Is.SameAs(to.InputPins[1].Color), "a taken socket with an unpainted middle");

        wire.Disconnect();

        Assert.Multiple(() =>
        {
            Assert.That(from.OutputPins[0].IsConnected, Is.False, "the socket stayed filled after the wire was cut");
            Assert.That(to.InputPins[1].Fill, Is.Null, "the middle stayed painted after the wire was cut");
        });
    }

    // A SOCKET MOVED ALONG ITS OWN SIDE TAKES ITS WIRES WITH IT. One change to the list and not a socket taken out and
    // put back: taken out, it is for that moment not on the node at all - the pins are fitted to what is there, so one
    // is destroyed, and the wires are rebuilt against a node one socket short.
    [Test]
    public void MovingASocketKeepsTheWiresOnIt()
    {
        var (canvas, _, nodes) = Stage();

        var left = Made("Add", 0, 0);
        var right = Made("Lerp", 300, 0, inputs: 3);
        nodes.Add(left);
        nodes.Add(right);

        var third = right.Inputs[2];
        var first = right.Inputs[0];

        // BOTH ENDS OF THE SWAP are wired: the socket that moves and the one it changes places with. An output branches,
        // so one of them can feed both.
        _ = new CanvasConnection(left.Outputs[0], third);
        _ = new CanvasConnection(left.Outputs[0], first);

        right.Inputs.Move(2, 0);

        TreeLoop.Flush(canvas);

        var node = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Last().Element;
        var drawn = canvas.ItemsHere().OfType<ConnectionItem>().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(right.Inputs[0], Is.SameAs(third), "the socket did not move");
            Assert.That(right.Inputs[1], Is.SameAs(first), "the socket it changed places with did not move");
            Assert.That(third.Connections, Has.Count.EqualTo(1), "the socket lost its wire on the way");
            Assert.That(first.Connections, Has.Count.EqualTo(1), "the one it swapped with lost its wire");
            Assert.That(left.Outputs[0].Connections, Has.Count.EqualTo(2), "the other end lost them");
            Assert.That(drawn, Has.Count.EqualTo(2), "a wire left the plane");

            // ...and BOTH sockets are still SHOWN as taken. Whether one is filled in is read off its own wires, and a
            // move does not touch those - so a socket that comes out of one hollow is drawn as free with a wire on it.
            Assert.That(node.InputPins[0].IsConnected, Is.True, "the socket that moved came out drawn as empty");
            Assert.That(node.InputPins[1].IsConnected, Is.True,
                "the socket it changed places with came out drawn as empty");
            Assert.That(node.InputPins[2].IsConnected, Is.False, "a socket with no wire was filled in");
        });
    }

    // ...and cut, it leaves the plane - and both sockets, which is the wire's own doing.
    [Test]
    public void ACutWireLeavesThePlaneAndBothSockets()
    {
        var (canvas, _, nodes) = Stage();

        var left = Made("Add", 0, 0);
        var right = Made("Lerp", 300, 0);
        nodes.Add(left);
        nodes.Add(right);

        var wire = new CanvasConnection(left.Outputs[0], right.Inputs[0]);
        wire.Disconnect();

        Assert.Multiple(() =>
        {
            Assert.That(canvas.ItemsHere().OfType<ConnectionItem>(), Is.Empty);
            Assert.That(left.Outputs[0].Connections, Is.Empty, "it is still sitting on the end it left");
            Assert.That(right.Inputs[0].Connections, Is.Empty);
        });
    }

    // A wire DRAWN on the plane joins the sockets themselves: the graph is the account of itself, and the gesture that
    // made the wire knows nothing about the application's objects.
    [Test]
    public void AWireDrawnOnThePlaneJoinsTheSockets()
    {
        var (canvas, scene, nodes) = Stage();

        var left = Made("Add", 0, 0);
        var right = Made("Lerp", 300, 0, inputs: 2);
        nodes.Add(left);
        nodes.Add(right);

        var items = canvas.ItemsHere().OfType<ElementItem>().ToList();
        var from = (CanvasNode)items[0].Element;
        var to = (CanvasNode)items[1].Element;

        scene.Add(new ConnectionItem(items[0], from.OutputPins[0], items[1], to.InputPins[1]));
        scene.Touch();

        Assert.Multiple(() =>
        {
            Assert.That(left.Outputs[0].Connections, Has.Count.EqualTo(1),
                "a wire was drawn and the graph does not know about it");
            Assert.That(right.Inputs[1].Connections, Has.Count.EqualTo(1),
                "it was written down against the wrong socket");
            Assert.That(left.Outputs[0].Connections[0].ToNode, Is.SameAs(right));
        });
    }

    // ...and one cut on the plane leaves them.
    [Test]
    public void AWireCutOnThePlaneLeavesTheSockets()
    {
        var (canvas, scene, nodes) = Stage();

        var left = Made("Add", 0, 0);
        var right = Made("Lerp", 300, 0);
        nodes.Add(left);
        nodes.Add(right);

        _ = new CanvasConnection(left.Outputs[0], right.Inputs[0]);

        var drawn = canvas.ItemsHere().OfType<ConnectionItem>().Single();
        scene.Remove(drawn);
        scene.Touch();

        Assert.That(right.Inputs[0].Connections, Is.Empty, "the wire was cut and the graph still holds it");
    }

    // THE POINT OF ALL OF IT: the graph is walkable, and upstream - "what feeds my inputs" - is the walk a node editor
    // actually makes. It costs reading one socket's wires, not a sweep over the graph.
    [Test]
    public void TheGraphWalksUpstreamFromASocket()
    {
        var (_, _, nodes) = Stage();

        var source = Made("Texture", 0, 0);
        var sink = Made("Output", 300, 0);
        nodes.Add(source);
        nodes.Add(sink);

        _ = new CanvasConnection(source.Outputs[0], sink.Inputs[0]);

        var feeding = sink.Inputs[0].Connections[0].FromNode;

        Assert.That(feeding, Is.SameAs(source), "the wire cannot say where it comes from");
    }

    // An input takes ONE wire: a second one displaces the first, which is what dropping a wire on a taken input means.
    [Test]
    public void ASecondWireIntoAnInputDisplacesTheFirst()
    {
        var (_, _, nodes) = Stage();

        var first = Made("Add", 0, 0);
        var second = Made("Noise", 0, 200);
        var sink = Made("Output", 300, 0);
        nodes.Add(first);
        nodes.Add(second);
        nodes.Add(sink);

        _ = new CanvasConnection(first.Outputs[0], sink.Inputs[0]);
        _ = new CanvasConnection(second.Outputs[0], sink.Inputs[0]);

        Assert.Multiple(() =>
        {
            Assert.That(sink.Inputs[0].Connections, Has.Count.EqualTo(1));
            Assert.That(sink.Inputs[0].Connections[0].FromNode, Is.SameAs(second));
            Assert.That(first.Outputs[0].Connections, Is.Empty, "the displaced wire is still on the end it left");
        });
    }

    // ...and an input that says it takes TWO takes two, and loses its oldest on the third. Many-to-one is a number on
    // the socket, so a graph that needs it says so instead of being told by the engine that it cannot.
    [Test]
    public void AnInputTakesAsManyWiresAsItSaysItDoes()
    {
        var (_, _, nodes) = Stage();

        var first = Made("Add", 0, 0);
        var second = Made("Noise", 0, 200);
        var third = Made("Texture", 0, 400);
        var sink = Made("Output", 300, 0);
        nodes.Add(first);
        nodes.Add(second);
        nodes.Add(third);
        nodes.Add(sink);

        sink.Inputs[0].Capacity = 2;

        _ = new CanvasConnection(first.Outputs[0], sink.Inputs[0]);
        _ = new CanvasConnection(second.Outputs[0], sink.Inputs[0]);

        Assert.That(sink.Inputs[0].Connections, Has.Count.EqualTo(2), "it said two and took one");

        _ = new CanvasConnection(third.Outputs[0], sink.Inputs[0]);

        Assert.Multiple(() =>
        {
            Assert.That(sink.Inputs[0].Connections, Has.Count.EqualTo(2), "it said two and took three");
            Assert.That(sink.Inputs[0].Connections[0].FromNode, Is.SameAs(second), "the wrong wire was displaced");
        });
    }

    // ...and the same when the wires are DRAWN rather than made: what the socket says has to reach the gesture, or the
    // rule lives twice and the one in the canvas wins. It did - "one wire per input" was written into the gesture, so a
    // socket told to take five still took one.
    [Test]
    public void AJoinOnThePlaneObeysWhatTheSocketTakes()
    {
        var (canvas, scene, nodes) = Stage();

        var first = Made("Add", 0, 0);
        var second = Made("Noise", 0, 200);
        var sink = Made("Output", 300, 0);
        nodes.Add(first);
        nodes.Add(second);
        nodes.Add(sink);

        sink.Inputs[0].Capacity = 5;
        TreeLoop.Flush(canvas);

        var into = canvas.ItemOf(sink);
        var pin = ((CanvasNode)into.Element).InputPins[0];

        canvas.Join(canvas.ItemOf(first), ((CanvasNode)canvas.ItemOf(first).Element).OutputPins[0], into, pin);
        canvas.Join(canvas.ItemOf(second), ((CanvasNode)canvas.ItemOf(second).Element).OutputPins[0], into, pin);

        Assert.Multiple(() =>
        {
            Assert.That(ConnectionItem.CountInto(scene, pin), Is.EqualTo(2), "the second line was cut as it was drawn");
            Assert.That(sink.Inputs[0].Connections, Has.Count.EqualTo(2), "the second wire displaced the first anyway");
        });
    }

    // ...and a socket that takes ONE still loses its wire to the next one drawn, which is what dropping a wire on a
    // taken input means everywhere.
    [Test]
    public void AJoinOnAFullSocketDisplacesTheWireItHeld()
    {
        var (canvas, scene, nodes) = Stage();

        var first = Made("Add", 0, 0);
        var second = Made("Noise", 0, 200);
        var sink = Made("Output", 300, 0);
        nodes.Add(first);
        nodes.Add(second);
        nodes.Add(sink);

        var into = canvas.ItemOf(sink);
        var pin = ((CanvasNode)into.Element).InputPins[0];

        canvas.Join(canvas.ItemOf(first), ((CanvasNode)canvas.ItemOf(first).Element).OutputPins[0], into, pin);
        canvas.Join(canvas.ItemOf(second), ((CanvasNode)canvas.ItemOf(second).Element).OutputPins[0], into, pin);

        Assert.Multiple(() =>
        {
            // ON THE PLANE as well as in the graph: the model displaces on its own, so asking it alone would pass with
            // the rule missing from the canvas and two lines left drawn into one socket.
            Assert.That(ConnectionItem.CountInto(scene, pin), Is.EqualTo(1), "it takes one and two are drawn into it");
            Assert.That(sink.Inputs[0].Connections, Has.Count.EqualTo(1), "it takes one and is holding two");
            Assert.That(sink.Inputs[0].Connections[0].FromNode, Is.SameAs(second));
        });
    }

    // Told it takes fewer than it holds, a socket lets the oldest go - it says what it holds, so it cannot be left
    // holding more than it says.
    [Test]
    public void LoweringWhatASocketTakesDropsTheOldestWires()
    {
        var (_, _, nodes) = Stage();

        var first = Made("Add", 0, 0);
        var second = Made("Noise", 0, 200);
        var sink = Made("Output", 300, 0);
        nodes.Add(first);
        nodes.Add(second);
        nodes.Add(sink);

        sink.Inputs[0].Capacity = 0;

        _ = new CanvasConnection(first.Outputs[0], sink.Inputs[0]);
        _ = new CanvasConnection(second.Outputs[0], sink.Inputs[0]);

        sink.Inputs[0].Capacity = 1;

        Assert.Multiple(() =>
        {
            Assert.That(sink.Inputs[0].Connections, Has.Count.EqualTo(1));
            Assert.That(first.Outputs[0].Connections, Is.Empty, "the dropped wire is still on the end it left");
        });
    }

    // An OUTPUT branches: one value feeding two inputs is the ordinary case, not a displacement.
    [Test]
    public void AnOutputFeedsAsManyInputsAsItIsGiven()
    {
        var (_, _, nodes) = Stage();

        var source = Made("Texture", 0, 0);
        var one = Made("Output", 300, 0);
        var two = Made("Output", 300, 200);
        nodes.Add(source);
        nodes.Add(one);
        nodes.Add(two);

        _ = new CanvasConnection(source.Outputs[0], one.Inputs[0]);
        _ = new CanvasConnection(source.Outputs[0], two.Inputs[0]);

        Assert.That(source.Outputs[0].Connections, Has.Count.EqualTo(2));
    }

    // A PIN TAKES ITS COLOR FROM WHAT FLOWS THROUGH IT, read off the catalog - so every socket carrying the same
    // thing looks the same, and nothing on a socket says what shade it is.
    private sealed class Carries : ICanvasSocketKind
    {
        public Carries(string kind, Color? color)
        {
            Kind = kind;
            Color = color is { } solid ? solid : null;
        }

        public string Kind { get; }

        public CanvasPaint Color { get; }

        public CanvasSocketShape Shape { get; init; }

        public double WireThickness { get; init; }

        public CanvasWireDash WireDash { get; init; }
    }

    // ...and its OUTLINE and the look of the wires leaving it the same way: the kind says, and a socket told it now
    // carries something else changes with it.
    [Test]
    public void APinAndItsWiresWearWhatItCarries()
    {
        var (canvas, _, nodes) = Stage();
        canvas.SocketKinds = new TrackingCollection<ICanvasSocketKind>
        {
            new Carries(string.Empty, null),
            new Carries("Number", Colors.Yellow)
            {
                Shape = CanvasSocketShape.Diamond, WireThickness = 5, WireDash = CanvasWireDash.Dashed
            },
            new Carries("Flag", Colors.Red) { Shape = CanvasSocketShape.Square, WireDash = CanvasWireDash.Dotted }
        };

        var source = Made("Number", 0, 0, inputs: 0);
        var sink = Made("Add", 300, 0);
        source.Outputs[0].Kind = "Number";
        nodes.Add(source);
        nodes.Add(sink);
        _ = new CanvasConnection(source.Outputs[0], sink.Inputs[0]);

        TreeLoop.Flush(canvas);

        var pin = Shown(canvas, source).OutputPins[0];
        var wire = canvas.ItemsHere().OfType<ConnectionItem>().Single();

        Assert.Multiple(() =>
        {
            Assert.That(pin.Shape, Is.EqualTo(CanvasSocketShape.Diamond), "the kind's outline never reached the pin");
            Assert.That(pin.WireThickness, Is.EqualTo(5));
            Assert.That(pin.WireDash, Is.EqualTo(CanvasWireDash.Dashed));
            Assert.That(wire.Width, Is.EqualTo(5), "the wire is not as thick as its socket's kind says");
            Assert.That(Shown(canvas, sink).InputPins[0].Shape, Is.EqualTo(CanvasSocketShape.Circle),
                "a socket that carries anything took somebody's outline");
        });

        source.Outputs[0].Kind = "Flag";
        TreeLoop.Flush(canvas);

        Assert.Multiple(() =>
        {
            Assert.That(pin.Shape, Is.EqualTo(CanvasSocketShape.Square), "the socket changed kind and kept the outline");
            Assert.That(pin.WireDash, Is.EqualTo(CanvasWireDash.Dotted));
            Assert.That(wire.Width, Is.EqualTo(wire.Thickness), "a kind that names no thickness left the old one");
        });

        // The catalog taken away: what it gave goes with it.
        canvas.SocketKinds = null;
        source.Outputs[0].Kind = "Number";
        TreeLoop.Flush(canvas);

        Assert.Multiple(() =>
        {
            Assert.That(pin.Shape, Is.EqualTo(CanvasSocketShape.Circle), "a catalog gone still dresses the pin");
            Assert.That(pin.WireDash, Is.EqualTo(CanvasWireDash.Solid));
            Assert.That(pin.Color, Is.Null, "a catalog gone still paints the pin");
        });
    }

    [Test]
    public void APinIsColoredByWhatItCarries()
    {
        var (canvas, _, nodes) = Stage();
        canvas.SocketKinds = new TrackingCollection<ICanvasSocketKind>
        {
            new Carries(string.Empty, null),
            new Carries("Number", Colors.Yellow)
        };

        var model = Made("Add", 0, 0);
        model.Inputs[0].Kind = "Number";
        nodes.Add(model);

        var node = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Single().Element;

        TreeLoop.Flush(canvas);

        Assert.Multiple(() =>
        {
            Assert.That(node.InputPins[0].Color, Is.TypeOf<Adamantium.UI.Core.Media.SolidColorBrush>(),
                "what the socket carries never reached the pin");
            Assert.That(((Adamantium.UI.Core.Media.SolidColorBrush)node.InputPins[0].Color).Color,
                Is.EqualTo(Colors.Yellow));
            Assert.That(node.OutputPins[0].Color, Is.Null, "a socket that carries anything was painted anyway");
        });
    }

    // A PRESS ON SOMETHING ALREADY THERE is about that thing. The node tool put a new node on top of the one that was
    // clicked, which is the one thing a press on a node cannot mean.
    [Test]
    public void TheNodeToolDoesNotPutANodeOnTopOfOne()
    {
        var (canvas, _, nodes) = Stage();
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new Sort("Add") };

        var select = new SelectTool();
        canvas.DefaultTool = select;

        var tool = new NodeTool();
        canvas.Tool = tool;

        var model = Made("Add", 0, 0);
        nodes.Add(model);

        var item = canvas.ItemsHere().OfType<ElementItem>().Single();
        var middle = new Vector2<double>(item.World.X + item.World.Width / 2, item.World.Y + item.World.Height / 2);

        tool.OnPressed(canvas, new CanvasPointerEventArgs
        {
            World = middle,
            Pointer = middle,
            Button = Adamantium.UI.Core.Input.MouseButtons.Left,
            ClickCount = 1
        });

        Assert.Multiple(() =>
        {
            Assert.That(canvas.InspectorFace, Is.Not.EqualTo(CanvasInspectorFace.Nodes),
                "it offered to make a node on top of the one pressed");
            Assert.That(nodes, Has.Count.EqualTo(1));
            Assert.That(canvas.Selection, Has.Count.EqualTo(1), "the press did not take hold of what it landed on");
        });
    }

    // A COLOR is a value on the node and a brush on the strip, and the brush is made per node: written into a shared
    // one, a node's color took the theme's accent with it and recolored everything else wearing it.
    [Test]
    public void ANodeSColorIsAValueOnItAndABrushOnTheStrip()
    {
        var (canvas, _, nodes) = Stage();
        var model = Made("Add", 0, 0);
        nodes.Add(model);

        var node = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Single().Element;

        Assert.That(node.Accent, Is.Null, "a node nobody colored was painted anyway");

        model.Accent = Colors.Red;
        TreeLoop.Flush(node);

        Assert.That(node.Accent, Is.TypeOf<Adamantium.UI.Core.Media.SolidColorBrush>(), "the color never reached the strip");
        Assert.That(((Adamantium.UI.Core.Media.SolidColorBrush)node.Accent).Color, Is.EqualTo(Colors.Red));
    }

    // A KIND'S PAINT - a gradient too - is what a node wears until it is given one of its own, and again once that is
    // taken away. The strip's brush is made from the value; what the application holds is never a brush.
    [Test]
    public void ANodeWithNoPaintOfItsOwnWearsItsKindS()
    {
        var glow = new CanvasPaint([new CanvasPaintStop(Colors.Red, 0), new CanvasPaintStop(Colors.Gold, 1)], 90);

        var (canvas, _, nodes) = Stage();
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new Sort("Add") { Accent = glow }, new Sort("Lerp") };

        var model = Made("Add", 0, 0);
        nodes.Add(model);

        var node = Shown(canvas, model);
        var worn = node.Accent as Adamantium.UI.Core.Media.LinearGradientBrush;

        Assert.Multiple(() =>
        {
            Assert.That(worn, Is.Not.Null, "the kind's gradient never reached the strip");
            Assert.That(worn?.GradientStops.Select(stop => stop.Color), Is.EqualTo(new[] { Colors.Red, Colors.Gold }));
            Assert.That(worn?.StartPoint.Y, Is.LessThan(worn?.EndPoint.Y), "90 degrees runs top to bottom");
            Assert.That(model.Accent, Is.Null, "the kind's paint was written into the node as its own");
        });

        model.Accent = Colors.Blue;
        TreeLoop.Flush(node);

        Assert.That(((Adamantium.UI.Core.Media.SolidColorBrush)node.Accent).Color, Is.EqualTo(Colors.Blue),
            "the node's own color lost to its kind's");

        model.Accent = null;
        TreeLoop.Flush(node);

        Assert.That(node.Accent, Is.TypeOf<Adamantium.UI.Core.Media.LinearGradientBrush>(),
            "a color taken away did not give the kind's back");

        model.Kind = "Lerp";
        TreeLoop.Flush(node);

        Assert.That(node.Accent, Is.Null, "a node turned into a kind with no brush kept the old one");
    }

    // A KIND'S MARK is on every node of that kind: whether the catalog came before the nodes or after them, and when a
    // node turns into another kind it takes the other mark. A kind with none shows none.
    [Test]
    public void ANodeWearsItsKindSMark()
    {
        var (canvas, _, nodes) = Stage();
        var model = Made("Add", 0, 0);
        nodes.Add(model);

        var node = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Single().Element;

        Assert.That(node.Icon, Is.Null, "a node of a kind nobody described wears a mark");

        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind>
        {
            new Sort("Add") { Icon = "M0,6 L12,6 M6,0 L6,12" },
            new Sort("Lerp") { Icon = "M0,0 L12,12" },
            new Sort("Output")
        };

        Assert.That(node.Icon, Is.EqualTo("M0,6 L12,6 M6,0 L6,12"), "the catalog came after the node and never marked it");

        model.Kind = "Lerp";
        TreeLoop.Flush(node);

        Assert.That(node.Icon, Is.EqualTo("M0,0 L12,12"), "the node changed kind and kept the old mark");

        model.Kind = "Output";
        TreeLoop.Flush(node);

        Assert.That(node.Icon, Is.Null, "a kind with no mark kept the last one");

        var later = Made("Add", 200, 0);
        later.Title = "Later";
        nodes.Add(later);

        Assert.That(Shown(canvas, later).Icon, Is.EqualTo("M0,6 L12,6 M6,0 L6,12"), "a node added after the catalog is bare");
    }

    // A node LEAVING the graph takes its wires, both ends of each - nothing is left pointing at a node nobody holds.
    [Test]
    public void ANodeRemovedTakesItsWires()
    {
        var (_, _, nodes) = Stage();

        var source = Made("Texture", 0, 0);
        var sink = Made("Output", 300, 0);
        nodes.Add(source);
        nodes.Add(sink);

        _ = new CanvasConnection(source.Outputs[0], sink.Inputs[0]);

        nodes.Remove(source);

        Assert.That(sink.Inputs[0].Connections, Is.Empty, "the far end still holds a wire from a node that is gone");
    }

    // Asking for a node turns the panel to the list of kinds, and PICKING is the answer: writing a kind puts that node
    // where it was asked for, and the list stays for the next. What the wire does when it lands is asked where nodes
    // really lay out - sockets are template parts, and a theme is what gives a node one (CanvasConnectionTests).
    [Test]
    public void PickingAKindPutsThatNodeWhereItWasAskedFor()
    {
        var (canvas, _, nodes) = Stage();
        var lerp = new Sort("Lerp");
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new Sort("Add"), lerp };
        canvas.IsInspectorOpen = false;

        Assert.That(canvas.AskForNode(new Vector2<double>(40, 60)), Is.True, "the graph refused to offer a node");

        Assert.Multiple(() =>
        {
            Assert.That(canvas.InspectorFace, Is.EqualTo(CanvasInspectorFace.Nodes), "the panel was not turned to the list");
            Assert.That(canvas.IsInspectorOpen, Is.True, "the list was asked for and left folded away");
        });

        canvas.PickedKind = lerp;

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Has.Count.EqualTo(1), "the picked node never joined the graph");
            Assert.That(nodes[0].Kind, Is.EqualTo("Lerp"));
            Assert.That(new Vector2<double>(nodes[0].Left, nodes[0].Top), Is.EqualTo(new Vector2<double>(40, 60)),
                "the node is not where it was asked for");
            Assert.That(canvas.PickedKind, Is.Null, "the pick is spent - left standing, the next open answers itself");
            Assert.That(canvas.InspectorFace, Is.EqualTo(CanvasInspectorFace.Nodes), "the list went away after one pick");
        });
    }

    // Picked with nothing asked - straight from the list on the panel - the node goes in the middle of the view.
    [Test]
    public void AKindPickedUnaskedGoesInTheMiddleOfTheView()
    {
        var (canvas, _, nodes) = Stage();
        var add = new Sort("Add");
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { add };

        var seen = canvas.VisibleWorld;
        canvas.PickedKind = add;

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Has.Count.EqualTo(1), "the picked node never joined the graph");
            Assert.That(new Vector2<double>(nodes[0].Left, nodes[0].Top),
                Is.EqualTo(new Vector2<double>(seen.X + seen.Width / 2, seen.Y + seen.Height / 2)),
                "the node is not in the middle of the view");
        });
    }

    // The list taken away while it is shown, the second tab lists the layers - not an empty page it keeps going back to.
    [Test]
    public void TheNodesFaceIsTheLayersOnceNoListIsOffered()
    {
        var (canvas, _, _) = Stage();
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new Sort("Add") };
        Assert.That(canvas.AskForNode(), Is.True, "the graph refused to offer a node");

        canvas.ShowsNodePalette = false;
        Assert.That(canvas.InspectorFace, Is.EqualTo(CanvasInspectorFace.Layers), "the tab shows a list not offered");

        canvas.ShowInspector(CanvasInspectorFace.Properties);
        canvas.ShowSecondTabCommand.Execute(null);
        Assert.That(canvas.InspectorFace, Is.EqualTo(CanvasInspectorFace.Layers), "turning back went to the list again");
    }

    // A node gone from the plane is not joined: the wire would run to nothing.
    [Test]
    public void ANodeThatLeftThePlaneIsNotJoined()
    {
        var (canvas, _, nodes) = Stage();
        var source = Made("Add", 0, 0);
        var sink = Made("Output", 300, 0);
        nodes.Add(source);
        nodes.Add(sink);

        var from = canvas.ItemOf(source);
        var into = canvas.ItemOf(sink);
        var fromPin = ((CanvasNode)from.Element).OutputPins[0];
        var intoPin = ((CanvasNode)into.Element).InputPins[0];
        nodes.Remove(source);

        Assert.Multiple(() =>
        {
            Assert.That(canvas.Join(from, fromPin, into, intoPin), Is.Null, "a wire was run from a node that is gone");
            Assert.That(sink.Inputs[0].Connections, Is.Empty);
        });
    }

    // What a node IS can change without the node being a different node: the kind is data, so the wires, the selection
    // and the undo step it is part of all survive it.
    [Test]
    public void ChangingTheKindKeepsTheSameNode()
    {
        var (canvas, _, nodes) = Stage();
        var model = Made("Add", 0, 0);
        nodes.Add(model);

        var before = canvas.ItemsHere().OfType<ElementItem>().Single();

        model.Kind = "Lerp";
        model.Title = "Lerp";

        // What the container shows is BOUND to the node, and a source change is applied once per frame - which a layout
        // pass does and a test has to ask for.
        TreeLoop.Flush(before.Element);

        var after = canvas.ItemsHere().OfType<ElementItem>().Single();

        Assert.Multiple(() =>
        {
            Assert.That(after, Is.SameAs(before), "the node was rebuilt for a change of kind");
            Assert.That(((CanvasNode)after.Element).Kind, Is.EqualTo("Lerp"));
        });
    }

    // THE SAME KIND PICKED TWICE PUTS TWO NODES ON THE PLANE. A list is answered by being picked FROM, so the canvas
    // lets go of the choice the moment it has acted on it - and the list has to let go with it, or the second pick of
    // the same row is no change at all and the canvas never hears it.
    [Test]
    public void PickingTheSameKindTwicePutsTwoNodesOnThePlane()
    {
        var (canvas, _, nodes) = Stage();
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind> { new Sort("Color") };

        var list = new TreeView { ItemsSource = canvas.NodeKinds };
        list.SetBinding(TreeView.SelectedItemProperty,
            new Adamantium.UI.Core.Data.Binding(nameof(NodeGraph.PickedKind))
            {
                Source = canvas,
                Mode = Adamantium.UI.Core.Data.BindingMode.TwoWay
            });

        TreeLoop.Flush(canvas);

        canvas.AskForNode(new Vector2<double>(0, 0));
        Pick(list);

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Has.Count.EqualTo(1), "picking a kind put nothing on the plane");
            Assert.That(canvas.PickedKind, Is.Null, "the canvas is still holding a pick it has acted on");
            Assert.That(list.SelectedItem, Is.Null, "the list kept a pick the canvas has already answered");
        });

        canvas.AskForNode(new Vector2<double>(200, 200));
        Pick(list);

        Assert.That(nodes, Has.Count.EqualTo(2), "the same kind picked a second time put nothing on the plane");
    }

    // Taking the FIRST row of a list, the way a click on it does - through the tree's own selection, which is what the
    // canvas is listening to. Home rather than a step, because a step goes to the NEXT row and a click goes to the one
    // under it however many times in a row it lands there - which is the whole point here.
    private static void Pick(TreeView list)
    {
        list.RaiseEvent(new Adamantium.UI.Core.Input.KeyEventArgs(
            TreeLoop.Context.Keyboard, Adamantium.UI.Core.Input.Key.Home,
            Adamantium.UI.Core.Input.InputModifiers.None, 0)
        {
            RoutedEvent = Adamantium.UI.Core.Input.Keyboard.KeyDownEvent
        });

        TreeLoop.Flush(list);
    }

    // TOLD IT IS NOW A TEXTURE, a node becomes one: the catalog says what the word means, the specialization is
    // replaced and reshapes the node, and what the container draws follows.
    [Test]
    public void ChangingTheKindReplacesWhatTheNodeIs()
    {
        var (canvas, _, nodes) = Stage();
        canvas.NodeKinds = new TrackingCollection<ICanvasNodeKind>
        {
            new Sort("Add", 2, 1),
            new Sort("Output", 1, 0)
        };

        var model = Made("Add", 0, 0, inputs: 2);
        nodes.Add(model);

        var node = (CanvasNode)canvas.ItemsHere().OfType<ElementItem>().Single().Element;

        model.Kind = "Output";

        // What the container shows is BOUND to the node, and a source change is applied once per frame - which a layout
        // pass does and a test has to ask for.
        TreeLoop.Flush(node);

        Assert.Multiple(() =>
        {
            Assert.That(((Body)model.Specialization).Of, Is.EqualTo("Output"), "it is still what it was");
            Assert.That(model.Inputs, Has.Count.EqualTo(1), "the new specialization never reshaped it");
            Assert.That(model.Outputs, Is.Empty);
            Assert.That(node.Content, Is.SameAs(model.Specialization), "the container draws what the node no longer is");
        });
    }
}
