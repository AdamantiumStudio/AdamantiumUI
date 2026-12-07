using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls;

/// <summary>
/// Bridge inside an <see cref="ItemsControl"/>'s template (named <c>PART_ItemsPresenter</c>): instantiates the
/// control's <c>ItemsPanel</c>, hosts it, and fills it with item containers. A non-virtualizing panel gets ALL
/// containers added to its <see cref="Panel.Children"/>; a <c>VirtualizingPanel</c> self-realizes only the
/// visible window.
/// </summary>
public class ItemsPresenter : InputUIComponent
{
    private ItemsControl _owner;
    private Panel _panel;

    /// <summary>The items host panel (for the owning control / tests).</summary>
    internal Panel Panel => _panel;

    /// <summary>The control whose items are being presented - how a panel built from an ItemsPanelTemplate reaches the
    /// settings that describe how to lay ITS items out (see <see cref="Panels.TabPanel"/>).</summary>
    internal ItemsControl Owner => _owner;

    private bool IsVirtualizing => _panel is VirtualizingPanel;

    /// <summary>Called by the owning <see cref="ItemsControl"/> from OnApplyTemplate: builds the panel and fills it.</summary>
    internal void Connect(ItemsControl owner)
    {
        _owner = owner;
        Rebuild();
    }

    /// <summary>Rebuilds the items panel (e.g. the ItemsPanel template changed) and refills it. The panel it replaces lets
    /// go of its containers and stops hosting, and the generator forgets them: a virtualizing panel realizes only what it
    /// finds unrealized, and would otherwise find every item realized - in the panel it replaced.</summary>
    internal void Rebuild()
    {
        ReleasePanel();
        if (_owner == null) return;

        var template = _owner.ItemsPanel ?? ItemsPanelTemplate.Default;
        _panel = template.Build(_owner).RootComponent as Panel ?? new StackPanel { Orientation = Orientation.Vertical };
        _panel.ItemsOwner = _owner;
        AddVisualChild(_panel);
        AddLogicalChild(_panel);

        if (_panel is VirtualizingPanel virtualizing)
            virtualizing.AttachOwner(_owner);   // panel self-realizes only the visible window
        else
            Refresh();                          // non-virtualizing panel: realize every container up front

        // Nothing is invalidated by hand here. A container placed in the new panel re-attaches, and re-attaching is
        // where an element settles the layout debt it could not register while it was out of a tree - see
        // MeasurableUIComponent.OnAttachedToVisualTree, which re-registers what has a constraint of its own and tells the
        // parent to re-read the rest. Repeating that here was one mechanism written twice.
    }

    /// <summary>Lets go of the owner, with the template it was in: its panel stops hosting the owner's containers. A
    /// virtualizing panel left attached realizes them on its own next measure, out of the panel of the template that
    /// replaced this one.</summary>
    internal void Disconnect()
    {
        ReleasePanel();
        _owner = null;
    }

    private void ReleasePanel()
    {
        if (_panel != null)
        {
            if (_panel is VirtualizingPanel replaced)
            {
                replaced.DetachOwner();
            }
            else
            {
                _panel.Children.Clear();
            }

            _panel.ItemsOwner = null;
            _owner?.ItemContainerGenerator.Clear();
            RemoveVisualChild(_panel);
            RemoveLogicalChild(_panel);
            _panel = null;
        }
    }

    /// <summary>Regenerates the item containers into the panel: full, non-virtualizing realization.</summary>
    internal void Refresh()
    {
        if (_owner == null || _panel == null) return;

        _panel.Children.Clear();
        var generator = _owner.ItemContainerGenerator;
        generator.Clear();

        var count = _owner.Items.Count;
        for (var i = 0; i < count; i++)
        {
            if (generator.Realize(i) is IMeasurableComponent container)
                _panel.Children.Add(container);
        }
    }

    /// <summary>Drops and re-generates all containers (ItemTemplate / ItemTemplateSelector / ItemContainerStyle changed).</summary>
    internal void RegenerateContainers()
    {
        if (_owner == null || _panel == null) return;
        if (_panel is VirtualizingPanel virtualizing)
            virtualizing.Revirtualize();   // clears the realized window + generator; next measure rebuilds with new settings
        else
            Refresh();
    }

    /// <summary>Applies a collection change incrementally so unaffected containers keep their state (non-virtualizing path).</summary>
    internal void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        if (_owner == null || _panel == null) return;

        // Virtualizing panel: patch the realized window IN PLACE (reindex + rebind only the changed slots), so unchanged
        // containers keep their state instead of the whole list being torn down and rebuilt on every add/remove.
        if (_panel is VirtualizingPanel virtualizing)
        {
            virtualizing.OnItemsChanged(e);
            return;
        }

        var generator = _owner.ItemContainerGenerator;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                generator.OnItemsInserted(e.NewStartingIndex, e.NewItems.Count);
                for (var i = 0; i < e.NewItems.Count; i++)
                {
                    var index = e.NewStartingIndex + i;
                    if (generator.Realize(index) is IMeasurableComponent container)
                        _panel.Children.Insert(index, container);
                }
                break;

            case NotifyCollectionChangedAction.Remove:
                for (var i = e.OldItems.Count - 1; i >= 0; i--)
                {
                    var index = e.OldStartingIndex + i;
                    if (generator.ContainerFromIndex(index) is IMeasurableComponent container)
                        _panel.Children.Remove(container);
                    generator.Recycle(index);
                }
                generator.OnItemsRemoved(e.OldStartingIndex, e.OldItems.Count);
                break;

            case NotifyCollectionChangedAction.Replace:
                for (var i = 0; i < e.NewItems.Count; i++)
                {
                    var index = e.OldStartingIndex + i;
                    if (generator.ContainerFromIndex(index) is IMeasurableComponent old)
                        _panel.Children.Remove(old);
                    generator.Recycle(index);
                    if (generator.Realize(index) is IMeasurableComponent fresh)
                        _panel.Children.Insert(index, fresh);
                }
                break;

            case NotifyCollectionChangedAction.Move when e.OldItems.Count == 1
                                                         && generator.ContainerFromIndex(e.OldStartingIndex) is IMeasurableComponent moved:
                generator.OnItemMoved(e.OldStartingIndex, e.NewStartingIndex);
                _panel.Children.Move(_panel.Children.IndexOf(moved), e.NewStartingIndex);
                break;

            default:
                Refresh();
                break;
        }
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        if (_panel is not IMeasurableComponent measurable) return new Size<double>();
        measurable.Measure(availableSize);
        return measurable.DesiredSize;
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        if (_panel is IMeasurableComponent measurable)
            measurable.Arrange(new Rect(finalSize));
        // Every items panel is laid out here, a popup's too: a scroll asked before the list had a viewport is made now.
        _owner?.OnItemsArranged();
        return finalSize;
    }
}
