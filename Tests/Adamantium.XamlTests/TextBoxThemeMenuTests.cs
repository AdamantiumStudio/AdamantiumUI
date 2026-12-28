using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Text;
using Adamantium.UI.Text;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>What the theme gives a text box: an editing menu of its own whose rows run the box's commands, and a height
/// in lines.</summary>
[TestFixture]
public class TextBoxThemeMenuTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void UseFluent()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private VirtualWindow Shown(UIComponent content)
    {
        var window = new VirtualWindow { Content = content, UseCustomChrome = false, ClientWidth = 500, ClientHeight = 600 };
        window.AttachContextAndInitialize(_app.UIContext);
        for (var i = 0; i < 5; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }

        return window;
    }

    [Test]
    public void EachBoxHasAnEditingMenuOfItsOwn_WhoseRowsRunItsCommands()
    {
        UseFluent();
        var first = new TextBox();
        var second = new TextBox();
        var window = Shown(new StackPanel { Children = { first, second } });
        first.ContextMenu.Open(first);
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        var rows = first.ContextMenu.Items.OfType<MenuItem>().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(first.ContextMenu, Is.Not.Null);
            Assert.That(first.ContextMenu, Is.Not.SameAs(second.ContextMenu), "one menu points at one box");
            Assert.That(rows.Select(row => row.Command), Is.EqualTo(new object[]
            {
                ApplicationCommands.Cut, ApplicationCommands.Copy, ApplicationCommands.Paste, ApplicationCommands.SelectAll,
            }));
            Assert.That(first.ContextMenu.Items.OfType<Separator>().Count(), Is.EqualTo(1));
        });
    }

    private sealed class Words : ISpellChecker
    {
        public bool Supports(string language) => true;

        public IReadOnlyList<TextRange> Check(string text, string language) =>
            text.StartsWith("Thsi", StringComparison.Ordinal) ? [new TextRange(0, 4)] : [];

        public IReadOnlyList<string> Suggest(string word, string language) => ["This"];

        public void IgnoreAll(string word, string language)
        {
        }

        public void AddToDictionary(string word, string language)
        {
        }
    }

    // The menu key opens the menu where the keyboard is: the word at the caret is the one offered for.
    [Test]
    public void TheMenuKey_OffersForTheWordAtTheCaret_AboveTheEditingRows()
    {
        UseFluent();
        var box = new TextBox { Text = "Thsi is" };
        SpellCheck.SetIsEnabled(box, true);
        var behavior = box.Behaviors.OfType<SpellCheckBehavior>().Single();
        behavior.ChecksInBackground = false;
        SpellCheck.SetChecker(box, new Words());
        Shown(new StackPanel { Children = { box } });
        box.CaretIndex = 1;

        box.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Apps, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });
        var rows = box.ContextMenu.Items.Select(row => (row as MenuItem)?.Header as string ?? row.GetType().Name).ToList();

        Assert.That(rows.First(), Is.EqualTo("This"));
        Assert.That(rows.Skip(rows.IndexOf("Separator") + 1).First(), Is.EqualTo("Cut"));
        // By the word: under the caret, not under the box's left edge.
        Assert.That(box.ContextMenu.HorizontalOffset, Is.GreaterThan(box.Padding.Left + 1));
    }

    // The keyboard on a display goes by it: a word picked in the menu does not have it leave and come back.
    [Test]
    public void ABox_IsEditedStill_WhileItsMenuHasTheFocus()
    {
        UseFluent();
        var box = new TextBox { Text = "This is" };
        var window = Shown(new StackPanel { Children = { box } });
        var row = new MenuItem { Header = "Thesis" };
        box.ContextMenu.Items.Insert(0, row);
        box.Focus();
        box.ContextMenu.Open(box);
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        window.PopupLayer.UpdateLayout(new Size<double>(window.ClientWidth, window.ClientHeight));
        var focus = window.UIContext.Focus;

        row.Focus();

        Assert.That(focus.Focused, Is.SameAs(row));
        Assert.That(focus.FindEditedEntry(), Is.SameAs(box));

        box.ContextMenu.IsOpen = false;

        Assert.That(focus.Focused, Is.SameAs(box));
    }

    // A floating placeholder given later takes its strip above the lines, as one given from the start does.
    [Test]
    public void APlaceholderGivenLater_TakesItsRoomAboveTheLines()
    {
        UseFluent();
        var early = new TextBox { MinLines = 3, FloatingPlaceholder = true, Placeholder = "Name" };
        var late = new TextBox { MinLines = 3, FloatingPlaceholder = true };
        var window = Shown(new StackPanel { Children = { early, late } });

        late.Placeholder = "Name";
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }

        Assert.That(late.DesiredSize.Height, Is.EqualTo(early.DesiredSize.Height).Within(0.5));
    }

    // At rest the label is the field's own line, so it stands in the middle of it; typed or focused, it goes up into the
    // strip over the text.
    [Test]
    public void AFloatingPlaceholder_RestsInTheMiddleOfAnEmptyField_AndAtTheTopOfAFilledOne()
    {
        UseFluent();
        var empty = new TextBox { FloatingPlaceholder = true, Placeholder = "Name" };
        var filled = new TextBox { FloatingPlaceholder = true, Placeholder = "Name", Text = "Rey" };
        Shown(new StackPanel { Children = { empty, filled } });

        var (restingMiddle, room) = LabelIn(empty);
        var (floatingMiddle, _) = LabelIn(filled);

        Assert.Multiple(() =>
        {
            Assert.That(restingMiddle, Is.EqualTo(room / 2).Within(1.5));
            Assert.That(floatingMiddle, Is.LessThan(room / 3));
        });

        static (double Middle, double Room) LabelIn(TextBox box)
        {
            var surface = box.GetVisualDescendants().OfType<TextPresenter>().Single();
            var session = new Adamantium.UITests.Rendering.RecordingDrawingSession();
            box.RenderSurface(session, surface.RenderSize);
            var (layout, top) = session.BlockTexts.Last(text => text.Layout.Text == "Name");
            return (top + layout.CalculatedLayoutSize.Height / 2, surface.RenderSize.Height);
        }
    }

    [Test]
    public void ABoxIsAsTallAsItsLeastLines_AndNoTallerThanItsMost()
    {
        UseFluent();
        var three = new TextBox { AcceptsReturn = true, Text = "a", MinLines = 3 };
        var two = new TextBox
        {
            AcceptsReturn = true, MaxLines = 2, Text = string.Join("\n", Enumerable.Range(0, 10).Select(i => $"line {i}")),
        };
        var twoLines = new TextBox { AcceptsReturn = true, Text = "a\nb" };
        var threeLines = new TextBox { AcceptsReturn = true, Text = "a\nb\nc" };
        Shown(new StackPanel { Children = { three, two, twoLines, threeLines } });

        Assume.That(threeLines.DesiredSize.Height - twoLines.DesiredSize.Height, Is.GreaterThan(5));
        Assert.Multiple(() =>
        {
            Assert.That(three.DesiredSize.Height, Is.EqualTo(threeLines.DesiredSize.Height).Within(1));
            Assert.That(two.DesiredSize.Height, Is.EqualTo(twoLines.DesiredSize.Height).Within(1));
        });
    }
}
