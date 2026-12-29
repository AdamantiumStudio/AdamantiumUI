using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A grid splitter without a mouse: Tab reaches it and the arrows along its way move it, as far as the parts
/// allow. A drag does not take the focus from the text being written.</summary>
[TestFixture]
public class GridSplitterKeyboardTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void Fresh()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [TearDown]
    public void LetGoOfTheFocus() => TreeLoop.Context.Focus.Reset();

    private static (AutomationSession Session, Grid Grid, GridSplitter Splitter, TextBox Field) Show(
        ResizeDirection direction)
    {
        var star = new GridLength(1, GridUnitType.Star);
        var columns = direction == ResizeDirection.Columns;
        var splitter = new GridSplitter { ResizeDirection = direction };
        var field = new TextBox();
        var grid = new Grid { Width = 406, Height = 406, Children = { field, splitter } };
        AutomationProperties.SetAutomationId(splitter, "Splitter");
        AutomationProperties.SetAutomationId(field, "Field");
        if (columns)
        {
            splitter.Width = 6;
            Grid.SetColumn(splitter, 1);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = star, MinWidth = 175 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = star });
        }
        else
        {
            splitter.Height = 6;
            Grid.SetRow(splitter, 1);
            grid.RowDefinitions.Add(new RowDefinition { Height = star, MinHeight = 175 });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = star });
        }

        var window = new Window { Width = 800, Height = 600, ClientWidth = 800, ClientHeight = 600, Content = grid };
        return (AutomationSession.InProcess(window), grid, splitter, field);
    }

    [TestCase(ResizeDirection.Columns, "Left", "Right", "Up")]
    [TestCase(ResizeDirection.Rows, "Up", "Down", "Left")]
    public async Task TheArrowsAlongItsWay_MoveIt_AsFarAsThePartsAllow(ResizeDirection direction, string back,
        string onward, string across)
    {
        var (session, grid, splitter, field) = Show(direction);
        await using var _ = session;
        await session.WaitForIdleAsync();
        double First() => direction == ResizeDirection.Columns
            ? grid.ColumnDefinitions[0].ActualWidth
            : grid.RowDefinitions[0].ActualHeight;

        await session.Find(By.Id("Field")).ClickAsync();
        await session.PressKeysAsync("Tab");
        Assert.That(splitter.IsKeyboardFocused, Is.True, "Tab reaches it");

        await session.PressKeysAsync(onward);
        await session.WaitForIdleAsync();
        Assert.That(First(), Is.EqualTo(210).Within(0.01));

        await session.PressKeysAsync(across);
        await session.WaitForIdleAsync();
        Assert.That(First(), Is.EqualTo(210).Within(0.01), "an arrow across its way");

        splitter.KeyboardIncrement = 30;
        await session.PressKeysAsync(back);
        await session.PressKeysAsync(back);
        await session.WaitForIdleAsync();
        Assert.That(First(), Is.EqualTo(175).Within(0.01), "the least the part allows");
        Assert.That(field.IsKeyboardFocused, Is.False);
    }

    // A key held down repeats faster than the grid is laid out.
    [Test]
    public async Task ArrowsBetweenTwoLayouts_AllCount()
    {
        var (session, grid, splitter, _) = Show(ResizeDirection.Columns);
        await using var closing = session;
        await session.WaitForIdleAsync();

        for (var i = 0; i < 3; i++)
        {
            splitter.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.RightArrow, InputModifiers.None, 0)
            {
                RoutedEvent = Keyboard.KeyDownEvent
            });
        }

        await session.WaitForIdleAsync();
        Assert.That(grid.ColumnDefinitions[0].ActualWidth, Is.EqualTo(230).Within(0.01));

        await session.Find(By.Id("Splitter")).MoveByAsync(-10, 0);
        await session.WaitForIdleAsync();
        Assert.That(grid.ColumnDefinitions[0].ActualWidth, Is.EqualTo(220).Within(0.01), "from where it stands now");
    }

    [Test]
    public async Task ADrag_LeavesTheFocusWhereItWas()
    {
        var (session, grid, splitter, field) = Show(ResizeDirection.Columns);
        await using var _ = session;
        await session.WaitForIdleAsync();
        await session.Find(By.Id("Field")).ClickAsync();

        await session.Find(By.Id("Splitter")).DragAsync(3, 200, 43, 200);
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(grid.ColumnDefinitions[0].ActualWidth, Is.EqualTo(240).Within(0.01));
            Assert.That(field.IsKeyboardFocused, Is.True);
            Assert.That(splitter.IsKeyboardFocused, Is.False);
        });
    }
}
