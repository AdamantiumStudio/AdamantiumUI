using System;
using System.Collections;
using System.Collections.Generic;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>The searchable list of <see cref="NodeGraph.NodeKinds"/>, the Nodes face of a graph's panel; a kind dragged
/// out of it onto the plane places its node where it is let go. A click only selects it.</summary>
public class CanvasNodePalette : Control, ICanvasPart
{
    public static readonly AdamantiumProperty CanvasProperty = AdamantiumProperty.Register(nameof(Canvas),
        typeof(InfiniteCanvas), typeof(CanvasNodePalette), new PropertyMetadata(null, OnCanvasChanged));

    /// <summary>What was typed to narrow the list. Empty shows everything.</summary>
    public static readonly AdamantiumProperty SearchProperty = AdamantiumProperty.Register(nameof(Search),
        typeof(String), typeof(CanvasNodePalette),
        new PropertyMetadata(String.Empty, PropertyMetadataOptions.BindsTwoWayByDefault, OnSearchChanged));

    /// <summary>The families to show, already narrowed - see <see cref="CanvasNodeGroup"/>.</summary>
    public static readonly AdamantiumProperty GroupsProperty = AdamantiumProperty.Register(nameof(Groups),
        typeof(IEnumerable), typeof(CanvasNodePalette), new PropertyMetadata(null));

    /// <summary>The plane this palette puts nodes on.</summary>
    public InfiniteCanvas Canvas
    {
        get => GetValue<InfiniteCanvas>(CanvasProperty);
        set => SetValue(CanvasProperty, value);
    }

    public String Search
    {
        get => GetValue<String>(SearchProperty);
        set => SetValue(SearchProperty, value);
    }

    public IEnumerable Groups
    {
        get => GetValue<IEnumerable>(GroupsProperty);
        private set => SetCurrentValue(GroupsProperty, value);
    }

    // The field typed into, which takes the typing when a node is asked for.
    private InputUIComponent _search;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _search = GetTemplateChild("PART_Search") as InputUIComponent;
    }

    private void OnNodeListAsked(object sender, EventArgs e) => PostToLoop(() => _search?.Focus());

    private static void OnCanvasChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not CanvasNodePalette palette) return;

        if (e.OldValue is NodeGraph was)
        {
            was.NodeKindsChanged -= palette.OnKindsChanged;
            was.NodeListAsked -= palette.OnNodeListAsked;
        }

        if (e.NewValue is NodeGraph now)
        {
            now.NodeKindsChanged += palette.OnKindsChanged;
            now.NodeListAsked += palette.OnNodeListAsked;
        }

        palette.Gather();
    }

    private void OnKindsChanged(object sender, EventArgs e) => Gather();

    private static void OnSearchChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not CanvasNodePalette palette) return;

        palette.Gather();
    }

    // THE WHOLE LIST, in sections, narrowed by what has been typed. Rebuilt rather than filtered in place: the list is
    // a catalog of a few dozen entries read once when the palette opens, and a rebuilt list is one that cannot go
    // stale.
    private void Gather()
    {
        if (Canvas is not NodeGraph { NodeKinds: { } kinds })
        {
            Groups = null;
            return;
        }

        var wanted = Search?.Trim();
        var sections = new List<CanvasNodeGroup>();
        var found = new Dictionary<string, List<ICanvasNodeKind>>(StringComparer.CurrentCultureIgnoreCase);

        foreach (var entry in kinds)
        {
            if (entry is not ICanvasNodeKind kind || !Matches(kind, wanted)) continue;

            // A kind with no family of its own stands under its own name rather than under a section called nothing.
            var title = String.IsNullOrWhiteSpace(kind.Group) ? kind.Title : kind.Group;

            if (!found.TryGetValue(title, out var family))
            {
                family = new List<ICanvasNodeKind>();
                found.Add(title, family);
                sections.Add(new CanvasNodeGroup(title, family));
            }

            family.Add(kind);
        }

        Groups = sections;
    }

    private static bool Matches(ICanvasNodeKind kind, string wanted) =>
        String.IsNullOrEmpty(wanted)
        || (kind.Title ?? String.Empty).Contains(wanted, StringComparison.CurrentCultureIgnoreCase)
        || (kind.Kind ?? String.Empty).Contains(wanted, StringComparison.CurrentCultureIgnoreCase)
        || (kind.Group ?? String.Empty).Contains(wanted, StringComparison.CurrentCultureIgnoreCase);

    protected override AutomationPeer OnCreateAutomationPeer() =>
        TemplatedParent == null ? new PaneAutomationPeer(this) : null;
}
