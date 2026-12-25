using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Panels;

public abstract class Panel: InputUIComponent, IContainer, INavigablePanel, IArrangesInParallel
{
   // A panel is a passive layout container - never a keyboard-focus target. That now comes for free from the
   // Focusable=false default (see InputUIComponent); no per-panel override needed.

   ParallelArrange IArrangesInParallel.ArrangingInParallel { get; set; }

   /// <summary>Tab and arrow navigation for a panel without a layout shape: children in tab-index or child order, forward
   /// on Next/Down/Right. Panels with rows or columns override this.</summary>
   public virtual IUIComponent Navigate(IUIComponent from, FocusNavigationDirection direction) =>
      TabNeighbor(from, IsForward(direction));

   /// <summary>The neighbor in TAB order: by <see cref="KeyboardNavigation.TabIndexProperty"/> first, and by the order
   /// the children stand in for the ties. The arrows deliberately do NOT use this - they are a question about the layout,
   /// and an explicit tab order says nothing about which control is physically to the left of another.</summary>
   private IUIComponent TabNeighbor(IUIComponent from, bool forward)
   {
      List<IUIComponent> ordered = null;
      var position = 0;

      foreach (var child in VisualChildren)
      {
         // Skip what is not on screen: a virtualizing panel PARKS an off-screen container (hidden, still a child).
         if (child.Visibility != Visibility.Visible && !ReferenceEquals(child, from)) continue;
         if (KeyboardNavigation.GetTabIndex(child) != int.MaxValue) ordered ??= [];
         position++;
      }

      // Nobody asked for an order: the children's own is the answer, and there is nothing to sort.
      if (ordered == null || position == 0) return Neighbor(from, forward);

      foreach (var child in VisualChildren)
      {
         if (child.Visibility != Visibility.Visible && !ReferenceEquals(child, from)) continue;
         ordered.Add(child);
      }

      var order = new Dictionary<IUIComponent, int>(ordered.Count);
      for (var i = 0; i < ordered.Count; i++) order[ordered[i]] = i;
      ordered.Sort((left, right) =>
      {
         var byIndex = KeyboardNavigation.GetTabIndex(left).CompareTo(KeyboardNavigation.GetTabIndex(right));
         return byIndex != 0 ? byIndex : order[left].CompareTo(order[right]);
      });

      var at = ordered.IndexOf(from);
      if (at < 0) return null;

      var next = at + (forward ? 1 : -1);
      return next >= 0 && next < ordered.Count ? ordered[next] : null;
   }

   /// <summary>The next or previous visual child, or null at either end. Visual rather than <see cref="Children"/>,
   /// since a virtualizing host's containers are visual children only.</summary>
   protected IUIComponent Neighbor(IUIComponent from, bool forward)
   {
      IUIComponent previous = null;
      var passed = false;

      // IReadOnlyCollection, so no indexer: one pass, remembering the last one before and taking the first one after.
      foreach (var child in VisualChildren)
      {
         if (ReferenceEquals(child, from)) { passed = true; continue; }
         // Skip what is not on screen: a virtualizing panel PARKS an off-screen container (hidden, still a child) rather
         // than detaching it, and a parked one is not somewhere the focus can go.
         if (child.Visibility != Visibility.Visible) continue;
         // A group's header is a row of the panel, not an item the arrows stop at.
         if (child is GroupHeader) continue;

         if (passed) return forward ? child : previous;
         previous = child;
      }

      return passed && !forward ? previous : null;
   }

   /// <summary>Down and Right run with the children's order; Up and Left run against it.</summary>
   protected static bool IsForward(FocusNavigationDirection direction) =>
      direction is FocusNavigationDirection.Next or FocusNavigationDirection.Down or FocusNavigationDirection.Right;

   protected static bool IsVertical(FocusNavigationDirection direction) =>
      direction is FocusNavigationDirection.Up or FocusNavigationDirection.Down;

   protected static bool IsArrow(FocusNavigationDirection direction) =>
      direction is not (FocusNavigationDirection.Next or FocusNavigationDirection.Previous);

   public static readonly AdamantiumProperty BackgroundProperty = AdamantiumProperty.Register(nameof(Background),
      typeof(Brush), typeof(Panel),
      new PropertyMetadata(Brushes.Transparent, PropertyMetadataOptions.AffectsRender));

   public Brush Background
   {
      get => GetValue<Brush>(BackgroundProperty);
      set => SetValue(BackgroundProperty, value);
   }

   [Content]
   public MeasurableComponentsCollection Children { get; }

   protected Panel()
   {
      Children = new MeasurableComponentsCollection();
      Children.CollectionChanged += ChildrenChanged;
   }

   /// <summary>The list whose items this panel lays out, or null. The list holds them, its containers and its elements;
   /// the panel only shows them.</summary>
   internal ItemsControl ItemsOwner { get; set; }

   /// <summary>Whether another holds the children, as a list its items, and the panel only shows them: a calendar's
   /// days are the calendar's.</summary>
   internal bool ShowsChildrenOfAnother { get; set; }

   private bool ShowsItems => ItemsOwner != null || ShowsChildrenOfAnother;

   // A list showing groups: its headers and items as they read, each header before its group's first item - not in the
   // order the panel happened to make them.
   protected internal override bool CollectAutomationPeers(List<AutomationPeer> into)
   {
      if (ItemsOwner is not { GroupHeaderPlaces.Count: > 0 } owner)
      {
         return false;
      }

      var shown = new List<int>(owner.ItemContainerGenerator.RealizedIndices);
      shown.Sort();
      var places = owner.GroupHeaderPlaces;
      var place = 0;
      foreach (var index in shown)
      {
         for (; place < places.Count && places[place].BeforeItem <= index; place++)
         {
            CollectHeader(owner, place, into);
         }

         if (owner.ItemContainerGenerator.ContainerFromIndex(index) is UIComponent { Visibility: Visibility.Visible } item)
         {
            UIComponentAutomationPeer.CollectOne(item, into);
         }
      }

      for (; place < places.Count; place++)
      {
         CollectHeader(owner, place, into);
      }

      return true;
   }

   private static void CollectHeader(ItemsControl owner, int place, List<AutomationPeer> into)
   {
      if (owner.GroupHeaderGenerator.HeaderAt(place) is { Visibility: Visibility.Visible } header)
      {
         UIComponentAutomationPeer.CollectOne(header, into);
      }
   }

   /// <summary>Shows <paramref name="child"/>, added as a visual child already: an element of the list's own the list
   /// takes as it is first shown; what another holds is only shown here; what nothing holds the panel takes.</summary>
   internal void ShowChild(IUIComponent child)
   {
      ItemsOwner?.HoldShownItem(child);
      if (child is FundamentalUIComponent { LogicalParent: { } holder } shown && !ReferenceEquals(holder, this))
         shown.ShowIn(this);
      else if (child.LogicalParent == null)
         AddLogicalChild(child);
   }

   /// <summary>Stops showing <paramref name="child"/>: held here, it is let go. Shown for another, it goes back to it as
   /// it leaves the visual tree.</summary>
   internal void StopShowingChild(IUIComponent child)
   {
      if (ReferenceEquals(child.LogicalParent, this))
         RemoveLogicalChild(child);
   }

   /// <summary>Gone for good, it stops showing what it showed for another - a view-model's element kept by the view-model
   /// would otherwise keep this panel, and all above it, alive.</summary>
   protected override void OnDiscarded()
   {
      base.OnDiscarded();
      for (var i = VisualChildrenCollection.Count - 1; i >= 0; i--)
      {
         if (i < VisualChildrenCollection.Count &&
             VisualChildrenCollection[i] is { } child && child is FundamentalUIComponent { ShownIn: var host }
             && ReferenceEquals(host, this))
         {
            RemoveVisualChild(child);
         }
      }
   }

   private void ItemsChanged(NotifyCollectionChangedEventArgs e)
   {
      switch (e.Action)
      {
         case NotifyCollectionChangedAction.Add:
            VisualChildrenCollection.InsertRange(e.NewStartingIndex, e.NewItems.OfType<IUIComponent>());
            foreach (var child in e.NewItems.OfType<IUIComponent>()) ShowChild(child);
            break;
         case NotifyCollectionChangedAction.Remove:
            foreach (var child in e.OldItems.OfType<IUIComponent>()) StopShowingChild(child);
            VisualChildrenCollection.Remove(e.OldItems.OfType<IUIComponent>());
            break;
         case NotifyCollectionChangedAction.Replace:
            for (var i = 0; i < e.OldItems.Count; ++i)
            {
               var old = (IUIComponent)e.OldItems[i];
               var child = (IUIComponent)e.NewItems[i];
               StopShowingChild(old);
               VisualChildrenCollection[VisualChildrenCollection.IndexOf(old)] = child;
               ShowChild(child);
            }
            break;
         case NotifyCollectionChangedAction.Move:
            VisualChildrenCollection.Move(e.OldStartingIndex, e.NewStartingIndex);
            break;
         case NotifyCollectionChangedAction.Reset:
            foreach (var child in VisualChildrenCollection) StopShowingChild(child);
            LogicalChildrenCollection.Clear();
            VisualChildrenCollection.Clear();
            break;
      }

      InvalidateMeasure();
   }

   private void ChildrenChanged(object sender, NotifyCollectionChangedEventArgs e)
   {
      if (ShowsItems)
      {
         ItemsChanged(e);
         return;
      }

      switch (e.Action)
      {
         case NotifyCollectionChangedAction.Add:
            var controls = e.NewItems.OfType<MeasurableUIComponent>();
            LogicalChildrenCollection.InsertRange(e.NewStartingIndex, controls);
            // Insert at the SAME index (not AddRange/append) so the visual order mirrors Children - an inserted child
            // (e.g. a reordered tab) must keep its slot in the paint order, not jump to the end.
            VisualChildrenCollection.InsertRange(e.NewStartingIndex, e.NewItems.OfType<IUIComponent>());
            break;
         case NotifyCollectionChangedAction.Remove:
            LogicalChildrenCollection.Remove(e.OldItems.OfType<MeasurableUIComponent>());
            VisualChildrenCollection.Remove(e.OldItems.OfType<IUIComponent>());
            break;
         case NotifyCollectionChangedAction.Replace:
            for (var i = 0; i < e.OldItems.Count; ++i)
            {
               var index = LogicalChildrenCollection.IndexOf((MeasurableUIComponent)e.OldItems[i]);
               var child = (MeasurableUIComponent)e.NewItems[i];
               LogicalChildrenCollection[index] = child;
               VisualChildrenCollection[index] = child;
            }
            break;

         case NotifyCollectionChangedAction.Move:
            LogicalChildrenCollection.Move(e.OldStartingIndex, e.NewStartingIndex);
            VisualChildrenCollection.Move(e.OldStartingIndex, e.NewStartingIndex);
            break;
         case NotifyCollectionChangedAction.Reset:
            LogicalChildrenCollection.Clear();
            VisualChildrenCollection.Clear();
            break;
      }

      InvalidateMeasure();
   }

   protected override void OnRender(IDrawingContext context)
   {
      context.ForControl(this).DrawRectangle(Background, new Rect(new Size<double>(ActualWidth, ActualHeight)));
  }

   // No HitTestCore override: a panel is hit across its bounds with or without a Background. Use IsHitTestVisible="False"
   // to make it pass-through.

   // A panel measures and arranges from Children, so that is where a child taken by another parent has to be removed:
   // dropping it from the visual collection alone would leave the panel still laying out a control it no longer owns.
   protected internal override void DisownVisualChild(IUIComponent child)
   {
      if (child is IMeasurableComponent measurable) Children.Remove(measurable);
      base.DisownVisualChild(child);
   }

   public void AddOrSetChildComponent(object component)
   {
      if (component is IMeasurableComponent measurable)
      {
         Children.Add(measurable);
      }
   }

   public void RemoveAllChildComponents()
   {
      Children.Clear();
   }

   public IReadOnlyList<object> GetChildComponents() => Children.Cast<object>().ToList();

   public void InsertChildComponent(int index, object component)
   {
      if (component is IMeasurableComponent measurable)
         Children.Insert(Math.Clamp(index, 0, Children.Count), measurable);
   }

   public void RemoveChildComponentAt(int index)
   {
      if (index >= 0 && index < Children.Count) Children.RemoveAt(index);
   }
}