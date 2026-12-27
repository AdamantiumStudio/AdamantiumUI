using System.Linq;
using Adamantium.Mathematics;
using Adamantium.Navigation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Docking;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Pulled so hard that its first move is already elsewhere, a pane or a panel is torn off all the same.</summary>
[TestFixture]
public class DockingHardPullTests
{
    private static readonly Vector2<double> Elsewhere = new(100, 300);

    private Window _window;
    private DockingArea _area;
    private PaneTearingOffEventArgs _torn;

    [SetUp]
    public void Open()
    {
        var resources = new ResourceManager();
        var themes = new ThemeManager(resources, null);
        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
        var context = IUIContext.Create(new UIDispatcher(), themes, resources, new DragSession());
        context.Dispatcher.Claim();

        var tools = new PaneGroup { Zone = DockZone.Right };
        tools.Items.Add(new Pane { Id = "Inspector", Header = "Inspector", Kind = PaneKind.Tool });
        tools.Items.Add(new Pane { Id = "Hierarchy", Header = "Hierarchy", Kind = PaneKind.Tool });
        var papers = new PaneGroup { Zone = DockZone.Center };
        papers.Items.Add(new Pane { Id = "Scene", Header = "Scene" });
        _area = new DockingArea { Children = { papers, tools } };
        _torn = null;
        _area.PaneTearingOff += (_, e) =>
        {
            _torn = e;
            e.Cancel = true;
        };
        _window = new Window { UIContext = context, Width = 1000, Height = 700, Content = _area };
        for (var pass = 0; pass < 5; pass++)
        {
            WindowExtension.UpdateTree(_window);
            TreeLoop.Flush(_window);
        }
    }

    [Test]
    public void ATab_IsTornOff()
    {
        Pull(_area.PaneById("Hierarchy"));

        Assert.That(_torn?.IsWholePanel, Is.False);
    }

    [Test]
    public void ACaption_TakesTheWholePanel()
    {
        Pull(Caption);

        Assert.That(_torn?.IsWholePanel, Is.True);
    }

    [Test]
    public void ACaptionLetGo_HoldsThePointerNoLonger()
    {
        var at = MiddleOf(Caption);
        Send(RawPointerEventType.Down, at, InputModifiers.LeftMouseButton, MouseButtons.Left);
        var held = _window.UIContext.Pointers.MousePointer.Captured;
        Send(RawPointerEventType.Up, at, InputModifiers.None, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.Not.Null);
            Assert.That(_window.UIContext.Pointers.MousePointer.Captured, Is.Null);
        });
    }

    private IUIComponent Caption => _area.GetVisualDescendants().OfType<PaneGroup>().First(group => group.Items.Count == 2)
        .GetVisualDescendants().First(part => part.Name == "PART_Header");

    private void Pull(IUIComponent part)
    {
        var from = MiddleOf(part);
        Send(RawPointerEventType.Move, from);
        Send(RawPointerEventType.Down, from, InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, Elsewhere, InputModifiers.LeftMouseButton);
        Send(RawPointerEventType.Move, Elsewhere, InputModifiers.LeftMouseButton);
    }

    private Vector2<double> MiddleOf(IUIComponent part)
    {
        var corner = part.PointToScreen(Vector2<double>.Zero) - _window.PointToScreen(Vector2<double>.Zero);
        return new Vector2<double>(corner.X + part.Bounds.Width / 3, corner.Y + part.Bounds.Height / 2);
    }

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers held = InputModifiers.None,
        MouseButtons changed = MouseButtons.None) =>
        _window.UIContext.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, held, 0)
        {
            ChangedButton = changed
        });
}
