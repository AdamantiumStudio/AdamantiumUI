using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.DataGrid;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// The grid's chrome under each theme. A template that THROWS while it is being built is not an error anybody sees: the
/// control keeps whatever look it had, which for a fresh one is none - the header strip simply vanishes, separators and
/// all. That is exactly how a single unparsable attribute took every column header out, so every part the control drives
/// by name is asked for here, under both themes.
/// </summary>
[TestFixture]
public class DataGridThemePartsTests
{
    private FakeApp _app;
    private ThemeManager _themes;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        _themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = _themes;

        _themes.AddTheme(theme.Name, theme);
        _themes.SetTheme(theme);
    }

    private static T Built<T>(T control) where T : Adamantium.UI.Core.Controls.Control
    {
        TreeLoop.Of(control);
        control.ApplyCurrentTheme();
        TreeLoop.Of(control);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(control);
        TreeLoop.Flush(control);
        control.Measure(new Size<double>(400, 300));
        control.Arrange(new Rect(0, 0, 400, 300));
        return control;
    }

    private static Theme MacOs() => new Adamantium.UI.Themes.MacOsTheme.MacOs();

    private static Theme Fluent() => new Adamantium.UI.Themes.FluentTheme.Fluent();

    [Test]
    public void TheHeaderKeepsItsPartsUnderMacOs() => HeaderContract(MacOs());

    [Test]
    public void TheHeaderKeepsItsPartsUnderFluent() => HeaderContract(Fluent());

    private void HeaderContract(Theme theme)
    {
        Use(theme);
        var header = Built(new DataGridColumnHeader { Content = "Owner" });

        Assert.Multiple(() =>
        {
            Assert.That(header.Template, Is.Not.Null, "a template that threw leaves the header with none at all");
            Assert.That(header.GetTemplateChild("PART_ContentPresenter"), Is.Not.Null, "the caption");
            Assert.That(header.GetTemplateChild("SortGlyph"), Is.Not.Null, "the sort arrow");
            Assert.That(header.GetTemplateChild("PART_FilterButton"), Is.Not.Null, "the funnel");
            Assert.That(header.GetTemplateChild("PART_FilterPopup"), Is.Not.Null, "and its flyout");
        });
    }

    [Test]
    public void TheFunnelStaysInsideANarrowColumnUnderMacOs() => NarrowHeader(MacOs());

    [Test]
    public void TheFunnelStaysInsideANarrowColumnUnderFluent() => NarrowHeader(Fluent());

    // Squeeze the column and the caption gives way first, but the arrow and the funnel keep their size - so they have to
    // be CUT at the separator rather than left hanging over the next column.
    private void NarrowHeader(Theme theme)
    {
        Use(theme);
        var header = Built(new DataGridColumnHeader { Content = "Unit Price", CanFilter = true });

        header.Measure(new Size<double>(36, 26), force: true);
        header.Arrange(new Rect(0, 0, 36, 26));

        var funnel = (IUIComponent)header.GetTemplateChild("PART_FilterButton");
        var left = funnel.WorldTransform.TranslationVector.X;

        Assert.Multiple(() =>
        {
            Assert.That(header.ClipToBounds, Is.True, "the header cuts what does not fit");
            Assert.That(left + funnel.RenderSize.Width, Is.LessThanOrEqualTo(36 + 0.5),
                $"the funnel starts at {left} and must end inside the column");
        });
    }

    [Test]
    public void TheCellKeepsItsPartsUnderMacOs() => CellContract(MacOs());

    [Test]
    public void TheCellKeepsItsPartsUnderFluent() => CellContract(Fluent());

    private void CellContract(Theme theme)
    {
        Use(theme);
        var cell = Built(new DataGridCell { Content = "value" });

        Assert.Multiple(() =>
        {
            Assert.That(cell.Template, Is.Not.Null);
            Assert.That(cell.GetTemplateChild("PART_ContentPresenter"), Is.Not.Null);
            Assert.That(cell.GetTemplateChild("PART_Expander"), Is.Not.Null, "the strip that opens a branch");
        });
    }

    private sealed class Item
    {
        public string Name { get; set; }
    }

    [Test]
    public void TheFilterFlyoutComesUpFilledUnderMacOs() => FilledFlyout(MacOs());

    [Test]
    public void TheFilterFlyoutComesUpFilledUnderFluent() => FilledFlyout(Fluent());

    // The editor lives in the popup's DEFERRED content, which does not exist until the popup is first opened. Looked up
    // in the header's own template it is simply not there, and the flyout comes up blank: no values to tick and no
    // operator chosen. Opening has to be what finds it.
    private void FilledFlyout(Theme theme)
    {
        Use(theme);

        var column = new DataGridTextColumn { Binding = new Binding("Name"), Width = new GridLength(120) };
        var grid = new TreeDataGrid();
        grid.Columns.Add(column);
        grid.ItemsSource = new[] { new Item { Name = "one" }, new Item { Name = "two" }, new Item { Name = "one" } };
        Built(grid);

        var header = FirstHeader(grid);
        Assert.That(header, Is.Not.Null, "the strip built its headers");

        var view = header.OpenFilter();

        Assert.Multiple(() =>
        {
            Assert.That(view, Is.Not.Null, "the flyout's editor was found once the content was built");
            Assert.That(view.Column, Is.SameAs(column), "and it knows which column it is for");
            Assert.That(view.Values.Count, Is.EqualTo(2), "two distinct values, the duplicate counted once");
            Assert.That(((DropDown)view.GetTemplateChild("PART_FirstOperator")).SelectedIndex, Is.EqualTo(0),
                "the operator comes up chosen, not blank");
            Assert.That(((ListBox)view.GetTemplateChild("PART_Values")).ItemsSource, Is.SameAs(view.Values));
            // The flyout was measured EMPTY - the editor can only be found once the popup built it - so filling it has
            // to ask for another pass, or the first open shows the form it was measured with and only the second works.
            Assert.That(view.IsMeasureValid, Is.False, "filling the form asks for a fresh layout");
        });
    }

    // The empty row stands wherever it is asked for, and stays empty: with adding off it is a placeholder - no hint, and
    // nothing to type into; adding on, it says what it is for and takes a record.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheEmptyRowIsAPlaceholder_UnlessRowsMayBeAdded(string name)
    {
        Use(name switch
        {
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            "MacOs" => MacOs(),
            _ => Fluent()
        });
        var grid = new TreeDataGrid { ShowEmptyRow = true, EmptyRowHint = "Add a record" };
        grid.Columns.Add(new DataGridTextColumn { Binding = new Binding("Name") });
        grid.ItemsSource = new[] { new Item { Name = "one" } };
        Built(grid);
        var band = (IUIComponent)grid.GetTemplateChild("PART_EmptyRowBand");
        var row = (DataGridEmptyRowPresenter)grid.GetTemplateChild("PART_EmptyRow");
        var placeholderShown = band.Visibility;
        var placeholderSays = row.CellAt(0).Content;
        var placeholderTakes = row.Begin(0);

        grid.CanUserAddRows = true;
        Built(grid);

        Assert.Multiple(() =>
        {
            Assert.That(placeholderShown, Is.EqualTo(Visibility.Visible), "the row stands with adding off");
            Assert.That(placeholderSays, Is.EqualTo(string.Empty), "empty, with no hint");
            Assert.That(placeholderTakes, Is.False, "and nothing is typed into it");
            Assert.That(row.CellAt(0).Content, Is.EqualTo("Add a record"), "adding on, it says what it is for");
            Assert.That(row.Begin(0), Is.True, "and takes a record");
        });
    }

    private static DataGridColumnHeader FirstHeader(TreeDataGrid grid)
    {
        if (grid.GetTemplateChild("PART_Headers") is not IUIComponent strip) return null;
        foreach (var child in strip.VisualChildren)
        {
            if (child is DataGridColumnHeader header) return header;
        }

        return null;
    }

    // A long value list virtualizes: it builds for its VIEWPORT, not for the twelve thousand values a column can hold.
    // It also arranges a couple of buffer rows outside that viewport - normal, and trimmed by the scroll area's clip -
    // so the list's own box has to clip, which is what keeps a buffer row off the form around it.
    [Test]
    public void TheValueListBuildsForItsViewport()
    {
        Use(MacOs());

        var column = new DataGridTextColumn { Binding = new Binding("Name"), Width = new GridLength(120) };
        var grid = new TreeDataGrid();
        grid.Columns.Add(column);
        var items = new Item[200];
        for (var i = 0; i < items.Length; i++) items[i] = new Item { Name = $"P-{i:D5}" };
        grid.ItemsSource = items;
        Built(grid);

        var view = FirstHeader(grid).OpenFilter();
        view.Measure(new Size<double>(260, 460));
        view.Arrange(new Rect(0, 0, 260, 460));

        var list = (ListBox)view.GetTemplateChild("PART_Values");
        var listTop = ((IUIComponent)list).WorldTransform.TranslationVector.Y;
        var listBottom = listTop + list.ActualHeight;

        var realized = 0;
        double lowest = 0;
        foreach (var index in list.ItemContainerGenerator.RealizedIndices)
        {
            realized++;
            if (list.ItemContainerGenerator.ContainerFromIndex(index) is IUIComponent container)
                lowest = System.Math.Max(lowest, container.WorldTransform.TranslationVector.Y);
        }

        TestContext.WriteLine($"list {listTop}..{listBottom} height={list.ActualHeight} realized={realized} lowest={lowest}");

        Assert.Multiple(() =>
        {
            Assert.That(realized, Is.LessThan(40), "the list virtualizes - the viewport is what it builds for");
            Assert.That(lowest, Is.GreaterThan(listBottom),
                "there ARE rows outside the viewport; the clip below is what keeps them off the form");
            Assert.That(list.ClipToBounds, Is.True, "so the list clips");
        });
    }

    [Test]
    public void ASelectedCellIsWashedNotFilledUnderMacOs() => SelectionWash(MacOs());

    [Test]
    public void ASelectedCellIsWashedNotFilledUnderFluent() => SelectionWash(Fluent());

    // A grid cell holds controls, not just text: a check box painted in the accent disappears into a selection painted
    // in the same accent. So the selection is TRANSLUCENT - and an invented palette key would resolve to nothing at all,
    // silently, which is the other half of what this guards.
    private void SelectionWash(Theme theme)
    {
        Use(theme);
        var cell = Built(new DataGridCell { Content = "value" });
        cell.IsSelected = true;

        var border = (Adamantium.UI.Controls.Decorators.Border)cell.GetTemplateChild("CellBorder");

        Assert.That(border.Background, Is.InstanceOf<Adamantium.UI.Core.Media.SolidColorBrush>(),
            "the selection brush resolved - a missing key paints nothing and says nothing");
        Assert.That(((Adamantium.UI.Core.Media.SolidColorBrush)border.Background).Color.A, Is.LessThan(255),
            "and it is a wash, so what is in the cell stays visible through it");
    }

    // Columns wider than the viewport have to BE scrollable: the extent the scroller sees must be the columns' width,
    // not the width it handed the rows - otherwise there is nothing to scroll and no bar to scroll it with.
    [Test]
    public void ColumnsWiderThanTheViewportScrollSideways()
    {
        Use(MacOs());

        var grid = new TreeDataGrid();
        for (var i = 0; i < 8; i++)
            grid.Columns.Add(new DataGridTextColumn { Header = $"C{i}", Binding = new Binding("Name"), Width = new GridLength(150) });
        grid.ItemsSource = new[] { new Item { Name = "one" }, new Item { Name = "two" } };

        TreeLoop.Of(grid);

        grid.ApplyCurrentTheme();
        TreeLoop.Of(grid);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(grid);
        TreeLoop.Flush(grid);
        grid.Measure(new Size<double>(600, 300));
        grid.Arrange(new Rect(0, 0, 600, 300));

        var scroll = (ScrollViewer)grid.GetTemplateChild("PART_ScrollHost");
        var row = (IMeasurableComponent)grid.ItemContainerGenerator.ContainerFromIndex(0);
        var panel = (IMeasurableComponent)grid.ItemsHostPanel;
        TestContext.WriteLine($"columns={grid.ColumnsWidth} extent={scroll.ExtentSize} viewport={scroll.ViewportSize} " +
                              $"row={row?.DesiredSize} panel={panel?.DesiredSize}");

        Assert.Multiple(() =>
        {
            Assert.That(grid.ColumnsWidth, Is.EqualTo(1200).Within(1), "eight fixed columns keep their width");
            Assert.That(scroll.ExtentSize.Width, Is.GreaterThan(scroll.ViewportSize.Width),
                "the scroller knows the content is wider than the window onto it");
        });

        // ...and once it IS scrolled, a header has to stand over its own column. The rows are moved by the scroller
        // translating their whole panel; the header strip is outside it and moves itself - two mechanisms for one
        // number, and applying that number twice on one side is exactly how they came apart.
        scroll.SetScrollOffset(new Vector2<double>(300, 0));

        // The strip's own invalidation is drained by the LayoutManager in the app; here the valid Border above it would
        // short-circuit the walk, so the chain is dirtied by hand - as everywhere else these tests re-lay a subtree.
        var header = FirstHeader(grid);
        for (IUIComponent node = header; node != null; node = node.VisualParent)
            (node as IMeasurableComponent)?.InvalidateMeasure();

        grid.Measure(new Size<double>(600, 300), force: true);
        grid.Arrange(new Rect(0, 0, 600, 300));
        var scrolledRow = (IUIComponent)grid.ItemContainerGenerator.ContainerFromIndex(0);
        Assert.That(scrolledRow.RenderSize.Width, Is.EqualTo(1200).Within(1),
            "a row is as wide as the COLUMNS - it paints the stripe and the selection, and a row cut at the window "
            + "leaves both short of the last column");

        IUIComponent cell = null;
        foreach (var child in scrolledRow.VisualChildren)
        {
            if (child is DataGridCell c && c.ColumnIndex == header.ColumnIndex) cell = c;
        }

        var headerX = ((IUIComponent)header).WorldTransform.TranslationVector.X;
        var cellX = cell.WorldTransform.TranslationVector.X;

        TestContext.WriteLine($"scrolled: offset={grid.HorizontalOffset} scroll={scroll.ScrollOffset.X} " +
                              $"headerWorld={headerX} cellWorld={cellX} " +
                              $"headerLocal={((IUIComponent)header).Bounds.X} cellLocal={cell.Bounds.X}");

        Assert.Multiple(() =>
        {
            Assert.That(grid.HorizontalOffset, Is.EqualTo(300).Within(1), "the grid follows its scroller");
            Assert.That(((IUIComponent)header).Bounds.X, Is.EqualTo(-300).Within(1),
                "the header strip is outside the scroller, so it carries the offset itself");
            Assert.That(cell.Bounds.X, Is.EqualTo(0).Within(1),
                "and a cell does NOT - the scroller already moved the whole rows panel, and shifting here too moved the "
                + "cells at twice their headers' speed");
        });
    }

    // Graphite's vertical bar takes a strip of its own beside the rows: the header and the totals end where the rows are
    // seen, not over the bar, and a star column fills what is left - the last one ends at the bar, not under it.
    [Test]
    public void UnderGraphite_TheStripsAndTheColumnsEndWhereTheRowsAreSeen()
    {
        Use(new Adamantium.UI.Themes.GraphiteTheme.Graphite());

        var grid = new TreeDataGrid();
        grid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new Binding("Name"), Width = new GridLength(1, GridUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Last", Binding = new Binding("Name"), Width = new GridLength(100) });
        grid.ItemsSource = Enumerable.Range(0, 100).Select(i => new Item { Name = $"row {i}" }).ToArray();
        grid.Width = 400;
        grid.Height = 200;
        var window = new Window { Width = 600, Height = 400, Content = grid };
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        for (var i = 0; i < 6; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(grid);
        }

        var scroll = (ScrollViewer)grid.GetTemplateChild("PART_ScrollHost");
        var headers = (IUIComponent)grid.GetTemplateChild("PART_Headers");
        var seen = scroll.ViewportSize.Width;

        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.LessThan(scroll.RenderSize.Width), "the bar shows, beside the rows");
            Assert.That(headers.RenderSize.Width, Is.EqualTo(seen).Within(0.5), "the header ends where the rows do");
            Assert.That(grid.ColumnsWidth, Is.EqualTo(seen).Within(0.5), "the columns give the bar its strip");
        });
    }

    // Pulled sideways past its first column on the rubber band - the middle button drags any scroll area - the rows give
    // way; the header strip, outside the scroller, has to give way with them, or it stands over the wrong cells.
    [Test]
    public void AHeaderFollowsItsRowsPastTheEnd()
    {
        Use(MacOs());

        var grid = new TreeDataGrid();
        for (var i = 0; i < 8; i++)
            grid.Columns.Add(new DataGridTextColumn { Header = $"C{i}", Binding = new Binding("Name"), Width = new GridLength(150) });
        grid.ItemsSource = new[] { new Item { Name = "one" }, new Item { Name = "two" } };
        grid.Width = 600;
        grid.Height = 300;

        // In a window of its own: the pointer reads where it is through it.
        var window = new Window { Width = 600, Height = 300, Content = grid };
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        for (var i = 0; i < 4; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(grid);
        }

        var scroll = (ScrollViewer)grid.GetTemplateChild("PART_ScrollHost");
        var presenter = (ScrollContentPresenter)scroll.GetTemplateChild("PART_ScrollContentPresenter");
        var held = Adamantium.UI.Core.Input.InputModifiers.MiddleMouseButton;
        var mouse = TreeLoop.Context.Pointers.MousePointer;
        try
        {
            mouse.ScreenPosition = new PixelPoint(100, 100);
            presenter.RaiseEvent(new Adamantium.UI.Core.Input.PointerPressedEventArgs(mouse,
                Adamantium.UI.Core.Input.MouseButtons.Middle, held, 1000)
            {
                RoutedEvent = Adamantium.UI.Core.Input.PointerEvents.PointerPressedEvent,
                Properties = Adamantium.UI.Core.Input.PointerPointProperties.FromMouse(held)
            });
            for (var i = 1; i <= 5; i++)
            {
                mouse.ScreenPosition = new PixelPoint(100 + i * 30, 100);
                presenter.RaiseEvent(new Adamantium.UI.Core.Input.PointerEventArgs(mouse, held, 1000 + (uint)i * 10)
                {
                    RoutedEvent = Adamantium.UI.Core.Input.PointerEvents.PointerMovedEvent,
                    Properties = Adamantium.UI.Core.Input.PointerPointProperties.FromMouse(held)
                });
            }

            var header = FirstHeader(grid);
            for (IUIComponent node = header; node != null; node = node.VisualParent)
                (node as IMeasurableComponent)?.InvalidateMeasure();
            for (var i = 0; i < 3; i++) Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

            var row = (IUIComponent)grid.ItemContainerGenerator.ContainerFromIndex(0);
            IUIComponent cell = null;
            foreach (var child in row.VisualChildren)
            {
                if (child is DataGridCell c && c.ColumnIndex == header.ColumnIndex) cell = c;
            }

            Assert.Multiple(() =>
            {
                Assert.That(scroll.ScrollOffset.X, Is.EqualTo(0), "the offset itself at the end");
                Assert.That(scroll.OverscrollOffset.X, Is.LessThan(0), "the rows pulled past it");
                Assert.That(grid.HorizontalOffset, Is.EqualTo(scroll.OverscrollOffset.X).Within(1e-9),
                    "the grid follows where its rows are shown");
                Assert.That(((IUIComponent)header).WorldTransform.TranslationVector.X,
                    Is.EqualTo(cell.WorldTransform.TranslationVector.X).Within(1), "the header over its own cell");
            });

            scroll.IsMiddleButtonPanEnabled = false;
            Assert.That(presenter.IsMiddleButtonPanEnabled, Is.False, "the viewer's switch reaches its presenter");
        }
        finally
        {
            mouse.Capture(null);
            mouse.ScreenPosition = default;
        }
    }

    [Test]
    public void HeadersCollapsedTheRowsStartAtTheTopUnderMacOs() => NoHeaders(MacOs());

    [Test]
    public void HeadersCollapsedTheRowsStartAtTheTopUnderFluent() => NoHeaders(Fluent());

    [Test]
    public void HeadersCollapsedTheRowsStartAtTheTopUnderGraphite() =>
        NoHeaders(new Adamantium.UI.Themes.GraphiteTheme.Graphite());

    private void NoHeaders(Theme theme)
    {
        Use(theme);
        var grid = new TreeDataGrid { HeadersVisibility = Visibility.Collapsed };
        grid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new Binding("Name") });
        grid.ItemsSource = new[] { new Item { Name = "one" } };
        Built(grid);

        var strip = (IUIComponent)grid.GetTemplateChild("PART_Headers");
        var row = (IUIComponent)grid.ItemContainerGenerator.ContainerFromIndex(0);
        var gridTop = ((IUIComponent)grid).WorldTransform.TranslationVector.Y;

        Assert.Multiple(() =>
        {
            Assert.That(((IUIComponent)strip.VisualParent).Visibility, Is.EqualTo(Visibility.Collapsed),
                "the header band goes");
            Assert.That(row.WorldTransform.TranslationVector.Y - gridTop, Is.LessThan(4),
                "and the first row stands where it stood");
        });
    }

    // A template column sized to its cells, beside one taking the rest: the second starts where the first's widest cell
    // ends.
    [Test]
    public void AnAutoTemplateColumnIsAsWideAsItsCells()
    {
        Use(Fluent());
        var grid = new TreeDataGrid { Width = 400 };
        grid.Columns.Add(new DataGridTemplateColumn
        {
            Header = "Name",
            Width = GridLength.Auto,
            CellTemplate = new Adamantium.UI.Core.Templates.DataTemplate(() =>
            {
                var text = new Adamantium.UI.Controls.Text.TextBlock { MarginRight = 16 };
                text.SetBinding("Text", new Binding("Name"));
                return new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = text };
            })
        });
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Value", Binding = new Binding("Name"), Width = new GridLength(1, GridUnitType.Star)
        });
        var item = new NamedItem { Name = "a" };
        grid.ItemsSource = new[] { item };
        var window = new Window { Width = 400, Height = 300, Content = grid };
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        Settle(window);
        var before = grid.Columns[0].ActualWidth;

        // Its cell's text grows after the grid was laid out - a binding applied a frame later - and the layout manager
        // re-measures only the text, with what it was given last, going up only as far as desired sizes change.
        item.Name = "a much longer name";
        TreeLoop.Flush(grid);
        for (var pass = 0; pass < 4; pass++)
            Adamantium.UI.Core.LayoutManager.For(window).ExecuteLayoutPass();

        var row = (IUIComponent)grid.ItemContainerGenerator.ContainerFromIndex(0);
        var cells = row.VisualChildren.OfType<DataGridCell>().OrderBy(cell => cell.ColumnIndex).ToList();
        var strip = (IUIComponent)grid.GetTemplateChild("PART_Headers");
        var valueHeader = strip.VisualChildren.OfType<DataGridColumnHeader>().Single(header => header.ColumnIndex == 1);
        TestContext.WriteLine($"auto column {before} -> {grid.Columns[0].ActualWidth}, cells {cells[0].RenderSize.Width} at " +
                              $"{cells[0].Bounds.X}, {cells[1].RenderSize.Width} at {cells[1].Bounds.X}, header at " +
                              $"{valueHeader.Bounds.X}, value measured at {cells[1].PreviousMeasureConstraint?.Width}");
        Assert.Multiple(() =>
        {
            Assert.That(grid.Columns[0].ActualWidth, Is.GreaterThan(before + 40), "the Auto column takes its widest cell");
            Assert.That(cells[0].RenderSize.Width, Is.EqualTo(grid.Columns[0].ActualWidth).Within(0.5),
                "and its cell is laid out at it");
            Assert.That(cells[1].Bounds.X, Is.EqualTo(grid.Columns[0].ActualWidth).Within(0.5),
                "the next column's cell starts after it");
            Assert.That(valueHeader.Bounds.X, Is.EqualTo(cells[1].Bounds.X).Within(0.5), "and its header over it");
            Assert.That(cells[1].PreviousMeasureConstraint?.Width, Is.EqualTo(cells[1].RenderSize.Width).Within(0.5),
                "measured, as text is trimmed, at the narrower width it is laid out at");
        });
    }

    // Rows come after the grid was laid out - a debugger's members, read as the card shows - and the layout manager
    // measures them on their own, at the widths the grid had: once the grid takes the wider Auto column, they are
    // measured again and seated at it.
    [Test]
    public void RowsArrivingLaterAreSeatedAtTheWidthsTheyGrewTheColumnTo()
    {
        Use(Fluent());
        var grid = new TreeDataGrid { Width = 400, HeadersVisibility = Visibility.Collapsed };
        grid.Columns.Add(new DataGridTemplateColumn
        {
            Width = GridLength.Auto,
            CellTemplate = new Adamantium.UI.Core.Templates.DataTemplate(() =>
            {
                var text = new Adamantium.UI.Controls.Text.TextBlock { MarginRight = 16 };
                text.SetBinding("Text", new Binding("Name"));
                return new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = text };
            })
        });
        grid.Columns.Add(new DataGridTextColumn { Binding = new Binding("Name"), Width = new GridLength(1, GridUnitType.Star) });
        var items = new Adamantium.Core.Collections.TrackingCollection<Item>();
        grid.ItemsSource = items;
        var window = new Window { Width = 400, Height = 300, Content = grid };
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        Settle(window);

        foreach (var name in new[] { "_radius", "_period", "a much longer name", "uid" })
            items.Add(new Item { Name = name });
        for (var pass = 0; pass < 6; pass++)
        {
            TreeLoop.Flush(grid);
            Adamantium.UI.Core.LayoutManager.For(window).ExecuteLayoutPass();
        }

        var row = (IUIComponent)grid.ItemContainerGenerator.ContainerFromIndex(0);
        var cells = row.VisualChildren.OfType<DataGridCell>().OrderBy(cell => cell.ColumnIndex).ToList();
        TestContext.WriteLine($"auto column {grid.Columns[0].ActualWidth}, cells {cells[0].RenderSize.Width} at " +
                              $"{cells[0].Bounds.X}, {cells[1].RenderSize.Width} at {cells[1].Bounds.X}");
        Assert.Multiple(() =>
        {
            Assert.That(grid.Columns[0].ActualWidth, Is.GreaterThan(100), "the Auto column takes its widest cell");
            Assert.That(cells[0].RenderSize.Width, Is.EqualTo(grid.Columns[0].ActualWidth).Within(0.5));
            Assert.That(cells[1].Bounds.X, Is.EqualTo(grid.Columns[0].ActualWidth).Within(0.5));
        });
    }

    // The strip for a new record shows a hint in its first cell: no record's value, so no width for an Auto column.
    [Test]
    public void TheEmptyRowHintDoesNotWidenAnAutoColumn()
    {
        Use(Fluent());
        var grid = new TreeDataGrid
        {
            Width = 400, ShowEmptyRow = true, CanUserAddRows = true, EmptyRowHint = "Add a record with a very long hint"
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Id", Binding = new Binding("Name"), Width = GridLength.Auto });
        grid.Columns.Add(new DataGridTextColumn { Header = "Value", Binding = new Binding("Name"), Width = new GridLength(1, GridUnitType.Star) });
        grid.ItemsSource = new Adamantium.Core.Collections.TrackingCollection<Item> { new Item { Name = "7" } };
        var window = new Window { Width = 400, Height = 300, Content = grid };
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        Settle(window);
        for (var pass = 0; pass < 4; pass++)
            Adamantium.UI.Core.LayoutManager.For(window).ExecuteLayoutPass();

        TestContext.WriteLine($"auto column {grid.Columns[0].ActualWidth}");
        Assert.That(grid.Columns[0].ActualWidth, Is.LessThan(100), "as wide as its values and its header, not the hint");
    }

    // The grid's border and the chooser's rail are beside the rows: star columns share what is left, and nothing scrolls.
    [Test]
    public void StarColumnsFillWhatTheRowsAreSeenIn([Values] bool hasRail)
    {
        Use(Fluent());
        var grid = new TreeDataGrid { Width = 400, CanUserChooseColumns = hasRail };
        for (var i = 0; i < 3; i++)
            grid.Columns.Add(new DataGridTextColumn { Binding = new Binding("Name"), Width = new GridLength(1, GridUnitType.Star) });
        grid.ItemsSource = new[] { new Item { Name = "one" } };
        var window = new Window { Width = 400, Height = 300, Content = grid };
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        Settle(window);
        for (var pass = 0; pass < 4; pass++)
            Adamantium.UI.Core.LayoutManager.For(window).ExecuteLayoutPass();

        var scroll = (ScrollViewer)grid.GetTemplateChild("PART_ScrollHost");
        Assert.Multiple(() =>
        {
            Assert.That(scroll.ViewportSize.Width, Is.EqualTo(hasRail ? 376 : 398));
            Assert.That(grid.Columns.Sum(column => column.ActualWidth), Is.EqualTo(scroll.ViewportSize.Width).Within(0.01));
            Assert.That(scroll.ExtentSize.Width, Is.LessThanOrEqualTo(scroll.ViewportSize.Width + 0.01));
        });
    }

    // Held under its widest by MaxWidth, an Auto column cuts its text: the text is measured at the column's width, where
    // it is trimmed, not unbounded.
    [Test]
    public void AnAutoColumnHeldByMaxWidthTrimsItsText()
    {
        Use(Fluent());
        var grid = new TreeDataGrid { Width = 400 };
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Name", Binding = new Binding("Name"), Width = GridLength.Auto, MaxWidth = 80
        });
        grid.ItemsSource = new[] { new Item { Name = "a much longer name than eighty pixels" } };
        var window = new Window { Width = 400, Height = 300, Content = grid };
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        Settle(window);

        var row = (IUIComponent)grid.ItemContainerGenerator.ContainerFromIndex(0);
        var cell = row.VisualChildren.OfType<DataGridCell>().Single();
        var presenter = (Adamantium.UI.Core.Controls.MeasurableUIComponent)cell.GetTemplateChild("PART_ContentPresenter");
        TestContext.WriteLine($"column {grid.Columns[0].ActualWidth}, content measured at {presenter.PreviousMeasureConstraint?.Width}");
        Assert.That(presenter.PreviousMeasureConstraint?.Width, Is.LessThanOrEqualTo(80), "measured at most as wide as the column");
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Flush(window);
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }
    }

    private sealed class NamedItem : System.ComponentModel.INotifyPropertyChanged
    {
        private string _name;

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Name)));
            }
        }
    }

    [Test]
    public void AChangedCellIsWashedLighterThanASelectedOneUnderMacOs() => ChangedWash(MacOs());

    [Test]
    public void AChangedCellIsWashedLighterThanASelectedOneUnderFluent() => ChangedWash(Fluent());

    [Test]
    public void AChangedCellIsWashedLighterThanASelectedOneUnderGraphite() =>
        ChangedWash(new Adamantium.UI.Themes.GraphiteTheme.Graphite());

    // A value changed since the step before - a debugger's - washes its whole cell in the accent, lighter than the
    // selection, so it never reads as selected; selected as well, it reads as selected.
    private void ChangedWash(Theme theme)
    {
        Use(theme);
        var changed = Built(new DataGridCell { Content = "value", State = "Changed" });
        var border = (Adamantium.UI.Controls.Decorators.Border)changed.GetTemplateChild("CellBorder");
        var wash = border.Background as Adamantium.UI.Core.Media.SolidColorBrush;
        var both = Built(new DataGridCell { Content = "value", State = "Changed", IsSelected = true });
        var selected = ((Adamantium.UI.Controls.Decorators.Border)both.GetTemplateChild("CellBorder")).Background
            as Adamantium.UI.Core.Media.SolidColorBrush;

        Assert.Multiple(() =>
        {
            Assert.That(wash, Is.SameAs(_themes.CurrentTheme.AccentFillColorChanged), "the theme's changed wash");
            Assert.That(wash.Color.A, Is.LessThan(selected.Color.A), "lighter than the selection");
            Assert.That(selected, Is.SameAs(_themes.CurrentTheme.AccentFillColorSelection), "the selection wins over it");
        });
    }

    [Test]
    public void AReadOnlyCellLooksReadOnlyUnderMacOs() => ReadOnlyLooksIt(MacOs());

    [Test]
    public void AReadOnlyCellLooksReadOnlyUnderFluent() => ReadOnlyLooksIt(Fluent());

    // A cell nobody can edit has to SAY so - otherwise the only way to find out is to double-click every column and see
    // which ones do nothing.
    private void ReadOnlyLooksIt(Theme theme)
    {
        Use(theme);

        var editable = Built(new DataGridCell { Content = "value" });
        var ordinary = ((ContentPresenter)editable.GetTemplateChild("PART_ContentPresenter")).Foreground;

        var locked = Built(new DataGridCell { Content = "value", IsReadOnly = true });
        var dimmed = ((ContentPresenter)locked.GetTemplateChild("PART_ContentPresenter")).Foreground;

        Assert.That(dimmed, Is.Not.Null);
        Assert.That(dimmed, Is.Not.EqualTo(ordinary), "read-only reads differently from the rest");
    }

    [Test]
    public void TheFilterViewKeepsItsPartsUnderMacOs() => FilterContract(MacOs());

    [Test]
    public void TheFilterViewKeepsItsPartsUnderFluent() => FilterContract(Fluent());

    // Every one of these is driven BY NAME from code: a missing part is a button that silently does nothing.
    private void FilterContract(Theme theme)
    {
        Use(theme);
        var view = Built(new DataGridFilterView());

        Assert.Multiple(() =>
        {
            Assert.That(view.Template, Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_SelectAll"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_Values"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_FirstOperator"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_FirstValue"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_FirstMatchCase"), Is.Not.Null, "aA on the first condition");
            Assert.That(view.GetTemplateChild("PART_Logic"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_SecondOperator"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_SecondValue"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_SecondMatchCase"), Is.Not.Null, "and on the second");
            Assert.That(view.GetTemplateChild("PART_Apply"), Is.Not.Null);
            Assert.That(view.GetTemplateChild("PART_Clear"), Is.Not.Null);
        });
    }
}
