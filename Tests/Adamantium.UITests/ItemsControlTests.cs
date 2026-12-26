using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

// Pure-CPU (no GPU) tests for the ItemsControl core: item -> container generation through the ItemContainerGenerator,
// and that the ItemTemplate's bindings resolve against each item. Non-virtualizing path.
[TestFixture]
public class ItemsControlTests
{
    // A drop gap slides the rows after it: the slides it started are not left running for the fixtures after it.
    [TearDown]
    public void TearDown() => TreeLoop.Animations.Reset();

    private sealed class Person
    {
        public string Name { get; init; }
        public double Size { get; init; }
    }

    // A control-level view model (the ItemsControl DataContext), NOT an item. Mirrors LayoutViewModel.RectSize driving
    // the tiled WrapPanel's uniform cell size.
    private sealed class SizeHolder
    {
        public double RectSize { get; init; }
    }

    // A minimal control template whose root is the ItemsPresenter the control looks up by PART name.
    private static ItemsControl ArrangedItemsControl(System.Collections.IEnumerable source, DataTemplate itemTemplate = null)
    {
        var ic = new ItemsControl();
        if (itemTemplate != null) ic.ItemTemplate = itemTemplate;
        ic.ItemsSource = source;
        ic.Template = new ControlTemplate(() =>
        {
            var presenter = new ItemsPresenter();
            var result = new TemplateResult { RootComponent = presenter };
            result.RegisterName("PART_ItemsPresenter", presenter);
            return result;
        });
        ic.Measure(new Size<double>(500, 500));
        ic.Arrange(new Rect(0, 0, 500, 500));
        return ic;
    }

    private static ControlTemplate ItemsPresenterTemplate() => new(() =>
    {
        var presenter = new ItemsPresenter();
        var result = new TemplateResult { RootComponent = presenter };
        result.RegisterName("PART_ItemsPresenter", presenter);
        return result;
    });

    // Records what the generator asked of it. A subclass hooking its containers has nowhere else to do it.
    private sealed class RecordingItemsControl : ItemsControl
    {
        public readonly List<(IUIComponent Container, object Item)> Prepared = [];

        protected internal override void PrepareContainer(IUIComponent container, object item)
        {
            Prepared.Add((container, item));
            base.PrepareContainer(container, item);
        }
    }

    // An item that is ALREADY a container is hosted as itself - but it is still a container being realized, and the
    // control is still entitled to prepare it. Skipping that leaves every control that hooks its containers (a selection
    // to reflect, an event to subscribe) silently inert for everything an author wrote in markup, with nothing to say so.
    [Test]
    public void AnItemThatIsItsOwnContainer_IsStillPrepared()
    {
        var authored = new Border();
        var ic = new RecordingItemsControl { Template = ItemsPresenterTemplate() };
        ic.Items.Add(authored);

        ic.Measure(new Size<double>(500, 500));
        ic.Arrange(new Rect(0, 0, 500, 500));

        Assert.That(ic.Prepared, Does.Contain((authored, (object)authored)));
    }

    // ...and preparing it must not rebind it to ITSELF: the base binds a container's content to its item, and here they
    // are one object.
    [Test]
    public void PreparingItsOwnContainer_DoesNotMakeItItsOwnContent()
    {
        var authored = new ContentPresenter { Content = "written by hand" };
        var ic = new ItemsControl { Template = ItemsPresenterTemplate() };
        ic.Items.Add(authored);

        ic.Measure(new Size<double>(500, 500));
        ic.Arrange(new Rect(0, 0, 500, 500));

        Assert.That(authored.Content, Is.EqualTo("written by hand"));
    }

    // An element has one place. A list handed another part's element - a page listing a ribbon's buttons - must not pull
    // it out of where it stands: the ribbon's group would be left empty, and nothing would put the button back.
    [Test]
    public void AnElementStandingElsewhere_IsLeftWhereItStands()
    {
        var button = new Border();
        var home = new StackPanel();
        home.Children.Add(button);

        var ic = ArrangedItemsControl(new[] { button });

        Assert.Multiple(() =>
        {
            Assert.That(button.VisualParent, Is.SameAs(home));
            Assert.That(home.Children, Does.Contain(button));
            Assert.That(ic.ItemContainerGenerator.ContainerFromIndex(0), Is.Not.SameAs(button), "its slot keeps a stand-in");
        });
    }

    // ...and an element written into another list belongs to it before that list ever shows it: a tab never opened still
    // owns its buttons.
    [Test]
    public void AnElementWrittenIntoAnotherList_IsNotTaken_EvenBeforeThatListShowsIt()
    {
        var button = new Border();
        var owner = new ItemsControl();
        owner.Items.Add(button);

        ArrangedItemsControl(new[] { button });

        Assert.That(button.VisualParent, Is.Null);
    }

    // A control may hand its own items to a list of its template - a tab control's ordinary and pinned rows do. That list
    // shows them for the control they were written into; it takes nothing from anyone.
    [Test]
    public void AListInTheOwnersTemplate_ShowsTheOwnersElements()
    {
        var button = new Border();
        ItemsControl inner = null;
        var owner = new ItemsControl();
        owner.Items.Add(button);
        owner.Template = new ControlTemplate(() =>
        {
            inner = new ItemsControl { Template = ItemsPresenterTemplate(), ItemsSource = owner.Items };
            return new TemplateResult { RootComponent = inner };
        });

        owner.Measure(new Size<double>(500, 500));
        owner.Arrange(new Rect(0, 0, 500, 500));

        Assert.That(button.VisualParent, Is.SameAs(inner.ItemsHostPanel));
    }

    // A list told to lay its items out in another panel shows them there, whatever kind of panel either one is. A
    // virtualizing panel that took over used to find every item already realized - in the panel it replaced - and showed
    // nothing; and the replaced panel, measured once more, took back whatever the new one had.
    [TestCase("StackPanel")]
    [TestCase("WrapPanel")]
    [TestCase("Grid")]
    public void SwitchingTheItemsPanel_ShowsTheItemsInTheNewOne(string kind)
    {
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Height = 20, Width = 20 } });
        var ic = new ItemsControl
        {
            Width = 500,
            Height = 500,
            ItemTemplate = template,
            ItemsSource = new[] { 1, 2, 3 },
            Template = ItemsPresenterTemplate()
        };
        WindowExtension.UpdateTree(ic);

        ic.ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
        {
            RootComponent = kind switch
            {
                "StackPanel" => new StackPanel(),
                "WrapPanel" => new WrapPanel(),
                _ => new Grid()
            }
        });
        WindowExtension.UpdateTree(ic);

        var panel = ic.ItemsHostPanel;
        var hosts = Enumerable.Range(0, 3)
            .Select(i => ic.ItemContainerGenerator.ContainerFromIndex(i)?.VisualParent)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(panel, Is.InstanceOf(kind == "StackPanel" ? typeof(StackPanel) : kind == "WrapPanel" ? typeof(WrapPanel) : typeof(Grid)));
            Assert.That(hosts, Has.All.SameAs(panel), "every item stands in the new panel");
        });
    }

    // What the list was given and took is its own: a rebuilt panel takes it again rather than calling it a stranger.
    [Test]
    public void AnElementTheListTook_ComesBackWhenItsPanelIsRebuilt()
    {
        var free = new Border();
        var ic = ArrangedItemsControl(new[] { free });
        var first = free.VisualParent;

        ic.ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult { RootComponent = new Grid() });
        ic.Measure(new Size<double>(500, 500));
        ic.Arrange(new Rect(0, 0, 500, 500));

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.Not.Null);
            Assert.That(free.VisualParent, Is.SameAs(ic.ItemsHostPanel));
        });
    }

    [Test]
    public void VirtualizingStackPanelRealizesOnlyVisibleWindow()
    {
        var items = Enumerable.Range(0, 10000).Cast<object>().ToList();
        // Uniform fixed-height item template -> item extent 20px.
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Height = 20 } });

        var ic = new ItemsControl { ItemTemplate = template, ItemsSource = items };
        ic.Template = ItemsPresenterTemplate();              // default ItemsPanel = vertical (virtualizing) StackPanel
        ic.Measure(new Size<double>(100, 300));
        ic.Arrange(new Rect(0, 0, 100, 300));

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var scroll = (IScrollableContent)panel;

        Assert.Multiple(() =>
        {
            Assert.That(gen.RealizedCount, Is.LessThan(60), "only the visible window (+buffer) is realized, not 10000");
            Assert.That(scroll.Extent.Height, Is.EqualTo(10000 * 20).Within(1), "extent spans all items");
            Assert.That(gen.ContainerFromIndex(0), Is.Not.Null, "top realized at offset 0");
            Assert.That(gen.ContainerFromIndex(9999), Is.Null, "far end not realized");
        });

        // Scroll to the middle (item ~250 = 5000/20): the window must move there and stay bounded.
        scroll.SetOffset(new Vector2<double>(0, 5000));
        panel.Measure(new Size<double>(100, 300), true);
        panel.Arrange(new Rect(0, 0, 100, 300), true);

        var realized = gen.RealizedIndices.ToList();
        Assert.Multiple(() =>
        {
            Assert.That(gen.RealizedCount, Is.LessThan(60), "window stays bounded after scrolling");
            Assert.That(realized, Has.Some.InRange(248, 252), "window now centered near item 250");
            Assert.That(gen.ContainerFromIndex(0), Is.Null, "the top is recycled away after scrolling");
        });
    }

    // An item taken out: the container that showed it goes back to the pool, and out of sight at once - not only at the
    // next layout, before which the window would show a container standing for no item (the editor's hierarchy did,
    // as a scene's entity left it).
    [Test]
    public void ARemovedItemsContainer_IsHiddenAtOnce_BeforeTheNextLayout()
    {
        var items = new ObservableCollection<object>(Enumerable.Range(0, 5).Cast<object>());
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Height = 20 } });
        var ic = new ItemsControl { ItemTemplate = template, ItemsSource = items };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(100, 300));
        ic.Arrange(new Rect(0, 0, 100, 300));
        var removed = ic.ItemContainerGenerator.ContainerFromIndex(2);
        Assume.That(removed, Is.Not.Null);

        items.RemoveAt(2);

        Assert.Multiple(() =>
        {
            Assert.That(removed.Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(((Adamantium.UI.Core.FundamentalUIComponent)removed).IsAwaitingReturn, Is.True, "pooled, not dead");
            Assert.That(ic.ItemContainerGenerator.ContainerFromIndex(2)?.Visibility, Is.Not.EqualTo(Visibility.Collapsed),
                "the item after it, moved up, still shows");
        });

        ic.Measure(new Size<double>(100, 300));
        ic.Arrange(new Rect(0, 0, 100, 300));

        Assert.That(ic.ItemContainerGenerator.RealizedCount, Is.EqualTo(4));
    }

    private static void ScrollTo(ItemsControl list, double offset)
    {
        var panel = list.ItemsHostPanel;
        ((IScrollableContent)panel).SetOffset(new Vector2<double>(0, offset));
        panel.Measure(new Size<double>(100, 300), true);
        panel.Arrange(new Rect(0, 0, 100, 300), true);
    }

    // The keyboard place in a long list is the ITEM. Scrolled away, its container is handed to another item and the
    // ring rode along onto that row; scrolled back, the ring returns to whichever container shows the item now.
    [Test]
    public void AFocusedRowScrolledAway_LeavesTheFocusWithTheList_AndTakesItBackWhenItReturns()
    {
        var list = new ListBox
        {
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Height = 20 } }),
            ItemsSource = Enumerable.Range(0, 1000).Cast<object>().ToList(),
            Template = ItemsPresenterTemplate()
        };
        list.Measure(new Size<double>(100, 300));
        list.Arrange(new Rect(0, 0, 100, 300));
        var generator = list.ItemContainerGenerator;
        var first = (ListBoxItem)generator.ContainerFromIndex(0);
        FocusManager.Focus(first);
        Assume.That(first.IsFocused, Is.True);

        ScrollTo(list, 5000);
        Assert.Multiple(() =>
        {
            Assert.That(generator.ContainerFromIndex(0), Is.Null, "the first row went out of the window");
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(list), "the list holds the keyboard while its row has no container");
        });

        ScrollTo(list, 0);
        Assert.Multiple(() =>
        {
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(generator.ContainerFromIndex(0)), "the row is back, and so is its focus");
            Assert.That(TreeLoop.Context.Focus.IsFocusVisible, Is.False, "a row focused without the keyboard came back wearing its ring");
        });
    }

    private sealed class PlaceableList : ListBox
    {
        public void PutKeyboardOn(int index) => KeyboardIndex = index;
    }

    private static T LongList<T>(System.Collections.IEnumerable items, Func<IUIComponent> row = null) where T : ListBox, new()
    {
        row ??= () => new Border { Height = 20 };
        var containerStyle = new Style { Selector = new StyleSelector { Types = { typeof(ListBoxItem) } } };
        containerStyle.Setters.Add(new Setter("Template", ListBoxItemChromeTemplate()));
        var list = new T
        {
            UIContext = TreeLoop.Context,
            ItemContainerStyle = containerStyle,
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = row() }),
            ItemsSource = items,
            Template = ItemsPresenterTemplate()
        };
        list.Measure(new Size<double>(100, 300));
        list.Arrange(new Rect(0, 0, 100, 300));
        return list;
    }

    // Rows equal by value are still different rows: the one scrolled in is not the one the keyboard is on.
    [Test]
    public void ARowEqualToTheFocusedOne_DoesNotTakeItsFocus()
    {
        var list = LongList<ListBox>(Enumerable.Repeat("same", 1000).ToList());
        var first = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
        FocusManager.Focus(first);

        ScrollTo(list, 5000);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(list), "a row holding an equal item took the focus of the one scrolled away");
    }

    // The keyboard place moves with the items: an item inserted above it does not hand the focus to its neighbor.
    [Test]
    public void TheKeyboardPlace_MovesWithAnInsertAboveIt()
    {
        var items = new ObservableCollection<object>(Enumerable.Range(0, 1000).Cast<object>());
        var list = LongList<ListBox>(items);
        var generator = list.ItemContainerGenerator;
        FocusManager.Focus((ListBoxItem)generator.ContainerFromIndex(0));

        items.Insert(0, -1);
        ScrollTo(list, 5000);
        ScrollTo(list, 0);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(generator.ContainerFromIndex(1)), "the focus went back to the old index");
    }

    // Only a focused ROW gives its focus to the list. A focus inside one - an editor in a cell - is left alone: taking it
    // away commits the edit, and the row is gone by then.
    [Test]
    public void AFocusInsideARow_IsNotTakenByTheList()
    {
        var list = LongList<ListBox>(Enumerable.Range(0, 1000).Cast<object>().ToList(), () => new Button { Height = 20 });
        var inner = Descendants((IUIComponent)list.ItemContainerGenerator.ContainerFromIndex(0)).OfType<Button>().First();
        FocusManager.Focus(inner);

        ScrollTo(list, 5000);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(inner));
    }

    // The keyboard jumps to a row not built yet while the row it left stays in the window: the focus follows it there,
    // instead of staying on the old row while the place has moved on.
    [Test]
    public void AJumpToARowNotBuiltYet_TakesTheFocusFromTheRowItLeft()
    {
        var list = LongList<PlaceableList>(Enumerable.Range(0, 1000).Cast<object>().ToList());
        var generator = list.ItemContainerGenerator;
        FocusManager.Focus((ListBoxItem)generator.ContainerFromIndex(10));
        Assume.That(generator.ContainerFromIndex(20), Is.Null, "the target row is not built yet");

        list.PutKeyboardOn(20);
        ScrollTo(list, 200);

        Assert.Multiple(() =>
        {
            Assert.That(generator.ContainerFromIndex(10), Is.Not.Null, "the row it left is still in the window");
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(generator.ContainerFromIndex(20)));
        });
    }

    // Tab enters a list at the row the keyboard is on. It entered at the container last focused, which by then showed
    // some other row - a "random" row each time the list had been scrolled.
    [Test]
    public void TabIntoTheList_EntersAtTheKeyboardRow_NotAtAContainerShowingAnotherRow()
    {
        var list = LongList<ListBox>(Enumerable.Range(0, 1000).Cast<object>().ToList());
        list.Height = 300;
        var before = new Button { Width = 40, Height = 20 };
        var root = new StackPanel { UIContext = TreeLoop.Context };
        root.Children.Add(before);
        root.Children.Add(list);
        root.Measure(new Size<double>(100, 400));
        root.Arrange(new Rect(0, 0, 100, 400));
        var generator = list.ItemContainerGenerator;
        FocusManager.Focus((ListBoxItem)generator.ContainerFromIndex(3));
        FocusManager.Focus(before, NavigationMethod.Tab);

        ScrollTo(list, 5000);
        Assume.That(generator.ContainerFromIndex(3), Is.Null, "the keyboard row went out of the window");
        KeyboardNavigation.Move(TreeLoop.Context.Focus, FocusNavigationDirection.Next);
        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(list), "the row is out of the window, so the list holds the place");

        ScrollTo(list, 0);
        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(generator.ContainerFromIndex(3)), "and hands it to the row as it comes in");
    }

    private static (StackPanel Root, Button Before, Button After) AroundAList(ListBox list)
    {
        list.Height = 300;
        var before = new Button { Width = 40, Height = 20 };
        var after = new Button { Width = 40, Height = 20 };
        var root = new StackPanel { UIContext = TreeLoop.Context };
        root.Children.Add(before);
        root.Children.Add(list);
        root.Children.Add(after);
        root.Measure(new Size<double>(100, 400));
        root.Arrange(new Rect(0, 0, 100, 400));
        return (root, before, after);
    }

    // A list that cannot take the focus is no wall. Its entry named the list anyway, the focus was refused, the key was
    // spent - and every Tab stopped in front of it.
    [Test]
    public void TabIsNotStoppedByAListThatCannotTakeTheFocus()
    {
        var list = LongList<ListBox>(Enumerable.Range(0, 1000).Cast<object>().ToList());
        var (_, before, _) = AroundAList(list);
        FocusManager.Focus((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(3));
        FocusManager.Focus(before, NavigationMethod.Tab);
        ScrollTo(list, 5000);
        list.IsEnabled = false;

        var moved = KeyboardNavigation.Move(TreeLoop.Context.Focus, FocusNavigationDirection.Next);

        Assert.Multiple(() =>
        {
            Assert.That(TreeLoop.Context.Focus.Focused, Is.Not.SameAs(before), "the Tab went nowhere");
            Assert.That(moved, Is.True);
        });
    }

    // Coming back into a list lands where the keyboard was inside its row - a field in it - not on the row around it.
    [Test]
    public void TabBackIntoAList_LandsOnTheFieldInTheRowItLeft()
    {
        var list = LongList<ListBox>(Enumerable.Range(0, 1000).Cast<object>().ToList(), () => new Button { Height = 20 });
        var (_, before, _) = AroundAList(list);
        var field = Descendants((IUIComponent)list.ItemContainerGenerator.ContainerFromIndex(0)).OfType<Button>().First();
        FocusManager.Focus(field, NavigationMethod.Tab);
        FocusManager.Focus(before, NavigationMethod.Tab);

        KeyboardNavigation.Move(TreeLoop.Context.Focus, FocusNavigationDirection.Next);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(field));
    }

    // Whether the ring comes back is decided by how the focus last came to the list, not by how it once left a row.
    [Test]
    public void AListClickedAfterItsRowLeft_BringsTheRowBackWithoutTheRing()
    {
        var list = LongList<ListBox>(Enumerable.Range(0, 1000).Cast<object>().ToList());
        var generator = list.ItemContainerGenerator;
        FocusManager.Focus((ListBoxItem)generator.ContainerFromIndex(0), NavigationMethod.Directional);

        ScrollTo(list, 5000);
        FocusManager.Focus(new Button { UIContext = TreeLoop.Context }, NavigationMethod.Mouse);
        FocusManager.Focus(list, NavigationMethod.Mouse);
        ScrollTo(list, 0);

        Assert.Multiple(() =>
        {
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(generator.ContainerFromIndex(0)));
            Assert.That(TreeLoop.Context.Focus.IsFocusVisible, Is.False, "a list taken by the mouse brought its row back with a ring");
        });
    }

    /// <summary>An item moved in the source keeps its container: it only changes place, it is never torn down and made
    /// again, nor taken out of the tree on the way - what it hosts (a 3D view, a text being typed) stays alive.</summary>
    [Test]
    public void MovedItem_KeepsItsContainer_AndNeverLeavesTheTree()
    {
        var items = new ObservableCollection<string> { "A", "B", "C", "D" };
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult { RootComponent = new Grid() })
        };
        ic.Template = ItemsPresenterTemplate();
        var window = new Window { UIContext = TreeLoop.Context, Width = 400, Height = 300, Content = ic };
        WindowExtension.UpdateTree(window);

        var panel = ic.ItemsHostPanel;
        var moved = (Adamantium.UI.Core.Controls.UIComponent)panel.Children[0];
        var detached = 0;
        moved.DetachedFromVisualTreeEvent += (_, _) => detached++;

        items.Move(0, 2);
        WindowExtension.UpdateTree(window);

        Assert.Multiple(() =>
        {
            Assert.That(panel.Children.IndexOf((IMeasurableComponent)moved), Is.EqualTo(2));
            Assert.That(panel.VisualChildren.ElementAt(2), Is.SameAs(moved), "the paint order follows");
            Assert.That(ic.ItemContainerGenerator.ContainerFromIndex(2), Is.SameAs(moved));
            Assert.That(detached, Is.Zero);
            Assert.That(moved.IsAttachedToVisualTree, Is.True);
        });
    }

    /// <summary>
    /// The drop gap is a REAL empty slot in the layout, not a nudge applied on top of it: everything from the insertion
    /// index on moves along by one, so a tile pushed past the end of its line WRAPS to the next one. That is the whole
    /// point of putting the gap in layout - a transform-only "spread" cannot make a line reflow, so tiles at a line
    /// boundary would slide over their neighbors instead.
    /// </summary>
    [Test]
    public void DropGap_OpensARealSlot_AndTheLineReflows()
    {
        var items = Enumerable.Range(0, 12).Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 50, ItemHeight = 50 }
            })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 300));            // 4 columns
        ic.Arrange(new Rect(0, 0, 200, 300));

        var gen = ic.ItemContainerGenerator;
        Rect RectOf(int i) => ((IUIComponent)gen.ContainerFromIndex(i)).Bounds;

        Assert.That(RectOf(3).Y, Is.EqualTo(0).Within(0.5), "index 3 ends the first line before any gap");

        var panel = (VirtualizingPanel)ic.ItemsHostPanel;
        panel.DropGapIndex = 1;
        panel.Measure(new Size<double>(200, 300), true);
        panel.Arrange(new Rect(0, 0, 200, 300), true);

        Assert.Multiple(() =>
        {
            Assert.That(RectOf(0).X, Is.EqualTo(0).Within(0.5), "items BEFORE the gap do not move");
            Assert.That(RectOf(0).Y, Is.EqualTo(0).Within(0.5));
            Assert.That(RectOf(1).X, Is.EqualTo(100).Within(0.5), "the item at the gap moves one slot along");
            Assert.That(RectOf(3).Y, Is.EqualTo(50).Within(0.5), "and the one pushed off the line WRAPS to the next");
            Assert.That(RectOf(3).X, Is.EqualTo(0).Within(0.5), "landing at the start of it, not overlapping anyone");
        });
    }

    /// <summary>
    /// The drop slot comes from the GRID, so an already-open gap cannot change it. Reading it off the containers instead
    /// is what made the gap flicker: the gap moves the tiles, the moved tiles change which one is nearest the cursor,
    /// that changes the gap - and on a slot boundary it swaps back and forth every frame.
    /// </summary>
    [Test]
    public void DropSlot_ComesFromTheGrid_AndDoesNotMoveWhenTheGapDoes()
    {
        var items = Enumerable.Range(0, 12).Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 50, ItemHeight = 50 }
            })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 300));            // 4 columns of 50
        ic.Arrange(new Rect(0, 0, 200, 300));

        var panel = (VirtualizingPanel)ic.ItemsHostPanel;
        var overSlot6 = new Vector2<double>(110, 60);      // column 2, line 1

        Assert.That(panel.TryGetDropSlot(overSlot6, out var before), Is.True);
        Assert.That(before.Index, Is.EqualTo(6), "column 2 of line 1");

        foreach (var gap in new[] { 0, 5, 6, 7, 11 })
        {
            panel.DropGapIndex = gap;
            panel.Measure(new Size<double>(200, 300), true);
            panel.Arrange(new Rect(0, 0, 200, 300), true);

            Assert.That(panel.TryGetDropSlot(overSlot6, out var withGap), Is.True);
            Assert.That(withGap.Index, Is.EqualTo(before.Index), $"the same point must answer the same slot with a gap at {gap}");
        }
    }

    // A drop gap open in a stack is one row more to scroll over: left out, the last row - pushed past the gap - stood
    // beyond the end of the scrolling, and nothing could be dropped after it.
    [TestCase(0)]
    [TestCase(7)]
    [TestCase(8)]
    public void AStacksDropGap_AddsARowToWhatScrolls(int gap)
    {
        var ic = new ItemsControl
        {
            ItemsSource = Enumerable.Range(0, 8).Select(_ => new Border { Height = 32 }).ToList(),
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult { RootComponent = new StackPanel() })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, double.PositiveInfinity));
        var panel = (VirtualizingPanel)ic.ItemsHostPanel;
        var closed = panel.DesiredSize.Height;

        panel.DropGapIndex = gap;
        panel.Measure(new Size<double>(200, double.PositiveInfinity), true);

        Assert.That(closed, Is.EqualTo(8 * 32).Within(0.5));
        Assert.That(panel.DesiredSize.Height, Is.EqualTo(9 * 32).Within(0.5));
    }

    // A move made of a removal and an insertion leaves the count as it was, so the panel arranges only what changed - and
    // every tile the move shifted to another index has changed. Left out, they stayed at their old cells: holes, and two
    // tiles on one cell, after a drag reordered the list.
    [Test]
    public void AMoveByRemoveAndInsert_PutsEveryShiftedTileInItsNewCell()
    {
        var items = new System.Collections.ObjectModel.ObservableCollection<object>(Enumerable.Range(0, 60).Cast<object>());
        var ic = new ListBox
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 50, ItemHeight = 50 }
            })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(150, 150));   // 3 columns, a few rows realized of twenty
        ic.Arrange(new Rect(0, 0, 150, 150));

        // Carried to the end, past the realized rows: nothing realized is bound anew, yet every tile after it moved up.
        var moved = items[3];
        items.RemoveAt(3);
        items.Add(moved);

        // An ordinary pass, as the layout runs one: no forced full arrange.
        for (IUIComponent n = ic.ItemsHostPanel; n != null; n = n.VisualParent)
        {
            (n as IMeasurableComponent)?.InvalidateMeasure();
        }

        ic.Measure(new Size<double>(150, 150));
        ic.Arrange(new Rect(0, 0, 150, 150));

        Assert.Multiple(() =>
        {
            foreach (var i in ic.ItemContainerGenerator.RealizedIndices)
            {
                var tile = ic.ItemContainerGenerator.ContainerFromIndex(i);
                Assert.That(tile.Bounds.X, Is.EqualTo(i % 3 * 50).Within(0.5), $"item {items[i]} at index {i}: column");
                Assert.That(tile.Bounds.Y, Is.EqualTo(i / 3 * 50).Within(0.5), $"item {items[i]} at index {i}: row");
            }
        });
    }

    [Test]
    public void VirtualizingWrapPanelRealizesOnlyVisibleGrid()
    {
        var items = Enumerable.Range(0, 10000).Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    ItemWidth = 50,
                    ItemHeight = 50
                }
            })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 300));            // 4 columns (200/50), 6 visible rows (300/50)
        ic.Arrange(new Rect(0, 0, 200, 300));

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var scroll = (IScrollableContent)panel;

        Assert.Multiple(() =>
        {
            Assert.That(gen.RealizedCount, Is.LessThan(60), "only the visible grid window realized, not 10000");
            Assert.That(scroll.Extent.Height, Is.EqualTo(2500 * 50).Within(1), "extent height = ceil(10000/4) lines * 50");
            Assert.That(scroll.Extent.Width, Is.EqualTo(4 * 50).Within(1), "extent width = 4 columns * 50");
            Assert.That(gen.ContainerFromIndex(0), Is.Not.Null);
            Assert.That(gen.ContainerFromIndex(9999), Is.Null);
        });

        // Scroll down to line 20 (1000 / 50): the realized grid window moves there.
        scroll.SetOffset(new Vector2<double>(0, 1000));
        panel.Measure(new Size<double>(200, 300), true);
        panel.Arrange(new Rect(0, 0, 200, 300), true);

        var realized = gen.RealizedIndices.ToList();
        Assert.Multiple(() =>
        {
            Assert.That(gen.RealizedCount, Is.LessThan(60), "window stays bounded after scrolling");
            Assert.That(realized, Has.Some.InRange(80, 84), "window around line 20 (index ~80 = 20*4)");
            Assert.That(gen.ContainerFromIndex(0), Is.Null, "top rows recycled away");
        });
    }

    [Test]
    public void VirtualizingWrapPanel_HugeWindow_RealizesInCappedSlicesButReportsFullExtent()
    {
        // All 600 tiles are on screen, so the fill must slice across passes while reporting the full extent at once. A
        // minimal positive time budget makes each pass bind exactly MinBindsPerPass (0 would mean no budget).
        const double TinySlice = 1e-6;
        {
            var slice = VirtualizingPanel.MinBindsPerPassDefault;
            var items = Enumerable.Range(0, 600).Cast<object>().ToList();
            var ic = new ItemsControl
            {
                ItemsSource = items,
                ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
                {
                    RootComponent = new WrapPanel
                    {
                        Orientation = Orientation.Horizontal, ItemWidth = 10, ItemHeight = 10,
                        ScrollBindBudget = TinySlice, FillBindBudget = TinySlice
                    }
                })
            };
            ic.Template = ItemsPresenterTemplate();
            var gen = ic.ItemContainerGenerator;

            ic.Measure(new Size<double>(300, 300));
            ic.Arrange(new Rect(0, 0, 300, 300));
            var panel = ic.ItemsHostPanel;
            var scroll = (IScrollableContent)panel;

            var firstRealized = gen.RealizedCount;
            Assert.Multiple(() =>
            {
                Assert.That(firstRealized, Is.GreaterThan(0));
                Assert.That(firstRealized, Is.LessThanOrEqualTo(slice), "first pass realizes ONE bind slice, not all 600");
                // Extent reflects the full set from the first pass (formula-based): ceil(600/30)=20 lines * 10px.
                Assert.That(scroll.Extent.Height, Is.EqualTo(20 * 10).Within(1), "extent covers all 600 while only a slice is realized");
            });

            // Simulate the following frames: each re-measure realizes the next slice until the whole visible set exists.
            var prev = firstRealized;
            var passes = 0;
            while (gen.RealizedCount < 600 && passes < 200)
            {
                panel.Measure(new Size<double>(300, 300), true);
                panel.Arrange(new Rect(0, 0, 300, 300), true);
                Assert.That(gen.RealizedCount - prev, Is.LessThanOrEqualTo(slice), "a pass grows the window by at most one bind slice");
                prev = gen.RealizedCount;
                passes++;
            }

            Assert.Multiple(() =>
            {
                Assert.That(gen.RealizedCount, Is.EqualTo(600), "the full on-screen set is realized after enough passes");
                Assert.That(passes, Is.GreaterThanOrEqualTo(600 / slice - 1), "600 tiles at one slice per pass => actually spread over passes");
            });
        }
    }

    [Test]
    public void VirtualizingWrapPanel_CellGrowsAfterRealize_ContainerAndContentResizeToNewCell()
    {
        // Stretch tiles without intrinsic size must fill a grown cell; the new size reaches them only through arrange.
        var items = Enumerable.Range(0, 300).Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 30, ItemHeight = 30 }
            }),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border() })
        };
        ic.Template = ItemsPresenterTemplate();

        ic.Measure(new Size<double>(300, 300));
        ic.Arrange(new Rect(0, 0, 300, 300));
        var panel = (WrapPanel)ic.ItemsHostPanel;
        var gen = ic.ItemContainerGenerator;

        // Slider up: grow the cell 30 -> 120. Panel re-measures + re-arranges its realized window.
        panel.ItemWidth = 120;
        panel.ItemHeight = 120;
        panel.Measure(new Size<double>(300, 300), true);
        panel.Arrange(new Rect(0, 0, 300, 300), true);

        Assert.Multiple(() =>
        {
            foreach (var idx in gen.RealizedIndices)
            {
                var c = gen.ContainerFromIndex(idx);
                Assert.That(c.Bounds.Width, Is.EqualTo(120).Within(0.5), $"container {idx}: cell did not grow");
                Assert.That(c.Bounds.Height, Is.EqualTo(120).Within(0.5), $"container {idx}: cell did not grow");

                var content = (c as ContentPresenter)?.VisualChildren.OfType<Border>().FirstOrDefault();
                Assert.That(content, Is.Not.Null, $"container {idx}: content Border missing");
                Assert.That(content.RenderSize.Width, Is.EqualTo(120).Within(0.5), $"container {idx}: content did NOT re-stretch to the grown cell (frozen small)");
                Assert.That(content.RenderSize.Height, Is.EqualTo(120).Within(0.5), $"container {idx}: content did NOT re-stretch to the grown cell (frozen small)");
            }
        });
    }

    // Mirrors the FluentDark ListBoxItem template: ItemBorder(Padding) -> ContentPresenter(alignment=ContentAlignment).
    private static ControlTemplate ListBoxItemChromeTemplate() => new(() =>
    {
        var border = new Border();
        var cp = new ContentPresenter();
        border.Child = cp;
        var r = new TemplateResult { RootComponent = border };
        r.RegisterName("ItemBorder", border);
        r.RegisterName("PART_ContentPresenter", cp);
        r.AddTemplateBinding(cp, "HorizontalAlignment", new TemplateBinding { Path = "HorizontalContentAlignment" });
        r.AddTemplateBinding(cp, "VerticalAlignment", new TemplateBinding { Path = "VerticalContentAlignment" });
        r.AddTemplateBinding(cp, "Content", new TemplateBinding { Path = "Content" });
        r.AddTemplateBinding(cp, "ContentTemplate", new TemplateBinding { Path = "ContentTemplate" });
        return r;
    });

    private static IEnumerable<IUIComponent> Descendants(IUIComponent root)
    {
        foreach (var child in root.VisualChildren)
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    // A reset drops the containers for good, so whatever was built for them is discarded - parked ones in the pool too.
    // An item that is an element of its own is not: the list hands it back and shows it again.
    [Test]
    public void ClearingTheContainers_DiscardsWhatWasBuilt_ButNotTheItemsOwnElements()
    {
        var containerStyle = new Style { Selector = new StyleSelector { Types = { typeof(ListBoxItem) } } };
        containerStyle.Setters.Add(new Setter("Template", ListBoxItemChromeTemplate()));
        var label = new TextBlock { Text = "own" };
        var lb = new ListBox { ItemContainerStyle = containerStyle, Template = ItemsPresenterTemplate() };
        lb.Items.Add(label);
        lb.Items.Add("b");
        lb.Items.Add("c");
        lb.Measure(new Size<double>(200, 200));
        lb.Arrange(new Rect(0, 0, 200, 200));

        var generator = lb.ItemContainerGenerator;
        var wrapper = (ListBoxItem)generator.ContainerFromIndex(0);
        Assume.That(Descendants(wrapper).Contains(label), "the element item is shown inside its container");

        generator.Clear();

        Assert.Multiple(() =>
        {
            Assert.That(wrapper.IsDiscarded, Is.True, "the container is gone for good");
            Assert.That(label.IsDiscarded, Is.False, "the item is the list's to show again");
        });
        TreeLoop.Discards.Drain(int.MaxValue);
    }

    // The container goes, the item it showed stays: the container must not take the item down with it when its own
    // release runs, out of the tree as both are by then.
    [Test]
    public void ClearingTheContainers_LeavesTheItemsOwnElementsAliveAfterTheRelease()
    {
        var containerStyle = new Style { Selector = new StyleSelector { Types = { typeof(ListBoxItem) } } };
        containerStyle.Setters.Add(new Setter("Template", ListBoxItemChromeTemplate()));
        var label = new TextBlock { Text = "own" };
        var lb = new ListBox { ItemContainerStyle = containerStyle, Template = ItemsPresenterTemplate() };
        lb.Items.Add(label);
        lb.Measure(new Size<double>(200, 200));
        lb.Arrange(new Rect(0, 0, 200, 200));
        var wrapper = (ListBoxItem)lb.ItemContainerGenerator.ContainerFromIndex(0);

        lb.ItemContainerGenerator.Clear();
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.Multiple(() =>
        {
            Assert.That(wrapper.IsDiscarded, Is.True, "the container is gone for good");
            Assert.That(label.IsDiscarded, Is.False, "the item is the list's to show again");
        });
    }

    [Test]
    public void ClearingTheContainers_DiscardsTheParkedOnesToo()
    {
        var lb = new ListBox { ItemsSource = new[] { "a", "b", "c", "d", "e" } };
        var generator = lb.ItemContainerGenerator;
        generator.SetWindow(0, 4);
        var tail = (ListBoxItem)generator.ContainerFromIndex(4);
        generator.SetWindow(0, 1);   // the window shrank: the containers past it wait in the pool

        generator.Clear();

        Assert.That(tail.IsDiscarded, Is.True);
        TreeLoop.Discards.Drain(int.MaxValue);
    }

    [Test]
    public void ListBox_WrapPanelBothPinned_CellGrows_ContentFillsCell()
    {
        // The FULL LayoutView chain headless: ListBox + ListBoxItem chrome (Stretch content via TemplateBinding) + a
        // DataTemplate tile (Border, no size) + a both-pinned WrapPanel. Realize at a small cell, then grow it. Every
        // realized tile's CONTENT (the DataTemplate Border, built by the ContentPresenter) must fill the grown cell.
        var items = Enumerable.Range(0, 300).Cast<object>().ToList();
        var containerStyle = new Style { Selector = new StyleSelector { Types = { typeof(ListBoxItem) } } };
        containerStyle.Setters.Add(new Setter("Template", ListBoxItemChromeTemplate()));
        containerStyle.Setters.Add(new Setter("HorizontalContentAlignment", HorizontalAlignment.Stretch));
        containerStyle.Setters.Add(new Setter("VerticalContentAlignment", VerticalAlignment.Stretch));
        containerStyle.Setters.Add(new Setter("Padding", new Thickness(0)));

        var lb = new ListBox
        {
            ItemsSource = items,
            ItemContainerStyle = containerStyle,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 30, ItemHeight = 30 }
            }),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border() })
        };
        lb.Template = ItemsPresenterTemplate();
        lb.Measure(new Size<double>(300, 300));
        lb.Arrange(new Rect(0, 0, 300, 300));
        var panel = (WrapPanel)lb.ItemsHostPanel;
        var gen = lb.ItemContainerGenerator;

        panel.ItemWidth = 120;
        panel.ItemHeight = 120;
        panel.Measure(new Size<double>(300, 300), true);
        panel.Arrange(new Rect(0, 0, 300, 300), true);

        Assert.Multiple(() =>
        {
            foreach (var idx in gen.RealizedIndices)
            {
                var c = (ListBoxItem)gen.ContainerFromIndex(idx);
                Assert.That(c.Bounds.Width, Is.EqualTo(120).Within(0.5), $"item {idx}: container cell not grown");
                var cp = Descendants(c).OfType<ContentPresenter>().FirstOrDefault();
                var content = cp?.VisualChildren.OfType<Border>().FirstOrDefault();
                Assert.That(content, Is.Not.Null, $"item {idx}: DataTemplate content missing");
                Assert.That(content.RenderSize.Width, Is.EqualTo(120).Within(0.5), $"item {idx}: content did NOT fill the grown cell");
                Assert.That(content.RenderSize.Height, Is.EqualTo(120).Within(0.5), $"item {idx}: content did NOT fill the grown cell");
            }
        });
    }

    [Test]
    public void ListBoxItemChrome_MeasuredUnbounded_ArrangeGrows_ContentReStretches()
    {
        // The exact LayoutView chrome (ListBoxItem template + Stretch content), fed the WrapPanel both-pinned path:
        // measured with a CONSTANT (unbounded) constraint, then arranged small, then LARGE. If arrange doesn't carry the
        // grown cell all the way to the content, the tile freezes at the old small size in a large cell.
        var content = new Border();
        var item = new ListBoxItem
        {
            Template = ListBoxItemChromeTemplate(),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Padding = new Thickness(0),
            Content = content
        };

        item.Measure(Size<double>.Infinity);
        item.Arrange(new Rect(0, 0, 30, 30));
        item.Measure(Size<double>.Infinity);              // cell grew; constraint unchanged -> measure gate-skips
        item.Arrange(new Rect(0, 0, 120, 120));   // only arrange carries the grown cell

        Assert.Multiple(() =>
        {
            Assert.That(content.RenderSize.Width, Is.EqualTo(120).Within(0.5), "chrome content did NOT re-stretch to grown arrange");
            Assert.That(content.RenderSize.Height, Is.EqualTo(120).Within(0.5), "chrome content did NOT re-stretch to grown arrange");
        });
    }

    [Test]
    public void VirtualizingWrapPanel_ReboundContainersAtNewCell_ResizeToNewCell()
    {
        // The user's hint: it's the RECYCLED/REBOUND containers (donors rebound to new items on scroll) that keep a stale
        // size, not the fresh ones. Realize a window at a small cell, then scroll AND grow the cell so the realized
        // containers are rebound to far-away indices at the new cell. Every rebound container - and its content - must be
        // at the new cell size.
        var items = Enumerable.Range(0, 600).Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 30, ItemHeight = 30 }
            }),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border() })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(300, 300));
        ic.Arrange(new Rect(0, 0, 300, 300));
        var panel = (WrapPanel)ic.ItemsHostPanel;
        var scroll = (IScrollableContent)panel;
        var gen = ic.ItemContainerGenerator;

        // Scroll far down (rebinds the realized containers to far indices) AND grow the cell in the same relayout.
        scroll.SetOffset(new Vector2<double>(0, 2000));
        panel.ItemWidth = 120;
        panel.ItemHeight = 120;
        panel.Measure(new Size<double>(300, 300), true);
        panel.Arrange(new Rect(0, 0, 300, 300), true);

        Assert.Multiple(() =>
        {
            foreach (var idx in gen.RealizedIndices)
            {
                var c = gen.ContainerFromIndex(idx);
                Assert.That(c.Bounds.Width, Is.EqualTo(120).Within(0.5), $"rebound container {idx}: cell not grown");
                var content = (c as ContentPresenter)?.VisualChildren.OfType<Border>().FirstOrDefault();
                Assert.That(content?.RenderSize.Width, Is.EqualTo(120).Within(0.5), $"rebound container {idx}: content did NOT re-stretch");
            }
        });
    }

    [Test]
    public void ListBox_LayoutManagerDrag_ChromeContentFillsFinalCell()
    {
        // The closest headless match to the LayoutView bug: REAL ListBoxItem chrome (Stretch content via TemplateBinding)
        // + a DataTemplate tile, driven across FRAMES by the LayoutManager while the cell is dragged (so the spread +
        // recycle pool are live). After settling, every realized tile's content must fill the final cell.
        var items = Enumerable.Range(0, 600).Cast<object>().ToList();
        var containerStyle = new Style { Selector = new StyleSelector { Types = { typeof(ListBoxItem) } } };
        containerStyle.Setters.Add(new Setter("Template", ListBoxItemChromeTemplate()));
        containerStyle.Setters.Add(new Setter("HorizontalContentAlignment", HorizontalAlignment.Stretch));
        containerStyle.Setters.Add(new Setter("VerticalContentAlignment", VerticalAlignment.Stretch));
        containerStyle.Setters.Add(new Setter("Padding", new Thickness(0)));

        WrapPanel panel = null;
        var lb = new ListBox
        {
            Width = 360,
            Height = 360,
            ItemsSource = items,
            ItemContainerStyle = containerStyle,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = panel = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 30, ItemHeight = 30 }
            }),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border() })
        };
        lb.Template = ItemsPresenterTemplate();


        WindowExtension.UpdateTree(lb);

        foreach (var cell in new[] { 30, 48, 72, 108, 150, 180 })
        {
            panel.ItemWidth = cell;
            panel.ItemHeight = cell;
            for (var frame = 0; frame < 8; frame++) WindowExtension.UpdateTree(lb);
        }

        var gen = lb.ItemContainerGenerator;
        Assert.Multiple(() =>
        {
            foreach (var idx in gen.RealizedIndices.ToList())
            {
                var c = (ListBoxItem)gen.ContainerFromIndex(idx);
                Assert.That(c.Bounds.Width, Is.EqualTo(180).Within(0.5), $"item {idx}: container cell not final");
                var cp = Descendants(c).OfType<ContentPresenter>().FirstOrDefault();
                var content = cp?.VisualChildren.OfType<Border>().FirstOrDefault();
                Assert.That(content?.RenderSize.Width, Is.EqualTo(180).Within(0.5), $"item {idx}: content has a stale size ({content?.RenderSize.Width})");
            }
        });
    }

    [Test]
    public void VirtualizingWrapPanel_LayoutManagerDrag_NoRealizedContainerKeepsStaleCell()
    {
        // Drive the REAL multi-frame path (LayoutManager passes + the sliced-realize spread + the recycle pool), not a
        // single forced Measure/Arrange that heals everything each call. Simulate a slider drag GROWING the cell across
        // frames; after it settles, every realized (visible-window) container and its content must be the final cell -
        // no container "left over from before" may keep a stale smaller size (the static garble the user reported).
        var items = Enumerable.Range(0, 600).Cast<object>().ToList();
        WrapPanel panel = null;
        var ic = new ItemsControl
        {
            Width = 360,
            Height = 360,   // a finite viewport so the panel virtualizes (and the spread caps)
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = panel = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 30, ItemHeight = 30 }
            }),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border() })
        };
        ic.Template = ItemsPresenterTemplate();


        WindowExtension.UpdateTree(ic);

        foreach (var cell in new[] { 30, 48, 72, 108, 150, 180 })
        {
            panel.ItemWidth = cell;
            panel.ItemHeight = cell;
            for (var frame = 0; frame < 8; frame++) WindowExtension.UpdateTree(ic);   // let the spread + relayout settle
        }

        var gen = ic.ItemContainerGenerator;
        Assert.Multiple(() =>
        {
            foreach (var idx in gen.RealizedIndices.ToList())
            {
                var c = gen.ContainerFromIndex(idx);
                Assert.That(c.Bounds.Width, Is.EqualTo(180).Within(0.5), $"container {idx}: still at a stale cell size (Bounds {c.Bounds.Width})");
                var content = (c as ContentPresenter)?.VisualChildren.OfType<Border>().FirstOrDefault();
                Assert.That(content?.RenderSize.Width, Is.EqualTo(180).Within(0.5), $"container {idx}: content has a stale size ({content?.RenderSize.Width})");
            }
        });
    }

    [Test]
    public void VirtualizingWrapPanel_AutoCell_VariableWidthItems_StableGridAndContent()
    {
        // Variable-width string items with NO ItemWidth/ItemHeight -> the panel resolves a UNIFORM cell itself and must
        // keep it stable across scrolls. Regression: the old code re-probed ONE item's width every pass, so the cell and
        // column count flickered (extent oscillated) and the grid reflowed into overlapping/garbled rows + scroll churn.
        var items = Enumerable.Range(0, 3000).Select(i => $"Item {i}").Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal }   // auto cell (no ItemWidth/Height)
            })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(320, 240));
        ic.Arrange(new Rect(0, 0, 320, 240));

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var scroll = (IScrollableContent)panel;

        void LayoutAt(double y)
        {
            scroll.SetOffset(new Vector2<double>(0, y));
            panel.Measure(new Size<double>(320, 240), true);
            panel.Arrange(new Rect(0, 0, 320, 240), true);
        }

        void AssertContentBound(string where)
        {
            foreach (var i in gen.RealizedIndices)
                Assert.That(((ContentPresenter)gen.ContainerFromIndex(i)).Content, Is.EqualTo(items[i]),
                    $"index {i} shows its own item ({where}) - recycling rebinds in place, no stale/duplicate text");
        }

        // Scroll forward: the cell may grow to fit wider items (more digits); track the peak row extent.
        var peakHeight = scroll.Extent.Height;
        var maxRealized = 0;
        for (double y = 0; y <= 4000; y += 173)
        {
            LayoutAt(y);
            peakHeight = Math.Max(peakHeight, scroll.Extent.Height);
            maxRealized = Math.Max(maxRealized, gen.RealizedCount);
            AssertContentBound($"forward y={y}");
        }

        // Scroll back over the SAME items: a grow-only cached cell must not shrink, so the extent stays at its peak. The
        // old per-pass re-probe shrank the cell here (narrow items at the top) -> column count jumped -> grid reflowed.
        for (double y = 4000; y >= 0; y -= 173)
        {
            LayoutAt(y);
            Assert.That(scroll.Extent.Height, Is.EqualTo(peakHeight).Within(0.5),
                $"row extent stays stable scrolling back (y={y}) - the cell does not flicker");
            AssertContentBound($"back y={y}");
        }

        Assert.That(maxRealized, Is.LessThan(150), "the realized grid window stays bounded at every scroll position");
    }

    [Test]
    public void RecyclingBoundsContainerAllocation()
    {
        var items = Enumerable.Range(0, 10000).Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Height = 20 } })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(100, 300));
        ic.Arrange(new Rect(0, 0, 100, 300));

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var scroll = (IScrollableContent)panel;

        var seen = new HashSet<IUIComponent>();
        var maxRealized = 0;

        // Scroll through the entire 10k list a viewport at a time.
        for (double y = 0; y <= scroll.Extent.Height - 300; y += 300)
        {
            scroll.SetOffset(new Vector2<double>(0, y));
            panel.Measure(new Size<double>(100, 300), true);
            panel.Arrange(new Rect(0, 0, 100, 300), true);

            foreach (var i in gen.RealizedIndices)
                seen.Add(gen.ContainerFromIndex(i));
            maxRealized = Math.Max(maxRealized, gen.RealizedCount);
        }

        Assert.Multiple(() =>
        {
            Assert.That(maxRealized, Is.LessThan(60), "the realized window is bounded at every scroll position");
            Assert.That(seen.Count, Is.LessThan(100),
                "containers are recycled from a small pool, not allocated per item (would be ~10000 without recycling)");
        });
    }

    [Test]
    public void ScrollContentPresenterDelegatesToVirtualizingPanel()
    {
        var ic = new ItemsControl
        {
            ItemsSource = Enumerable.Range(0, 10000).Cast<object>().ToList(),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Height = 20 } })
        };
        ic.Template = ItemsPresenterTemplate();

        // A ScrollContentPresenter (CanContentScroll) hosting the items control must delegate its scroll surface to the
        // inner virtualizing panel - WPF's CanContentScroll on the IScrollableContent seam.
        var scp = new ScrollContentPresenter { CanContentScroll = true, Content = ic };
        scp.Measure(new Size<double>(100, 300));
        scp.Arrange(new Rect(0, 0, 100, 300));

        var surface = (IScrollableContent)scp;
        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;

        Assert.That(surface.Extent.Height, Is.EqualTo(10000 * 20).Within(1), "SCP delegates extent to the inner panel");

        // Scrolling via the SCP reaches the panel; drive the panel layout to realize the new window.
        surface.SetOffset(new Vector2<double>(0, 5000));
        panel.Measure(new Size<double>(100, 300), true);
        panel.Arrange(new Rect(0, 0, 100, 300), true);

        Assert.Multiple(() =>
        {
            Assert.That(surface.Offset.Y, Is.EqualTo(5000).Within(0.5), "SCP offset reads from the panel");
            Assert.That(gen.RealizedIndices.ToList(), Has.Some.InRange(248, 252), "SetOffset via the SCP moved the panel window");
            Assert.That(gen.ContainerFromIndex(0), Is.Null);
        });
    }

    // A virtualized list capped by its slot - a popup's MaxHeight - wants its rows, not the cap: five rows in a 300 high
    // slot are 100 high. A list longer than the slot still wants all of it.
    [TestCase(5, 100)]
    [TestCase(100, 300)]
    public void AVirtualizedList_WantsItsRows_UpToTheSlot(int count, double height)
    {
        var ic = new ItemsControl
        {
            ItemsSource = Enumerable.Range(0, count).Cast<object>().ToList(),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 80, Height = 20 } })
        };
        ic.Template = ItemsPresenterTemplate();
        var scp = new ScrollContentPresenter { CanContentScroll = true, Content = ic };

        scp.Measure(new Size<double>(400, 300));

        Assert.Multiple(() =>
        {
            Assert.That(scp.DesiredSize.Height, Is.EqualTo(height).Within(0.5));
            Assert.That(scp.DesiredSize.Width, Is.LessThanOrEqualTo(400));
        });
    }

    // A virtualized list that wants its rows grows with them: rows added - a folder opened in a tree - are asked for, up
    // to the slot. It stayed at the height of its old rows and the new ones scrolled under its edge.
    [Test]
    public void AVirtualizedList_GrowsWithItsRows_UpToTheSlot()
    {
        var items = new System.Collections.ObjectModel.ObservableCollection<object>(Enumerable.Range(0, 5).Cast<object>());
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 80, Height = 20 } })
        };
        ic.Template = ItemsPresenterTemplate();
        var scp = new ScrollContentPresenter { CanContentScroll = true, Content = ic, MaxHeight = 300 };
        var page = new StackPanel { Width = 400 };
        page.Children.Add(scp);
        WindowExtension.UpdateTree(page);

        for (var i = 5; i < 10; i++)
        {
            items.Add(i);
        }

        for (var frame = 0; frame < 4; frame++)
        {
            WindowExtension.UpdateTree(page);
        }

        Assert.That(scp.DesiredSize.Height, Is.EqualTo(200).Within(0.5));
    }

    // A list on a scrolling page is measured unbounded and arranged at its whole height: nothing scrolls it, so it
    // realizes every row. It realized a default screenful and left the rest of its height empty.
    [Test]
    public void AListNothingScrolls_RealizesEveryRow()
    {
        var ic = new ItemsControl
        {
            ItemsSource = Enumerable.Range(0, 200).Cast<object>().ToList(),
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 80, Height = 20 } })
        };
        ic.Template = ItemsPresenterTemplate();
        var page = new StackPanel { Width = 300 };
        page.Children.Add(ic);

        for (var frame = 0; frame < 4; frame++)
        {
            WindowExtension.UpdateTree(page);
        }

        Assert.That(ic.ItemContainerGenerator.RealizedIndices.Count(), Is.EqualTo(200));
    }

    [Test]
    public void RealizesOneContainerPerItem()
    {
        var ic = ArrangedItemsControl(new[] { "a", "b", "c" });
        var gen = ic.ItemContainerGenerator;

        Assert.Multiple(() =>
        {
            Assert.That(gen.ContainerFromIndex(0), Is.InstanceOf<ContentPresenter>());
            Assert.That(gen.ContainerFromIndex(1), Is.InstanceOf<ContentPresenter>());
            Assert.That(gen.ContainerFromIndex(2), Is.InstanceOf<ContentPresenter>());
            Assert.That(gen.ContainerFromIndex(3), Is.Null, "only as many containers as items");
            // Each container projects its own item.
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(0)).Content, Is.EqualTo("a"));
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(2)).Content, Is.EqualTo("c"));
        });
    }

    [Test]
    public void ContainerIndexRoundTrips()
    {
        var ic = ArrangedItemsControl(new[] { "x", "y" });
        var gen = ic.ItemContainerGenerator;
        var c1 = gen.ContainerFromIndex(1);
        Assert.That(gen.IndexFromContainer(c1), Is.EqualTo(1));
    }

    [Test]
    public void ItemTemplateBindingResolvesAgainstItem()
    {
        var people = new List<Person>
        {
            new() { Name = "A", Size = 40 },
            new() { Name = "B", Size = 120 },
            new() { Name = "C", Size = 250 }
        };

        var template = new DataTemplate(() =>
        {
            var border = new Border();
            var result = new TemplateResult { RootComponent = border };
            result.AddBinding(border, "Width", new Binding("Size"));
            return result;
        });

        var ic = ArrangedItemsControl(people, template);
        var gen = ic.ItemContainerGenerator;

        Assert.Multiple(() =>
        {
            for (var i = 0; i < people.Count; i++)
            {
                var container = (ContentPresenter)gen.ContainerFromIndex(i);
                var border = container.VisualChildren.OfType<Border>().First();
                Assert.That(border.Width, Is.EqualTo(people[i].Size).Within(0.5),
                    $"item {i}: ItemTemplate {{Binding Size}} must resolve against the item");
            }
        });
    }

    // The items host inherits the control's DataContext, so ItemWidth/ItemHeight bindings resolve and only a bounded
    // window is realized (a collapsed cell would realize all 600).
    [Test]
    public void ItemsHostPanelBindingResolvesAgainstControlDataContext_AndVirtualizes()
    {
        var vm = new SizeHolder { RectSize = 64 };
        var items = Enumerable.Range(0, 600).Cast<object>().ToList();

        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border() }),
            ItemsPanel = new ItemsPanelTemplate(() =>
            {
                var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
                wrap.SetBinding("ItemWidth", new Binding("RectSize"));
                wrap.SetBinding("ItemHeight", new Binding("RectSize"));
                return new TemplateResult { RootComponent = wrap };
            })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.DataContext = vm;

        // Host in a fixed-size Border so the window pass measures the panel at a real 800x400 viewport (not Infinity).
        var host = new Border { Width = 800, Height = 400, Child = ic };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);

        var panel = (WrapPanel)ic.ItemsHostPanel;
        var gen = ic.ItemContainerGenerator;

        // Bounded by the realized window: 12 columns x 11 lines (visible, partial, and a lead line each side).
        var window = panel.Columns * 11;

        Assert.Multiple(() =>
        {
            Assert.That(panel.ItemWidth, Is.EqualTo(64).Within(0.5),
                "items-host {Binding RectSize} must resolve against the ItemsControl DataContext, not stay NaN");
            Assert.That(gen.RealizedCount, Is.LessThanOrEqualTo(window),
                $"a 64px cell realizes at most its window ({window}); a collapsed cell would realize all {items.Count}");
        });
    }

    // Drives the REAL window layout pass (separate measure-then-arrange phases over the whole tree, like the app) rather
    // than calling panel.Measure/Arrange back-to-back. This is what exposes a container whose arrange aborts (its measure
    // got re-invalidated between the two phases) -> it keeps a STALE position -> items render out of order.
    [Test]
    public void VirtualizedContainersStayValidThroughWindowLayoutPass()
    {
        var people = Enumerable.Range(0, 500)
            .Select(i => new Person { Name = $"P{i}", Size = 20 + i % 13 }).ToList();
        var template = new DataTemplate(() =>
        {
            var border = new Border { Height = 20 };
            var result = new TemplateResult { RootComponent = border };
            result.AddBinding(border, "Width", new Binding("Size"));
            return result;
        });

        var ic = new ItemsControl { ItemTemplate = template, ItemsSource = people };
        ic.Template = ItemsPresenterTemplate();
        // Host in a fixed-size Border so the window-style pass measures the panel at the 100x300 viewport (not Infinity).
        var host = new Border { Width = 100, Height = 300, Child = ic };


        Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var scroll = (IScrollableContent)panel;

        void Scroll(double y) { scroll.SetOffset(new Vector2<double>(0, y)); Adamantium.UI.Extensions.WindowExtension.UpdateTree(host); }

        Assert.Multiple(() =>
        {
            foreach (var y in new double[] { 0, 1000, 5000, 200, 3333, 80, 9000, 0 })
            {
                Scroll(y);
                var actual = scroll.Offset.Y;
                foreach (var i in gen.RealizedIndices.ToList())
                {
                    var c = (IMeasurableComponent)gen.ContainerFromIndex(i);
                    Assert.That(c.IsMeasureValid, Is.True, $"offset {actual}, index {i}: measure valid (not aborted)");
                    Assert.That(c.IsArrangeValid, Is.True, $"offset {actual}, index {i}: arrange APPLIED (not aborted -> stale position)");
                    var border = (c as ContentPresenter)?.VisualChildren.OfType<Border>().FirstOrDefault();
                    Assert.That(border?.Width, Is.EqualTo(people[i].Size).Within(0.5), $"offset {actual}, index {i}: correct data");
                }
            }
        });
    }

    // The closest headless mirror of the app: a delegating ScrollContentPresenter hosts the ItemsControl, driven through
    // the real window layout pass. Checks the APPLIED render position (WorldTransform) of every realized container is
    // monotonic by index and spaced by the item extent - i.e. nothing renders out of order / outside the viewport.
    [Test]
    public void VirtualizedItemsRenderInOrderThroughScrollContentPresenter()
    {
        var people = Enumerable.Range(0, 500)
            .Select(i => new Person { Name = $"P{i}", Size = 20 + i % 13 }).ToList();
        var template = new DataTemplate(() =>
        {
            var border = new Border { Height = 20 };
            var result = new TemplateResult { RootComponent = border };
            result.AddBinding(border, "Width", new Binding("Size"));
            return result;
        });

        var ic = new ItemsControl { ItemTemplate = template, ItemsSource = people };
        ic.Template = ItemsPresenterTemplate();
        var scp = new ScrollContentPresenter { CanContentScroll = true, Content = ic };
        var host = new Border { Width = 100, Height = 300, Child = scp };


        Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);

        var gen = ic.ItemContainerGenerator;
        var surface = (IScrollableContent)scp;

        void Scroll(double y) { surface.SetOffset(new Vector2<double>(0, y)); Adamantium.UI.Extensions.WindowExtension.UpdateTree(host); }

        static double WorldY(IUIComponent c) =>
            new Rect(0, 0, c.RenderSize.Width, c.RenderSize.Height).TransformToAABB(c.WorldTransform).Y;

        Assert.Multiple(() =>
        {
            foreach (var y in new double[] { 0, 1000, 5000, 200, 3333, 80, 9000, 0 })
            {
                Scroll(y);
                var actual = surface.Offset.Y;

                foreach (var i in gen.RealizedIndices.ToList())
                {
                    var c = gen.ContainerFromIndex(i);
                    // The renderer positions each container by its WorldTransform; it must equal index*extent - offset.
                    Assert.That(WorldY(c), Is.EqualTo(i * 20 - actual).Within(1.0),
                        $"offset {actual}, index {i}: rendered position must follow index order (not jumbled/stale)");
                    var border = (c as ContentPresenter)?.VisualChildren.OfType<Border>().FirstOrDefault();
                    Assert.That(border?.Width, Is.EqualTo(people[i].Size).Within(0.5),
                        $"offset {actual}, index {i}: correct item data");
                }
            }
        });
    }

    // Continuous (incremental) scroll, like the wheel in the app: tiny offset deltas, many frames, so containers are
    // recycled 1-2 at a time and the pool state builds up - the regime a big-jump test never reaches. After EVERY step
    // every realized container must still show its own index's data at its own (index-ordered) position.
    [Test]
    public void VirtualizedListStaysCorrectUnderContinuousScroll()
    {
        var people = Enumerable.Range(0, 500)
            .Select(i => new Person { Name = $"P{i}", Size = 20 + i % 13 }).ToList();
        var template = new DataTemplate(() =>
        {
            var border = new Border { Height = 20 };
            var result = new TemplateResult { RootComponent = border };
            result.AddBinding(border, "Width", new Binding("Size"));
            return result;
        });

        var ic = new ItemsControl { ItemTemplate = template, ItemsSource = people };
        ic.Template = ItemsPresenterTemplate();
        var scp = new ScrollContentPresenter { CanContentScroll = true, Content = ic };
        var host = new Border { Width = 100, Height = 300, Child = scp };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var surface = (IScrollableContent)scp;
        static double WorldY(IUIComponent c) =>
            new Rect(0, 0, c.RenderSize.Width, c.RenderSize.Height).TransformToAABB(c.WorldTransform).Y;

        Assert.Multiple(() =>
        {
            double off = 0;
            for (var step = 0; step < 600; step++)   // 600 * 17 = 10200 > extent, so it sweeps the whole list and back
            {
                off += step < 300 ? 17 : -17;        // forward then backward, to exercise both recycle directions
                surface.SetOffset(new Vector2<double>(0, off));
                Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);
                var actual = surface.Offset.Y;

                var realized = gen.RealizedIndices.Select(idx => gen.ContainerFromIndex(idx)).ToHashSet();
                foreach (var i in gen.RealizedIndices.ToList())
                {
                    var c = gen.ContainerFromIndex(i);
                    Assert.That(WorldY(c), Is.EqualTo(i * 20 - actual).Within(1.0),
                        $"step {step} (off {actual}), index {i}: position must stay index-ordered");
                    var border = (c as ContentPresenter)?.VisualChildren.OfType<Border>().FirstOrDefault();
                    Assert.That(border?.Width, Is.EqualTo(people[i].Size).Within(0.5),
                        $"step {step} (off {actual}), index {i}: data must stay correct (no stale recycle)");
                }

                // The renderer draws every VISIBLE child of the panel, not just the realized window. So a pooled
                // (recycled, unrealized) container that is still Visible would paint stale data at a stale position
                // ALONGSIDE the correct items - the "вразнобой / за пределами" symptom. Visible must mean realized.
                foreach (var child in panel.VisualChildren)
                    Assert.That(child.Visibility == Visibility.Visible, Is.EqualTo(realized.Contains(child)),
                        $"step {step} (off {actual}): a container is Visible iff it's in the realized window " +
                        $"(visible={child.Visibility == Visibility.Visible}, realized={realized.Contains(child)})");
            }
        });
    }

    // The WrapPanel under transform-only scroll: 5 columns of 20x20 cells, index i at world (col*20, row*20 - offset)
    // after every fractional step.
    [Test]
    public void VirtualizedWrapGridStaysCorrectUnderContinuousScroll()
    {
        const int columns = 5, cell = 20;
        var people = Enumerable.Range(0, 2500)
            .Select(i => new Person { Name = $"P{i}", Size = cell }).ToList();
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = cell, Height = cell } });

        var ic = new ItemsControl
        {
            ItemTemplate = template,
            ItemsSource = people,
            Template = ItemsPresenterTemplate(),
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = cell, ItemHeight = cell }
            })
        };
        var scp = new ScrollContentPresenter { CanContentScroll = true, Content = ic };
        var host = new Border { Width = columns * cell, Height = 300, Child = scp };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var surface = (IScrollableContent)scp;
        static Vector2<double> World(IUIComponent c)
        {
            var p = new Rect(0, 0, c.RenderSize.Width, c.RenderSize.Height).TransformToAABB(c.WorldTransform);
            return new Vector2<double>((float)p.X, (float)p.Y);
        }

        Assert.Multiple(() =>
        {
            double off = 0;
            for (var step = 0; step < 600; step++)
            {
                off += step < 300 ? 17 : -17;
                surface.SetOffset(new Vector2<double>(0, off));
                Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);
                var actual = surface.Offset.Y;

                var realized = gen.RealizedIndices.Select(idx => gen.ContainerFromIndex(idx)).ToHashSet();
                foreach (var i in gen.RealizedIndices.ToList())
                {
                    var c = gen.ContainerFromIndex(i);
                    var w = World(c);
                    Assert.That(w.X, Is.EqualTo(i % columns * cell).Within(1.0),
                        $"step {step} (off {actual}), index {i}: column position must stay index-ordered");
                    Assert.That(w.Y, Is.EqualTo(i / columns * cell - actual).Within(1.0),
                        $"step {step} (off {actual}), index {i}: row position must follow index order (not jumbled/stale)");
                }

                foreach (var child in panel.VisualChildren)
                    Assert.That(child.Visibility == Visibility.Visible, Is.EqualTo(realized.Contains(child)),
                        $"step {step} (off {actual}): a container is Visible iff it's realized");
            }
        });
    }

    // The render walks the VISUAL tree once per node; a node that appears twice in some parent's VisualChildren is
    // walked (and drawn) twice. This reproduces the "every item rendered twice" overdraw by asserting no component
    // has a duplicate in its VisualChildren after realizing + scrolling.
    [Test]
    public void NoDuplicateVisualChildrenInVirtualizedList()
    {
        var people = Enumerable.Range(0, 500).Select(i => new Person { Name = $"P{i}", Size = 28 }).ToList();
        var template = new DataTemplate(() =>
        {
            var border = new Border { Height = 28 };
            var result = new TemplateResult { RootComponent = border };
            result.AddBinding(border, "Width", new Binding("Size"));
            return result;
        });
        var ic = new ItemsControl { ItemTemplate = template, ItemsSource = people };
        ic.Template = ItemsPresenterTemplate();
        var scp = new ScrollContentPresenter { CanContentScroll = true, Content = ic };
        var host = new Border { Width = 100, Height = 300, Child = scp };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);
        var surface = (IScrollableContent)scp;

        static (IUIComponent node, IUIComponent dup) FindDuplicateChild(IUIComponent root)
        {
            var seen = new HashSet<IUIComponent>();
            foreach (var child in root.VisualChildren)
                if (!seen.Add(child)) return (root, child);
            foreach (var child in root.VisualChildren)
            {
                var deeper = FindDuplicateChild(child);
                if (deeper.dup != null) return deeper;
            }
            return (null, null);
        }

        Assert.Multiple(() =>
        {
            foreach (var y in new double[] { 0, 200, 1000, 5000, 200, 0 })
            {
                surface.SetOffset(new Vector2<double>(0, y));
                Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);
                var (node, dup) = FindDuplicateChild(host);
                Assert.That(dup, Is.Null,
                    $"offset {y}: {node?.GetType().Name} has {dup?.GetType().Name} twice in VisualChildren (=> drawn twice)");
            }
        });
    }

    [Test]
    public void RecycledContainerShowsCorrectItemAfterScrolling()
    {
        // Distinct per-item Size so a stale rebind (recycled container still showing the previous item) is detectable.
        var people = Enumerable.Range(0, 500)
            .Select(i => new Person { Name = $"P{i}", Size = 20 + i % 13 }).ToList();
        var template = new DataTemplate(() =>
        {
            var border = new Border { Height = 20 };               // fixed height -> virtualizes, item extent 20
            var result = new TemplateResult { RootComponent = border };
            result.AddBinding(border, "Width", new Binding("Size"));
            return result;
        });

        var ic = new ItemsControl { ItemTemplate = template, ItemsSource = people };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(100, 300));
        ic.Arrange(new Rect(0, 0, 100, 300));

        var gen = ic.ItemContainerGenerator;
        var panel = ic.ItemsHostPanel;
        var scroll = (IScrollableContent)panel;

        void ScrollTo(double y)
        {
            scroll.SetOffset(new Vector2<double>(0, y));
            panel.Measure(new Size<double>(100, 300), true);
            panel.Arrange(new Rect(0, 0, 100, 300), true);
        }

        Assert.Multiple(() =>
        {
            foreach (var y in new double[] { 0, 1000, 5000, 200, 9960, 3333, 80, 0 })
            {
                ScrollTo(y);

                // Every index whose row is inside the viewport must be realized (nothing missing). Use the panel's
                // actual (clamped) offset, and never expect an index past the last item.
                var actual = scroll.Offset.Y;
                var firstVisible = (int)(actual / 20);
                var lastVisible = Math.Min(people.Count - 1, (int)((actual + 300) / 20) - 1);
                for (var i = firstVisible; i <= lastVisible; i++)
                    Assert.That(gen.ContainerFromIndex(i), Is.Not.Null, $"offset {actual}: viewport index {i} must be realized");

                // Every realized container must project ITS index's item (no stale/jumbled data).
                foreach (var i in gen.RealizedIndices.ToList())
                {
                    var border = (gen.ContainerFromIndex(i) as ContentPresenter)?.VisualChildren.OfType<Border>().FirstOrDefault();
                    Assert.That(border, Is.Not.Null, $"offset {y}, index {i}: container has its template visual");
                    Assert.That(border.Width, Is.EqualTo(people[i].Size).Within(0.5),
                        $"offset {y}, index {i}: recycled container must show item {i}, not a stale item");
                }
            }
        });
    }

    [Test]
    public void ObservableCollectionChangesUpdateContainers()
    {
        var data = new ObservableCollection<string> { "a", "b", "c" };
        var ic = ArrangedItemsControl(data);
        var gen = ic.ItemContainerGenerator;

        // Containers are (re)realized on layout. A collection change invalidates the PANEL (Revirtualize); the live
        // framework re-measures it via the layout manager's dirty queue (MeasureDirty), so the headless test drives the
        // panel's layout directly - re-measuring ic alone would skip it, since ic's still-valid ancestors of the panel
        // don't re-cascade into it (finer measure propagation: a parent isn't re-measured unless its own size changed).
        void Relayout()
        {
            var panel = ic.ItemsHostPanel;
            panel.Measure(new Size<double>(500, 500), true);
            panel.Arrange(new Rect(0, 0, 500, 500), true);
        }

        string ContentAt(int i) => (gen.ContainerFromIndex(i) as ContentPresenter)?.Content as string;

        Assert.That(ContentAt(2), Is.EqualTo("c"), "initial");

        data.Add("d");
        Relayout();
        Assert.That(ContentAt(3), Is.EqualTo("d"), "append");

        data.Insert(1, "B2");                       // a, B2, b, c, d
        Relayout();
        Assert.Multiple(() =>
        {
            Assert.That(ContentAt(1), Is.EqualTo("B2"), "inserted in the middle");
            Assert.That(ContentAt(2), Is.EqualTo("b"), "item after the insert shifted up");
        });

        data[0] = "A2";                             // replace head
        Relayout();
        Assert.That(ContentAt(0), Is.EqualTo("A2"), "replace");

        data.RemoveAt(0);                           // A2, B2, b, c, d -> B2, b, c, d
        Relayout();
        Assert.Multiple(() =>
        {
            Assert.That(ContentAt(0), Is.EqualTo("B2"), "remove shifts the rest down");
            Assert.That(gen.ContainerFromIndex(4), Is.Null, "count dropped to 4");
        });
    }

    private sealed class EvenOddSelector : DataTemplateSelector
    {
        public DataTemplate Even { get; init; }
        public DataTemplate Odd { get; init; }
        public override DataTemplate SelectTemplate(object item, AdamantiumComponent container)
            => (int)item % 2 == 0 ? Even : Odd;
    }

    [Test]
    public void ItemTemplateSelectorPicksPerItem()
    {
        var even = new DataTemplate(() => new TemplateResult { RootComponent = new Border() });
        var odd = new DataTemplate(() => new TemplateResult { RootComponent = new TextBlock() });

        var ic = new ItemsControl
        {
            ItemTemplateSelector = new EvenOddSelector { Even = even, Odd = odd },
            ItemsSource = new[] { 0, 1, 2, 3 }.Cast<object>().ToList()
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 500));
        ic.Arrange(new Rect(0, 0, 200, 500));

        var gen = ic.ItemContainerGenerator;
        Assert.Multiple(() =>
        {
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(0)).VisualChildren.OfType<Border>().Any(), Is.True, "even -> Border template");
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(1)).VisualChildren.OfType<TextBlock>().Any(), Is.True, "odd -> TextBlock template");
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(2)).VisualChildren.OfType<Border>().Any(), Is.True);
        });
    }

    // A non-virtualizing StackPanel host (a menu) stacks items by their OWN measured height, so a short "separator" takes
    // only its height instead of a uniform row cell. The uniform-cell (virtualized) path would report 3*30 = 90.
    [Test]
    public void NonVirtualizingStackPanel_StacksMixedHeightsIndividually()
    {
        var items = new object[] { new Border { Height = 30 }, new Border { Height = 8 }, new Border { Height = 30 } };
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new StackPanel { Orientation = Orientation.Vertical, IsVirtualizing = false }
            })
        };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 500));
        ic.Arrange(new Rect(0, 0, 200, 500));

        var scroll = (IScrollableContent)ic.ItemsHostPanel;
        Assert.That(scroll.Extent.Height, Is.EqualTo(68).Within(0.5),
            "mixed heights stacked individually (30+8+30), NOT a uniform 3*30 cell");
    }

    private sealed class MyContainer : ContentPresenter { }

    private sealed class CustomContainerItemsControl : ItemsControl
    {
        protected internal override bool IsItemItsOwnContainer(object item) => false;
        protected internal override IUIComponent GetContainerForItem(object item) => new MyContainer();
    }

    [Test]
    public void ContainerSeamLetsSubclassChooseContainerType()
    {
        var ic = new CustomContainerItemsControl { ItemsSource = new[] { "a", "b" } };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 500));
        ic.Arrange(new Rect(0, 0, 200, 500));

        var gen = ic.ItemContainerGenerator;
        Assert.Multiple(() =>
        {
            Assert.That(gen.ContainerFromIndex(0), Is.InstanceOf<MyContainer>(), "subclass container type is used by the generator");
            Assert.That(((MyContainer)gen.ContainerFromIndex(1)).Content, Is.EqualTo("b"), "base PrepareContainer still binds the item");
        });
    }

    [Test]
    public void ItemContainerStyleAppliesToEachContainer()
    {
        var style = new Style { Selector = new StyleSelector { Types = { typeof(ContentPresenter) } } };
        style.Setters.Add(new Setter("Width", "42"));

        var ic = new ItemsControl { ItemContainerStyle = style, ItemsSource = new[] { "a", "b", "c" } };
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 500));
        ic.Arrange(new Rect(0, 0, 200, 500));

        var gen = ic.ItemContainerGenerator;
        Assert.Multiple(() =>
        {
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(0)).Width, Is.EqualTo(42).Within(0.5));
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(2)).Width, Is.EqualTo(42).Within(0.5));
        });
    }

    private sealed class ItemVm
    {
        public string Name { get; init; }
    }

    private sealed class ListVm
    {
        public ObservableCollection<ItemVm> People { get; } = new();
    }

    [Test]
    public void ViewModelBoundItemsSourceAndItemTemplate()
    {
        var vm = new ListVm();
        vm.People.Add(new ItemVm { Name = "Alice" });
        vm.People.Add(new ItemVm { Name = "Bob" });

        var ic = new ItemsControl
        {
            DataContext = vm,
            ItemTemplate = new DataTemplate(() =>
            {
                var tb = new TextBlock();
                var r = new TemplateResult { RootComponent = tb };
                r.AddBinding(tb, "Text", new Binding("Name"));   // item template binds to ItemVm.Name
                return r;
            })
        };
        // ItemsSource bound to the view-model's collection (resolves against DataContext = vm).
        BindingEngine.SetBinding(ic, ItemsControl.ItemsSourceProperty, new Binding("People"));
        ic.Template = ItemsPresenterTemplate();
        ic.Measure(new Size<double>(200, 500));
        ic.Arrange(new Rect(0, 0, 200, 500));

        var gen = ic.ItemContainerGenerator;
        string NameAt(int i) => ((ContentPresenter)gen.ContainerFromIndex(i)).VisualChildren.OfType<TextBlock>().First().Text;

        Assert.Multiple(() =>
        {
            Assert.That(NameAt(0), Is.EqualTo("Alice"), "VM collection bound to ItemsSource, item template bound to item prop");
            Assert.That(NameAt(1), Is.EqualTo("Bob"));
        });

        // Mutating the VM's collection flows through to a new container after layout. The collection change invalidates
        // the PANEL (Revirtualize); re-measure it directly (the manager does this via MeasureDirty at runtime) - finer
        // measure propagation means re-measuring ic alone wouldn't re-cascade into the still-valid panel ancestors.
        vm.People.Add(new ItemVm { Name = "Carol" });
        var panel = ic.ItemsHostPanel;
        panel.Measure(new Size<double>(200, 500), true);
        panel.Arrange(new Rect(0, 0, 200, 500), true);
        Assert.That(NameAt(2), Is.EqualTo("Carol"), "VM collection add -> new container");
    }

    [Test]
    public void DirectMarkupItemsAreRealized()
    {
        // Items authored directly (no ItemsSource) — the [Content] / IContainer path.
        var ic = new ItemsControl();
        ((IContainer)ic).AddOrSetChildComponent("one");
        ((IContainer)ic).AddOrSetChildComponent("two");
        ic.Template = new ControlTemplate(() =>
        {
            var presenter = new ItemsPresenter();
            var result = new TemplateResult { RootComponent = presenter };
            result.RegisterName("PART_ItemsPresenter", presenter);
            return result;
        });
        ic.Measure(new Size<double>(500, 500));
        ic.Arrange(new Rect(0, 0, 500, 500));

        var gen = ic.ItemContainerGenerator;
        Assert.Multiple(() =>
        {
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(0)).Content, Is.EqualTo("one"));
            Assert.That(((ContentPresenter)gen.ContainerFromIndex(1)).Content, Is.EqualTo("two"));
            Assert.That(gen.ContainerFromIndex(2), Is.Null);
        });
    }

    // --- HierarchicalDataTemplate: a MenuItem root projects a tree; a PARENT node's generated container gets its own
    // items bound from the node's Children (HasItems true), a LEAF's stays empty. This is the menu / TreeView recursion. ---
    private sealed class TreeNode : ISeparatorItem
    {
        public string Title { get; init; }
        public bool IsSeparator { get; init; }
        public ObservableCollection<TreeNode> Children { get; } = [];
    }

    [Test]
    public void HierarchicalDataTemplate_SeparatorNode_BecomesSeparatorContainer()
    {
        var hdt = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new TextBlock() })
        {
            ItemsSource = new Binding { Path = new PropertyPath("Children") }
        };

        var items = new object[] { new TreeNode { Title = "Cut" }, new TreeNode { IsSeparator = true }, new TreeNode { Title = "Paste" } };
        var root = new MenuItem { ItemTemplate = hdt, ItemsSource = items };
        root.Template = ItemsPresenterTemplate();

        Assert.DoesNotThrow(() => { root.Measure(new Size<double>(300, 300)); root.Arrange(new Rect(0, 0, 300, 300)); },
            "realizing a menu that mixes MenuItem rows and a separator node must not throw");

        var gen = root.ItemContainerGenerator;
        Assert.Multiple(() =>
        {
            Assert.That(gen.ContainerFromIndex(0), Is.InstanceOf<MenuItem>(), "a normal node -> MenuItem");
            Assert.That(gen.ContainerFromIndex(1), Is.InstanceOf<Separator>(), "a separator node -> Separator");
            Assert.That(gen.ContainerFromIndex(2), Is.InstanceOf<MenuItem>());
        });
    }

    [Test]
    public void HierarchicalDataTemplate_ParentNodeContainer_GetsChildrenBound()
    {
        var parent = new TreeNode { Title = "Zoom" };
        parent.Children.Add(new TreeNode { Title = "50%" });
        parent.Children.Add(new TreeNode { Title = "200%" });
        var leaf = new TreeNode { Title = "Cut" };

        var hdt = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new TextBlock() })
        {
            ItemsSource = new Binding { Path = new PropertyPath("Children") }
        };

        var root = new MenuItem { ItemTemplate = hdt, ItemsSource = new[] { parent, leaf } };
        root.Template = ItemsPresenterTemplate();
        root.Measure(new Size<double>(300, 300));
        root.Arrange(new Rect(0, 0, 300, 300));

        var gen = root.ItemContainerGenerator;
        var parentContainer = gen.ContainerFromIndex(0) as MenuItem;
        var leafContainer = gen.ContainerFromIndex(1) as MenuItem;

        Assert.Multiple(() =>
        {
            Assert.That(parentContainer, Is.Not.Null, "parent node -> MenuItem container");
            Assert.That(leafContainer, Is.Not.Null, "leaf node -> MenuItem container");
            Assert.That(parentContainer?.DataContext, Is.SameAs(parent), "container bound to its node");
            Assert.That(parentContainer?.HasItems, Is.True, "parent's Children bound into the container's Items");
            Assert.That(parentContainer?.Items.Count, Is.EqualTo(2), "both child nodes present");
            Assert.That(leafContainer?.HasItems, Is.False, "leaf has no children");
        });
    }
}
