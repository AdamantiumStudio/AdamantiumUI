using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Core.Commands;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Converters;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.Localization;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Themes.Localization;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>The inspector's own logic: what a row reads, what it writes, what refuses, and how the two halves share one
/// width. Everything here is asked of the CONTROL, not of a theme.
/// <para>Every value in it travels through a REAL binding - there is no member-name shortcut to test, because there is
/// none in the control.</para></summary>
[TestFixture]
public class PropertyGridTests
{
    [TearDown]
    public void BackToBaseLanguage() => Languages.Current = null;

    private sealed class Target : INotifyPropertyChanged
    {
        private string _name = "entity";
        private double _scale = 1.5;
        private bool _isEnabled;

        public string Name
        {
            get => _name;
            set { _name = value; Raise(nameof(Name)); }
        }

        public double Scale
        {
            get => _scale;
            set { _scale = value; Raise(nameof(Scale)); }
        }

        public bool IsEnabled
        {
            get => _isEnabled;
            set { _isEnabled = value; Raise(nameof(IsEnabled)); }
        }

        public Visibility Visibility { get; set; } = Visibility.Visible;

        public int Locked { get; set; } = 7;

        private Color _tint = Colors.CornflowerBlue;

        public Color Tint
        {
            get => _tint;
            set { _tint = value; Raise(nameof(Tint)); }
        }

        /// <summary>A brush the line paints INTO. Get-only on purpose: the property is never written, which is the
        /// whole claim - and a setter would let a test pass that had quietly replaced it.</summary>
        public Brush Fill { get; set; } =new SolidColorBrush(Colors.Tomato);

        public Brush Frozen { get; set; } = Snapshot(new SolidColorBrush(Colors.Tomato));

        private static Brush Snapshot(Brush brush)
        {
            brush.ForRendering();
            return brush.Snapshot;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public int Listeners => PropertyChanged?.GetInvocationList().Length ?? 0;

        private void Raise(string property) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    public sealed class Model
    {
        public string[] Materials { get; init; }
    }

    private sealed class Doubling : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is double number ? number * 2 : value;

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is double number ? number / 2 : value;
    }

    // The grid is templated by a theme in the application; here it gets the one part it drives by name, so the logic can
    // be asked about without dragging a theme in.
    private static PropertyGrid Built(params PropertySection[] sections)
    {
        var grid = new PropertyGrid { Template = Chrome() };
        foreach (var section in sections) grid.Sections.Add(section);

        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));
        return grid;
    }

    private static Adamantium.UI.Core.Templates.ControlTemplate Chrome() =>
        new(() =>
        {
            var host = new Adamantium.UI.Controls.Panels.StackPanel();
            var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = host };
            result.RegisterName("PART_Sections", host);
            return result;
        });

    private static PropertySection Section(object target, params PropertyDefinition[] properties)
    {
        var section = new PropertySection { Header = "Transform", Target = target, IsExpanded = true };
        foreach (var property in properties) section.Properties.Add(property);
        return section;
    }

    // Rows are templated by a theme in the application. A test that asks about the EDITOR has to give them one, because
    // the editor is built by the value presenter and a row with no parts has nowhere to build it. Only the one part the
    // question needs - the rest of the row is chrome.
    private static void TemplateRows(PropertyGrid grid)
    {
        var chrome = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
        {
            var host = new ContentPresenter();
            var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = host };
            result.RegisterName("PART_Value", host);
            return result;
        });

        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;
            foreach (var child in host.VisualChildren)
            {
                if (child is not PropertyRow row) continue;

                row.Template = chrome;
                // The row's OWN pass, not the grid's: the editor is built by the presenter during measure and picked up
                // in arrange, and a grid that has already settled will not walk down to a child again.
                row.Measure(new Size<double>(400, 40), force: true);
                row.Arrange(new Rect(0, 0, 400, 40));
            }
        }
    }

    private static PropertyRow RowOf(PropertyGrid grid, PropertyDefinition definition)
    {
        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;
            foreach (var child in host.VisualChildren)
            {
                if (child is PropertyRow row && Shows(row, definition)) return row;
            }
        }

        return null;
    }

    // A row shows a line written in the inspector, or an item's copy of one.
    private static bool Shows(PropertyRow row, PropertyDefinition definition) =>
        ReferenceEquals(row.Definition, definition) || ReferenceEquals(row.Definition?.AsWritten, definition);

    [Test]
    public void RowsReadTheirValueThroughTheirBinding()
    {
        var target = new Target();
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = Built(Section(target, name, scale));

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, name)?.Value, Is.EqualTo("entity"));
            Assert.That(RowOf(grid, scale)?.Value, Is.EqualTo(1.5));
        });
    }

    // Automation finds a row whatever the language says: by the id written on its line, else by the path it is bound by.
    [Test]
    public void ARowsAutomationId_IsItsLinesOwn_ElseThePathItIsBoundBy()
    {
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        AutomationProperties.SetAutomationId(scale, "Size");
        var grid = Built(Section(new Target(), name, scale));

        name.Header = "Имя";

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, name).GetAutomationPeer().AutomationId, Is.EqualTo("Name"));
            Assert.That(RowOf(grid, scale).GetAutomationPeer().AutomationId, Is.EqualTo("Size"));
        });
    }

    // A rebuild with the same lines against another object keeps and re-aims its existing rows.
    [Test]
    public void RebuildingWithTheSameLinesKeepsTheRowsItHas()
    {
        var first = new Target { Name = "one" };
        var second = new Target { Name = "two" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };

        var section = Section(first, name, scale);
        var grid = Built(section);

        var was = RowOf(grid, name);
        Assert.That(was, Is.Not.Null);

        // The same lines, a different object: what selecting something else on a plane does.
        section.Target = second;
        grid.Rebuild();

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, name), Is.SameAs(was), "the row was thrown away and built again");
            Assert.That(was.Targets[0], Is.SameAs(second), "...and it was not re-aimed at the new object");
        });
    }

    // ...and it still gets rid of what is no longer wanted, or a panel would only ever grow.
    [Test]
    public void RebuildingWithFewerLinesDropsTheExtraRows()
    {
        var target = new Target();
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };

        var section = Section(target, name, scale);
        var grid = Built(section);

        scale.IsVisible = false;
        grid.Rebuild();

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, scale), Is.Null, "a line nobody asked for is still shown");
            Assert.That(RowOf(grid, name), Is.Not.Null);
        });
    }

    // One section serves every object of its type, and its folding is each object's own: bound to its target, it opens
    // and closes as the object it is pointed at says, and folding it is written back to that object.
    [Test]
    public void ASectionBoundToItsTarget_FoldsAsEachObjectSays()
    {
        var open = new Folding { IsExpanded = true };
        var closed = new Folding { IsExpanded = false };
        var source = new ObservableCollection<object> { open };
        var section = new PropertySection { DataType = typeof(Folding), Header = "Folding" };
        section.SetBinding(nameof(PropertySection.IsExpanded), new Self { Path = "Target.IsExpanded", Mode = BindingMode.TwoWay });
        var grid = new PropertyGrid { Template = Chrome(), SectionsSource = source };
        grid.Sections.Add(section);
        Settle(grid);
        var whileOpen = section.IsExpanded;

        source[0] = closed;
        Settle(grid);
        var whileClosed = section.IsExpanded;
        section.IsExpanded = true;

        Assert.Multiple(() =>
        {
            Assert.That(whileOpen, Is.True);
            Assert.That(whileClosed, Is.False, "pointed at a folded object, the section folds");
            Assert.That(closed.IsExpanded, Is.True, "opening it opens the object's own");
            Assert.That(open.IsExpanded, Is.True);
        });
    }

    // The header gives an icon room only while there is one.
    [Test]
    public void ASectionHasAnIcon_OnlyWhileItIsGivenOne()
    {
        var section = new PropertySection();
        var none = section.HasIcon;
        section.Icon = "M2,2 L14,14";
        var given = section.HasIcon;
        section.Icon = null;

        Assert.Multiple(() =>
        {
            Assert.That(none, Is.False);
            Assert.That(given, Is.True);
            Assert.That(section.HasIcon, Is.False);
        });
    }

    // The application's icons go to every section shown - written for a type and built for an item alike - by the object
    // each shows, drawn its way; a section naming its own keeps it, drawn the theme's way. Cleared, the icons it gave go.
    [Test]
    public void SectionIcons_GiveEverySectionShownTheIconOfItsObject_UnderTheSectionsOwn()
    {
        var folding = new Folding();
        var target = new Target { Name = "first" };
        var source = new TrackingCollection<object> { folding, target };
        var own = new PropertySection { DataType = typeof(Folding), Header = "Folding", Icon = "own" };
        var grid = new PropertyGrid { Template = Chrome(), SectionsSource = source, AutoGenerateSectionsFor = typeof(Target) };
        grid.Sections.Add(own);
        var templates = new Adamantium.UI.Core.Templates.DataTemplateSet();
        grid.SectionIcons = new IconsByType();
        grid.SectionIconTemplateSelector = templates;
        Settle(grid);
        var built = grid.Displayed.Single(section => ReferenceEquals(section.Target, target));
        var given = built.Icon;
        var givenTemplates = built.IconTemplateSelector;

        grid.SectionIcons = null;
        Settle(grid);

        Assert.Multiple(() =>
        {
            Assert.That(own.Icon, Is.EqualTo("own"), "the section's own");
            Assert.That(own.IconTemplateSelector, Is.Not.SameAs(templates), "drawn the theme's way");
            Assert.That(given, Is.EqualTo(nameof(Target)));
            Assert.That(givenTemplates, Is.SameAs(templates));
            Assert.That(built.Icon, Is.Null, "taken back");
            Assert.That(built.HasIcon, Is.False);
            Assert.That(built.IconTemplateSelector, Is.Not.SameAs(templates));
        });
    }

    // A section with no object to show is not asked about: no icon for it.
    [Test]
    public void SectionIcons_AreNotAskedOfASectionWithNoObject()
    {
        var section = new PropertySection { Header = "Nothing" };
        var grid = Built(section);
        grid.SectionIcons = new IconsByType();
        Settle(grid);

        Assert.That(section.Icon, Is.Null);
    }

    // Beside the sections written for a type, the items of the type the grid is told to build sections for get one each,
    // from their own type; any other item no section is written for stays unshown.
    [Test]
    public void ItemsOfTheTypeToBuildSectionsFor_GetSectionsOfTheirOwn_OthersStayUnshown()
    {
        var first = new Target { Name = "first" };
        var second = new Target { Name = "second" };
        var source = new ObservableCollection<object> { new Folding(), first, new Uri("https://example.com"), second };
        var grid = new PropertyGrid
        {
            Template = Chrome(),
            SectionsSource = source,
            AutoGenerateSectionsFor = typeof(Target)
        };
        grid.Sections.Add(new PropertySection { DataType = typeof(Folding), Header = "Folding" });
        Settle(grid);

        var shown = grid.Displayed.ToList();

        Assert.Multiple(() =>
        {
            Assert.That(shown, Has.Count.EqualTo(3));
            Assert.That(shown[0].Header, Is.EqualTo("Folding"));
            Assert.That(shown.Skip(1).Select(section => section.Target), Is.EqualTo(new object[] { first, second }));
        });
    }

    // Items whose own type carries the attribute the grid is told of get a section each; a type below one marked, not
    // marked itself, does not, and a marked item a written section claims is shown there alone.
    [Test]
    public void ItemsOfATypeMarkedToBuildSectionsFor_GetSectionsOfTheirOwn_OnlyTheirOwnTypeCounts()
    {
        var marked = new Marked { Name = "marked" };
        var below = new MarkedBelow { Name = "below" };
        var claimed = new MarkedAndWritten();
        var source = new ObservableCollection<object> { new Folding(), marked, below, claimed };
        var grid = new PropertyGrid
        {
            Template = Chrome(),
            SectionsSource = source,
            AutoGenerateSectionsForMarked = typeof(OfferedAttribute)
        };
        grid.Sections.Add(new PropertySection { DataType = typeof(Folding), Header = "Folding" });
        grid.Sections.Add(new PropertySection { DataType = typeof(MarkedAndWritten), Header = "Written" });
        Settle(grid);

        var shown = grid.Displayed.ToList();

        Assert.Multiple(() =>
        {
            Assert.That(shown.Select(section => section.Header?.ToString()).Take(2), Is.EqualTo(new[] { "Folding", "Written" }));
            Assert.That(shown.Skip(2).Select(section => section.Target), Is.EqualTo(new object[] { marked }));
        });
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    private sealed class OfferedAttribute : Attribute;

    [Offered]
    private class Marked
    {
        public string Name { get; set; }
    }

    private sealed class MarkedBelow : Marked;

    [Offered]
    private sealed class MarkedAndWritten
    {
        public string Name { get; set; }
    }

    // The sections the grid builds itself take the style it is given for them - set before or after they are built -
    // and the sections written in markup do not.
    [Test]
    public void SectionsTheGridBuilds_TakeTheGeneratedSectionStyle_WrittenOnesDoNot()
    {
        var target = new Target { Name = "first" };
        var source = new ObservableCollection<object> { new Folding(), target };
        var grid = new PropertyGrid
        {
            Template = Chrome(),
            SectionsSource = source,
            AutoGenerateSectionsFor = typeof(Target)
        };
        var written = new PropertySection { DataType = typeof(Folding), Header = "Folding" };
        grid.Sections.Add(written);
        Settle(grid);
        var built = grid.Displayed.Single(section => ReferenceEquals(section.Target, target));

        var accent = new SolidColorBrush(Colors.Orange);
        var style = new Style();
        style.Selector.Types.Add(typeof(PropertySection));
        style.Setters.Add(new Setter(nameof(PropertySection.Accent), accent));
        grid.GeneratedSectionStyle = style;
        source.Add(new Target { Name = "second" });
        Settle(grid);
        var later = grid.Displayed.Last();

        Assert.Multiple(() =>
        {
            Assert.That(built.Accent, Is.SameAs(accent));
            Assert.That(later, Is.Not.SameAs(built));
            Assert.That(later.Accent, Is.SameAs(accent));
            Assert.That(written.Accent, Is.Null);
        });
    }

    // Items a section template is picked for get a section each, made from it - never one section for all of them, as a
    // section written for their type would be - and lose it with leaving the source; a written section claims first.
    [Test]
    public void ItemsWithASectionTemplate_GetASectionEach_MadeFromIt()
    {
        var first = new Target { Name = "first" };
        var second = new Target { Name = "second" };
        var source = new ObservableCollection<object> { new Folding(), first, second };
        var templates = new Adamantium.UI.Core.Templates.DataTemplateSet();
        templates.Templates.Add(new Adamantium.UI.Core.Templates.DataTemplate(() =>
            new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = new PropertySection { Header = "Templated" } })
        {
            DataType = typeof(Target)
        });
        var grid = new PropertyGrid { Template = Chrome(), SectionsSource = source, SectionTemplateSelector = templates };
        grid.Sections.Add(new PropertySection { DataType = typeof(Folding), Header = "Folding" });
        Settle(grid);
        var shown = grid.Displayed.ToList();

        source.Remove(first);
        Settle(grid);
        var after = grid.Displayed.ToList();

        Assert.Multiple(() =>
        {
            Assert.That(shown.Select(section => section.Header), Is.EqualTo(new object[] { "Folding", "Templated", "Templated" }));
            Assert.That(shown.Skip(1).Select(section => section.Target), Is.EqualTo(new object[] { first, second }));
            Assert.That(shown[1].Targets, Is.EqualTo(new object[] { first }));
            Assert.That(after, Has.Count.EqualTo(2));
            Assert.That(after[1], Is.SameAs(shown[2]), "the section of an item that stays is reused, not made again");
        });
    }

    // A section made from a template for an item goes with the item: released, and dropped by the grid - left there, it
    // held the item, and whatever the item holds.
    [Test]
    public void ASectionMadeFromATemplate_GoesWithItsItem()
    {
        var item = new Target { Name = "first" };
        var source = new ObservableCollection<object> { item };
        var templates = new Adamantium.UI.Core.Templates.DataTemplateSet();
        templates.Templates.Add(new Adamantium.UI.Core.Templates.DataTemplate(() =>
            new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = new PropertySection { Header = "Templated" } })
        {
            DataType = typeof(Target)
        });
        var grid = new PropertyGrid { Template = Chrome(), SectionsSource = source, SectionTemplateSelector = templates };
        Settle(grid);
        var section = grid.Displayed.Single();
        var heldBefore = grid.KeepsTemplatedSection(section);

        source.Remove(item);
        Settle(grid);
        while (TreeLoop.Discards.Drain(64) > 0)
        {
        }

        Assert.Multiple(() =>
        {
            Assert.That(heldBefore, Is.True, "held while shown");
            Assert.That(grid.KeepsTemplatedSection(section), Is.False, "let go once its item left");
            Assert.That(section.IsDiscarded, Is.True, "released");
        });
    }

    // A section offers its menu once it has one, and an item of that menu reaches the object of its section through
    // the logical tree - which is how a "Remove component" knows which component.
    [Test]
    public void ASectionWithAMenu_SaysSo_AndItsItemsReachTheSectionsTarget()
    {
        var target = new Target { Name = "first" };
        var section = new PropertySection { Header = "First", Target = target };
        var before = section.HasMenu;

        var item = new MenuItem { Header = "Remove" };
        item.SetBinding(nameof(MenuItem.CommandParameter),
            new Ancestor { AncestorType = typeof(PropertySection), Path = nameof(PropertySection.Target), Logical = true });
        var menu = new ContextMenu();
        menu.Items.Add(item);
        section.ContextMenu = menu;
        var offered = section.HasMenu;

        // What the menu's panel does with a row it shows: the menu takes it. A popup is not built without a screen.
        menu.HoldShownItem(item);
        var parameter = item.CommandParameter;
        section.ContextMenu = null;

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(offered, Is.True);
            Assert.That(parameter, Is.SameAs(target));
            Assert.That(section.HasMenu, Is.False);
        });
    }

    // A search opens what it needs without telling the object the section is bound to, and the section reads the
    // object's folding again when it ends - the object it shows by then, if another was picked meanwhile.
    [Test]
    public void ASearch_OpensABoundSection_WithoutWritingTheObjectsFolding()
    {
        var folded = new Folding { IsExpanded = false };
        var open = new Folding { IsExpanded = true };
        var source = new ObservableCollection<object> { folded };
        var section = new PropertySection { DataType = typeof(Folding), Header = "Folding" };
        section.Properties.Add(new StringDefinition { Header = "Offset", Binding = new Binding("Name") });
        section.SetBinding(nameof(PropertySection.IsExpanded), new Self { Path = "Target.IsExpanded", Mode = BindingMode.TwoWay });
        var grid = new PropertyGrid { Template = Chrome(), SectionsSource = source };
        grid.Sections.Add(section);
        Settle(grid);

        grid.SearchText = "offset";
        Settle(grid);
        var openedBySearch = section.IsExpanded;
        var foldedWhileSearching = folded.IsExpanded;
        source[0] = open;
        Settle(grid);
        grid.SearchText = null;
        Settle(grid);

        Assert.Multiple(() =>
        {
            Assert.That(openedBySearch, Is.True, "opened, or the answer is behind a fold");
            Assert.That(foldedWhileSearching, Is.False, "the search wrote its opening into the object");
            Assert.That(folded.IsExpanded, Is.False);
            Assert.That(open.IsExpanded, Is.True, "the end of the search folded the object picked meanwhile");
            Assert.That(section.IsExpanded, Is.True, "the section shows the folding of the object it shows");
        });
    }

    private sealed class Folding : INotifyPropertyChanged
    {
        private bool isExpanded;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Name { get; set; }

        public bool IsExpanded
        {
            get => isExpanded;
            set
            {
                if (isExpanded == value) return;
                isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }
    }

    // A line is the grid's own element, built for a definition written in markup that has none: in the designer it says
    // so, and a click on it selects the definition's line of markup rather than the whole section.
    [Test]
    public void InTheDesigner_ALineStandsForItsDefinition()
    {
        var wasDesignMode = Design.IsDesignMode;
        try
        {
            Design.IsDesignMode = true;
            var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
            var grid = Built(Section(new Target(), name));

            Assert.That(Design.AuthoredOf(RowOf(grid, name)), Is.SameAs(name));
        }
        finally
        {
            Design.IsDesignMode = wasDesignMode;
        }
    }

    // A path that goes THROUGH a property whose declared type is an interface has to resolve the rest of it on what the
    // object actually IS. An inspector points at an item that carries a control, and the control's own lines can only
    // be reached that way - "Element.Accent" where Element is declared as IUIComponent and happens to be a node.
    [Test]
    public void APathThroughAnInterfaceResolvesOnTheRuntimeType()
    {
        var node = new CanvasNode { Accent = Brushes.Red };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var accent = new SolidColorBrushDefinition { Header = "Accent", Binding = new Binding("Element.Accent") };
        var grid = Built(Section(item, accent));

        Assert.That(RowOf(grid, accent)?.Value, Is.SameAs(node.Accent));
    }

    // ...and the swatch has to END UP wearing it. Reading the right brush and showing the wrong color is the same
    // thing to the person looking at the row.
    [Test]
    public void ASwatchWearsTheBrushItWasPointedAt()
    {
        var node = new CanvasNode { Accent = Brushes.Red };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var accent = new SolidColorBrushDefinition { Header = "Accent", Binding = new Binding("Element.Accent") };
        var grid = Built(Section(item, accent));

        TemplateRows(grid);

        var swatch = RowOf(grid, accent)?.Editor as ColorPickerButton;

        Assert.That(swatch, Is.Not.Null, "the row built no editor at all");
        Assert.That(swatch.SelectedColor, Is.EqualTo(Colors.Red));
    }

    // A grid only showing writes nothing, and its lines say so - as a line of a read-only property does.
    [Test]
    public void AReadOnlyGrid_WritesNothing_UntilItIsNotAnyMore()
    {
        var node = new CanvasNode { Accent = new SolidColorBrush(Colors.Blue) };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var accent = new SolidColorBrushDefinition { Header = "Accent", Binding = new Binding("Element.Accent") };
        var grid = Built(Section(item, accent));

        grid.IsReadOnly = true;
        var refused = grid.Write(RowOf(grid, accent), Colors.Red);
        var shownOnly = RowOf(grid, accent).IsReadOnly;
        grid.IsReadOnly = false;
        var written = grid.Write(RowOf(grid, accent), Colors.Red);

        Assert.Multiple(() =>
        {
            Assert.That(refused, Is.False);
            Assert.That(shownOnly, Is.True, "the line still offered an editor");
            Assert.That(written, Is.True);
            Assert.That(RowOf(grid, accent).IsReadOnly, Is.False);
            Assert.That((node.Accent as SolidColorBrush)?.Color, Is.EqualTo(Colors.Red));
        });
    }

    [Test]
    public void EditingAThemeBrushLeavesTheThemesOwnBrushAlone()
    {
        var shared = new SolidColorBrush(Colors.Blue);
        ((Brush)shared).IsShared = true;

        var node = new CanvasNode { Accent = shared };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var accent = new SolidColorBrushDefinition { Header = "Accent", Binding = new Binding("Element.Accent") };
        var grid = Built(Section(item, accent));

        grid.Write(RowOf(grid, accent), Colors.Red);

        Assert.Multiple(() =>
        {
            Assert.That(shared.Color, Is.EqualTo(Colors.Blue), "the theme's own brush was repainted");
            Assert.That(node.Accent, Is.Not.SameAs(shared), "the node still holds the theme's brush");
            Assert.That((node.Accent as SolidColorBrush)?.Color, Is.EqualTo(Colors.Red));
        });
    }

    // ...and so is a brush two nodes share: the one edited is given its own, the other keeps its color.
    [Test]
    public void EditingABrushTwoNodesShare_RecolorsOnlyTheOneEdited()
    {
        var own = new SolidColorBrush(Colors.Blue);
        var node = new CanvasNode { Accent = own };
        var other = new CanvasNode { Accent = own };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var accent = new SolidColorBrushDefinition { Header = "Accent", Binding = new Binding("Element.Accent") };
        var grid = Built(Section(item, accent));

        grid.Write(RowOf(grid, accent), Colors.Red);

        Assert.Multiple(() =>
        {
            Assert.That((node.Accent as SolidColorBrush)?.Color, Is.EqualTo(Colors.Red));
            Assert.That((other.Accent as SolidColorBrush)?.Color, Is.EqualTo(Colors.Blue));
        });
    }

    // A list of things that each have properties of their own could only be written out by hand, which means writing
    // out a number of lines nobody knows in advance. One group of lines per item, each pointed at that item.
    [Test]
    public void AnItemsLineRepeatsItsChildrenPerElement()
    {
        var node = new CanvasNode { Inputs = 3, Outputs = 0, Phrases = CanvasStrings.Current };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name")
        };
        sockets.Children.Add(name);

        var grid = Built(Section(item, sockets));

        var rows = RowsOf(grid, name);

        Assert.Multiple(() =>
        {
            Assert.That(rows.Count, Is.EqualTo(3), "one line per socket");
            Assert.That(rows[0].Targets[0], Is.SameAs(node.InputPins[0]), "a line has to read the item, not the node");
            Assert.That(rows[2].Targets[0], Is.SameAs(node.InputPins[2]));
            Assert.That(rows[1].Value, Is.EqualTo("In 2"));
        });
    }

    // A group written in a markup file of its own is a class whose constructor writes its lines: each item's copy of it
    // has them once, not the file's beside the copied ones.
    [Test]
    public void AGroupOfItsOwnFile_InAnItemsLine_HasItsLinesOncePerItem()
    {
        var node = new CanvasNode { Inputs = 3, Outputs = 0, Phrases = CanvasStrings.Current };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var group = new GroupOfItsOwnFile { IsExpanded = true };
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name")
        };
        sockets.Children.Add(group);

        var grid = Built(Section(item, sockets));

        Assert.Multiple(() =>
        {
            Assert.That(RowsOf(grid, group.Children[0]), Has.Count.EqualTo(3), "a copy of its line per socket");
            Assert.That(RowsOf(grid, group).Select(row => row.Definition.Children.Count), Is.All.EqualTo(1));
        });
    }

    // THE SOCKETS OF THE THING SELECTED, read off the application's own node - which is the shape the inspector
    // actually uses: the line is bound through the item to the node it stands for, not to the control showing it. And
    // a socket ADDED while the line is open is another group, without anything being reselected.
    [Test]
    public void AnItemsLineFollowsTheModelsOwnList()
    {
        var node = new Graph.GraphNode { Kind = "Mix", Title = "Mix" };
        node.Inputs.Add(new Graph.GraphSocket { Name = "A" });
        node.Inputs.Add(new Graph.GraphSocket { Name = "B" });

        var item = new ElementItem(new CanvasNode(), new Rect(0, 0, 190, 110)) { Model = node };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Model.Inputs"),
            ItemHeader = new Binding("Name")
        };

        sockets.Children.Add(name);

        var grid = Built(Section(item, sockets));

        Assert.That(RowsOf(grid, name).Count, Is.EqualTo(2), "the node's sockets are not shown at all");

        node.Inputs.Add(new Graph.GraphSocket { Name = "Amount" });
        TreeLoop.Flush(grid);

        var rows = RowsOf(grid, name);

        Assert.Multiple(() =>
        {
            Assert.That(rows.Count, Is.EqualTo(3), "a socket added while the list was open never showed up");
            Assert.That(rows[2].Value, Is.EqualTo("Amount"));
        });
    }

    // Each group is named by the ITEM - a socket's own name over its own lines. Numbered when the items have nothing to
    // be called.
    [Test]
    public void EachGroupIsNamedByItsItem()
    {
        var node = new CanvasNode { Inputs = 2, Outputs = 0 };
        node.InputPins[0].Name = "Base";
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name")
        };
        sockets.Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });

        var grid = Built(Section(item, sockets));

        Assert.That(Headers(grid), Does.Contain("Base"));
    }

    // The button beside each item given once the lines are built - bound, its command found only when the grid has a
    // data context: each item's line gets it then, not at the next rebuild.
    [Test]
    public void AnItemButtonGivenAfterTheLinesAreBuilt_ShowsOnEachItem()
    {
        var node = new CanvasNode { Inputs = 2, Outputs = 0 };
        node.InputPins[0].Name = "Base";
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name")
        };
        sockets.Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });
        var grid = Built(Section(item, sockets));
        var before = RowsWhoseHeaderIs(grid, "Base").Definition.ShowActionButton;

        sockets.ItemAction = new Doing();
        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));

        var line = RowsWhoseHeaderIs(grid, "Base").Definition;
        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False, "no button yet");
            Assert.That(line.ShowActionButton, Is.True);
            Assert.That(line.ActionCommand, Is.SameAs(sockets.ItemAction));
        });
    }

    // One command for another - the panel's view-model replaced - goes on each item's button: the old one would act on
    // a view-model that is gone.
    [Test]
    public void AnItemButtonsCommandReplaced_GoesOnEachItem()
    {
        var node = new CanvasNode { Inputs = 2, Outputs = 0 };
        node.InputPins[0].Name = "Base";
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name"),
            ItemAction = new Doing()
        };
        sockets.Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });
        var grid = Built(Section(item, sockets));

        var replaced = new Doing();
        sockets.ItemAction = replaced;
        Settled(grid);

        Assert.That(ButtonsOf(grid, "Base"), Is.EqualTo(new[] { replaced }));
    }

    // ...and its picture and words replaced: each item's button takes them too.
    [Test]
    public void AnItemButtonsPictureAndWordsReplaced_GoOnEachItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        list.ItemActionIcon = "BinIcon";
        list.ItemActionTip = "Remove";
        var grid = Built(Section(shelves, list));
        grid.DataContext = new Removing();
        Settled(grid);

        list.ItemActionIcon = "UnlinkIcon";
        list.ItemActionTip = "Unlink";
        Settled(grid);

        var heading = RowsWhoseHeaderIs(grid, "Shelf 0").Definition;
        Assert.Multiple(() =>
        {
            Assert.That(heading.ActionIcon, Is.EqualTo("UnlinkIcon"));
            Assert.That(heading.ActionTip, Is.EqualTo("Unlink"));
        });
    }

    // The button bound to the panel's view-model, as the editor's layers list has it: one build more when the command is
    // found, then none however many passes follow.
    [Test]
    public void AnItemButtonBoundToTheDataContext_BuildsOnceMore_ThenRests()
    {
        var shelves = new Shelves();
        var list = Listed("Items", "Remove");
        var grid = Built(Section(shelves.Items[0], list));
        var before = PropertyGrid.Rebuilds;

        grid.DataContext = new Removing();
        var found = Settled(grid) - before;
        var resting = Settled(grid) - before - found;

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.EqualTo(1), "one build more when the command is found");
            Assert.That(resting, Is.Zero, "nothing after");
            Assert.That(RowsWhoseHeaderIs(grid, "A").Definition.ShowActionButton, Is.True);
        });
    }

    // A view-model handing out a new command each time it is asked: the grid asks once more at the end of a pass, and
    // that is no reason to build again.
    [Test]
    public void AnItemButtonNewOnEveryRead_Rests()
    {
        var shelves = new Shelves();
        var list = Listed("Items", "Remove");
        var grid = Built(Section(shelves.Items[0], list));
        var before = PropertyGrid.Rebuilds;

        grid.DataContext = new RemovingAnew();
        var found = Settled(grid) - before;
        var resting = Settled(grid) - before - found;

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.EqualTo(1), "one build more when the command is found");
            Assert.That(resting, Is.Zero);
            Assert.That(RowsWhoseHeaderIs(grid, "A").Definition.ShowActionButton, Is.True);
        });
    }

    // A list in a list, the inner one's button read off each outer item: the outer items each have one - the value moves
    // from one command to another, and nothing is built again.
    [Test]
    public void AnInnerListsButtonReadOffEachItem_RestsWhenEveryItemHasOne()
    {
        var shelves = new Shelves();
        var grid = Built(Section(shelves, Nested()));
        var before = PropertyGrid.Rebuilds;

        var settling = Settled(grid) - before;
        var resting = Settled(grid) - before - settling;

        Assert.Multiple(() =>
        {
            Assert.That(resting, Is.Zero);
            Assert.That(ButtonsOf(grid, "A"),
                Is.EqualTo(new[] { shelves.Shelved[0].Remove, shelves.Shelved[1].Remove, shelves.Shelved[2].Remove }),
                "each shelf's items, their own shelf's button");
        });
    }

    // ...and some outer items with no button: the value comes and goes as the lines are built. The grid has to come to
    // rest all the same.
    [Test]
    public void AnInnerListsButtonReadOffEachItem_RestsWhenSomeItemsHaveNone()
    {
        var shelves = new Shelves();
        shelves.Shelved[1].Remove = null;
        var grid = Built(Section(shelves, Nested()));
        var before = PropertyGrid.Rebuilds;

        var settling = Settled(grid) - before;
        var resting = Settled(grid) - before - settling;

        Assert.Multiple(() =>
        {
            Assert.That(settling, Is.LessThanOrEqualTo(2));
            Assert.That(resting, Is.Zero);
            Assert.That(ButtonsOf(grid, "A"), Is.EqualTo(new[] { shelves.Shelved[0].Remove, null, shelves.Shelved[2].Remove }),
                "the shelf with no button, its items with none");
        });
    }

    // A line shown only for some items, read off each: the answer comes and goes as the lines are built, and each item
    // still gets its own.
    [Test]
    public void ALineShownOnlyForSomeItems_Rests()
    {
        var shelves = new Shelves();
        shelves.Shelved[1].Shown = false;
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.Shown" });
        var grid = Built(Section(shelves, list));
        var before = PropertyGrid.Rebuilds;

        var settling = Settled(grid) - before;
        var resting = Settled(grid) - before - settling;

        Assert.Multiple(() =>
        {
            Assert.That(resting, Is.Zero);
            Assert.That(RowsOf(grid, name), Has.Count.EqualTo(2), "the two items that show it");
        });
    }

    // ...and later, any of the items changes its answer: its own line comes or goes. What no line reads builds nothing.
    [Test]
    public void ALineShownOnlyForSomeItems_FollowsEachItemLater()
    {
        var shelves = new Shelves();
        shelves.Shelved[1].Shown = false;
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.Shown" });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        shelves.Shelved[1].Shown = true;
        Settled(grid);
        var allShown = RowsOf(grid, name).Count;

        shelves.Shelved[0].Shown = false;
        Settled(grid);
        var firstHidden = RowsOf(grid, name).Count;

        var before = PropertyGrid.Rebuilds;
        shelves.Shelved[0].Remove = new Doing();
        var unread = Settled(grid) - before;

        Assert.Multiple(() =>
        {
            Assert.That(allShown, Is.EqualTo(3), "the middle one, shown again");
            Assert.That(firstHidden, Is.EqualTo(2), "the first, hidden");
            Assert.That(unread, Is.Zero, "a property no line reads");
        });
    }

    // An item renamed after the lines are built: its heading says the new name, read by the heading itself - the grid is
    // not built again for it.
    [Test]
    public void AnItemRenamedLater_ShowsItsNewName_WithNothingBuiltAgain()
    {
        var shelves = new Shelves();
        var grid = Built(Section(shelves, Listed("Shelved", "Remove")));
        Settled(grid);
        var before = PropertyGrid.Rebuilds;

        shelves.Shelved[0].Name = "Top";
        shelves.Shelved[2].Name = "Bottom";
        var built = Settled(grid) - before;

        Assert.Multiple(() =>
        {
            Assert.That(built, Is.Zero);
            Assert.That(RowsWhoseHeaderIs(grid, "Top"), Is.Not.Null);
            Assert.That(RowsWhoseHeaderIs(grid, "Bottom"), Is.Not.Null);
        });
    }

    // Built again, an item's lines are pointed at the same targets: refreshed, not bound anew - a spinner held on one of
    // them stays one move.
    [Test]
    public void AnItemsLinesBuiltAgain_KeepTheirTargets()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        var grid = Built(Section(shelves, list));
        var before = RowsOf(grid, name).Select(row => row.Targets).ToList();

        grid.Rebuild();
        var after = RowsOf(grid, name).Select(row => row.Targets).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(after, Has.Count.EqualTo(3));
            Assert.That(Enumerable.Range(0, after.Count).All(index => ReferenceEquals(after[index], before[index])), Is.True);
        });
    }

    // A line's words read off each item - its description - are each item's own.
    [Test]
    public void ALinesWordsReadOffEachItem_AreEachItemsOwn()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.Description), new Self { Path = "Inspected.Name" });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        Assert.That(RowsOf(grid, name).Select(row => row.ToolTip), Is.EqualTo(new[] { "Shelf 0", "Shelf 1", "Shelf 2" }));
    }

    // A list folded lets go of its items' lines - they hold the items - and an item changing then builds nothing.
    [Test]
    public void AFoldedList_LetsGoOfItsItemsLines()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.Shown" });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        // As its row folds it: the line folded, the grid built again.
        list.IsExpanded = false;
        grid.Rebuild();
        Settled(grid);
        var before = PropertyGrid.Rebuilds;

        shelves.Shelved[2].Shown = false;
        var built = Settled(grid) - before;

        Assert.Multiple(() =>
        {
            Assert.That(list.Items, Is.Empty);
            Assert.That(built, Is.Zero);
        });
    }

    // An item's line whose choices the item hands out new on every read: the grid's own reading at the end of a pass is
    // no reason to build it again, and it comes to rest.
    [Test]
    public void AnItemsLineReadNewOnEveryRead_Rests()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var kind = new SelectorDefinition { Header = "Kind", Binding = new Binding("Name") };
        kind.SetBinding(SelectorDefinition.ItemsSourceProperty, new Self { Path = "Inspected.Options" });
        list.Children.Add(kind);
        var grid = Built(Section(shelves, list));
        var before = PropertyGrid.Rebuilds;

        var settling = Settled(grid) - before;
        var resting = Settled(grid) - before - settling;

        Assert.That(resting, Is.Zero);
    }

    // A line read off something the item holds - a step deeper than the item - follows it on every item.
    [Test]
    public void ALineReadTwoStepsDeep_FollowsEachItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.Inner.Shown" });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        shelves.Shelved[0].Inner.Shown = false;
        Settled(grid);

        Assert.That(RowsOf(grid, name), Has.Count.EqualTo(2));
    }

    // A value written through one item's line leaves the other items' lines as they were: read-only where their item
    // says so, editable where it does not.
    [Test]
    public void AWriteThroughOneItemsLine_LeavesTheOthersOwnState()
    {
        var shelves = new Shelves();
        shelves.Shelved[0].Shown = false;
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.IsReadOnly), new Self { Path = "Inspected.Shown", Converter = new Not() });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        grid.Write(RowsOf(grid, name)[1], "Renamed");
        Settled(grid);

        Assert.That(RowsOf(grid, name).Select(row => row.IsReadOnly), Is.EqualTo(new[] { true, false, false }));
    }

    // An item whose line is read-only only for now: the line follows it, one way and back.
    [Test]
    public void ALineReadOnlyForAnItem_FollowsItLater()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.IsReadOnly), new Self { Path = "Inspected.Shown", Converter = new Not() });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        shelves.Shelved[1].Shown = false;
        Settled(grid);
        var held = RowsOf(grid, name).Select(row => row.IsReadOnly).ToList();
        shelves.Shelved[1].Shown = true;
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.EqualTo(new[] { false, true, false }));
            Assert.That(RowsOf(grid, name).Select(row => row.IsReadOnly), Is.All.False);
        });
    }

    // A line's own button read off its item runs that item's command, on every item's row.
    [Test]
    public void ALinesButtonReadOffEachItem_RunsThatItemsCommand()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.ShowActionButton = true;
        name.SetBinding(nameof(PropertyDefinition.ActionCommand), new Self { Path = "Inspected.Remove" });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        Assert.That(RowsOf(grid, name).Select(row => row.Definition.ActionCommand),
            Is.EqualTo(shelves.Shelved.Select(shelf => shelf.Remove)));
    }

    // A heading made of several of the item's properties shows them, and follows them.
    [Test]
    public void AnItemsHeadingOfSeveralParts_ShowsAndFollowsTheItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var heading = new MultiBinding { Converter = new Joined() };
        heading.Bindings.Add(new Binding("Name"));
        heading.Bindings.Add(new Binding("Shown"));
        list.ItemHeader = heading;
        var grid = Built(Section(shelves, list));
        Settled(grid);
        var shown = RowsWhoseHeaderIs(grid, "Shelf 1 True");

        shelves.Shelved[1].Name = "Middle";
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.Not.Null);
            Assert.That(RowsWhoseHeaderIs(grid, "Middle True"), Is.Not.Null);
        });
    }

    // The list's line as written, changed later, changes on every item.
    [Test]
    public void AListsLineChangedLater_ChangesOnEveryItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        var grid = Built(Section(shelves, list));
        Settled(grid);

        name.Description = "What the shelf is called";
        Settled(grid);

        Assert.That(RowsOf(grid, name).Select(row => row.ToolTip), Has.All.EqualTo("What the shelf is called"));
    }

    // An item taken out of the list lets go of its lines, and they of it.
    [Test]
    public void AnItemTakenOut_ItsLinesAreLetGo()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var grid = Built(Section(shelves, list));
        Settled(grid);
        var taken = shelves.Shelved[1];

        shelves.Shelved.Remove(taken);
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(list.Items.Select(lines => lines.Item), Has.None.SameAs(taken));
            Assert.That(list.Items.Count(), Is.EqualTo(2));
        });
    }

    // A list of values - a new box for each on every reading - keeps one set of lines per value and comes to rest.
    [Test]
    public void AListOfValues_KeepsItsLinesAndRests()
    {
        var values = new Values();
        var list = new ItemsDefinition { Header = "Sizes", IsExpanded = true, Binding = new Binding("Sizes") };
        list.ItemAction = new Doing();
        list.Children.Add(new StringDefinition { Header = "Size", Binding = new Binding(".") });
        var grid = Built(Section(values, list));
        Settled(grid);
        var lines = list.Items.Select(item => item.Heading).ToList();
        var before = PropertyGrid.Rebuilds;

        grid.Rebuild();
        var built = Settled(grid) - before;

        Assert.Multiple(() =>
        {
            Assert.That(built, Is.EqualTo(1));
            Assert.That(list.Items.Select(item => item.Heading), Is.EqualTo(lines), "the same lines");
        });
    }

    // Another object selected - the section showing the list gone - lets go of the list's items' lines.
    [Test]
    public void AListsSectionNoLongerShown_LetsGoOfItsItemsLines()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var section = Section(shelves, list);
        var grid = Built(section);
        Settled(grid);

        grid.Sections.Remove(section);
        Settled(grid);

        Assert.That(list.Items, Is.Empty);
    }

    // An item whose name reads nothing is numbered, and shows its name once it has one.
    [Test]
    public void AnItemWithNoName_IsNumbered_ThenNamed()
    {
        var shelves = new Shelves();
        shelves.Shelved[1].Name = null;
        var grid = Built(Section(shelves, Listed("Shelved", "Remove")));
        Settled(grid);
        var numbered = RowsWhoseHeaderIs(grid, "2");

        shelves.Shelved[1].Name = "Middle";
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(numbered, Is.Not.Null);
            Assert.That(RowsWhoseHeaderIs(grid, "Middle"), Is.Not.Null);
        });
    }

    // An edit through an item's line is told as the list's line as written: one line for every item, standing when the
    // item is gone - what an undo writes back through.
    [Test]
    public void AnEditThroughAnItemsLine_IsToldAsTheListsLine()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        var grid = Built(Section(shelves, list));
        Settled(grid);
        PropertyDefinition told = null;
        grid.ValueCommitted += (_, e) => told = e.Property;

        grid.Write(RowsOf(grid, name)[2], "Bottom");

        Assert.Multiple(() =>
        {
            Assert.That(told, Is.SameAs(name));
            Assert.That(shelves.Shelved[2].Name, Is.EqualTo("Bottom"));
        });
    }

    // A binding given to the list's line later reaches every item's copy, each reading its own item.
    [Test]
    public void ABindingGivenToAListsLineLater_ReachesEveryItem()
    {
        var shelves = new Shelves();
        shelves.Shelved[0].Shown = false;
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        var grid = Built(Section(shelves, list));
        Settled(grid);

        name.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.Shown" });
        Settled(grid);
        grid.Rebuild();
        Settled(grid);

        Assert.That(RowsOf(grid, name), Has.Count.EqualTo(2));
    }

    // A list emptied, then given a line and items again: the new line is the list's, set later on every item too.
    [Test]
    public void AListEmptiedThenGivenALine_FollowsTheNewLine()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var grid = Built(Section(shelves, list));
        Settled(grid);
        var all = shelves.Shelved.ToList();
        shelves.Shelved.Clear();
        Settled(grid);

        var note = new StringDefinition { Header = "Note", Binding = new Binding("Name") };
        list.Children.Add(note);
        foreach (var shelf in all) shelves.Shelved.Add(shelf);
        Settled(grid);
        grid.Rebuild();
        note.Description = "A note";
        Settled(grid);

        Assert.That(RowsOf(grid, note).Select(row => row.ToolTip), Is.EqualTo(new[] { "A note", "A note", "A note" }));
    }

    // A line added to a list already showing its items shows on every item at once.
    [Test]
    public void ALineAddedToAShownList_ShowsOnEveryItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var grid = Built(Section(shelves, list));
        Settled(grid);

        var note = new StringDefinition { Header = "Note", Binding = new Binding("Name") };
        list.Children.Add(note);
        Settled(grid);

        Assert.That(RowsOf(grid, note).Select(row => row.Targets[0]), Is.EqualTo(shelves.Shelved));
    }

    // One object listed twice is two groups of lines, each with its own place.
    [Test]
    public void AnObjectListedTwice_IsTwoGroups()
    {
        var shelves = new Shelves();
        shelves.Shelved[1].Name = null;
        shelves.Shelved.Add(shelves.Shelved[1]);
        var grid = Built(Section(shelves, Listed("Shelved", "Remove")));
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(RowsWhoseHeaderIs(grid, "2"), Is.Not.Null);
            Assert.That(RowsWhoseHeaderIs(grid, "4"), Is.Not.Null);
        });
    }

    // An item with no name is numbered by its place, counted again as the list changes.
    [Test]
    public void AnItemWithNoName_IsNumberedAgainWhenTheListChanges()
    {
        var shelves = new Shelves();
        shelves.Shelved[2].Name = null;
        var grid = Built(Section(shelves, Listed("Shelved", "Remove")));
        Settled(grid);
        var third = RowsWhoseHeaderIs(grid, "3");

        shelves.Shelved.RemoveAt(0);
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(third, Is.Not.Null);
            Assert.That(RowsWhoseHeaderIs(grid, "2"), Is.Not.Null);
        });
    }

    // A composite inside an item folded open stays open as the list's items are made again - the list folded and opened.
    [Test]
    public void ACompositeOpenedInAnItem_StaysOpenWhenTheItemsAreMadeAgain()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var inner = new CompositeDefinition { Header = "Inner" };
        inner.Children.Add(new StringDefinition { Header = "Box", Binding = new Binding("Inner.Name") });
        list.Children.Add(inner);
        var grid = Built(Section(shelves, list));
        Settled(grid);

        grid.ToggleComposite(RowsOf(grid, inner)[1]);
        list.IsExpanded = false;
        grid.Rebuild();
        list.IsExpanded = true;
        grid.Rebuild();
        Settled(grid);

        Assert.That(RowsOf(grid, inner.Children[0]), Has.Count.EqualTo(3));
    }

    // A change reaching every item's line at once - the list's line given a setting - builds the grid once, not once per
    // item.
    [Test]
    public void AChangeReachingEveryItem_BuildsOnce()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        var grid = Built(Section(shelves, list));
        Settled(grid);
        var before = PropertyGrid.Rebuilds;

        name.ShowActionButton = true;
        var built = Settled(grid) - before;

        Assert.Multiple(() =>
        {
            Assert.That(built, Is.EqualTo(1));
            Assert.That(RowsOf(grid, name).Select(row => row.ShowActionButton), Has.All.True);
        });
    }

    // The button's words replaced - a language switched - reach every heading, the items' lines staying.
    [Test]
    public void TheButtonsWordsReplaced_KeepTheItemsLines()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        list.ItemActionTip = "Remove";
        var grid = Built(Section(shelves, list));
        grid.DataContext = new Removing();
        Settled(grid);
        var headings = list.Items.Select(lines => lines.Heading).ToList();

        list.ItemActionTip = "Entfernen";
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(list.Items.Select(lines => lines.Heading), Is.EqualTo(headings));
            Assert.That(headings.Select(heading => heading.ActionTip), Has.All.EqualTo("Entfernen"));
        });
    }

    // A list's line given a data context of its own keeps it on every item's copy.
    [Test]
    public void AListsLineWithADataContextOfItsOwn_KeepsItOnEveryItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        var own = new Removing();
        name.DataContext = own;
        var grid = Built(Section(shelves, list));
        Settled(grid);

        Assert.That(RowsOf(grid, name).Select(row => row.Definition.DataContext), Has.All.SameAs(own));
    }

    // A list whose items are new objects on every reading, its lines finding a binding late: the grid comes to rest.
    [Test]
    public void AListOfNewObjectsOnEveryRead_Rests()
    {
        var fresh = new FreshShelves();
        var list = new ItemsDefinition { Header = "Fresh", IsExpanded = true, Binding = new Binding("Fresh"), ItemHeader = new Binding("Name") };
        var kind = new SelectorDefinition { Header = "Kind", Binding = new Binding("Name") };
        kind.SetBinding(SelectorDefinition.ItemsSourceProperty, new Binding("Kinds"));
        list.Children.Add(kind);
        var grid = Built(Section(fresh, list));

        grid.DataContext = new Catalog();
        Settled(grid);
        grid.Rebuild();
        Settled(grid);

        Assert.That(RowsOf(grid, kind), Has.Count.EqualTo(3));
    }

    // ...a list inside such a list, its button read off its outer item, its lines shown for some items: it rests too.
    [Test]
    public void AListWithAButtonInsideAListOfNewObjects_Rests()
    {
        var fresh = new FreshShelves();
        var inner = new ItemsDefinition { Header = "Items", IsExpanded = true, Binding = new Binding("Items"), ItemHeader = new Binding("Name") };
        inner.SetBinding(ItemsDefinition.ItemActionProperty, new Self { Path = "Inspected.Remove" });
        var box = new StringDefinition { Header = "Box", Binding = new Binding("Name") };
        box.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.Shown" });
        inner.Children.Add(box);
        var outer = new ItemsDefinition { Header = "Fresh", IsExpanded = true, Binding = new Binding("Fresh"), ItemHeader = new Binding("Name") };
        outer.Children.Add(inner);
        var grid = Built(Section(fresh, outer));

        Settled(grid);
        grid.Rebuild();
        Settled(grid);

        Assert.That(RowsOf(grid, box), Has.Count.EqualTo(6));
    }

    // ...a list inside such a list too: its lines finding a binding late, the grid comes to rest.
    [Test]
    public void AListInsideAListOfNewObjects_Rests()
    {
        var fresh = new FreshShelves();
        var inner = new ItemsDefinition { Header = "Items", IsExpanded = true, Binding = new Binding("Items"), ItemHeader = new Binding("Name") };
        var kind = new SelectorDefinition { Header = "Kind", Binding = new Binding("Name") };
        kind.SetBinding(SelectorDefinition.ItemsSourceProperty, new Binding("Kinds"));
        inner.Children.Add(kind);
        var outer = new ItemsDefinition { Header = "Fresh", IsExpanded = true, Binding = new Binding("Fresh"), ItemHeader = new Binding("Name") };
        outer.Children.Add(inner);
        var grid = Built(Section(fresh, outer));

        grid.DataContext = new Catalog();
        Settled(grid);
        grid.Rebuild();
        Settled(grid);

        Assert.That(RowsOf(grid, kind), Has.Count.EqualTo(6));
    }

    // A binding given to the list's line, changing what it says, reaches every item with nothing else asked.
    [Test]
    public void ABindingGivenToAListsLine_ChangingItsValue_ReachesEveryItemAtOnce()
    {
        var shelves = new Shelves();
        shelves.Shelved[0].Shown = false;
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        var grid = Built(Section(shelves, list));
        grid.DataContext = new Catalog();
        Settled(grid);

        name.SetBinding(nameof(PropertyDefinition.Description), new Binding("Hint"));
        Settled(grid);

        Assert.That(RowsOf(grid, name).Select(row => row.ToolTip), Has.All.EqualTo("Pick one"));
    }

    // The list's line's binding replaced by another reaches every item's copy too.
    [Test]
    public void ABindingOfAListsLineReplaced_ReachesEveryItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.Description), new Binding("Hint"));
        var grid = Built(Section(shelves, list));
        grid.DataContext = new Catalog();
        Settled(grid);

        name.SetBinding(nameof(PropertyDefinition.Description), new Binding("Other"));
        Settled(grid);

        Assert.That(RowsOf(grid, name).Select(row => row.ToolTip), Has.All.EqualTo("Something else"));
    }

    // A value the list's line holds from a theme or a resource - standing where markup put it, not as a binding - shows
    // on every item, and follows the theme when it changes.
    [Test]
    public void AListsLineValueFromATheme_ShowsAndFollowsOnEveryItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetValue(PropertyDefinition.DescriptionProperty, "Light", ValuePriority.Template);
        var grid = Built(Section(shelves, list));
        Settled(grid);
        var shown = RowsOf(grid, name).Select(row => row.ToolTip).ToList();

        name.SetValue(PropertyDefinition.DescriptionProperty, "Dark", ValuePriority.Template);
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Has.All.EqualTo("Light"));
            Assert.That(RowsOf(grid, name).Select(row => row.ToolTip), Has.All.EqualTo("Dark"));
        });
    }

    // The list's line given a value of its own over its binding shows it on every item; the value taken away, every item
    // reads through the binding again.
    [Test]
    public void AValueOverABindingOfAListsLine_ComesAndGoesOnEveryItem()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.Description), new Binding("Hint"));
        var grid = Built(Section(shelves, list));
        grid.DataContext = new Catalog();
        Settled(grid);

        name.Description = "Fixed";
        Settled(grid);
        var fixedShown = RowsOf(grid, name).Select(row => row.ToolTip).ToList();

        name.ClearValue(PropertyDefinition.DescriptionProperty);
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(fixedShown, Has.All.EqualTo("Fixed"));
            Assert.That(RowsOf(grid, name).Select(row => row.ToolTip), Has.All.EqualTo("Pick one"));
        });
    }

    // A composite whose folding is read off its item folds that item alone, written back to it.
    [Test]
    public void ACompositeFoldedByItsItem_FoldsThatItemAlone()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var inner = new CompositeDefinition { Header = "Inner" };
        inner.SetBinding(CompositeDefinition.IsExpandedProperty, new Self { Path = "Inspected.Open", Mode = BindingMode.TwoWay });
        inner.Children.Add(new StringDefinition { Header = "Box", Binding = new Binding("Inner.Name") });
        list.Children.Add(inner);
        var grid = Built(Section(shelves, list));
        Settled(grid);

        grid.ToggleComposite(RowsOf(grid, inner)[1]);
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(shelves.Shelved.Select(shelf => shelf.Open), Is.EqualTo(new[] { false, true, false }));
            Assert.That(RowsOf(grid, inner.Children[0]), Has.Count.EqualTo(1));
        });
    }

    // A list without headings: each item's ONE composite names it, folds it by its item and carries its button - no
    // line of the list's own over it.
    [Test]
    public void AListWithoutHeadings_LetsEachItemsCompositeStandForIt()
    {
        var shelves = new Shelves();
        var list = new ItemsDefinition
        {
            Header = "Shelved", IsExpanded = true, Binding = new Binding("Shelved"), ItemHeader = new Binding("Name"),
            ShowItemHeadings = false
        };
        var shelf = new CompositeDefinition();
        shelf.SetBinding(PropertyDefinition.HeaderProperty, new Self { Path = "Inspected.Name" });
        shelf.SetBinding(CompositeDefinition.IsExpandedProperty, new Self { Path = "Inspected.Open", Mode = BindingMode.TwoWay });
        var box = new StringDefinition { Header = "Box", Binding = new Binding("Inner.Name") };
        shelf.Children.Add(box);
        list.Children.Add(shelf);
        var grid = Built(Section(shelves, list));
        Settled(grid);

        var shelfRows = RowsOf(grid, shelf);
        Assert.Multiple(() =>
        {
            Assert.That(Headers(grid).Count(header => header == "Shelf 1"), Is.EqualTo(1), "named once, by its composite");
            Assert.That(shelfRows, Has.Count.EqualTo(3));
            Assert.That(shelfRows[0].Indent, Is.GreaterThan(RowOf(grid, list).Indent), "one step in from the list");
            Assert.That(RowsOf(grid, box), Is.Empty, "folded, as its item is");
        });

        grid.ToggleComposite(shelfRows[1]);
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(shelves.Shelved.Select(item => item.Open), Is.EqualTo(new[] { false, true, false }));
            Assert.That(RowsOf(grid, box), Has.Count.EqualTo(1));
        });
    }

    // A list with no line of its own: its items stand as the lines of the section, where it would.
    [Test]
    public void AListWithoutItsOwnLine_PutsItsItemsWhereItWouldStand()
    {
        var shelves = new Shelves();
        var title = new StringDefinition { Header = "Count", Binding = new Binding("Shelved.Count") };
        var list = new ItemsDefinition
        {
            Header = "Shelved", Binding = new Binding("Shelved"), ShowItemHeadings = false, ShowOwnLine = false
        };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        list.Children.Add(name);
        var grid = Built(Section(shelves, title, list));
        Settled(grid);

        var rows = RowsOf(grid, name);
        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, list), Is.Null, "no line of the list's own");
            Assert.That(Headers(grid), Does.Not.Contain("Shelved"));
            Assert.That(rows.Select(row => row.Value), Is.EqualTo(new[] { "Shelf 0", "Shelf 1", "Shelf 2" }),
                "shown though the list was never opened: there is nothing to open");
            Assert.That(rows.Select(row => row.Indent), Has.All.EqualTo(RowOf(grid, title).Indent));
        });

        shelves.Shelved.Add(new Shelf { Name = "Shelf 3" });
        Settled(grid);

        Assert.That(RowsOf(grid, name), Has.Count.EqualTo(4), "an item added is a line more");
    }

    // A value replaced by one equal to it as listing goes - the same id - and holding something else shows what the new
    // one holds.
    [Test]
    public void AValueReplacedByAnEqualOne_ShowsWhatTheNewOneHolds()
    {
        var slots = new Slots();
        var list = new ItemsDefinition { Header = "Slots", IsExpanded = true, Binding = new Binding("Items") };
        var label = new StringDefinition { Header = "Label", Binding = new Binding("Label") };
        list.Children.Add(label);
        var grid = Built(Section(slots, list));
        Settled(grid);

        slots.Items[0] = new Slot(1, "B");
        Settled(grid);

        Assert.That(RowsOf(grid, label)[0].Value, Is.EqualTo("B"));
    }

    // A composite whose folding is read off its item one way only folds the item's line all the same, and it stays.
    [Test]
    public void ACompositeFoldedOneWayByItsItem_StaysFolded()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        var inner = new CompositeDefinition { Header = "Inner" };
        inner.SetBinding(CompositeDefinition.IsExpandedProperty, new Self { Path = "Inspected.Open" });
        inner.Children.Add(new StringDefinition { Header = "Box", Binding = new Binding("Inner.Name") });
        list.Children.Add(inner);
        var grid = Built(Section(shelves, list));
        Settled(grid);

        grid.ToggleComposite(RowsOf(grid, inner)[1]);
        Settled(grid);
        grid.Rebuild();
        Settled(grid);

        Assert.That(RowsOf(grid, inner.Children[0]), Has.Count.EqualTo(1));
    }

    public readonly struct Slot(int id, string label)
    {
        public int Id { get; } = id;

        public string Label { get; } = label;

        public override bool Equals(object other) => other is Slot slot && slot.Id == Id;

        public override int GetHashCode() => Id;
    }

    public sealed class Slots
    {
        public TrackingCollection<Slot> Items { get; } = new() { new Slot(1, "A"), new Slot(2, "C") };
    }

    // An item's lines let go of are not held by what they took from the list's line - its classes.
    [Test]
    public void AnItemsLinesLetGo_AreNotHeldByTheListsLine()
    {
        var shelves = new Shelves();
        var list = Listed("Shelved", "Remove");
        list.Children[0].Classes = new Classes(new[] { "Wide" });
        var grid = Built(Section(shelves, list));
        Settled(grid);

        var gone = LetOneGo(shelves, list, grid);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.That(gone.IsAlive, Is.False);
    }

    // The object shown outlives the row, and held it, and the page it stood in, through the values the row binds.
    [Test]
    public void ADiscardedRow_ListensToTheObjectItShowedNoMore()
    {
        var target = new Target();
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = Built(Section(target, name));
        Settled(grid);
        Assume.That(target.Listeners, Is.GreaterThan(0));

        DiscardedVisuals.PublishSubtree(RowOf(grid, name));
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.That(target.Listeners, Is.Zero);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference LetOneGo(Shelves shelves, ItemsDefinition list, PropertyGrid grid)
    {
        var taken = shelves.Shelved[1];
        var copy = list.Items.First(lines => ReferenceEquals(lines.Item, taken)).Lines[0];
        shelves.Shelved.Remove(taken);
        Settled(grid);
        return new WeakReference(copy);
    }

    public sealed class Catalog
    {
        public string[] Kinds { get; } = { "Wide", "Narrow" };

        public string Hint => "Pick one";

        public string Other => "Something else";
    }

    public sealed class FreshShelves
    {
        public List<Shelf> Fresh => Enumerable.Range(0, 3).Select(index =>
        {
            var shelf = new Shelf { Name = "Fresh " + index };
            shelf.Items.Add(new Shelf { Name = "A" });
            shelf.Items.Add(new Shelf { Name = "B" });
            return shelf;
        }).ToList();
    }

    public sealed class Values
    {
        public TrackingCollection<int> Sizes { get; } = new() { 1, 2, 3 };
    }

    private sealed class Joined : IMultiValueConverter
    {
        public object Convert(object[] value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            String.Join(" ", value);

        public object[] ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private sealed class Not : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is not true;

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }

    // Two items equal to each other are still two to hear: the first of them changing its answer is heard too.
    [Test]
    public void ALineShownOnlyForSomeItems_HearsEachOfTwoEqualItems()
    {
        var twins = new Twins();
        var list = Listed("Items", "Remove");
        var name = list.Children[0];
        name.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.Shown" });
        var grid = Built(Section(twins, list));
        Settled(grid);

        twins.Items[0].Shown = false;
        Settled(grid);

        Assert.That(RowsOf(grid, name), Has.Count.EqualTo(1));
    }

    // An inner list's button read off its outer item: an item given one later shows it on its items.
    [Test]
    public void AnInnerListsButtonReadOffEachItem_FollowsEachItemLater()
    {
        var shelves = new Shelves();
        shelves.Shelved[1].Remove = null;
        var grid = Built(Section(shelves, Nested()));
        Settled(grid);

        var given = new Doing();
        shelves.Shelved[1].Remove = given;
        Settled(grid);

        Assert.That(ButtonsOf(grid, "A"), Is.EqualTo(new[] { shelves.Shelved[0].Remove, given, shelves.Shelved[2].Remove }));
    }

    // Ten passes of bindings and layout; the rebuild count after them.
    private static long Settled(PropertyGrid grid)
    {
        for (var pass = 0; pass < 10; pass++)
        {
            TreeLoop.Flush(grid);
            grid.Measure(new Size<double>(400, 400), force: true);
            grid.Arrange(new Rect(0, 0, 400, 400));
        }

        return PropertyGrid.Rebuilds;
    }

    private static ItemsDefinition Listed(string path, string command)
    {
        var list = new ItemsDefinition
        {
            Header = path, IsExpanded = true, Binding = new Binding(path), ItemHeader = new Binding("Name")
        };
        list.SetBinding(ItemsDefinition.ItemActionProperty, new Binding(command));
        list.Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });
        return list;
    }

    private static ItemsDefinition Nested()
    {
        var inner = new ItemsDefinition
        {
            Header = "Items", IsExpanded = true, Binding = new Binding("Items"), ItemHeader = new Binding("Name")
        };
        inner.SetBinding(ItemsDefinition.ItemActionProperty, new Self { Path = "Inspected.Remove" });
        inner.Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });

        var outer = new ItemsDefinition
        {
            Header = "Shelved", IsExpanded = true, Binding = new Binding("Shelved"), ItemHeader = new Binding("Name")
        };
        outer.Children.Add(inner);
        return outer;
    }

    public sealed class Removing
    {
        public ICommand Remove { get; } = new Doing();
    }

    public sealed class RemovingAnew
    {
        public ICommand Remove => new Doing();
    }

    // An item equal to any other of its kind, as a record of equal values is.
    public sealed class Twin : INotifyPropertyChanged
    {
        private bool _shown = true;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Name { get; set; }

        public bool Shown
        {
            get => _shown;
            set
            {
                _shown = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Shown)));
            }
        }

        public override bool Equals(object other) => other is Twin;

        public override int GetHashCode() => 1;
    }

    public sealed class Twins
    {
        public TrackingCollection<Twin> Items { get; } = new() { new Twin { Name = "A" }, new Twin { Name = "B" } };
    }

    public sealed class Shelf : INotifyPropertyChanged
    {
        private string _name;
        private ICommand _remove = new Doing();
        private bool _shown = true;
        private bool _open;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Name
        {
            get => _name;
            set => Set(ref _name, value);
        }

        public ICommand Remove
        {
            get => _remove;
            set => Set(ref _remove, value);
        }

        public bool Shown
        {
            get => _shown;
            set => Set(ref _shown, value);
        }

        public bool Open
        {
            get => _open;
            set => Set(ref _open, value);
        }

        public TrackingCollection<Shelf> Items { get; } = new();

        /// <summary>What the shelf holds, a step deeper.</summary>
        public Shelf Inner { get; set; }

        public string[] Options => new[] { "Wide", "Narrow" };

        private void Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public sealed class Shelves
    {
        public Shelves()
        {
            for (var index = 0; index < 3; index++)
            {
                var shelf = new Shelf { Name = "Shelf " + index, Inner = new Shelf { Name = "Box " + index } };
                shelf.Items.Add(new Shelf { Name = "A" });
                shelf.Items.Add(new Shelf { Name = "B" });
                Shelved.Add(shelf);
            }
        }

        public TrackingCollection<Shelf> Shelved { get; } = new();

        public TrackingCollection<Shelf> Items => Shelved;
    }

    // Writing through one of those lines reaches the ITEM and nothing else - renaming the second socket leaves the
    // first alone, which is the whole point of a line per item.
    [Test]
    public void WritingThroughAnItemsLineReachesThatItem()
    {
        var node = new CanvasNode { Inputs = 2, Outputs = 0, Phrases = CanvasStrings.Current };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name")
        };
        sockets.Children.Add(name);

        var grid = Built(Section(item, sockets));

        grid.Write(RowsOf(grid, name)[1], "Bias");

        Assert.Multiple(() =>
        {
            Assert.That(node.InputPins[1].Name, Is.EqualTo("Bias"));
            Assert.That(node.InputPins[0].Name, Is.EqualTo("In 1"));
        });
    }

    // A socket added or dropped is a LINE appearing or going, which no amount of re-reading values can do. The grid
    // follows the collection it is showing and builds again.
    [Test]
    public void AddingToTheCollectionAddsItsLines()
    {
        var node = new CanvasNode { Inputs = 2, Outputs = 0 };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name")
        };
        sockets.Children.Add(name);

        var grid = Built(Section(item, sockets));

        node.Inputs = 4;

        Assert.That(RowsOf(grid, name).Count, Is.EqualTo(4));
    }

    // Three dots mean "there is more", and a button that silently drops something is not that. A list says what its
    // per-item button does, and the lines it makes wear it - there is nowhere else to say it, because those lines are
    // made as the grid builds.
    [Test]
    public void AnItemsLineCarriesWhatItsButtonDoes()
    {
        var node = new CanvasNode { Inputs = 1, Outputs = 0, Phrases = CanvasStrings.Current };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));
        var sockets = new ItemsDefinition
        {
            Header = "In",
            IsExpanded = true,
            Binding = new Binding("Element.InputPins"),
            ItemHeader = new Binding("Name"),
            ItemAction = new Doing(),
            ItemActionIcon = "CanvasBinIcon",
            ItemActionTip = "Remove this socket"
        };
        sockets.Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });

        var grid = Built(Section(item, sockets));
        var header = RowsWhoseHeaderIs(grid, "In 1");

        Assert.That(header, Is.Not.Null, "no line for the socket at all");
        Assert.Multiple(() =>
        {
            Assert.That(header.Definition.ShowActionButton, Is.True);
            Assert.That(header.Definition.ActionIcon, Is.EqualTo("CanvasBinIcon"), "it would still be three dots");
            Assert.That(header.Definition.ActionTip, Is.EqualTo("Remove this socket"));
        });
    }

    // A COLOR NOBODY HAS SET is still a line you can press. The node's accent is empty until somebody picks one - the
    // theme's is what it wears meanwhile - and a blank cell there is a color that can never be chosen.
    [Test]
    public void AColorLineWithNoValueStillOffersItsSwatch()
    {
        var node = new Graph.GraphNode { Kind = "Add", Title = "Add" };
        var item = new ElementItem(new CanvasNode(), new Rect(0, 0, 190, 110)) { Model = node };

        var accent = new ColorDefinition { Header = "Accent", Binding = new Binding("Model.Accent") };
        var grid = Built(Section(item, accent));
        TemplateRows(grid);

        var row = RowOf(grid, accent);

        Assert.That(row.Value, Is.Null, "the node has a color already, so this proves nothing");
        Assert.That(row.Editor, Is.Not.Null, "the line is blank, so there is nothing to pick a color with");
    }

    private sealed class Tinted
    {
        public Vector3F Light { get; set; } = new(1f, 0.5f, 0f);
        public Vector4F Diffuse { get; set; } = new(0f, 0f, 1f, 0.5f);
    }

    // A COLOR A GAME KEEPS AS NUMBERS is still picked as a color: the converter shows the vector as a Color and writes the
    // pick back as the same kind of vector, alpha and all.
    [Test]
    public void AColorStoredAsAVector_IsPickedAsAColor()
    {
        var tinted = new Tinted();
        var light = new ColorDefinition
        {
            Header = "Light", Binding = new Binding("Light") { Converter = new VectorToColorConverter() }
        };
        var diffuse = new ColorDefinition
        {
            Header = "Diffuse", Binding = new Binding("Diffuse") { Converter = new VectorToColorConverter() }
        };
        var grid = Built(Section(tinted, light, diffuse));

        var shown = RowOf(grid, light).Value;
        var lightWritten = grid.Write(RowOf(grid, light), Colors.Red);
        var diffuseWritten = grid.Write(RowOf(grid, diffuse), Color.FromRgba((byte)0, (byte)255, (byte)0, (byte)51));

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.EqualTo(new Color(new Vector3F(1f, 0.5f, 0f))));
            Assert.That(lightWritten && diffuseWritten, Is.True);
            Assert.That(tinted.Light, Is.EqualTo(new Vector3F(1f, 0f, 0f)));
            Assert.That(tinted.Diffuse.Y, Is.EqualTo(1f));
            Assert.That(tinted.Diffuse.W, Is.EqualTo(0.2f).Within(0.005f), "alpha preserved");
        });
    }

    // SHOWING a line must not set what it shows. The inspector's "Folded" box appeared the first time nodes were
    // selected, and the nodes folded - a selection doing something only a person clicking that box should do.
    [Test]
    public void ShowingABooleanLineDoesNotSetIt()
    {
        var node = new Graph.GraphNode { Kind = "Add", Title = "Add" };
        var item = new ElementItem(new CanvasNode(), new Rect(0, 0, 190, 110)) { Model = node };

        var folded = new BooleanDefinition { Header = "Folded", Binding = new Binding("Model.IsCollapsed") };
        var grid = Built(Section(item, folded));

        // The EDITOR built, which is what showing the line actually does - a row with no parts has nowhere to build one
        // and would prove nothing.
        TemplateRows(grid);

        Assert.That(node.IsCollapsed, Is.False, "the line folded the node by being shown");
    }

    // ...AND NOT WHEN IT IS SHOWN FOR SEVERAL THINGS AT ONCE. Click one node, then select them all: the line is built
    // again, now for many targets, and building it must still be a reading. It was not - every node folded the moment
    // the selection grew, which is the one thing a selection may not do.
    [Test]
    public void ShowingABooleanLineForSeveralThingsDoesNotSetThem()
    {
        var first = new Graph.GraphNode { Kind = "Add", Title = "Add" };
        var second = new Graph.GraphNode { Kind = "Mix", Title = "Mix" };
        var third = new Graph.GraphNode { Kind = "Out", Title = "Out", IsCollapsed = true };

        var folded = new BooleanDefinition { Header = "Folded", Binding = new Binding("Model.IsCollapsed") };

        // TWO THAT DISAGREE first: one folded, one not. The line cannot show either, so it goes mixed - which is the
        // state whose rule is "true for all".
        var section = new PropertySection { Header = "Node", IsExpanded = true };
        section.Properties.Add(folded);

        var grid = new PropertyGrid { Template = Chrome() };
        grid.Sections.Add(section);
        grid.SelectedObjects = new object[] { Item(first), Item(third) };

        Settle(grid);
        TemplateRows(grid);

        Assert.That(first.IsCollapsed, Is.False, "showing a line that cannot answer already folded a node");
        Assert.That(RowOf(grid, folded).IsMixed, Is.True, "the line is not mixed, so this proves nothing");

        // ...and NOW a selection they all agree on. The line takes its targets again and puts their answer in the box -
        // a change of what the box holds, raised exactly as a click raises it, while the line still counts as mixed.
        grid.SelectedObjects = new object[] { Item(first), Item(second) };

        Settle(grid);
        TemplateRows(grid);

        Assert.Multiple(() =>
        {
            Assert.That(first.IsCollapsed, Is.False, "selecting them all folded a node");
            Assert.That(second.IsCollapsed, Is.False, "selecting them all folded a node");
            Assert.That(third.IsCollapsed, Is.True, "the one that was folded came open by being shown");
        });
    }

    // A LINE IS ABOUT THE OBJECTS THAT HAVE WHAT IT ASKS FOR. A band takes wires along with the nodes, and a wire has
    // no "folded" - it is not an object that disagrees, it is one the line is not about. Counted as a disagreement, the
    // line goes mixed, and the rule for mixed is "make them all agree" - which folded every node in the graph.
    [Test]
    public void ALineIgnoresWhatCannotAnswerIt()
    {
        var first = new Graph.GraphNode { Kind = "Add", Title = "Add" };
        var second = new Graph.GraphNode { Kind = "Mix", Title = "Mix" };

        var folded = new BooleanDefinition { Header = "Folded", Binding = new Binding("Model.IsCollapsed") };
        var section = new PropertySection { Header = "Node", IsExpanded = true };
        section.Properties.Add(folded);

        var grid = new PropertyGrid { Template = Chrome() };
        grid.Sections.Add(section);

        // A wire is not an ElementItem at all, so "Model.IsCollapsed" finds nothing on it - which is exactly what a
        // selection of a whole graph hands the line.
        grid.SelectedObjects = new object[] { Item(first), new StrokeItem(Vector2<double>.Zero, Brushes.White, 2), Item(second) };

        Settle(grid);
        TemplateRows(grid);

        var row = RowOf(grid, folded);

        Assert.Multiple(() =>
        {
            Assert.That(row.IsMixed, Is.False, "something that cannot answer was read as an object that disagrees");
            Assert.That(row.Value, Is.False, "the line does not show what the nodes actually say");
            Assert.That(first.IsCollapsed, Is.False, "showing the line folded a node");
            Assert.That(second.IsCollapsed, Is.False, "showing the line folded a node");
        });
    }

    private static ElementItem Item(ICanvasNode model) =>
        new(new CanvasNode(), new Rect(0, 0, 190, 110)) { Model = model };

    private static void Settle(PropertyGrid grid)
    {
        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));
        TreeLoop.Flush(grid);
    }

    // Rows are REUSED as the grid rebuilds, and a line that reads nothing - an item's name - has to show nothing. One
    // that still had what the row held before it showed the count of the list that used to stand in that place.
    [Test]
    public void ALineThatReadsNothingShowsNothing()
    {
        var node = new CanvasNode { Inputs = 1, Outputs = 1 };
        var item = new ElementItem(node, new Rect(0, 0, 190, 110));

        var grid = Built(Section(item,
            Sockets("In", "Element.InputPins"),
            Sockets("Out", "Element.OutputPins")));

        // One more input, so the line that stood where the OUT list's name stood is now an input's name.
        node.Inputs = 2;

        Assert.That(RowsWhoseHeaderIs(grid, "In 2")?.Value, Is.Null, "the line is wearing the value of what it was");
    }

    private static ItemsDefinition Sockets(string header, string path)
    {
        var sockets = new ItemsDefinition
        {
            Header = header,
            IsExpanded = true,
            Binding = new Binding(path),
            ItemHeader = new Binding("Name")
        };

        sockets.Children.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });

        return sockets;
    }

    private class Doing : ICommand
    {
        public event EventHandler CanExecuteChanged;

        public bool CanExecute(object parameter) => true;

        public void Execute(object parameter)
        {
        }

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private static PropertyRow RowsWhoseHeaderIs(PropertyGrid grid, string header)
    {
        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;
            foreach (var child in host.VisualChildren)
            {
                if (child is PropertyRow row && Equals(row.Definition?.Header, header)) return row;
            }
        }

        return null;
    }

    // The command on the button of each line so named, top to bottom: none where a line has no button.
    private static List<ICommand> ButtonsOf(PropertyGrid grid, string header)
    {
        var found = new List<ICommand>();
        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;
            foreach (var child in host.VisualChildren)
            {
                if (child is not PropertyRow row || !Equals(row.Definition?.Header, header)) continue;
                found.Add(row.Definition.ShowActionButton ? row.Definition.ActionCommand : null);
            }
        }

        return found;
    }

    private static List<PropertyRow> RowsOf(PropertyGrid grid, PropertyDefinition definition)
    {
        var found = new List<PropertyRow>();

        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;
            foreach (var child in host.VisualChildren)
            {
                if (child is PropertyRow row && Shows(row, definition)) found.Add(row);
            }
        }

        return found;
    }

    private static List<string> Headers(PropertyGrid grid)
    {
        var found = new List<string>();

        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;
            foreach (var child in host.VisualChildren)
            {
                if (child is PropertyRow row) found.Add(row.Definition?.Header as string);
            }
        }

        return found;
    }

    // The whole reason the value is a binding and not a member name: everything the binding system can do comes with
    // it. A converter is the plainest proof - a name could never carry one.
    public struct Span2
    {
        public double Width { get; set; }
    }

    private sealed class Part
    {
        public double Mass { get; set; }

        public Span2 Size { get; set; }
    }

    private sealed class Holder
    {
        public Part Part { get; } = new();
    }

    public struct Spot
    {
        public string XText { get; set; }
    }

    private sealed class Placed
    {
        public Spot Position { get; set; }
    }

    // An exact number - a position far out, as its text - is edited with every digit, and written back as text.
    [Test]
    public void AnExactNumber_IsEditedWithEveryDigit_AndWrittenBackAsText()
    {
        var placed = new Placed { Position = new Spot { XText = "1000000000000000000000.000000003" } };
        var x = new NumericDefinition { Header = "X", Binding = new Binding("Position.XText"), IsExact = true };
        var grid = Built(Section(placed, x));
        TemplateRows(grid);
        var editor = (NumericUpDown)RowOf(grid, x).Editor;
        var shown = editor.ExactValue;

        editor.ExactValue = "1000000000000000000000.000000004";
        var written = placed.Position.XText;
        editor.ExactValue = null;

        Assert.Multiple(() =>
        {
            Assert.That(editor.IsExact, Is.True);
            Assert.That(shown, Is.EqualTo("1000000000000000000000.000000003"));
            Assert.That(written, Is.EqualTo("1000000000000000000000.000000004"));
            Assert.That(placed.Position.XText, Is.EqualTo(written), "emptied, nothing written");
            Assert.That(editor.ExactValue, Is.EqualTo(written), "and the line shows what it holds again");
        });
    }

    // What a write sets, said with it: a path through objects writes the last of them; a path into a struct writes the
    // object holding the struct, the struct's own property.
    [Test]
    public void AWrite_SaysTheObjectAndPropertyItSets()
    {
        var holder = new Holder();
        var mass = new NumericDefinition { Header = "Mass", Binding = new Binding("Part.Mass") };
        var width = new NumericDefinition { Header = "Width", Binding = new Binding("Part.Size.Width") };
        var grid = Built(Section(holder, mass, width));
        var seen = new List<PropertyValuesChangedEventArgs>();
        grid.ValueChanged += (_, about) => seen.Add(about);

        grid.Write(RowOf(grid, mass), 2.0);
        grid.Write(RowOf(grid, width), 3.0);

        Assert.Multiple(() =>
        {
            Assert.That(seen[0].WrittenObjects, Is.EqualTo(new object[] { holder.Part }));
            Assert.That(seen[0].WrittenProperty, Is.EqualTo("Mass"));
            Assert.That(seen[1].WrittenObjects, Is.EqualTo(new object[] { holder.Part }), "the struct's holder");
            Assert.That(seen[1].WrittenProperty, Is.EqualTo("Size"));
            Assert.That(holder.Part.Size.Width, Is.EqualTo(3.0));
        });
    }

    // A write nothing moves on from is settled at once; one still moving waits for the move to end, and is settled once.
    [Test]
    public void AWrite_IsSettledAtOnce_AMove_WhenItEnds()
    {
        var holder = new Holder();
        var mass = new NumericDefinition { Header = "Mass", Binding = new Binding("Part.Mass") };
        var grid = Built(Section(holder, mass));
        var committed = new List<PropertyValuesChangedEventArgs>();
        grid.ValueCommitted += (_, about) => committed.Add(about);

        grid.Write(RowOf(grid, mass), 2.0);
        Assert.That(committed, Has.Count.EqualTo(1), "a plain write");

        grid.Write(RowOf(grid, mass), 3.0, keepUnshown: true, interactive: true);
        grid.Write(RowOf(grid, mass), 4.0, keepUnshown: true, interactive: true);
        Assert.That(committed, Has.Count.EqualTo(1), "not while it moves");

        grid.CommitInteraction(RowOf(grid, mass));
        Assert.Multiple(() =>
        {
            Assert.That(committed, Has.Count.EqualTo(2), "once when it ends");
            Assert.That(committed[1].WrittenObjects, Is.EqualTo(new object[] { holder.Part }));
            Assert.That(holder.Part.Mass, Is.EqualTo(4.0));
        });
    }

    [Test]
    public void AValueBindingCarriesItsConverter()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition
        {
            Header = "Scale",
            Binding = new Binding("Scale") { Converter = new Doubling() }
        };

        var grid = Built(Section(target, scale));

        Assert.That(RowOf(grid, scale).Value, Is.EqualTo(6.0), "shown through the converter");

        grid.Write(RowOf(grid, scale), 10.0);
        Assert.That(target.Scale, Is.EqualTo(5.0), "and written back through it");
    }

    // A one-way binding is a value to LOOK at. Reporting a write that never happened would leave the inspector showing
    // a number the object never took.
    [Test]
    public void AOneWayValueIsNotWritten()
    {
        var target = new Target();
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") { Mode = BindingMode.OneWay } };
        var grid = Built(Section(target, name));

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, name).Value, Is.EqualTo("entity"), "read, like any other row");
            Assert.That(grid.Write(RowOf(grid, name), "changed"), Is.False, "and the write says it did not land");
            Assert.That(target.Name, Is.EqualTo("entity"));
        });
    }

    // The model moved on its own - another view wrote it, a simulation stepped. A row bound properly follows; one that
    // read a member name once would sit there showing a stale number.
    [Test]
    public void ARowFollowsTheObjectWhenSomethingElseChangesIt()
    {
        var target = new Target();
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = Built(Section(target, name));

        target.Name = "moved elsewhere";
        TreeLoop.Flush(grid);

        Assert.That(RowOf(grid, name).Value, Is.EqualTo("moved elsewhere"));
    }

    // Typing into a row writes the PROPERTY, converting on the way: an editor produces text and a double is what the
    // member takes.
    [Test]
    public void WritingConvertsToTheMembersType()
    {
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        Languages.Current = "ru";

        Assert.Multiple(() =>
        {
            Assert.That(scale.TryConvert("2.5", typeof(double), out var invariant), Is.True, "as a file writes it");
            Assert.That(invariant, Is.EqualTo(2.5));

            Assert.That(scale.TryConvert("2,5", typeof(double), out var local), Is.True, "as the application's language types it");
            Assert.That(local, Is.EqualTo(2.5));

            Assert.That(scale.TryConvert("not a number", typeof(double), out _), Is.False,
                "a value the member will not take is a refusal, not a crash");
        });
    }

    [Test]
    public void AFlagFlipsOnOneClick()
    {
        var target = new Target();
        var flag = new BooleanDefinition { Header = "Enabled", Binding = new Binding("IsEnabled") };
        var grid = Built(Section(target, flag));

        Assert.That(grid.ToggleRow(RowOf(grid, flag)), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(target.IsEnabled, Is.True, "written through to the object");
            Assert.That(RowOf(grid, flag).Value, Is.True, "and the row shows it");
        });

        grid.ToggleRow(RowOf(grid, flag));
        Assert.That(target.IsEnabled, Is.False, "and back again");
    }

    // A read-only row shows TEXT, not a disabled editor: that is both the honest look and what says it cannot be
    // edited. And every write it is asked for is refused.
    [Test]
    public void AReadOnlyRowShowsTextAndRefusesWrites()
    {
        var target = new Target();
        var locked = new StringDefinition { Header = "Locked", Binding = new Binding("Locked"), IsReadOnly = true };
        var open = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = Built(Section(target, locked, open));

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, locked).IsReadOnly, Is.True);
            Assert.That(RowOf(grid, locked).Editor, Is.Null, "no editor at all on a row nobody can edit");
            Assert.That(grid.Write(RowOf(grid, locked), "changed"), Is.False, "and the write is refused");
            Assert.That(target.Locked, Is.EqualTo(7));
            Assert.That(RowOf(grid, open).IsReadOnly, Is.False);
        });
    }

    // A read-only number reads as its editor would show it: its decimals, in the language's own way.
    [Test]
    public void AReadOnlyNumberShowsItsDecimalsInTheLanguage()
    {
        var target = new Target { Scale = 523.5987755 };
        var mass = new NumericDefinition { Header = "Mass used", Binding = new Binding("Scale"), IsReadOnly = true };
        Languages.Current = "ru";
        var grid = Built(Section(target, mass));
        TemplateRows(grid);
        TreeLoop.Flush(grid);

        Assert.That(TextsIn(RowOf(grid, mass)), Does.Contain("523,599"));
    }

    // What a number counts stands in its editor beside it, and after a read-only one; changed with the grid open, it shows.
    [Test]
    public void ANumbersUnitShowsWithIt()
    {
        var target = new Target { Scale = 5 };
        var distance = new NumericDefinition { Header = "Distance", Binding = new Binding("Scale"), Unit = "m" };
        var read = new NumericDefinition { Header = "Read", Binding = new Binding("Scale"), Unit = "m", IsReadOnly = true };
        var grid = Built(Section(target, distance, read));
        TemplateRows(grid);
        TreeLoop.Flush(grid);
        var editor = (NumericUpDown)RowOf(grid, distance).Editor;
        var unit = editor.Unit;

        distance.Unit = "м";

        Assert.Multiple(() =>
        {
            Assert.That(unit, Is.EqualTo("m"));
            Assert.That(editor.Value, Is.EqualTo(5), "the unit is no part of the value");
            Assert.That(((NumericUpDown)RowOf(grid, distance).Editor).Unit, Is.EqualTo("м"), "a switched language");
            Assert.That(TextsIn(RowOf(grid, read)), Does.Contain("5 m"));
        });
    }

    // Page Up and a scrub with Ctrl go ten steps, whatever the step; a line that snaps lands on whole steps.
    [Test]
    public void ANumbersLargeStepIsTenSteps_AndASnappingOneLandsOnThem()
    {
        var target = new Target { Scale = 5 };
        var share = new NumericDefinition { Header = "Share", Binding = new Binding("Scale"), Step = 0.05 };
        var whole = new NumericDefinition { Header = "Whole", Binding = new Binding("Scale"), Step = 2, SnapsToStep = true };
        var grid = Built(Section(target, share, whole));
        TemplateRows(grid);
        TreeLoop.Flush(grid);
        var shares = (NumericUpDown)RowOf(grid, share).Editor;
        var wholes = (NumericUpDown)RowOf(grid, whole).Editor;

        Assert.Multiple(() =>
        {
            Assert.That(shares.LargeChange, Is.EqualTo(0.5).Within(1e-9));
            Assert.That(shares.SnapsToSmallChange, Is.False);
            Assert.That(wholes.LargeChange, Is.EqualTo(20));
            Assert.That(wholes.SnapsToSmallChange, Is.True);
        });
    }

    // Objects that disagree leave a read-only number empty, not a crash on the empty text standing for no value.
    [Test]
    public void AReadOnlyNumberOfObjectsThatDisagreeShowsNothing()
    {
        var mass = new NumericDefinition { Header = "Mass used", Binding = new Binding("Scale"), IsReadOnly = true };
        var section = new PropertySection { Header = "Transform", IsExpanded = true };
        section.Properties.Add(mass);
        var grid = new PropertyGrid { Template = Chrome() };
        grid.Sections.Add(section);
        grid.SelectedObjects = new object[] { new Target { Scale = 1 }, new Target { Scale = 2 } };
        Settle(grid);
        TemplateRows(grid);
        TreeLoop.Flush(grid);

        var texts = TextsIn(RowOf(grid, mass));
        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, mass).IsMixed, Is.True, "the objects agree, so this proves nothing");
            Assert.That(texts, Has.Count.EqualTo(1), "one text");
            Assert.That(texts, Is.All.Empty, "and empty");
        });
    }

    private static List<string> TextsIn(IUIComponent root)
    {
        var texts = new List<string>();
        var stack = new Stack<IUIComponent>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var component = stack.Pop();
            if (component is TextBlock text)
                texts.Add(text.Text);

            foreach (var child in component.VisualChildren)
            {
                if (child is IUIComponent visual)
                    stack.Push(visual);
            }
        }

        return texts;
    }

    [Test]
    public void AnEnumPropertyFillsItsOwnChoices()
    {
        var choice = new SelectorDefinition
        {
            Header = "Visibility", Binding = new Binding("Visibility"), EnumType = typeof(Visibility)
        };

        Assert.That(choice.GetChoices(), Is.Not.Null);
        Assert.That(choice.GetChoices(), Does.Contain(Visibility.Collapsed));
    }

    // An enum's values named in the application's words: the list shows each through the line's template, and a line
    // that cannot be edited shows its value the same way.
    [Test]
    public void AnEnumPropertysTemplate_ShowsItsChoices_AndItsValueWhenReadOnly()
    {
        var named = new DataTemplate(() => new TemplateResult { RootComponent = new TextBlock() });
        var choice = new SelectorDefinition
        {
            Header = "Visibility", Binding = new Binding("Visibility"), EnumType = typeof(Visibility), ItemTemplate = named
        };
        var drop = new DropDown();

        choice.PrepareEditor(drop, Visibility.Collapsed);

        Assert.Multiple(() =>
        {
            Assert.That(drop.ItemTemplate, Is.SameAs(named));
            Assert.That(drop.SelectedItem, Is.EqualTo(Visibility.Collapsed));
            Assert.That(choice.ValueFor(), Is.SameAs(named));
            choice.ValuePath = "Value";
            Assert.That(choice.ValueFor(), Is.Null, "a value that is not the choice itself is shown as text");
        });
    }

    // A definition is in the inspector's LOGICAL tree, so its own properties bind like any element's: against the
    // DataContext the grid stands in. That is what makes a list of choices owned by a view-model reachable without a
    // provider of any kind - the thing this control used to need one for.
    [Test]
    public void ADefinitionsOwnPropertiesBindToTheGridsDataContext()
    {
        var choices = new[] { "Steel", "Glass" };
        var target = new Target();
        var material = new SelectorDefinition { Header = "Material", Binding = new Binding("Name") };

        var section = new PropertySection { Header = "General", Target = target, IsExpanded = true };
        section.Properties.Add(material);

        var grid = Built(section);
        grid.DataContext = new Model { Materials = choices };
        TreeLoop.Flush(grid);

        material.SetBinding(SelectorDefinition.ItemsSourceProperty, new Binding("Materials"));
        TreeLoop.Flush(grid);

        Assert.That(material.ItemsSource, Is.EquivalentTo(choices),
            "the definition reached the view-model through the tree it stands in");
    }

    // ...and with a value to fall back on it still shows the view-model's: the rows are built with the section in the
    // tree, where the view-model is, not while it is taken out to be laid again.
    [Test]
    public void ALineReadOnlyByTheViewModel_FollowsIt_NotItsFallback()
    {
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        name.SetBinding(nameof(PropertyDefinition.IsReadOnly), new Binding("Shown") { FallbackValue = false });
        var over = new CompositeDefinition { Header = "Over", IsExpanded = true };
        over.Children.Add(name);
        var model = new Shelf { Shown = true };
        var grid = Built(Section(new Target(), over));
        grid.DataContext = model;
        Settled(grid);
        var held = RowOf(grid, name).IsReadOnly;

        model.Shown = false;
        Settled(grid);
        var freed = RowOf(grid, name).IsReadOnly;
        model.Shown = true;
        Settled(grid);

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.True);
            Assert.That(freed, Is.False);
            Assert.That(RowOf(grid, name).IsReadOnly, Is.True);
        });
    }

    // ...AND THE OBJECT IT IS POINTED AT is reachable too, through Inspected. Two different questions on one line - the
    // panel's own view-model and the thing being edited - so they are two different ways in, and neither takes the
    // other's slot.
    [Test]
    public void ADefinitionCanBeWrittenToDependOnWhatItIsPointedAt()
    {
        var target = new Target { IsEnabled = true };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };

        scale.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.IsEnabled" });

        var grid = Built(Section(target, scale));

        Assert.That(RowsOf(grid, scale), Has.Count.EqualTo(1), "the line was written for an object that admits it");

        // ...and the same line, pointed at something that says no, is not built at all.
        target.IsEnabled = false;
        TreeLoop.Flush(grid);
        grid.Rebuild();

        Assert.That(RowsOf(grid, scale), Is.Empty, "the line stayed after the object it is about said it should not");
    }

    // NOTHING WHILE SEVERAL ARE SELECTED: the line then stands for all of them, and no single one of them is what it is
    // about - so a condition read off "the object" has no honest answer and the line is left out.
    [Test]
    public void WhatALineIsPointedAtIsNothingForAMultipleSelection()
    {
        var one = new Target { IsEnabled = true };
        var two = new Target { IsEnabled = true };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };

        scale.SetBinding(nameof(PropertyDefinition.IsVisible), new Self { Path = "Inspected.IsEnabled", FallbackValue = false });

        var section = new PropertySection { Header = "General", IsExpanded = true };

        section.Properties.Add(scale);

        var grid = new PropertyGrid { Template = Chrome(), SelectedObjects = new[] { one, two } };

        grid.Sections.Add(section);
        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));

        Assert.That(scale.Inspected, Is.Null, "one of several selected objects was taken as what the line is about");
    }

    // A line that says it is not shown is not built at all - which is what an inspector with a "show advanced" switch
    // is made of, and the switch itself is an ordinary binding.
    [Test]
    public void AnInvisibleDefinitionGetsNoRow()
    {
        var target = new Target();
        var shown = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var hidden = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale"), IsVisible = false };
        var grid = Built(Section(target, shown, hidden));

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, shown), Is.Not.Null);
            Assert.That(RowOf(grid, hidden), Is.Null, "no row at all, not a hidden one");
        });
    }

    // ...and it comes BACK. An inspector whose lines belong to what is selected turns them on and off while it is open,
    // so the grid has to hear a definition change its mind - reading IsVisible once at build time made it a switch that
    // only ever worked before anybody could see it.
    [Test]
    public void ALineTurnedVisibleGetsItsRow()
    {
        var target = new Target();
        var hidden = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale"), IsVisible = false };
        var grid = Built(Section(target, hidden));

        Assert.That(RowOf(grid, hidden), Is.Null);

        hidden.IsVisible = true;
        Settled(grid);

        Assert.That(RowOf(grid, hidden), Is.Not.Null, "the grid has to rebuild when a line says it is shown again");
    }

    // Three axes read-only by one value of the view model: the rows are built once for them, not once for each.
    [Test]
    public void LinesChangingTogether_AreBuiltOnce()
    {
        var lines = Enumerable.Range(0, 3)
            .Select(at => new NumericDefinition { Header = "Scale " + at, Binding = new Binding("Scale") }).ToArray();
        var grid = Built(Section(new Target(), lines));
        var stood = RowOf(grid, lines[0]);

        foreach (var line in lines)
            line.IsReadOnly = true;

        Assert.That(RowOf(grid, lines[0]), Is.SameAs(stood), "nothing is built before the next layout");
        Settled(grid);
        Assert.That(lines.Select(line => RowOf(grid, line).IsReadOnly), Is.All.True);
    }

    // A rebuild requested during a rebuild must not re-enter (it would add sections twice). Reading this property makes
    // a definition visible, requesting a rebuild mid-pass.
    private sealed class Tripwire : INotifyPropertyChanged
    {
        private bool _tripped;

        public PropertyDefinition Flip;

        public string Name
        {
            get
            {
                if (!_tripped && Flip != null)
                {
                    _tripped = true;
                    Flip.IsVisible = true;
                }

                return "tripwire";
            }
        }

        public event PropertyChangedEventHandler PropertyChanged
        {
            add { }
            remove { }
        }
    }

    [Test]
    public void ARebuildAskedForFromInsideOneDoesNotDoubleTheSections()
    {
        var target = new Tripwire();
        var shown = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var late = new StringDefinition { Header = "Late", Binding = new Binding("Name"), IsVisible = false };
        target.Flip = late;

        var grid = Built(Section(target, shown, late));
        var section = grid.Sections[0];

        Assert.Multiple(() =>
        {
            Assert.That(Count(grid, section), Is.EqualTo(1),
                "the section is in the host ONCE, however many rebuilds were asked for while one was running");
            Assert.That(RowOf(grid, late), Is.Not.Null, "and the line the inner pass asked for is there");
        });
    }

    private static int Count(IUIComponent root, IUIComponent wanted)
    {
        var found = 0;
        var stack = new Stack<IUIComponent>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (ReferenceEquals(node, wanted)) found++;
            foreach (var child in node.VisualChildren) stack.Push(child);
        }

        return found;
    }

    // The WHOLE LINE opens a composite, not only the fourteen pixels of chevron beside it. Raised on the LABEL inside
    // the name presenter, which is where a press actually lands - and the point of the test: the old left-button
    // event was DIRECT, so a handler on the presenter heard nothing at all, and only a bubbling event reaches the row from
    // whatever the template put under the pointer.
    [Test]
    public void PressingTheNameOpensAComposite()
    {
        var target = new Target();
        var x = new NumericDefinition { Header = "X", Binding = new Binding("Scale") };
        // The header IS the label, so the press can be raised on the very element the name presenter holds - which is
        // where a real press lands, and the whole point of the test.
        var label = new TextBlock { Text = "Position" };
        var composite = new CompositeDefinition { Header = label };
        composite.Children.Add(x);

        var grid = Built(Section(target, composite));
        var row = RowOf(grid, composite);

        row.Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
        {
            var name = new ContentPresenter();
            var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = name };
            result.RegisterName("PART_Name", name);
            return result;
        });

        row.Measure(new Size<double>(400, 40), force: true);
        row.Arrange(new Rect(0, 0, 400, 40));

        PointerInput.Press(label);

        Assert.Multiple(() =>
        {
            Assert.That(composite.IsExpanded, Is.True);
            Assert.That(RowOf(grid, x), Is.Not.Null);
        });
    }

    // ...and anywhere ELSE on the line does too - the value half of a composite row holds no editor, so there is nothing
    // there for a press to mean instead.
    [Test]
    public void PressingTheValueHalfOpensACompositeToo()
    {
        var target = new Target();
        var x = new NumericDefinition { Header = "X", Binding = new Binding("Scale") };
        var composite = new CompositeDefinition { Header = "Position" };
        composite.Children.Add(x);

        var grid = Built(Section(target, composite));
        var row = RowOf(grid, composite);
        var value = new TextBlock { Text = "-" };

        row.Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
        {
            var host = new ContentPresenter { Content = value };
            var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = host };
            result.RegisterName("PART_Layout", host);
            return result;
        });

        row.Measure(new Size<double>(400, 40), force: true);
        row.Arrange(new Rect(0, 0, 400, 40));

        PointerInput.Press(value);

        Assert.That(composite.IsExpanded, Is.True);
    }

    // ...but NOT through a button on that line. One press cannot both press the button and fold away the thing it was
    // pressed on.
    [Test]
    public void PressingAButtonOnACompositeDoesNotOpenIt()
    {
        var target = new Target();
        var x = new NumericDefinition { Header = "X", Binding = new Binding("Scale") };
        var composite = new CompositeDefinition { Header = "Position" };
        composite.Children.Add(x);

        var grid = Built(Section(target, composite));
        var row = RowOf(grid, composite);
        var button = new Adamantium.UI.Controls.Buttons.Button { Content = "+" };

        row.Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
        {
            var host = new ContentPresenter { Content = button };
            var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = host };
            result.RegisterName("PART_Layout", host);
            return result;
        });

        row.Measure(new Size<double>(400, 40), force: true);
        row.Arrange(new Rect(0, 0, 400, 40));

        PointerInput.Press(button);

        Assert.That(composite.IsExpanded, Is.False, "the press went through the button and folded the row");
    }

    // A composite row is a node: folded it shows one line, opened it adds its children, indented one level.
    [Test]
    public void ACompositeDefinitionOpensIntoItsChildren()
    {
        var target = new Target();
        var x = new NumericDefinition { Header = "X", Binding = new Binding("Scale") };
        var composite = new CompositeDefinition { Header = "Position" };
        composite.Children.Add(x);

        var grid = Built(Section(target, composite));

        Assert.That(RowOf(grid, x), Is.Null, "folded: the child has no row at all, not a hidden one");

        grid.ToggleComposite(RowOf(grid, composite));

        Assert.Multiple(() =>
        {
            Assert.That(composite.IsExpanded, Is.True);
            Assert.That(RowOf(grid, x), Is.Not.Null);
            Assert.That(RowOf(grid, x).Indent, Is.EqualTo(grid.Indent).Within(0.01), "one level in");
            Assert.That(RowOf(grid, composite).Indent, Is.EqualTo(0).Within(0.01));
        });
    }

    // The width belongs to the GRID, and every row reads that one number - a per-row width would let the halves of two
    // rows drift apart and the inspector would read as a staircase.
    [Test]
    public void TheNameWidthIsOneNumberForEveryRow()
    {
        var target = new Target();
        var first = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var second = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = Built(Section(target, first, second));

        grid.NameColumnWidth = 200;
        Assert.That(grid.NameColumnWidth, Is.EqualTo(200));

        grid.NameColumnWidth = 5;
        Assert.That(grid.NameColumnWidth, Is.EqualTo(grid.MinNameColumnWidth),
            "and it cannot be squeezed past the minimum, however far the grip is dragged");
    }

    // ---- Several objects at once -----------------------------------------------------------------------------------

    private static PropertyGrid MultiGrid(PropertyDefinition definition, params Target[] targets)
    {
        var section = new PropertySection { Header = "General", IsExpanded = true };
        section.Properties.Add(definition);

        var grid = Built(section);
        grid.MixedText = "multiple values";
        grid.SelectedObjects = targets;

        // Again, because the selection arrives AFTER the first pass and a row finds its editor once a pass has run.
        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));
        return grid;
    }

    // An editor almost always has several things selected. One definition then stands for the same property on all of
    // them: it shows their common value, and SAYS SO when they differ instead of showing a blank that reads as "empty".
    [Test]
    public void SeveralObjectsShowTheirCommonValue()
    {
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = MultiGrid(name, new Target { Name = "same" }, new Target { Name = "same" });

        var row = RowOf(grid, name);
        Assert.Multiple(() =>
        {
            Assert.That(row.Value, Is.EqualTo("same"));
            Assert.That(row.IsMixed, Is.False);
        });
    }

    [Test]
    public void SeveralObjectsThatDisagreeSaySo()
    {
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = MultiGrid(name, new Target { Name = "one" }, new Target { Name = "two" });

        var row = RowOf(grid, name);
        Assert.Multiple(() =>
        {
            Assert.That(row.IsMixed, Is.True, "the row says the objects differ");
            Assert.That(row.Value, Is.Null, "and shows no value, because there is none to show");
        });
    }

    [Test]
    public void WritingReachesEverySelectedObject()
    {
        var flag = new BooleanDefinition { Header = "Enabled", Binding = new Binding("IsEnabled") };
        var first = new Target { IsEnabled = false };
        var second = new Target { IsEnabled = true };
        var grid = MultiGrid(flag, first, second);

        Assert.That(RowOf(grid, flag).IsMixed, Is.True, "one on, one off");

        grid.ToggleRow(RowOf(grid, flag));

        Assert.Multiple(() =>
        {
            Assert.That(first.IsEnabled, Is.True);
            Assert.That(second.IsEnabled, Is.True, "both, and to the SAME value - mixed resolves to true");
            Assert.That(RowOf(grid, flag).IsMixed, Is.False, "and they no longer disagree");
        });
    }

    [Test]
    public void ChangingTheObjectRebuildsTheRows()
    {
        var first = new Target { Name = "one" };
        var second = new Target { Name = "two" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };

        var section = new PropertySection { Header = "General", IsExpanded = true };
        section.Properties.Add(name);

        var grid = Built(section);
        grid.SelectedObject = first;
        Assert.That(RowOf(grid, name).Value, Is.EqualTo("one"));

        grid.SelectedObject = second;
        Assert.That(RowOf(grid, name).Value, Is.EqualTo("two"), "the section follows the selection");
    }

    // A color is a value like any other: the line reads one and writes one back.
    [Test]
    public void AColorLineReadsAndWritesAColor()
    {
        var target = new Target();
        var tint = new ColorDefinition { Header = "Tint", Binding = new Binding("Tint") };
        var grid = Built(Section(target, tint));

        Assert.That(RowOf(grid, tint).Value, Is.EqualTo(Colors.CornflowerBlue));

        Assert.That(grid.Write(RowOf(grid, tint), Colors.Goldenrod), Is.True);
        Assert.That(target.Tint, Is.EqualTo(Colors.Goldenrod));
    }

    // The line writes the object's property, never the brush it finds there: others may paint with that one.
    [Test]
    public void ABrushLinePutsANewBrushInTheProperty_AsStrongAsTheOneHeld()
    {
        var held = new SolidColorBrush(Colors.Tomato, 0.5);
        var target = new Target { Fill = held };
        var fill = new SolidColorBrushDefinition { Header = "Fill", Binding = new Binding("Fill") };
        var grid = Built(Section(target, fill));

        Assert.That(grid.Write(RowOf(grid, fill), Colors.Goldenrod), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(held.Color, Is.EqualTo(Colors.Tomato), "the brush held stays as it was");
            Assert.That(((SolidColorBrush)target.Fill).Color, Is.EqualTo(Colors.Goldenrod));
            Assert.That(target.Fill.Opacity, Is.EqualTo(0.5));
        });
    }

    // A frozen brush is replaced as any other is.
    [Test]
    public void AFrozenBrushIsReplacedRatherThanPainted()
    {
        var target = new Target();
        var before = target.Frozen;

        var frozen = new SolidColorBrushDefinition { Header = "Frozen", Binding = new Binding("Frozen") };
        var grid = Built(Section(target, frozen));

        Assert.That(grid.Write(RowOf(grid, frozen), Colors.Goldenrod), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(target.Frozen, Is.Not.SameAs(before), "a new brush, because the old one cannot be painted");
            Assert.That(((SolidColorBrush)target.Frozen).Color, Is.EqualTo(Colors.Goldenrod));
            Assert.That(((SolidColorBrush)before).Color, Is.EqualTo(Colors.Tomato), "and the shared one is untouched");
        });
    }

    // The "..." button is the line's, not the inspector's: off everywhere until a line asks for it, so an inspector of
    // lines that offer nothing shows no buttons at all.
    [Test]
    public void TheActionButtonIsOffUnlessTheLineAsksForIt()
    {
        var target = new Target();
        var plain = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var offering = new StringDefinition
        {
            Header = "Tag",
            Binding = new Binding("Name"),
            ShowActionButton = true
        };
        var grid = Built(Section(target, plain, offering));

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, plain).ShowActionButton, Is.False);
            Assert.That(RowOf(grid, offering).ShowActionButton, Is.True, "the row mirrors what the line asked for");
        });
    }

    // What the button DOES is the application's business. The inspector only hands over what the line is pointed at -
    // one object, or all of them when several are selected.
    [Test]
    public void TheActionButtonRunsTheApplicationsCommand()
    {
        var target = new Target();
        var command = new Recording();
        var tag = new StringDefinition
        {
            Header = "Tag",
            Binding = new Binding("Name"),
            ShowActionButton = true,
            ActionCommand = command
        };
        var grid = Built(Section(target, tag));

        Assert.That(RowOf(grid, tag).RunAction(), Is.True);
        Assert.That(command.Ran, Is.SameAs(target), "the one object the line is pointed at");
    }

    [Test]
    public void TheActionButtonHandsOverEveryObjectWhenSeveralAreSelected()
    {
        var first = new Target();
        var second = new Target();
        var command = new Recording();
        var tag = new StringDefinition
        {
            Header = "Tag",
            Binding = new Binding("Name"),
            ShowActionButton = true,
            ActionCommand = command
        };
        var grid = MultiGrid(tag, first, second);

        Assert.That(RowOf(grid, tag).RunAction(), Is.True);
        Assert.That(command.Ran, Is.EqualTo(new object[] { first, second }));
    }

    // A command that says it cannot run must not be run - and the row must SAY the press did nothing rather than
    // reporting a press that never reached anything.
    [Test]
    public void AnActionThatCannotRunIsNotRun()
    {
        var target = new Target();
        var command = new Recording { CanRun = false };
        var tag = new StringDefinition
        {
            Header = "Tag",
            Binding = new Binding("Name"),
            ShowActionButton = true,
            ActionCommand = command
        };
        var grid = Built(Section(target, tag));

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, tag).RunAction(), Is.False);
            Assert.That(command.Ran, Is.Null);
        });
    }

    // The button SAYS so before it is pressed: grayed while its command cannot run, back as soon as it can.
    [Test]
    public void TheActionButtonIsGrayedWhileItsCommandCannotRun()
    {
        var target = new Target();
        var command = new Recording { CanRun = false };
        var tag = new StringDefinition
        {
            Header = "Tag",
            Binding = new Binding("Name"),
            ShowActionButton = true,
            ActionCommand = command
        };
        var grid = Built(Section(target, tag));
        var action = new Adamantium.UI.Controls.Buttons.Button();
        var row = RowOf(grid, tag);
        row.Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
        {
            var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = action };
            result.RegisterName("PART_Action", action);
            return result;
        });
        row.Measure(new Size<double>(400, 40), force: true);
        row.Arrange(new Rect(0, 0, 400, 40));

        var grayed = action.IsEnabled;
        command.CanRun = true;
        command.RaiseCanExecuteChanged();
        var back = action.IsEnabled;
        command.CanRun = false;
        command.RaiseCanExecuteChanged();

        Assert.Multiple(() =>
        {
            Assert.That(grayed, Is.False, "grayed while the command cannot run");
            Assert.That(back, Is.True, "back once it can");
            Assert.That(action.IsEnabled, Is.False, "grayed again");
        });
    }

    // A line offering the button but no command: pressing it is a no-op, not a crash.
    [Test]
    public void AButtonWithNoCommandDoesNothing()
    {
        var target = new Target();
        var tag = new StringDefinition { Header = "Tag", Binding = new Binding("Name"), ShowActionButton = true };
        var grid = Built(Section(target, tag));

        Assert.That(RowOf(grid, tag).RunAction(), Is.False);
    }

    // Two objects each holding their OWN brush of the same color hold, as far as the line is concerned, the same
    // value - a brush has no equality of its own, so comparing them by reference would have the row reporting a
    // difference nobody can see.
    [Test]
    public void TwoBrushesOfOneColorAreNotADifference()
    {
        var fill = new SolidColorBrushDefinition { Header = "Fill", Binding = new Binding("Fill") };
        var grid = MultiGrid(fill, new Target(), new Target());

        var row = RowOf(grid, fill);
        Assert.Multiple(() =>
        {
            Assert.That(row.Target, Is.Not.SameAs(row.Targets[1]));
            Assert.That(((Target)row.Targets[0]).Fill, Is.Not.SameAs(((Target)row.Targets[1]).Fill),
                "two brushes, not one - which is what makes this worth asserting");
            Assert.That(row.IsMixed, Is.False, "and the line shows the color they agree on");
        });
    }

    [Test]
    public void TwoBrushesOfDifferentColorsStillDisagree()
    {
        var second = new Target();
        ((SolidColorBrush)second.Fill).Color = Colors.Goldenrod;

        var fill = new SolidColorBrushDefinition { Header = "Fill", Binding = new Binding("Fill") };
        var grid = MultiGrid(fill, new Target(), second);

        Assert.That(RowOf(grid, fill).IsMixed, Is.True);
    }

    // A row of disagreeing objects KEEPS its editor: putting one value on all of them is the point of selecting
    // several, and a row with nothing in it cannot be filled.
    [Test]
    public void ARowTheObjectsDisagreeOnCanStillBeEdited()
    {
        var first = new Target { Name = "one" };
        var second = new Target { Name = "two" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = MultiGrid(name, first, second);

        TemplateRows(grid);

        var row = RowOf(grid, name);
        Assert.That(row.Editor, Is.Not.Null, "the editor is there even with nothing to show");

        Assert.That(grid.Write(row, "agreed"), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(first.Name, Is.EqualTo("agreed"));
            Assert.That(second.Name, Is.EqualTo("agreed"));
            Assert.That(row.IsMixed, Is.False, "and they no longer disagree");
        });
    }

    // The conversion has to know the type even when there is no common value to read it off - otherwise what was typed
    // reaches a double-valued property as a string. Typed the way the application's language writes it, which is what the
    // grid reads first: "7,5" means 7.5 in Russian and 75 in English.
    [Test]
    public void ANumberTypedIntoADisagreeingRowIsStillConverted()
    {
        var first = new Target { Scale = 1 };
        var second = new Target { Scale = 2 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = MultiGrid(scale, first, second);

        var row = RowOf(grid, scale);
        Assert.That(row.IsMixed, Is.True);

        Languages.Current = "ru";
        Assert.That(grid.Write(row, "7,5"), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(first.Scale, Is.EqualTo(7.5));
            Assert.That(second.Scale, Is.EqualTo(7.5));
        });
    }

    // A color swatch has no empty state - it is a color or it is nothing. So that one row stays blank rather than
    // standing there showing a color neither object holds.
    [Test]
    public void AColorRowTheObjectsDisagreeOnStaysBlank()
    {
        var second = new Target { Tint = Colors.Goldenrod };
        var tint = new ColorDefinition { Header = "Tint", Binding = new Binding("Tint") };
        var grid = MultiGrid(tint, new Target(), second);

        TemplateRows(grid);

        var row = RowOf(grid, tint);
        Assert.Multiple(() =>
        {
            Assert.That(row.IsMixed, Is.True);
            Assert.That(row.Editor, Is.Null, "no swatch, because there is no color it could honestly show");
        });
    }

    // An empty editor says nothing on its own, and "nothing" is not what happened - a double cannot hold nothing at
    // all. So the editor's prompt says the objects hold more than one value, and it goes once they agree.
    [Test]
    public void ADisagreeingEditorSaysSoAndStopsWhenTheyAgree()
    {
        var first = new Target { Scale = 1 };
        var second = new Target { Scale = 2 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = MultiGrid(scale, first, second);

        TemplateRows(grid);

        var row = RowOf(grid, scale);
        Assert.That(row.Editor, Is.InstanceOf<NumericUpDown>());
        Assert.That(((NumericUpDown)row.Editor).Placeholder, Is.EqualTo(grid.MixedText));

        Assert.That(grid.Write(row, 7.0), Is.True);
        Assert.That(((NumericUpDown)row.Editor).Placeholder, Is.Null, "they agree now - there is nothing to say");
    }

    // A line's own placeholder - what an empty one stands for - shows in its editor; objects that disagree say that.
    [Test]
    public void ALinesPlaceholderShowsInItsEditor_UntilTheObjectsDisagree()
    {
        var first = new Target { Name = string.Empty };
        var second = new Target { Name = string.Empty };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name"), Placeholder = "From the system" };
        var grid = MultiGrid(name, first, second);
        TemplateRows(grid);
        var agreed = ((TextBox)RowOf(grid, name).Editor).Placeholder;
        name.Placeholder = "Said again";
        var changed = ((TextBox)RowOf(grid, name).Editor).Placeholder;

        second.Name = "Other";
        grid.SelectedObjects = new[] { first, second };
        TemplateRows(grid);
        var mixed = ((TextBox)RowOf(grid, name).Editor).Placeholder;

        Assert.Multiple(() =>
        {
            Assert.That(agreed, Is.EqualTo("From the system"));
            Assert.That(changed, Is.EqualTo("Said again"), "a placeholder changed with the grid open did not show");
            Assert.That(mixed, Is.EqualTo(grid.MixedText), "the objects' disagreement is what an empty editor says");
        });
    }

    // The point of the whole thing: the caption appears ONLY where the objects really hold different values. A row they
    // all agree on shows that value, however many of them are selected.
    [Test]
    public void OnlyTheRowsThatReallyDifferSaySo()
    {
        var first = new Target { Name = "Player", Scale = 1 };
        var second = new Target { Name = "Enemy", Scale = 1 };

        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };

        var section = new PropertySection { Header = "General", IsExpanded = true };
        section.Properties.Add(name);
        section.Properties.Add(scale);

        var grid = Built(section);
        grid.SelectedObjects = new[] { first, second };
        TemplateRows(grid);

        var differing = RowOf(grid, name);
        var agreed = RowOf(grid, scale);

        Assert.Multiple(() =>
        {
            Assert.That(differing.IsMixed, Is.True);
            Assert.That(((TextBox)differing.Editor).Placeholder, Is.EqualTo(grid.MixedText));

            Assert.That(agreed.IsMixed, Is.False, "they hold the same number");
            Assert.That(agreed.Value, Is.EqualTo(1.0), "so the row shows it");
            Assert.That(((NumericUpDown)agreed.Editor).Placeholder, Is.Null, "and says nothing about a difference");
        });
    }

    // A hundred objects that agree are still one value, not a hundred.
    [Test]
    public void ManyObjectsThatAgreeShowTheirValue()
    {
        var targets = new Target[100];
        for (var i = 0; i < targets.Length; i++) targets[i] = new Target { Name = "shared" };

        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = MultiGrid(name, targets);

        TemplateRows(grid);

        var row = RowOf(grid, name);
        Assert.Multiple(() =>
        {
            Assert.That(row.IsMixed, Is.False);
            Assert.That(row.Value, Is.EqualTo("shared"));
            Assert.That(((TextBox)row.Editor).Placeholder, Is.Null);
        });
    }

    // And a hundred that do not agree still say it in one phrase - what each of them holds is not something a row can
    // show, and trying would fill it with a line nobody can read.
    [Test]
    public void ManyObjectsThatDisagreeSaySoInOnePhrase()
    {
        var targets = new Target[100];
        for (var i = 0; i < targets.Length; i++) targets[i] = new Target { Name = $"object {i}" };

        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = MultiGrid(name, targets);

        TemplateRows(grid);

        var row = RowOf(grid, name);
        Assert.Multiple(() =>
        {
            Assert.That(row.IsMixed, Is.True);
            Assert.That(((TextBox)row.Editor).Placeholder, Is.EqualTo(grid.MixedText));
        });
    }

    // An unticked box on a row where half the objects are ticked would be a plain lie. Indeterminate, and one flip
    // resolves them all - to TRUE, because leaving them disagreeing is the one thing nobody asked for.
    [Test]
    public void ABooleanTheObjectsDisagreeOnIsIndeterminate()
    {
        var first = new Target { IsEnabled = true };
        var second = new Target { IsEnabled = false };
        var enabled = new BooleanDefinition { Header = "Enabled", Binding = new Binding("IsEnabled") };
        var grid = MultiGrid(enabled, first, second);

        TemplateRows(grid);

        var row = RowOf(grid, enabled);
        Assert.That(row.Editor, Is.InstanceOf<ToggleButton>());
        Assert.That(((ToggleButton)row.Editor).IsChecked, Is.Null, "neither on nor off - they disagree");

        Assert.That(grid.ToggleRow(row), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(first.IsEnabled, Is.True);
            Assert.That(second.IsEnabled, Is.True);
            Assert.That(((ToggleButton)row.Editor).IsChecked, Is.True);
        });
    }

    private static List<string> HeadersOf(PropertyGrid grid)
    {
        var headers = new List<string>();
        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;
            foreach (var child in host.VisualChildren)
            {
                if (child is PropertyRow row) headers.Add(row.Definition.Header as string);
            }
        }

        return headers;
    }

    private static PropertyGrid Searchable()
    {
        var target = new Target();

        var general = new PropertySection { Header = "General", Target = target, IsExpanded = true };
        general.Properties.Add(new StringDefinition { Header = "Name", Binding = new Binding("Name") });
        general.Properties.Add(new BooleanDefinition { Header = "Enabled", Binding = new Binding("IsEnabled") });

        var transform = new PropertySection { Header = "Transform", Target = target, IsExpanded = true };
        var position = new CompositeDefinition { Header = "Position", IsExpanded = true };
        position.Children.Add(new NumericDefinition { Header = "Scale X", Binding = new Binding("Scale") });
        position.Children.Add(new NumericDefinition { Header = "Offset", Binding = new Binding("Scale") });
        transform.Properties.Add(position);

        return Built(general, transform);
    }

    // An inspector of a real object runs to dozens of rows, and scrolling for the one being looked for is the thing a
    // search replaces.
    [Test]
    public void SearchKeepsOnlyTheRowsThatCarryIt()
    {
        var grid = Searchable();
        Assert.That(HeadersOf(grid), Does.Contain("Enabled"));

        grid.SearchText = "name";
        Assert.That(HeadersOf(grid), Is.EqualTo(new[] { "Name" }), "and case is not what a search is about");

        grid.SearchText = null;
        Assert.That(HeadersOf(grid), Does.Contain("Enabled"), "cleared, the inspector is whole again");
    }

    // A composite whose CHILD is the answer has to stand: hiding the parent would hide what was found.
    [Test]
    public void SearchKeepsTheParentOfWhatItFound()
    {
        var grid = Searchable();

        grid.SearchText = "offset";
        Assert.That(HeadersOf(grid), Is.EqualTo(new[] { "Position", "Offset" }));
    }

    // Asking for a section by name means the whole of it, not the one row that happens to repeat the word.
    [Test]
    public void SearchingForASectionKeepsAllOfIt()
    {
        var grid = Searchable();

        grid.SearchText = "transform";
        Assert.That(HeadersOf(grid), Is.EqualTo(new[] { "Position", "Scale X", "Offset" }));
    }

    // A section with no answer is not shown empty: a column of bare headers reads as a result.
    [Test]
    public void ASectionWithNoAnswerIsNotShown()
    {
        var grid = Searchable();

        Assert.That(((IUIComponent)grid.Sections[0]).VisualParent, Is.Not.Null, "General is on screen to begin with");

        grid.SearchText = "offset";
        Assert.That(((IUIComponent)grid.Sections[0]).VisualParent, Is.Null, "and gone - it has nothing to answer with");
    }

    // A search that hides its own results behind something folded is worse than no search - and what the user folded
    // himself comes back once it is cleared.
    [Test]
    public void SearchOpensWhatItNeedsAndGivesItBack()
    {
        var grid = Searchable();
        grid.Sections[1].IsExpanded = false;

        grid.SearchText = "offset";
        Assert.That(grid.Sections[1].IsExpanded, Is.True, "opened, or the answer is behind a fold");

        grid.SearchText = null;
        Assert.That(grid.Sections[1].IsExpanded, Is.False, "and folded again, the way the user left it");
    }

    // One way out of a search, reached two ways - and the row it was narrowed down to may well have the focus by then,
    // which is why Escape is the inspector's and not only the field's.
    [Test]
    public void ClearSearchDropsIt()
    {
        var grid = Searchable();
        grid.SearchText = "offset";

        grid.ClearSearch();
        Assert.Multiple(() =>
        {
            Assert.That(grid.SearchText, Is.Null);
            Assert.That(HeadersOf(grid), Does.Contain("Enabled"), "and every property is back");
        });
    }

    [Test]
    public void EscapeDropsTheSearch()
    {
        var grid = Searchable();
        grid.SearchText = "offset";

        var pressed = new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Escape, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };
        grid.RaiseEvent(pressed);

        Assert.Multiple(() =>
        {
            Assert.That(grid.SearchText, Is.Null);
            Assert.That(pressed.Handled, Is.True, "and the key is spent - it undid something");
        });
    }

    // Escape with nothing to undo belongs to whatever else wants it - a dialog to close, an edit to abandon.
    [Test]
    public void EscapeWithNoSearchIsLeftAlone()
    {
        var grid = Searchable();

        var pressed = new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Escape, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };
        grid.RaiseEvent(pressed);

        Assert.That(pressed.Handled, Is.False);
    }

    // The mark is the point as much as the button: an inspector of forty rows has to say which of them were touched.
    [Test]
    public void ARowMarksItselfWhenItHoldsSomethingOtherThanTheDefault()
    {
        var target = new Target { Name = "entity" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name"), DefaultValue = "entity" };
        var grid = Built(Section(target, name));

        var row = RowOf(grid, name);
        Assert.That(row.IsModified, Is.False, "it is at its default");

        grid.Write(row, "changed");
        Assert.That(row.IsModified, Is.True);

        Assert.That(row.ResetToDefault(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(target.Name, Is.EqualTo("entity"));
            Assert.That(row.IsModified, Is.False, "and the mark goes with it");
        });
    }

    // Without a default there is nothing to go back to, and the row must not pretend otherwise.
    [Test]
    public void ARowWithNoDefaultOffersNoReset()
    {
        var target = new Target { Name = "anything" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
        var grid = Built(Section(target, name));

        var row = RowOf(grid, name);
        Assert.Multiple(() =>
        {
            Assert.That(row.IsModified, Is.False);
            Assert.That(row.ResetToDefault(), Is.False);
        });
    }

    // NULL is a perfectly good default for a reference, which is why having one is a flag and not a null check.
    [Test]
    public void ADefaultOfNothingIsStillADefault()
    {
        var target = new Target { Name = "something" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name"), DefaultValue = null };
        var grid = Built(Section(target, name));

        var row = RowOf(grid, name);
        Assert.That(row.IsModified, Is.True, "it holds a name, and the default is none");

        Assert.That(row.ResetToDefault(), Is.True);
        Assert.That(target.Name, Is.Null);
    }

    // A read-only row cannot take a write, so a mark there would promise a button that does nothing.
    [Test]
    public void AReadOnlyRowIsNeverMarkedModified()
    {
        var target = new Target();
        var locked = new StringDefinition
        {
            Header = "Locked",
            Binding = new Binding("Locked"),
            IsReadOnly = true,
            DefaultValue = 0
        };
        var grid = Built(Section(target, locked));

        var row = RowOf(grid, locked);
        Assert.Multiple(() =>
        {
            Assert.That(row.IsModified, Is.False);
            Assert.That(row.ResetToDefault(), Is.False, "and the reset is refused like any other write");
            Assert.That(target.Locked, Is.EqualTo(7));
        });
    }

    // Several objects that disagree cannot all be at the default - at most one of them is - and one reset is what makes
    // them agree again.
    [Test]
    public void ResettingSeveralObjectsBringsThemAllBack()
    {
        var first = new Target { Name = "one" };
        var second = new Target { Name = "two" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name"), DefaultValue = "entity" };
        var grid = MultiGrid(name, first, second);

        var row = RowOf(grid, name);
        Assert.That(row.IsModified, Is.True, "they disagree, so they are not all at the default");

        Assert.That(row.ResetToDefault(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(first.Name, Is.EqualTo("entity"));
            Assert.That(second.Name, Is.EqualTo("entity"));
            Assert.That(row.IsMixed, Is.False);
            Assert.That(row.IsModified, Is.False);
        });
    }

    // The generated inspector gets defaults with no markup at all: they are what a FRESH instance of the type holds.
    [Test]
    public void TheBuilderReadsDefaultsOffTheType()
    {
        var sections = new PropertyDefinitionBuilder().BuildSections(typeof(Target));

        PropertyDefinition name = null;
        foreach (var section in sections)
        {
            foreach (var property in section.Properties)
            {
                if (property.Header as string == "Name") name = property;
            }
        }

        Assert.That(name, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(name.HasDefault, Is.True);
            Assert.That(name.DefaultValue, Is.EqualTo("entity"), "what a new Target is called");
        });
    }

    private static PropertyGrid Generated(params Target[] targets)
    {
        var grid = Built();
        grid.AutoGenerateSections = true;
        grid.SelectedObjects = targets;
        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));
        return grid;
    }

    private static List<string> DisplayedHeaders(PropertyGrid grid)
    {
        var headers = new List<string>();
        foreach (var section in grid.Displayed)
        {
            if (section.Content is not IUIComponent host)
            {
                continue;
            }

            foreach (var child in host.VisualChildren)
            {
                if (child is PropertyRow row)
                {
                    headers.Add(row.Definition.Header as string);
                }
            }
        }

        return headers;
    }

    [Test]
    public void AGeneratedInspectorShowsTheTypesProperties()
    {
        var grid = Generated(new Target());

        Assert.That(DisplayedHeaders(grid), Does.Contain("Name").And.Contain("Scale"));
    }

    // A view is built again whenever its tab comes back, and the old one keeps its grid until it is collected. Sections
    // held by the view-model were stolen between the two, and the old grid letting go of its selection emptied the new.
    [Test]
    public void AnOldInspectorLettingGoDoesNotEmptyTheNewOne()
    {
        var target = new Target();
        var old = Generated(target);
        var fresh = Generated(target);
        var oldSections = new List<PropertySection>(old.Displayed);

        old.SelectedObjects = null;
        old.Measure(new Size<double>(400, 400), force: true);
        old.Arrange(new Rect(0, 0, 400, 400));

        Assert.Multiple(() =>
        {
            Assert.That(DisplayedHeaders(fresh), Does.Contain("Name"));
            Assert.That(fresh.Displayed, Has.None.Matches<PropertySection>(oldSections.Contains),
                "each grid builds its own sections");
        });
    }

    [Test]
    public void ASectionAddedToTheSourceIsShown()
    {
        var target = new Target();
        var source = new TrackingCollection<PropertySection>
        {
            Section(target, new StringDefinition { Header = "Name", Binding = new Binding("Name") })
        };
        var grid = Built();
        grid.SectionsSource = source;

        source.Add(Section(target, new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") }));

        Assert.That(DisplayedHeaders(grid), Does.Contain("Name").And.Contain("Scale"));
    }

    [Test]
    public void AReplacedSourceIsNoLongerFollowed()
    {
        var old = new TrackingCollection<PropertySection>();
        var grid = Built();
        grid.SectionsSource = old;
        grid.SectionsSource = new TrackingCollection<PropertySection>();
        var rebuilds = PropertyGrid.Rebuilds;

        old.Add(Section(new Target(), new StringDefinition { Header = "Name", Binding = new Binding("Name") }));

        Assert.That(PropertyGrid.Rebuilds, Is.EqualTo(rebuilds));
    }

    [Test]
    public void AnObjectInTheSourceGetsASectionOfItsOwn()
    {
        var target = new Target();
        var grid = Built();
        grid.SectionsSource = new TrackingCollection<object> { target };

        var sections = new List<PropertySection>(grid.Displayed);
        Assert.Multiple(() =>
        {
            Assert.That(sections, Has.Count.EqualTo(1));
            Assert.That(sections[0].Target, Is.SameAs(target));
            Assert.That(DisplayedHeaders(grid), Does.Contain("Name"));
        });
    }

    // An inspector of an entity: the sections are written once, for the kinds of component, in the order they are to
    // stand - and the components come in whatever order the entity was built in.
    private sealed class Other
    {
        public string Name { get; set; } = "other";
    }

    private static PropertySection TypedSection(Type type, string header) =>
        new() { DataType = type, Header = header, Properties = { new StringDefinition { Header = header, Binding = new Binding("Name") } } };

    [Test]
    public void SectionsForATypeStandInTheirWrittenOrder_WhateverOrderTheItemsComeIn()
    {
        var target = new Target();
        var other = new Other();
        var grid = Built(TypedSection(typeof(Target), "T"), TypedSection(typeof(Other), "O"));

        grid.SectionsSource = new TrackingCollection<object> { other, target };

        var sections = new List<PropertySection>(grid.Displayed);
        Assert.Multiple(() =>
        {
            Assert.That(sections.Select(s => s.Header), Is.EqualTo(new[] { "T", "O" }));
            Assert.That(sections[0].Target, Is.SameAs(target));
            Assert.That(sections[1].Target, Is.SameAs(other));
            Assert.That(RowOf(grid, sections[0].Properties[0])?.Value, Is.EqualTo("entity"), "the row reads its own object");
            Assert.That(RowOf(grid, sections[1].Properties[0])?.Value, Is.EqualTo("other"));
        });
    }

    // Several entities selected: one section for a kind of component takes all of theirs, and its rows edit them together.
    [Test]
    public void ASectionForAType_TakesEveryObjectOfIt_AndItsRowsEditThemAll()
    {
        var first = new Other { Name = "a" };
        var second = new Other { Name = "b" };
        var section = TypedSection(typeof(Other), "O");
        var grid = Built(section);

        grid.SectionsSource = new TrackingCollection<object> { first, second };
        var sections = new List<PropertySection>(grid.Displayed);
        var row = RowOf(grid, section.Properties[0]);
        var mixed = row.IsMixed;
        row.WriteValue("same");

        Assert.Multiple(() =>
        {
            Assert.That(sections, Has.Count.EqualTo(1));
            Assert.That(section.Targets, Is.EqualTo(new object[] { first, second }));
            Assert.That(row.Targets, Is.EqualTo(new object[] { first, second }));
            Assert.That(mixed, Is.True, "a and b disagree");
            Assert.That(new[] { first.Name, second.Name }, Is.EqualTo(new[] { "same", "same" }), "one edit writes both");
        });
    }

    // A section with no object of its kind any more lets its rows go: they went on reading the last one.
    [Test]
    public void ASectionLeftWithoutItsObject_LetsItsRowsGo()
    {
        var section = TypedSection(typeof(Other), "O");
        var grid = Built(section);
        grid.SectionsSource = new TrackingCollection<object> { new Other() };
        Assume.That(((IUIComponent)section.Content).VisualChildren, Is.Not.Empty);

        grid.SectionsSource = new TrackingCollection<object> { new Target() };

        Assert.Multiple(() =>
        {
            Assert.That(section.Target, Is.Null);
            Assert.That(((IUIComponent)section.Content).VisualChildren, Is.Empty);
        });
    }

    // Without a source there is nothing for a section written for a type to show.
    [Test]
    public void WithoutASource_SectionsForATypeAreLeftOut()
    {
        var typed = TypedSection(typeof(Target), "T");
        var plain = new PropertySection { Header = "P" };
        var grid = Built(typed, plain);
        grid.SectionsSource = new TrackingCollection<object> { new Target() };

        grid.SectionsSource = null;

        Assert.Multiple(() =>
        {
            Assert.That(grid.Displayed, Is.EqualTo(new[] { plain }));
            Assert.That(typed.Target, Is.Null);
        });
    }

    // The designer has no view model to give a source: every section is shown, empty, so the layout can be seen.
    [Test]
    public void InTheDesigner_SectionsForATypeAreShownWithoutASource()
    {
        var typed = TypedSection(typeof(Target), "T");
        var plain = new PropertySection { Header = "P" };
        Design.IsDesignMode = true;
        try
        {
            var grid = Built(typed, plain);
            grid.SectionsSource = new TrackingCollection<object> { new Target() };

            grid.SectionsSource = null;

            Assert.Multiple(() =>
            {
                Assert.That(grid.Displayed, Is.EqualTo(new[] { typed, plain }), "in the written order");
                Assert.That(typed.Target, Is.Null, "nothing of its type to read");
                Assert.That(((Adamantium.UI.Controls.Panels.StackPanel)typed.Content).Children, Is.Not.Empty,
                    "its rows are there to be seen");
            });
        }
        finally
        {
            Design.IsDesignMode = false;
        }
    }

    [Test]
    public void ASectionWithNothingOfItsType_IsLeftOut_AndAnItemWithNoSection_TooUnlessGenerated()
    {
        var grid = Built(TypedSection(typeof(Other), "O"));
        grid.SectionsSource = new TrackingCollection<object> { new Target() };

        Assert.That(grid.Displayed, Is.Empty);

        grid.AutoGenerateSections = true;
        Assert.That(DisplayedHeaders(grid), Does.Contain("Name"), "the item no section is written for, generated");
    }

    // The same section serves the next object of its type, so it stays folded the way it was left.
    [Test]
    public void ASectionForAType_KeepsItsFoldingFromOneObjectToTheNext()
    {
        var section = TypedSection(typeof(Target), "T");
        var grid = Built(section);
        grid.SectionsSource = new TrackingCollection<object> { new Target() };
        section.IsExpanded = false;

        var next = new Target();
        grid.SectionsSource = new TrackingCollection<object> { next };

        Assert.Multiple(() =>
        {
            Assert.That(grid.Displayed.Single(), Is.SameAs(section));
            Assert.That(section.Target, Is.SameAs(next));
            Assert.That(section.IsExpanded, Is.False);
        });
    }

    // A world adds its components on its own thread; the grid rebuilds on its own.
    [Test]
    public void AnItemAddedOnAnotherThread_IsShownByTheGridsThread()
    {
        using var loop = new TestLoop();
        var grid = Built(TypedSection(typeof(Target), "T"));
        var source = new TrackingCollection<object>();
        grid.SectionsSource = source;

        var added = new Target();
        var rebuilds = PropertyGrid.Rebuilds;
        System.Threading.Tasks.Task.Run(() => source.Add(added)).Wait();
        Assert.That(PropertyGrid.Rebuilds, Is.EqualTo(rebuilds), "not rebuilt on the world's thread");

        loop.Drain();
        Assert.Multiple(() =>
        {
            Assert.That(PropertyGrid.Rebuilds, Is.GreaterThan(rebuilds), "rebuilt on the grid's own");
            Assert.That(RowOf(grid, grid.Sections[0].Properties[0])?.Target, Is.SameAs(added));
        });
    }

    // Two views of one view-model: the old one rebuilding must not take anything from the new one.
    [Test]
    public void TwoGridsOverOneSourceKeepTheirOwnSections()
    {
        var source = new TrackingCollection<object> { new Target() };
        var old = Built();
        old.SectionsSource = source;
        var fresh = Built();
        fresh.SectionsSource = source;

        old.Rebuild();

        Assert.Multiple(() =>
        {
            Assert.That(DisplayedHeaders(fresh), Does.Contain("Name"));
            Assert.That(fresh.Displayed, Has.None.Matches<PropertySection>(new List<PropertySection>(old.Displayed).Contains));
        });
    }

    // A row a pass no longer wants is gone for good: the next pass makes a new one. Only taken out of the panel, it went on
    // holding the grid and following the theme through its reset button - each folded composite leaked its whole page.
    [Test]
    public void TheRowsOfAFoldedComposite_AreDiscarded()
    {
        var part = new StringDefinition { Header = "X", Binding = new Binding("Name") };
        var composite = new CompositeDefinition { Header = "Position", IsExpanded = true };
        composite.Children.Add(part);
        var grid = Built(Section(new Target(), composite));
        var row = RowOf(grid, part);
        Assume.That(row, Is.Not.Null, "the open composite shows its part");

        composite.IsExpanded = false;
        grid.Rebuild();
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.That(row.IsDiscarded, Is.True);
    }

    [Test]
    public void AddingAnObjectLeavesTheOtherSectionsAsTheyWere()
    {
        var source = new TrackingCollection<object> { new Target() };
        var grid = Built();
        grid.SectionsSource = source;
        var folded = new List<PropertySection>(grid.Displayed)[0];
        folded.IsExpanded = false;

        source.Add(new Target());

        var sections = new List<PropertySection>(grid.Displayed);
        Assert.Multiple(() =>
        {
            Assert.That(sections, Has.Count.EqualTo(2));
            Assert.That(sections[0], Is.SameAs(folded));
            Assert.That(folded.IsExpanded, Is.False);
        });
    }

    [Test]
    public void ARemovedObjectTakesItsSectionWithIt()
    {
        var first = new Target();
        var second = new Target();
        var source = new TrackingCollection<object> { first, second };
        var grid = Built();
        grid.SectionsSource = source;

        source.Remove(first);

        var sections = new List<PropertySection>(grid.Displayed);
        Assert.Multiple(() =>
        {
            Assert.That(sections, Has.Count.EqualTo(1));
            Assert.That(sections[0].Target, Is.SameAs(second));
        });
    }

    // The section of an object no longer inspected is gone for good: the object coming back gets a new one. Only left out
    // of the panel, its rows held the grid and followed the theme, and an inspector held every section it ever showed.
    [Test]
    public void TheSectionOfARemovedObject_IsDiscarded()
    {
        var first = new Target();
        var source = new TrackingCollection<object> { first, new Target() };
        var grid = Built();
        grid.SectionsSource = source;
        var section = new List<PropertySection>(grid.Displayed)[0];
        Assume.That(section.Target, Is.SameAs(first));

        source.Remove(first);
        grid.Rebuild();

        Assert.That(section.IsDiscarded, Is.True);
    }

    // The field is the only way back to the whole inspector. Taking it away while a search is running would leave the
    // panel narrowed down with nothing on it to widen it again - and looking like it had lost most of its properties.
    [Test]
    public void HidingTheSearchDropsIt()
    {
        var grid = Searchable();
        grid.SearchText = "offset";
        Assert.That(HeadersOf(grid), Does.Not.Contain("Name"));

        grid.ShowSearch = false;
        Assert.Multiple(() =>
        {
            Assert.That(grid.SearchText, Is.Null);
            Assert.That(HeadersOf(grid), Does.Contain("Name"), "every property is back");
        });
    }

    [Test]
    public void TheSearchIsThereUnlessItIsTurnedOff()
    {
        Assert.That(new PropertyGrid().ShowSearch, Is.True);
    }

    private sealed class Recording : ICommand
    {
        public object Ran;

        public bool CanRun = true;

        public Action<object> Running;

        public bool CanExecute(object parameter = null) => CanRun;

        public void Execute(object parameter = null)
        {
            Ran = parameter;
            Running?.Invoke(parameter);
        }

        public event EventHandler CanExecuteChanged;

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    // A MEASUREMENT, not a check - explicit, so it runs when asked. How the inspector scales with the size of the
    // selection, which is the number that decides whether an editor can point it at everything a user just selected.
    // Written to a file because a number printed from a test run is lost.
    [Test, Explicit]
    public void MeasureLargeSelection()
    {
        var report = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "propertygrid-selection.csv");
        System.IO.File.WriteAllText(report, "objects,rows,bind ms,read ms,write ms\n");

        foreach (var count in new[] { 1, 10, 100, 1000, 10000, 50000 })
        {
            var targets = new Target[count];
            for (var i = 0; i < count; i++) targets[i] = new Target { Name = "shared", Scale = 1 };

            var section = new PropertySection { Header = "General", IsExpanded = true };
            var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") };
            section.Properties.Add(name);
            section.Properties.Add(new StringDefinition { Header = "Locked", Binding = new Binding("Locked") });
            section.Properties.Add(new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") });
            section.Properties.Add(new BooleanDefinition { Header = "Enabled", Binding = new Binding("IsEnabled") });

            var grid = Built(section);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            grid.SelectedObjects = targets;
            var bind = watch.Elapsed.TotalMilliseconds;

            var row = RowOf(grid, name);

            watch.Restart();
            grid.Refresh();
            var read = watch.Elapsed.TotalMilliseconds;

            watch.Restart();
            grid.Write(row, "pushed");
            var write = watch.Elapsed.TotalMilliseconds;

            System.IO.File.AppendAllText(report,
                $"{count},{section.Properties.Count},{bind:F1},{read:F1},{write:F1}\n");
        }

        TestContext.Out.WriteLine(System.IO.File.ReadAllText(report));
    }

    // A WRITE IS ANNOUNCED TWICE - before and after - and that is ALL an inspector owes anybody. What becomes of it is
    // not its business: it knows nothing of planes, scenes or histories, and must not, or every inspector in the
    // application would carry a canvas's vocabulary. Whoever cares listens - see InfiniteCanvas.Inspector.
    [Test]
    public void AWriteIsAnnouncedBeforeAndAfter()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };

        var grid = Built(Section(target, scale));

        var said = new List<string>();

        grid.ValueChanging += (_, about) => said.Add($"before {grid.ValueOf(target, about.Property)}");
        grid.ValueChanged += (_, about) => said.Add($"after {grid.ValueOf(target, about.Property)}");

        grid.Write(RowOf(grid, scale), 10.0);

        Assert.That(said, Is.EqualTo(new[] { "before 3", "after 10" }),
            "the value before the write exists only between the two, and that is what undo is made of");
    }

    // What is about to be written is told before it is: whatever the value names - a file - can be made before the
    // targets take it. A value taken back tells none.
    [Test]
    public void AWriteTellsTheValueToWrite_BeforeItIsWritten()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale"), DefaultValue = 1.0 };
        var grid = Built(Section(target, scale));
        var told = new List<object>();
        grid.ValueChanging += (_, about) => told.Add(about.ValueToWrite);

        grid.Write(RowOf(grid, scale), 10.0);
        grid.Reset(RowOf(grid, scale));

        Assert.That(told, Is.EqualTo(new object[] { 10.0, null }));
    }

    [Test]
    public void AWriteRunsTheValueChangedCommand()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = Built(Section(target, scale));
        var command = new Recording();
        grid.ValueChangedCommand = command;

        grid.Write(RowOf(grid, scale), 10.0);
        Assert.That(command.Ran, Is.InstanceOf<PropertyValuesChangedEventArgs>());
        Assert.That(((PropertyValuesChangedEventArgs)command.Ran).Property, Is.SameAs(scale));
    }

    // A view model keeping an undo is bound to the command, not to the event: it runs while the old value is still there.
    [Test]
    public void AWriteRunsTheValueChangingCommand_BeforeTheValueIsReplaced()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = Built(Section(target, scale));
        object before = null;
        grid.ValueChangingCommand = new Recording { Running = _ => before = scale.ReadValue(target) };

        grid.Write(RowOf(grid, scale), 10.0);

        Assert.That(before, Is.EqualTo(3.0));
    }

    // An undo puts a value back with no grid at hand - the rows may show something else by then.
    [Test]
    public void ADefinition_ReadsAndWritesAValue_WithNoGrid()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };

        var read = scale.ReadValue(target);
        var written = scale.WriteValue(target, 7.0);

        Assert.Multiple(() =>
        {
            Assert.That(read, Is.EqualTo(3.0));
            Assert.That(written, Is.True);
            Assert.That(target.Scale, Is.EqualTo(7.0));
        });
    }

    // The inspected objects live on a game world's thread, which the grid's tree names: an edit and an undo write there,
    // not on the UI's thread.
    [Test]
    public void UnderASourceThread_AnEditAndAnUndo_AreWrittenOnThatThread()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = Built(Section(target, scale));
        var thread = new QueuedSourceThread();
        BindingEngine.SetSourceThread(grid, thread);

        grid.Write(RowOf(grid, scale), 10.0);
        var afterEdit = target.Scale;
        thread.RunAll();
        var editRun = target.Scale;
        scale.WriteValue(target, 3.0);
        var afterUndo = target.Scale;
        thread.RunAll();

        Assert.Multiple(() =>
        {
            Assert.That(afterEdit, Is.EqualTo(3.0), "the edit, on the UI's thread");
            Assert.That(editRun, Is.EqualTo(10.0));
            Assert.That(afterUndo, Is.EqualTo(10.0), "the undo, on the UI's thread");
            Assert.That(target.Scale, Is.EqualTo(3.0));
        });
    }

    // Undone before the source's thread took the edit, the object still holds the old value: it is written all the same,
    // after the edit.
    [Test]
    public void UnderASourceThread_AnUndoBeforeTheEditIsTaken_IsWrittenAfterIt()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = Built(Section(target, scale));
        var thread = new QueuedSourceThread();
        BindingEngine.SetSourceThread(grid, thread);

        grid.Write(RowOf(grid, scale), 10.0);
        scale.WriteValue(target, 3.0, thread);
        thread.RunAll();

        Assert.That(target.Scale, Is.EqualTo(3.0));
    }

    // Something keeping an undo is told the value written: under a source's thread the objects take it later, and read
    // back at once they would still say the old one.
    [Test]
    public void AWrite_TellsTheValueWritten()
    {
        var target = new Target { Scale = 3 };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale") };
        var grid = Built(Section(target, scale));
        BindingEngine.SetSourceThread(grid, new QueuedSourceThread());
        PropertyValuesChangedEventArgs told = null;
        grid.ValueChanged += (_, about) => told = about;

        grid.Write(RowOf(grid, scale), 10.0);

        Assert.Multiple(() =>
        {
            Assert.That(told?.HasValue, Is.True);
            Assert.That(told?.Value, Is.EqualTo(10.0));
            Assert.That(target.Scale, Is.EqualTo(3.0), "not taken yet");
        });
    }

    // A view model inspected in the panel passes a world's object on: a number of a struct of that object is written on
    // the world's thread, which holds the object, not the view model.
    [Test]
    public void UnderASourceThread_AStructOfAnObjectPassedOn_IsWrittenWhereThatObjectLives()
    {
        var held = new WorldView { Placed = new WorldObject { Offset = new Vector2<double>(1, 2) } };
        var x = new NumericDefinition { Header = "X", Binding = new Binding("Placed.Offset.X") };
        var grid = Built(Section(held, x));
        var thread = new QueuedSourceThread { Holding = source => source is WorldObject };
        BindingEngine.SetSourceThread(grid, thread);

        grid.Write(RowOf(grid, x), 5.0);
        var before = held.Placed.Offset;
        thread.RunAll();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(new Vector2<double>(1, 2)));
            Assert.That(held.Placed.Offset, Is.EqualTo(new Vector2<double>(5, 2)));
        });
    }

    // Takes no size below one, saying nothing of it, and no count below zero at all.
    private sealed class Bounded
    {
        private double _size = 1;

        public double Size
        {
            get => _size;
            set => _size = Math.Max(1, value);
        }

        public uint Count { get; set; } = 2;
    }

    [TestCase("Size", 1.0)]
    [TestCase("Count", 2u)]
    public void ANumberTheObjectDidNotTake_IsNotLeftInTheEditor(string property, object held)
    {
        var line = new NumericDefinition { Header = property, Binding = new Binding(property) };
        var grid = Built(Section(new Bounded(), line));
        TemplateRows(grid);
        TreeLoop.Flush(grid);
        var editor = (NumericUpDown)RowOf(grid, line).Editor;

        editor.Value = -3;

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(grid, line).Value, Is.EqualTo(held));
            Assert.That(editor.Value, Is.EqualTo(Convert.ToDouble(held)));
        });
    }

    private sealed class HalfDefaults : IDefaultValueSource
    {
        public bool TryGetDefaultValue(object target, PropertyDefinition definition, out object value)
        {
            value = 0.5;
            return definition.Header as string == "Scale";
        }
    }

    [Test]
    public void HidingDefaults_LeavesOutThePlainObjectsLinesAtTheirDefault()
    {
        var target = new Target { Scale = 0.5, Name = "changed" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name"), DefaultValue = "entity" };
        var scale = new NumericDefinition { Header = "Scale", Binding = new Binding("Scale"), DefaultValue = "1.5" };
        var locked = new NumericDefinition { Header = "Locked", Binding = new Binding("Locked"), DefaultValue = "7" };
        var enabled = new BooleanDefinition { Header = "Enabled", Binding = new Binding("IsEnabled") };
        var parts = new CompositeDefinition { Header = "Parts", IsExpanded = true };
        var part = new NumericDefinition { Header = "Part", Binding = new Binding("Locked"), DefaultValue = "7" };
        parts.Children.Add(part);
        var grid = Built(Section(target, name, scale, locked, enabled, parts));
        PropertyDefinition[] lines = [name, scale, locked, enabled, parts, part];

        grid.HideDefaultValues = true;
        var shown = lines.Where(line => RowOf(grid, line) != null).ToList();
        grid.DefaultValueSource = new HalfDefaults();
        var bySource = lines.Where(line => RowOf(grid, line) != null).ToList();
        grid.HideDefaultValues = false;
        var all = lines.Where(line => RowOf(grid, line) != null).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.EqualTo(new PropertyDefinition[] { name, scale, enabled }),
                "one whose default nobody knows stays; a line of lines goes with them");
            Assert.That(bySource, Is.EqualTo(new PropertyDefinition[] { name, enabled }), "the source's default comes first");
            Assert.That(all, Is.EqualTo(lines));
        });
    }

    [Test]
    public void ABrushLineWrittenByHand_OffersEveryBrush_AndOpensIntoTheOneHeld()
    {
        var target = new Target { Fill = new SolidColorBrush(Colors.Tomato) };
        var fill = new BrushDefinition { Header = "Fill", Binding = new Binding("Fill"), IsExpanded = true };
        var grid = Built(Section(target, fill));
        TemplateRows(grid);
        TreeLoop.Flush(grid);
        var choices = ((DropDown)RowOf(grid, fill).Editor).ItemsSource.Cast<ObjectKind>().Select(kind => kind.Type).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(choices, Does.Contain(typeof(SolidColorBrush)).And.Contain(typeof(LinearGradientBrush)));
            Assert.That(choices, Does.Not.Contain(typeof(InkBrush)));
            Assert.That(fill.Children.Select(line => ((Binding)line.Binding).Path.Path), Does.Contain("Fill.Color"));
        });
    }

    private sealed class WorldView
    {
        public WorldObject Placed { get; init; }
    }

    private sealed class WorldObject
    {
        public Vector2<double> Offset { get; set; }
    }

    // A line bound to the panel's own view-model - not to the object inspected - is the UI's, and is written at once.
    [Test]
    public void UnderASourceThread_ALineWithItsOwnSource_IsWrittenAtOnce()
    {
        var target = new Target { Scale = 3 };
        var own = new Target { Name = "own" };
        var name = new StringDefinition { Header = "Name", Binding = new Binding("Name") { Source = own } };
        var grid = Built(Section(target, name));
        var thread = new QueuedSourceThread();
        BindingEngine.SetSourceThread(grid, thread);

        grid.Write(RowOf(grid, name), "written");

        Assert.Multiple(() =>
        {
            Assert.That(own.Name, Is.EqualTo("written"));
            Assert.That(thread.Waiting, Is.Zero);
        });
    }
}
