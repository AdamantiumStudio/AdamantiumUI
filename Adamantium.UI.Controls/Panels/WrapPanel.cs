using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Controls.Panels;

public class WrapPanel : VirtualizingPanel, IHitTestChildren
{
   private readonly List<IMeasurableComponent> _ownSized = [];
   private readonly IUIComponent[] _hitOne = new IUIComponent[1];   // reused single-child hit-test result (no per-move alloc)

   // A uniform grid derives every slot from an index, so opening a hole costs one addition per tile - and, unlike a
   // transform nudge, it makes the line genuinely REFLOW: a tile pushed past the end of its line wraps to the next.
   // The index that drives it comes from TryGetDropSlot - the GRID, never the shifted containers, or the gap would move
   // the tiles, the moved tiles would change the index, and it would oscillate between two slots every frame.
   public override bool SupportsDropGap => IsVirtualizing;

   // The grid answers where a drop lands, from the SAME arithmetic the hit-test uses. The cell size, the column count and
   // the origin are all unaffected by an open gap - only which item sits in which slot is - so the answer does not move
   // when the gap does, and the feedback loop that made the gap flicker between two slots cannot form.
   // Grouped, the lines as they stand: nothing before the gap moves for it, and the cell under the pointer is the gap's.
   public override bool TryGetDropSlot(Vector2<double> point, out DropSlot slot)
   {
      slot = DropSlot.None;
      // A cell of 1 is the UNSEEDED value, not a real one: an empty list returns from measure before SeedCell runs, so
      // there is no item to probe a cell from and the gap would be a single pixel. Say no, and the drag keeps its caret -
      // which is the honest cue when we cannot say how big the thing being dropped will be.
      if (!IsItemsHost || !IsVirtualizing || _cellFlow <= 1 || _cellScroll <= 1 || _columns <= 0) return false;

      var horizontal = Orientation == Orientation.Horizontal;
      var flow = Math.Max(0, horizontal ? point.X : point.Y);
      var scroll = horizontal ? point.Y : point.X;
      var col = Math.Min(_columns - 1, (int)(flow / _cellFlow));
      if (ShowsGroups)
      {
         if (!_groupLines.TryGetDropSlot(scroll, col, out var inGroup)) return false;
         slot = DropSlotOf(inGroup);
         return true;
      }

      var cell = (int)(Math.Max(0, scroll) / _cellScroll) * _columns + col;

      // Past the last item the drop appends - the grid keeps answering with empty slots beyond it.
      slot = new DropSlot(Math.Clamp(cell, 0, Owner.Items?.Count ?? 0));
      return true;
   }

   // O(1) hit-test: the tile that a point can hit is the ONE at its grid slot (tiles are absolute + non-overlapping), so
   // resolve the slot by arithmetic and return just that container/skeleton - instead of the base walk visiting every
   // realized tile's whole subtree (thousands of nodes) on every mouse move (the second-monitor freeze). `local` is in
   // panel space (absolute slot coordinates); null = let the caller do the default full walk (a plain, non-items panel).
   static WrapPanel()
   {
      // A field of tiles KEEPS the arrows: at its edge the key does nothing rather than throwing the focus onto some
      // control beside the panel. Leaving is Tab's job - one arrow too many should not cost you your place in a grid.
      KeyboardNavigation.DirectionalNavigationProperty.OverrideMetadata(typeof(WrapPanel),
         new PropertyMetadata(KeyboardNavigationMode.Contained));
   }

   /// <summary>Every slot comes from the index and the uniform cell, so where the n-th item sits is arithmetic - and
   /// stays answerable for an item that has been virtualized away, which is exactly when someone needs to scroll to it.</summary>
   public override bool TryGetItemRect(int index, out Rect rect)
   {
      rect = default;
      if (HostsItemsOfTheirOwnSize)
      {
         if (Owner.ItemContainerGenerator.ContainerFromIndex(index) is not { } placed) return false;

         rect = placed.Bounds;
         return true;
      }

      if (!IsItemsHost || _columns <= 0 || _cellFlow <= 0 || _cellScroll <= 0 || index < 0) return false;

      if (ShowsGroups)
      {
         rect = GroupedItemRect(index);
         return true;
      }

      var flow = index % _columns * _cellFlow;
      var scroll = index / _columns * _cellScroll;
      rect = Orientation == Orientation.Horizontal
         ? new Rect(flow, scroll, _cellFlow, _cellScroll)
         : new Rect(scroll, flow, _cellScroll, _cellFlow);
      return true;
   }

   /// <summary>Arrow navigation from arranged positions: along the flow to the neighbor, across it to the nearest tile on
   /// the next line; null while that neighbor is not realized.</summary>
   public override IUIComponent Navigate(IUIComponent from, FocusNavigationDirection direction)
   {
      if (!IsArrow(direction)) return base.Navigate(from, direction);
      if (from == null) return null;

      // From the ARRANGED positions, not from an index: a plain wrap panel has children of DIFFERENT sizes and lines
      // of different lengths, so there is no items-per-line number to step by - the count the virtualized path keeps
      // (_columns) is meaningless here, and using it made every arrow answer nothing at all. The layout this panel
      // already produced is the only honest source of who sits beside whom.
      var horizontal = Orientation == Orientation.Horizontal;
      var alongTheFlow = IsVertical(direction) != horizontal;
      var forward = IsForward(direction);

      var self = from.Bounds;
      var selfLine = horizontal ? self.Y : self.X;
      var selfFlow = horizontal ? self.X + self.Width / 2 : self.Y + self.Height / 2;

      IUIComponent best = null;
      double bestLine = 0, bestFlow = 0;
      IUIComponent wrapped = null;                 // where the flow carries on when this line runs out
      double wrappedLine = 0, wrappedFlow = 0;
      var isOurs = false;

      foreach (var candidate in VisualChildren)
      {
         if (ReferenceEquals(candidate, from)) { isOurs = true; continue; }

         // A group's header is a row of the panel, not an item: the arrows pass it by to the group's tiles.
         if (candidate is GroupHeader) continue;

         // A PARKED container is still a visual child - virtualization hides it rather than detaching it - and it keeps
         // the bounds it had when it was last on screen. Offering one as a neighbor put the focus nowhere and left the
         // search to carry on from a position that no longer exists: a wall in the middle of a visible row, forwards
         // only, because the parked ones lie in the direction the window has moved.
         if (candidate.Visibility != Visibility.Visible) continue;

         var bounds = candidate.Bounds;
         var line = horizontal ? bounds.Y : bounds.X;
         var flow = horizontal ? bounds.X + bounds.Width / 2 : bounds.Y + bounds.Height / 2;

         if (alongTheFlow)
         {
            if (Math.Abs(line - selfLine) <= LineTolerance)
            {
               if (forward ? flow <= selfFlow : flow >= selfFlow) continue;                   // behind us
               if (best != null && (forward ? flow >= bestFlow : flow <= bestFlow)) continue; // further than one we have

               best = candidate;
               bestFlow = flow;
               continue;
            }

            // The LINE ends, the flow does not: like text, it carries on at the start of the next line - and backwards,
            // at the end of the previous one. Held as a fallback so it is used only once the line has truly run out.
            if (forward ? line <= selfLine + LineTolerance : line >= selfLine - LineTolerance) continue;
            if (wrapped != null)
            {
               if (forward ? line > wrappedLine + LineTolerance : line < wrappedLine - LineTolerance) continue;
               if (Math.Abs(line - wrappedLine) <= LineTolerance &&
                   (forward ? flow >= wrappedFlow : flow <= wrappedFlow)) continue;
            }

            wrapped = candidate;
            wrappedLine = line;
            wrappedFlow = flow;
            continue;
         }

         if (forward ? line <= selfLine + LineTolerance : line >= selfLine - LineTolerance) continue;
         if (best != null)
         {
            // The NEAREST line wins; within one line, the neighbor nearest along the flow - which is what keeps a
            // column when the tiles above and below are of different widths.
            if (forward ? line > bestLine + LineTolerance : line < bestLine - LineTolerance) continue;
            if (Math.Abs(line - bestLine) <= LineTolerance &&
                Math.Abs(flow - selfFlow) >= Math.Abs(bestFlow - selfFlow)) continue;
         }

         best = candidate;
         bestLine = line;
         bestFlow = flow;
      }

      if (!isOurs) return null;
      return alongTheFlow ? best ?? wrapped : best;
   }

   private const double LineTolerance = 0.5;   // two children are on one line when their line coordinates agree to this

   IReadOnlyList<IUIComponent> IHitTestChildren.GetHitTestChildren(Vector2<double> local)
   {
      // With groups, headers stand between the lines, and items of their own size stand in no grid: no slot is named by
      // arithmetic, so the default walk.
      if (!IsItemsHost || ShowsGroups || HostsItemsOfTheirOwnSize) return null;
      var horizontal = Orientation == Orientation.Horizontal;
      var flow = horizontal ? local.X : local.Y;
      var scroll = horizontal ? local.Y : local.X;
      if (flow < 0 || scroll < 0 || _cellFlow <= 0 || _cellScroll <= 0) return System.Array.Empty<IUIComponent>();
      var col = (int)(flow / _cellFlow);
      if (col >= _columns) return System.Array.Empty<IUIComponent>();
      var index = (int)(scroll / _cellScroll) * _columns + col;
      var hit = Owner.ItemContainerGenerator.ContainerFromIndex(index);   // the loading overlay is hit-transparent
      if (hit == null) return System.Array.Empty<IUIComponent>();
      _hitOne[0] = hit;
      return _hitOne;
   }

   // ---- Virtualized 2D state (items host) ----
   private const int MaxBuffer = 2;     // extra lead lines on each side of the viewport: a row must be realized BEFORE the
                                        // scroll reveals it. With 1 the lead was consumed by the reveal outpacing a
                                        // 1-frame realize (a row visibly "catching up" to the scroll, esp. scrolling UP
                                        // where the top lead is thinnest); 2 keeps a realized row ahead of the edge.

   // ...but the lead is a fraction of the viewport converted to lines (1..MaxBuffer), so tall cells do not double the
   // realized set.
   private const double LeadFraction = 0.10;

   private int _bufferLines = MaxBuffer;   // resolved per measure from the live viewport + cell (see ResolveBufferLines)

   private int ResolveBufferLines(double viewportScroll)
   {
      if (_cellScroll <= 0 || viewportScroll <= 0) return MaxBuffer;
      return Math.Clamp((int)Math.Round(viewportScroll * LeadFraction / _cellScroll), 1, MaxBuffer);
   }
   private const int MaxCellPasses = 4; // bound the in-pass convergence of the auto-sized cell
   // Binding is budgeted by time, not count (creating a container costs ~50x a rebind); the budget comes from
   // VirtualizingPanel.ScrollBindBudget / FillBindBudget / MinBindsPerPass (0 = none), and deferred slots show skeletons.
   private const int ParallelArrangeThreshold = 64;   // arrange tiles across cores only above this many realized (else thread overhead > win)

   // The previous measure's offset, telling an active scroll from a static fill; the fill gets a guaranteed generous slice
   // rather than whatever the frame has left.
   private Vector2<double> _lastMeasuredOffset = new(double.NaN, double.NaN);

   // The last FINITE viewport extent on the scroll axis. When a measure comes in with an infinite scroll-axis viewport (a
   // ScrollViewer probing its content's extent, e.g. the first measure on tab-entry), we realize a window sized to this
   // instead of the whole list - so a tab-entry doesn't build all N tiles. Seeded to a default screenful until a real one.
   private double _lastViewportScroll;
   private const double DefaultViewportScroll = 1080.0;   // fallback viewport (px) before any real one is known

   // ...and the same for the FLOW axis, for the same reason. A parent probing the natural width measures with infinity
   // there, and infinity is not "infinitely many columns": (int)(inf / cell) SATURATES to int.MaxValue, so the extent
   // comes out as int.MaxValue x cell - measured as a tab strip 257,698,037,640 wide after a theme swap, with a height of
   // zero to go with it (count + columns - 1 overflows int, so the line count divides to nothing).
   private double _lastViewportFlow;
   private const double DefaultViewportFlow = 1920.0;

   private bool _measuringHorizontal;               // orientation snapshot for OnSlotBound (called from SetWindow)
   private bool _cellGrew;                           // did a bound tile grow the auto cell? -> another MaxCellPasses pass
   private System.Action<IUIComponent> _onSlotBound; // cached delegate (no per-frame closure alloc)
   // Called by SetWindow for each newly-(re)bound tile, INSIDE the time budget: attach (fresh ones), measure, and grow
   // the auto cell to fit. Measuring HERE (not in a later loop) is what lets the budget bound bind+measure together.
   private void OnSlotBound(IUIComponent container)
   {
      if (container.VisualParent != this) { AddVisualChild(container); AddLogicalChild(container); }
      var m = (IMeasurableComponent)container;
      if (!m.IsMeasureValid) m.Measure(CellConstraint(_measuringHorizontal));
      _cellGrew |= GrowCell(_measuringHorizontal, m.DesiredSize);
   }

   // What every tile's rect is a function of. While these hold still, a tile still at its index has the same rect, so
   // visiting it can only produce a short-circuit inside Arrange - which is what 20-178 thousand visits a second were
   // buying (10-95 ms/s of it). Any change here forces one full pass, and a full pass re-stamps.
   private int _stampColumns = -1;
   private double _stampCellFlow = double.NaN, _stampCellScroll = double.NaN;
   private Orientation _stampOrientation;
   private int _stampGap = -2;
   private int _stampItemCount = -1;
   private bool _stampValid;
   private double _cellFlow = 1;        // cell size along the flow axis
   private double _cellScroll = 1;      // cell size along the scroll (wrap) axis
   private int _columns = 1;            // items per line
   private readonly System.Threading.Lock _cellGate = new();
   private int _probeItem;              // the first item in view last pass -> probed next pass
   private int _lastItemCount = -1;     // detect data changes -> re-establish the cached cell

   /// <summary>Grid metrics from the last virtualized measure (items-host mode): items per line, and the uniform cell
   /// PITCH along the flow / scroll axes (cell size incl. the inter-cell gap). An items host built on this panel reads
   /// them to place things by ABSOLUTE index rather than realized bounds - e.g. TilesHost computes each tile's shared-photo
   /// UV slice from its item index + these, so the photo maps correctly with virtualization on. Valid after a measure.</summary>
   public int Columns => _columns;
   public double CellFlow => _cellFlow;
   public double CellScroll => _cellScroll;

   public static readonly AdamantiumProperty OrientationProperty = AdamantiumProperty.Register(nameof(Orientation),
      typeof(Orientation), typeof(WrapPanel), new PropertyMetadata(Orientation.Horizontal,
         PropertyMetadataOptions.AffectsMeasure|PropertyMetadataOptions.AffectsArrange));

   // AffectsMeasure (not just AffectsArrange): the virtualizing cell size is computed in MeasureVirtualized (SeedCell
   // reads ItemWidth/ItemHeight). If only arrange were invalidated, a slider-driven size change wouldn't recompute the
   // cell until the next measure - so tiles only resized on the next scroll. Measure re-runs -> cell + window rebuild.
   public static readonly AdamantiumProperty ItemWidthProperty = AdamantiumProperty.Register(nameof(ItemWidth),
      typeof(Double), typeof(WrapPanel), new PropertyMetadata(Double.NaN, PropertyMetadataOptions.AffectsMeasure|PropertyMetadataOptions.AffectsArrange));

   public static readonly AdamantiumProperty ItemHeightProperty = AdamantiumProperty.Register(nameof(ItemHeight),
      typeof(Double), typeof(WrapPanel), new PropertyMetadata(Double.NaN, PropertyMetadataOptions.AffectsMeasure|PropertyMetadataOptions.AffectsArrange));

   public Orientation Orientation
   {
      get => GetValue<Orientation>(OrientationProperty);
      set => SetValue(OrientationProperty, value);
   }

   public Double ItemWidth
   {
      get => GetValue<Double>(ItemWidthProperty);
      set => SetValue(ItemWidthProperty, value);
   }

   public Double ItemHeight
   {
      get => GetValue<Double>(ItemHeightProperty);
      set => SetValue(ItemHeightProperty, value);
   }

   public static readonly AdamantiumProperty ItemSpacingProperty = AdamantiumProperty.Register(nameof(ItemSpacing),
      typeof(Double), typeof(WrapPanel), new PropertyMetadata(0d, PropertyMetadataOptions.AffectsMeasure|PropertyMetadataOptions.AffectsArrange));

   public static readonly AdamantiumProperty WrapSpacingProperty = AdamantiumProperty.Register(nameof(WrapSpacing),
      typeof(Double), typeof(WrapPanel), new PropertyMetadata(0d, PropertyMetadataOptions.AffectsMeasure|PropertyMetadataOptions.AffectsArrange));

   /// <summary>The gap between two neighbors on one line, with explicit children or items not virtualized; none before
   /// the first or after the last.</summary>
   public Double ItemSpacing
   {
      get => GetValue<Double>(ItemSpacingProperty);
      set => SetValue(ItemSpacingProperty, value);
   }

   /// <summary>The gap between two lines, with explicit children or items not virtualized; none before the first or
   /// after the last.</summary>
   public Double WrapSpacing
   {
      get => GetValue<Double>(WrapSpacingProperty);
      set => SetValue(WrapSpacingProperty, value);
   }

   public WrapPanel()
   { }

   private bool HostsItemsOfTheirOwnSize => IsItemsHost && !IsVirtualizing && !ShowsGroups;

   // ---- Lines of children, or items not virtualized, each of its own size -----------------
   protected override Size<double> MeasurePlain(Size<double> availableSize) => MeasureLines(Children, availableSize);

   protected override Size<double> ArrangePlain(Size<double> finalSize) => ArrangeLines(Children, finalSize);

   private Size<double> MeasureLines(IReadOnlyList<IMeasurableComponent> children, Size<double> availableSize)
   {
      Size<double> desiredSize = new Size<double>();
      Size<double> lineSize = new Size<double>();
      var itemWidth = ItemWidth;
      var itemHeight = ItemHeight;

      double childAvailableWidth = availableSize.Width;
      double childAvailableHeight = availableSize.Height;

      if (!double.IsNaN(Width))
      {
         childAvailableWidth = Width;
      }

      childAvailableWidth = Math.Min(childAvailableWidth, MaxWidth);
      childAvailableWidth = Math.Max(childAvailableWidth, MinWidth);

      if (!double.IsNaN(Height))
      {
         childAvailableHeight = Height;
      }

      childAvailableHeight = Math.Min(childAvailableHeight, MaxHeight);
      childAvailableHeight = Math.Max(childAvailableHeight, MinHeight);

      if (!Double.IsNaN(itemWidth))
      {
         childAvailableWidth = itemWidth;
      }

      if (!Double.IsNaN(itemHeight))
      {
         childAvailableHeight = itemHeight;
      }

      var itemSpacing = ItemSpacing;
      var lineSpacing = WrapSpacing;
      var lines = 0;
      var inLine = 0;
      foreach (var child in children)
      {
         child.Measure(new Size<double>(childAvailableWidth, childAvailableHeight));

         var childSize = child.DesiredSize;
         if (!Double.IsNaN(itemWidth))
         {
            childSize.Width = ItemWidth;
         }

         if (!Double.IsNaN(itemHeight))
         {
            childSize.Height = itemHeight;
         }

         // The panel's cross-axis extent is the sum of LINE sizes (each line = the max child along the cross axis); it must
         // grow once per COMPLETED line, i.e. only when a child wraps to the next one (plus a final flush after the loop).
         // The previous code accumulated lineSize into desiredSize on EVERY child, so a single row of N items reported a
         // height of sum(item heights) instead of the row's height - inflating the panel ~N× (the huge empty WrapPanel).
         if (child.Visibility == Visibility.Collapsed)
         {
            continue;
         }

         var gap = inLine > 0 ? itemSpacing : 0;
         if (Orientation == Orientation.Horizontal)
         {
            if (inLine > 0 && lineSize.Width + gap + childSize.Width > availableSize.Width)   // wrap (as ArrangePlain)
            {
               desiredSize.Width = Math.Max(desiredSize.Width, lineSize.Width);
               desiredSize.Height += lineSize.Height + (lines > 0 ? lineSpacing : 0);
               lines++;
               lineSize = childSize;
               inLine = 1;
            }
            else
            {
               lineSize.Width += gap + childSize.Width;
               lineSize.Height = Math.Max(lineSize.Height, childSize.Height);
               inLine++;
            }
         }
         else
         {
            if (inLine > 0 && lineSize.Height + gap + childSize.Height > availableSize.Height)
            {
               desiredSize.Height = Math.Max(desiredSize.Height, lineSize.Height);
               desiredSize.Width += lineSize.Width + (lines > 0 ? lineSpacing : 0);
               lines++;
               lineSize = childSize;
               inLine = 1;
            }
            else
            {
               lineSize.Height += gap + childSize.Height;
               lineSize.Width = Math.Max(lineSize.Width, childSize.Width);
               inLine++;
            }
         }
      }

      // Flush the final (in-progress) line.
      var lastGap = lines > 0 && inLine > 0 ? lineSpacing : 0;
      if (Orientation == Orientation.Horizontal)
      {
         desiredSize.Width = Math.Max(desiredSize.Width, lineSize.Width);
         desiredSize.Height += lineSize.Height + lastGap;
      }
      else
      {
         desiredSize.Height = Math.Max(desiredSize.Height, lineSize.Height);
         desiredSize.Width += lineSize.Width + lastGap;
      }

      return desiredSize;
   }

   private Size<double> ArrangeLines(IReadOnlyList<IMeasurableComponent> children, Size<double> finalSize)
   {
      double accumulated = 0;
      var lineSize = new Size<double>();
      int firstChildInLineindex = 0;
      var itemSpacing = ItemSpacing;
      var lineSpacing = WrapSpacing;
      var inLine = 0;
      for (int i = 0; i < children.Count; i++)
      {
         var child = children[i];
         if (child.Visibility == Visibility.Collapsed)
         {
            continue;
         }

         var childSize = child.DesiredSize;
         if (!Double.IsNaN(ItemWidth))
         {
            childSize.Width = ItemWidth;
         }
         if (!Double.IsNaN(ItemHeight))
         {
            childSize.Height = ItemHeight;
         }

         var gap = inLine > 0 ? itemSpacing : 0;
         if (Orientation == Orientation.Horizontal)
         {
            if (inLine == 0 || lineSize.Width + gap + childSize.Width <= finalSize.Width)
            {
               lineSize.Width += gap + childSize.Width;
               lineSize.Height = Math.Max(lineSize.Height, childSize.Height);
               inLine++;
            }
            else
            {
               var controlsInLine = GetControlsBetween(children, firstChildInLineindex, i);
               ArrangeLine(accumulated, lineSize.Height, controlsInLine);
               accumulated += lineSize.Height + lineSpacing;
               lineSize = childSize;
               firstChildInLineindex = i;
               inLine = 1;
            }
         }
         else
         {
            if (inLine == 0 || lineSize.Height + gap + childSize.Height <= finalSize.Height)
            {
               lineSize.Height += gap + childSize.Height;
               lineSize.Width = Math.Max(lineSize.Width, childSize.Width);
               inLine++;
            }
            else
            {
               var controlsInLine = GetControlsBetween(children, firstChildInLineindex, i);
               ArrangeLine(accumulated, lineSize.Width, controlsInLine);
               accumulated += lineSize.Width + lineSpacing;
               lineSize = childSize;
               firstChildInLineindex = i;
               inLine = 1;
            }
         }
      }
      if (firstChildInLineindex < children.Count)
      {
         var controlsInLine = GetControlsBetween(children, firstChildInLineindex, children.Count);
         ArrangeLine(accumulated, Orientation == Orientation.Horizontal ? lineSize.Height : lineSize.Width,
            controlsInLine);
      }

      return finalSize;

   }

   private static IEnumerable<IMeasurableComponent> GetControlsBetween(IReadOnlyList<IMeasurableComponent> children,
      int first, int last)
   {
      return children.Skip(first).Take(last - first);
   }

   private void ArrangeLine(double accumulated, double lineSize, IEnumerable<IMeasurableComponent> controls)
   {
      bool isHorizontal = (Orientation == Orientation.Horizontal);
      double accumulatedY = 0;
      var spacing = ItemSpacing;
      var placed = false;
      foreach (var control in controls)
      {
         if (control.Visibility == Visibility.Collapsed)
         {
            control.Arrange(new Rect(isHorizontal ? accumulatedY : accumulated, isHorizontal ? accumulated : accumulatedY, 0, 0));
            continue;
         }

         if (placed)
         {
            accumulatedY += spacing;
         }

         placed = true;
         var childSize = control.DesiredSize;
         if (!Double.IsNaN(ItemWidth))
         {
            childSize.Width = ItemWidth;
         }
         if (!Double.IsNaN(ItemHeight))
         {
            childSize.Height = ItemHeight;
         }
         if (Orientation == Orientation.Horizontal)
         {
            var x = accumulatedY;
            var y = accumulated;
            var width = childSize.Width;
            var height = lineSize;
            control.Arrange(new Rect(x, y, width, height));
            accumulatedY += childSize.Width;
         }
         else
         {
            var x = accumulated;
            var y = accumulatedY;
            var width =  isHorizontal ? childSize.Width: lineSize;
            var height = isHorizontal ? lineSize : childSize.Height;
            control.Arrange(new Rect(x, y, width, height));
            accumulatedY += childSize.Height;
         }
      }
   }

   // The realized window is a band of ROWS starting at firstLine = max(0, floor(scrollOffset / cellScroll) - Buffer).
   // It shifts only when that top line changes - i.e. when the scroll offset crosses a whole-row boundary. A sub-pixel
   // scroll that stays within the current row leaves the window (and every realized container) exactly as it was, so the
   // base can skip re-realizing it and just slide + track the thumb. Cell not measured yet (_cellScroll <= 0) -> re-realize.
   protected override bool RealizedWindowMovesFor(Vector2<double> from, Vector2<double> to)
   {
      // Not virtualized, every item is realized already.
      if (HostsItemsOfTheirOwnSize) return false;

      // Headers between the lines move the line boundaries off the grid: always realize again.
      if (_cellScroll <= 0 || ShowsGroups) return true;
      var horizontal = Orientation == Orientation.Horizontal;
      var fromScroll = horizontal ? from.Y : from.X;
      var toScroll = horizontal ? to.Y : to.X;
      var fromLine = Math.Max(0, (int)Math.Floor(fromScroll / _cellScroll) - _bufferLines);
      var toLine = Math.Max(0, (int)Math.Floor(toScroll / _cellScroll) - _bufferLines);
      return fromLine != toLine;
   }

   // ---- Virtualized 2D layout (items host): uniform cell -> only the visible grid window is realized -----------

   protected override Size<double> MeasureVirtualized(Size<double> availableSize, Vector2<double> offset)
   {
      var horizontal = Orientation == Orientation.Horizontal;
      var count = Owner.Items.Count;
      if (count == 0)
      {
         foreach (var c in Owner.ItemContainerGenerator.SetWindow(0, -1)) ParkContainer(c);
         SetHeaderWindow(0, -1);
         _lastItemCount = 0;
         return new Size<double>();
      }

      if (ShowsGroups) return MeasureGrouped(availableSize, offset, count);

      // No groups (any more): headers a grouped pass made are put away.
      SetHeaderWindow(0, -1);

      if (HostsItemsOfTheirOwnSize)
      {
         foreach (var c in Owner.ItemContainerGenerator.SetWindow(0, count - 1)) ParkContainer(c);
         _ownSized.Clear();
         for (var i = 0; i < count; i++) _ownSized.Add((IMeasurableComponent)RealizeInWindow(i));
         return MeasureLines(_ownSized, availableSize);
      }

      var viewportFlow = horizontal ? availableSize.Width : availableSize.Height;
      var viewportScroll = horizontal ? availableSize.Height : availableSize.Width;

      // An unconstrained flow axis falls back to the last real viewport, as the scroll axis does; infinity would saturate
      // the column count.
      if (double.IsInfinity(viewportFlow))
         viewportFlow = _lastViewportFlow > 0 ? _lastViewportFlow : DefaultViewportFlow;
      else if (viewportFlow > 0)
         _lastViewportFlow = viewportFlow;

      // The data set changed -> the cached uniform cell may no longer represent the items; re-establish it.
      if (count != _lastItemCount)
      {
         _cellFlow = _cellScroll = 1;
         _lastItemCount = count;
      }

      // Seed the assumed cell so we have a sane column count before windowing (explicit ItemWidth/Height win).
      SeedCell(horizontal, count);

      // Guaranteed (re)bind slice: small while actively scrolling (stay responsive), large on a static fill (drain the
      // backlog in a handful of frames). NOT the frame's leftover time - see _lastMeasuredOffset's note on why leftovers
      // starve the fill to ~10 tiles/frame.
      var scrolling = offset != _lastMeasuredOffset;
      _lastMeasuredOffset = offset;
      // The user's dial now (ScrollBindBudget / FillBindBudget on VirtualizingPanel), not a constant. 0 = no budget.
      var bindBudget = PassBudget(scrolling ? ScrollBindBudget : FillBindBudget);

      // Resolve columns + the realized window and measure it; if a realized item is bigger than the assumed uniform
      // cell, grow the cell (only along axes the user didn't pin) and resolve again. This converges in a couple of passes
      // and then stays put across scrolls. The old code re-probed ONE variable-width item every pass, so the cell and
      // column count flickered -> the whole grid reflowed (overlapping/garbled rows) and every frame re-bound the window.
      int first = 0, last = -1;
      for (var pass = 0; pass < MaxCellPasses; pass++)
      {
         _columns = Math.Max(1, (int)Math.Floor(viewportFlow / _cellFlow));
         var lines = (count + _columns - 1) / _columns;

         // An unconstrained scroll axis (a ScrollViewer probing extent) realizes a window sized to the last real viewport,
         // still reporting the full extent.
         double effectiveViewport;
         if (double.IsInfinity(viewportScroll))
         {
            OnNoViewport();
            effectiveViewport = UnboundedWindow(horizontal, _lastViewportScroll, DefaultViewportScroll);
         }
         else
         {
            effectiveViewport = viewportScroll;
            _lastViewportScroll = viewportScroll;
         }

         var scrollOffset = horizontal ? offset.Y : offset.X;
         // Both window edges derive from floor(top) plus a fixed spanRows, so fractional scrolls slide the window without
         // oscillating.
         _bufferLines = ResolveBufferLines(effectiveViewport);
         var spanRows = (int)Math.Ceiling(effectiveViewport / _cellScroll) + 1 + 2 * _bufferLines;
         var topLine = (int)Math.Floor(scrollOffset / _cellScroll);
         var firstLine = Math.Max(0, topLine - _bufferLines);
         var lastLine = Math.Min(lines - 1, firstLine + spanRows);
         first = firstLine * _columns;
         _probeItem = first;
         last = Math.Min(count - 1, (lastLine + 1) * _columns - 1);
         // The window is always the full visible range; SetWindow binds and measures (OnSlotBound) within the budget and
         // defers the rest to PendingIndices, shown as skeletons. GrowCell feeds back through _cellGrew.
         _measuringHorizontal = horizontal;
         _cellGrew = false;
         _onSlotBound ??= OnSlotBound;

         foreach (var c in Owner.ItemContainerGenerator.SetWindow(first, last, bindBudget, PassMinBinds, _onSlotBound))
            ParkContainer(c);   // hide + deactivate its bindings so an off-screen tile leaves any shared source's fan-out

         if (!_cellGrew) break;
      }

      // Deferred slots continue next pass (InvalidateMeasureNextPass; a same-pass re-measure would defeat the budget).
      if (Owner.ItemContainerGenerator.PendingIndices.Count > 0 && FillsPending)
         LayoutManager.For(this).InvalidateMeasureNextPass(this);

      // Slots, not items: an open drop gap adds one, which can push the grid onto another line - the extent has to say so
      // or the last line would fall outside the scrollable area.
      var totalLines = (SlotCount(count) + _columns - 1) / _columns;
      var flowExtent = _columns * _cellFlow;
      var scrollExtent = totalLines * _cellScroll;

      return horizontal ? new Size<double>(flowExtent, scrollExtent) : new Size<double>(scrollExtent, flowExtent);
   }

   private readonly List<int> _arrangeIndexBuf = [];   // reused each arrange - no per-frame List alloc over the window

   protected override void ArrangeVirtualized(Size<double> finalSize, Vector2<double> offset)
   {
      var horizontal = Orientation == Orientation.Horizontal;
      if (ShowsGroups)
      {
         ArrangeGrouped(finalSize);
         return;
      }

      if (HostsItemsOfTheirOwnSize)
      {
         _stampValid = false;
         ArrangeLines(_ownSized, finalSize);
         return;
      }

      // Tiles sit at absolute slots (the presenter translates the panel on scroll), so only rebound slots re-arrange; a
      // change of cell, columns, drop gap or item count forces one full pass.
      var gapNow = DropGapIndex;
      var itemsNow = Owner?.Items?.Count ?? 0;
      var full = !_stampValid
                 || _columns != _stampColumns
                 || _cellFlow != _stampCellFlow
                 || _cellScroll != _stampCellScroll
                 || Orientation != _stampOrientation
                 || gapNow != _stampGap
                 || itemsNow != _stampItemCount;

      _arrangeIndexBuf.Clear();
      if (full)
      {
         _arrangeIndexBuf.AddRange(Owner.ItemContainerGenerator.RealizedIndices);
         _stampValid = true;
         _stampColumns = _columns;
         _stampCellFlow = _cellFlow;
         _stampCellScroll = _cellScroll;
         _stampOrientation = Orientation;
         _stampGap = gapNow;
         _stampItemCount = itemsNow;
      }
      else
      {
         var bound = Owner.ItemContainerGenerator.DrainNewlyMapped();
         for (var i = 0; i < bound.Count; i++)
         {
            var index = Owner.ItemContainerGenerator.IndexFromContainer(bound[i]);
            if (index >= 0)
            {
               _arrangeIndexBuf.Add(index);
            }
         }
      }

      void ArrangeAt(int index)
      {
         if (Owner.ItemContainerGenerator.ContainerFromIndex(index) is not IMeasurableComponent container) return;
         // SLOT, not index: while a drop gap is open everything from it on moves along by one, so a tile pushed past the
         // end of its line genuinely wraps to the next one. That is the whole reason the gap lives in layout.
         var slot = SlotOf(index);
         var line = slot / _columns;
         var col = slot % _columns;
         var flowPos = col * _cellFlow;
         var scrollPos = line * _cellScroll;
         container.Arrange(horizontal
            ? new Rect(flowPos, scrollPos, _cellFlow, _cellScroll)
            : new Rect(scrollPos, flowPos, _cellScroll, _cellFlow));
      }

      // Each tile's slot is CONSTANT from its index (absolute grid, no cumulative dependency), so the tiles' Arrange are
      // INDEPENDENT - fan them across cores when there are enough to amortize the thread overhead (a maximize-to-4K storm
      // arranges thousands at once; a range Partitioner keeps per-tile overhead low). Small windows stay sequential.
      // The only shared write a tile arrange makes is RenderDirty.MarkGeometry (locked); diagnostic counters race harmlessly.
      if (_arrangeIndexBuf.Count >= ParallelArrangeThreshold)
      {
         ParallelArrange.Run(this, _arrangeIndexBuf.Count, Owner.ItemContainerGenerator.IndexFromContainer,
            i => ArrangeAt(_arrangeIndexBuf[i]));
      }
      else
      {
         foreach (var index in _arrangeIndexBuf)
         {
            ArrangeAt(index);
         }
      }

      // Budget-deferred slots (generator.PendingIndices): show a pooled per-slot loading skeleton card at each (a fast
      // fling / cold fill shows pulsing placeholders instead of holes). Reconciled here (after the real tiles) since this
      // is where the slot geometry lives; the panel owns the cards' lifecycle.
      // After the tiles are in their final places: whatever layout MOVED slides there from where it was.
      AnimateLayoutMoves(SlotRect);
      ReconcileDropPlaceholder(SlotRect);
      ReconcileSkeletons(SlotRect);

      Rect SlotRect(int i)
      {
         var line = i / _columns;
         var col = i % _columns;
         var flowPos = col * _cellFlow;
         var scrollPos = line * _cellScroll;
         return horizontal
            ? new Rect(flowPos, scrollPos, _cellFlow, _cellScroll)
            : new Rect(scrollPos, flowPos, _cellScroll, _cellFlow);
      }
   }

   // ---- Groups: each a header line across the panel, then its tiles in lines of the uniform cell ----------------

   private readonly GroupLines _groupLines = new();

   // As the plain virtualized measure, with the lines laid out by group: the cell and the columns as there, a header's
   // length along the scroll axis by its level, the window the items and headers whose lines it crosses.
   private Size<double> MeasureGrouped(Size<double> availableSize, Vector2<double> offset, int count)
   {
      var horizontal = Orientation == Orientation.Horizontal;
      var viewportFlow = horizontal ? availableSize.Width : availableSize.Height;
      var viewportScroll = horizontal ? availableSize.Height : availableSize.Width;
      if (double.IsInfinity(viewportFlow))
         viewportFlow = _lastViewportFlow > 0 ? _lastViewportFlow : DefaultViewportFlow;
      else if (viewportFlow > 0)
         _lastViewportFlow = viewportFlow;

      if (count != _lastItemCount)
      {
         _cellFlow = _cellScroll = 1;
         _lastItemCount = count;
      }

      SeedCell(horizontal, count);
      var places = Owner.GroupHeaderPlaces;
      var headerConstraint = HeaderConstraint(horizontal, viewportFlow);
      ProbeHeaderExtents(headerConstraint, horizontal);

      var scrolling = offset != _lastMeasuredOffset;
      _lastMeasuredOffset = offset;
      var bindBudget = PassBudget(scrolling ? ScrollBindBudget : FillBindBudget);

      var window = default(LinesWindow);
      for (var pass = 0; pass < MaxCellPasses; pass++)
      {
         _columns = Math.Max(1, (int)Math.Floor(viewportFlow / _cellFlow));
         var gapPlace = DropGapPlace(out var gapSlot);
         _groupLines.Build(places, count, _columns, HeaderExtents, 0, _cellScroll, null, gapPlace, gapSlot);

         double effectiveViewport;
         if (double.IsInfinity(viewportScroll))
         {
            OnNoViewport();
            effectiveViewport = UnboundedWindow(horizontal, _lastViewportScroll, DefaultViewportScroll);
         }
         else
         {
            effectiveViewport = viewportScroll;
            _lastViewportScroll = viewportScroll;
         }

         var scrollOffset = horizontal ? offset.Y : offset.X;
         _bufferLines = ResolveBufferLines(effectiveViewport);
         var lead = _bufferLines * _cellScroll;
         window = _groupLines.Window(scrollOffset - lead, scrollOffset + effectiveViewport + lead);
         // SeedCell probes the window's first item next pass - not item 0, and not a line start of no group's.
         _probeItem = window.FirstItem;

         _measuringHorizontal = horizontal;
         _cellGrew = false;
         _onSlotBound ??= OnSlotBound;
         // A folded group's tiles are inside the window's span, not in what it shows: none of them is made.
         foreach (var c in Owner.ItemContainerGenerator.SetWindow(window.FirstItem, window.LastItem,
                     _groupLines.FoldedItems, bindBudget, PassMinBinds, _onSlotBound))
            ParkContainer(c);

         if (!_cellGrew) break;
      }

      if (Owner.ItemContainerGenerator.PendingIndices.Count > 0 && FillsPending)
         LayoutManager.For(this).InvalidateMeasureNextPass(this);

      ShowHeadersInWindow(window, headerConstraint, horizontal);

      var flowExtent = _columns * _cellFlow;
      var scrollExtent = _groupLines.Extent;
      return horizontal ? new Size<double>(flowExtent, scrollExtent) : new Size<double>(scrollExtent, flowExtent);
   }

   // A header is a whole line: the panel's width across, its own length along the scroll axis.
   private static Size<double> HeaderConstraint(bool horizontal, double viewportFlow) => horizontal
      ? new Size<double>(viewportFlow, double.PositiveInfinity)
      : new Size<double>(double.PositiveInfinity, viewportFlow);

   private Rect GroupedItemRect(int index)
   {
      var scrollPos = _groupLines.ItemStart(index, out var column);
      var flowPos = column * _cellFlow;
      return Orientation == Orientation.Horizontal
         ? new Rect(flowPos, scrollPos, _cellFlow, _cellScroll)
         : new Rect(scrollPos, flowPos, _cellScroll, _cellFlow);
   }

   // Every realized tile and header at its line: the tiles' places depend on the groups before them, so a grouped
   // arrange is a full pass over the window rather than the plain path's only-what-moved.
   private void ArrangeGrouped(Size<double> finalSize)
   {
      _stampValid = false;   // the plain path re-stamps once groups go
      var horizontal = Orientation == Orientation.Horizontal;
      foreach (var index in Owner.ItemContainerGenerator.RealizedIndices)
      {
         if (Owner.ItemContainerGenerator.ContainerFromIndex(index) is IMeasurableComponent container)
            container.Arrange(GroupedItemRect(index));
      }

      var flowLength = Math.Max(horizontal ? finalSize.Width : finalSize.Height, _columns * _cellFlow);
      foreach (var place in Owner.GroupHeaderGenerator.RealizedPlaces)
      {
         var header = Owner.GroupHeaderGenerator.HeaderAt(place);
         var start = _groupLines.HeaderStart(place);
         var extent = _groupLines.HeaderExtent(place);
         header.Arrange(horizontal
            ? new Rect(0, start, flowLength, extent)
            : new Rect(start, 0, extent, flowLength));
      }

      ReconcileSkeletons(GroupedItemRect);
      AnimateLayoutMoves(GroupedItemRect);
      ShowDropPlaceholder(GroupedGapRect());
   }

   // The open gap's cell in its group, or null.
   private Rect? GroupedGapRect()
   {
      if (!_groupLines.TryGetGapStart(out var scrollPos, out var column)) return null;
      var flowPos = column * _cellFlow;
      return Orientation == Orientation.Horizontal
         ? new Rect(flowPos, scrollPos, _cellFlow, _cellScroll)
         : new Rect(scrollPos, flowPos, _cellScroll, _cellFlow);
   }

   // Seed the assumed uniform cell. Explicit ItemWidth/ItemHeight are taken as-is; an unspecified axis is probed from a
   // representative item (the first one in view) - the window measure then grows it to fit. We keep whatever the cell
   // already holds (it only grows), so the column count stays stable across scrolls instead of flickering per pass.
   private void SeedCell(bool horizontal, int count)
   {
      var widthExplicit = !double.IsNaN(ItemWidth);
      var heightExplicit = !double.IsNaN(ItemHeight);
      if (widthExplicit) { if (horizontal) _cellFlow = Math.Max(1, ItemWidth); else _cellScroll = Math.Max(1, ItemWidth); }
      if (heightExplicit) { if (horizontal) _cellScroll = Math.Max(1, ItemHeight); else _cellFlow = Math.Max(1, ItemHeight); }
      if (widthExplicit && heightExplicit) return;

      var probeIndex = Math.Clamp(_probeItem, 0, count - 1);
      var probe = (IMeasurableComponent)RealizeInWindow(probeIndex);
      probe.Measure(CellConstraint(horizontal));
      GrowCell(horizontal, probe.DesiredSize);
   }

   // Measure constraint for one item: an axis pinned by ItemWidth/ItemHeight is constrained to the cell; an unspecified
   // axis is left free so the item reports its natural size and we can grow the cell to fit it (text stays on one line).
   private Size<double> CellConstraint(bool horizontal)
   {
      // Both axes pinned: the measured size is unused, so a constant unbounded constraint lets cell changes skip
      // re-measuring (items only re-arrange).
      if (!double.IsNaN(ItemWidth) && !double.IsNaN(ItemHeight)) return Size<double>.Infinity;

      var flow = (horizontal ? !double.IsNaN(ItemWidth) : !double.IsNaN(ItemHeight)) ? _cellFlow : double.PositiveInfinity;
      var scroll = (horizontal ? !double.IsNaN(ItemHeight) : !double.IsNaN(ItemWidth)) ? _cellScroll : double.PositiveInfinity;
      return horizontal ? new Size<double>(flow, scroll) : new Size<double>(scroll, flow);
   }

   protected override void OnChildSizeChanged(MeasurableUIComponent child)
   {
      // An item that takes more room than its cell - its picture loaded - grows every cell.
      if (IsItemsHost && IsVirtualizing && GrowCellTo(child))
      {
         MeasureForChangedItem();
         return;
      }

      base.OnChildSizeChanged(child);
   }

   private bool GrowCellTo(MeasurableUIComponent child)
   {
      if (Owner.ItemContainerGenerator.IndexFromContainer(child) < 0) return false;

      // Tiles arranged on several cores may tell at once.
      lock (_cellGate) return GrowCell(Orientation == Orientation.Horizontal, child.DesiredSize);
   }

   // Grow the uniform cell to fit a measured item, but never along an axis the user pinned via ItemWidth/ItemHeight.
   private bool GrowCell(bool horizontal, Size<double> desired)
   {
      var grew = false;
      var flowExplicit = horizontal ? !double.IsNaN(ItemWidth) : !double.IsNaN(ItemHeight);
      var scrollExplicit = horizontal ? !double.IsNaN(ItemHeight) : !double.IsNaN(ItemWidth);
      var flow = horizontal ? desired.Width : desired.Height;
      var scroll = horizontal ? desired.Height : desired.Width;
      if (!flowExplicit && flow > _cellFlow) { _cellFlow = flow; grew = true; }
      if (!scrollExplicit && scroll > _cellScroll) { _cellScroll = scroll; grew = true; }
      return grew;
   }
}