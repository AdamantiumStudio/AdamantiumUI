using System.Reflection;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A tip placed <see cref="PlacementMode.Pointer"/> - a wide list row's: the card shows under the point the
/// pointer rested on, not under the element's edge, and stays there while the pointer moves on the element.</summary>
[TestFixture]
public class ToolTipAtPointerTests
{
    private FakeApp _app;
    private AutomationSession _session;
    private Window _window;
    private Border _row;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public async Task ShowARow()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);

        var row = _row = new Border
        {
            Width = 700, Height = 30, Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetAutomationId(row, "Row");
        ToolTipService.SetToolTip(row, "row");
        ToolTipService.SetPlacement(row, PlacementMode.Pointer);
        ToolTipService.SetInitialShowDelay(row, 10);

        var window = _window = new Window { Width = 800, Height = 600, ClientWidth = 800, ClientHeight = 600, Content = row };
        _session = AutomationSession.InProcess(window);
        await _session.WaitForIdleAsync();
    }

    [TearDown]
    public async Task PutAway()
    {
        if (_window != null)
        {
            typeof(ToolTips).GetMethod("Hide", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_window.PopupLayer.ToolTips, null);
        }

        if (_session != null)
        {
            await _session.DisposeAsync();
            _session = null;
        }
    }

    private AutomationElement Row => _session.Find(By.Id("Row"));

    private Task<ElementInfo> Tip() => _session.Find(By.Type(AutomationControlType.ToolTip)).WaitForAsync();

    private async Task<Vector2<double>> TipAt()
    {
        var row = (await Row.WaitForAsync()).Bounds;
        var tip = (await Tip()).Bounds;
        return new Vector2<double>(tip[0] - row[0], tip[1] - row[1]);
    }

    private async Task Quiet()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Task.Delay(20);
            await _session.WaitForIdleAsync();
        }
    }

    [Test]
    public async Task TheCard_StartsAtThePointer_JustUnderIt_AndStaysWhileThePointerMovesOnTheRow()
    {
        await Row.HoverAsync(500, 10);
        var tip = await Tip();
        await Quiet();
        var at = await TipAt();
        await Row.HoverAsync(100, 20);
        await Quiet();
        var after = await TipAt();

        Assert.Multiple(() =>
        {
            Assert.That(tip.Name, Is.EqualTo("row"));
            Assert.That(at.X, Is.EqualTo(500).Within(1), "the card starts at the pointer, not at the row's edge");
            Assert.That(at.Y, Is.EqualTo(30).Within(1), "the card stands just under the pointer");
            Assert.That(after, Is.EqualTo(at), "it stays where it opened while the pointer moves on the row");
        });
    }

    // The pointer moved on before the card showed: the card shows where it came to rest, not where it came in.
    [Test]
    public async Task ThePointerMovedBeforeTheCardShows_TheCardIsWhereItRested()
    {
        ToolTipService.SetInitialShowDelay(_row, 400);
        await Row.HoverAsync(50, 10);
        await Row.HoverAsync(300, 10);
        await Tip();
        await Quiet();
        var at = await TipAt();

        Assert.That(at.X, Is.EqualTo(300).Within(1));
    }
}
