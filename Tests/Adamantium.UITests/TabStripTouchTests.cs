using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A finger scrolls a strip whose tabs do not fit and selects a tab by a tap; a trackpad scrolls it sideways
/// the way the fingers go.</summary>
[TestFixture]
public class TabStripTouchTests
{
    private const uint FingerId = 60;

    private Window _window;
    private TabControl _tabs;
    private TabStripScroller _strip;

    [SetUp]
    public void SetUp()
    {
        _tabs = new TabControl { AllowTabDrag = false, Width = 300, Height = 100 };
        for (var i = 0; i < 10; i++)
        {
            _tabs.Items.Add(new TabItem { Width = 100, Height = 30 });
        }

        _tabs.ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
        {
            RootComponent = new TabPanel { Orientation = Orientation.Horizontal }
        });
        _tabs.Template = new ControlTemplate(() =>
        {
            var presenter = new ItemsPresenter();
            _strip = new TabStripScroller { Orientation = Orientation.Horizontal, Child = presenter };
            var result = new TemplateResult { RootComponent = _strip };
            result.RegisterName("PART_ItemsPresenter", presenter);
            return result;
        });

        // Ten 100-wide tabs in a 300-wide strip.
        _window = new Window { Width = 300, Height = 100, Content = _tabs, UIContext = TreeLoop.Context };
        Update();
        _tabs.SelectedIndex = 0;
        Update();
    }

    [TearDown]
    public void TearDown() => TreeLoop.Animations.Reset();

    [Test]
    public void AFingerDraggedAlongTheTabs_ScrollsThemAndSelectsNone()
    {
        Send(RawPointerEventType.Down, 250);
        Send(RawPointerEventType.Move, 200);
        Send(RawPointerEventType.Move, 100);
        Send(RawPointerEventType.Up, 100);
        Update();

        Assert.Multiple(() =>
        {
            Assert.That(LeftOfFirst(), Is.EqualTo(-150).Within(0.5), "the tabs followed the finger");
            Assert.That(_tabs.SelectedIndex, Is.Zero, "the tab the finger began on was not selected");
        });
    }

    // Tabs that can be carried are scrolled too: a finger carries one only once it has held it.
    [Test]
    public void AFingerDraggedAlongTabsThatCanBeCarried_ScrollsThem()
    {
        _tabs.AllowTabDrag = true;
        var first = _tabs.Items[0];

        Send(RawPointerEventType.Down, 250);
        Send(RawPointerEventType.Move, 200);
        Send(RawPointerEventType.Move, 100);
        Send(RawPointerEventType.Up, 100);
        Update();

        Assert.Multiple(() =>
        {
            Assert.That(LeftOfFirst(), Is.EqualTo(-150).Within(0.5));
            Assert.That(_tabs.Items[0], Is.SameAs(first), "no tab was carried away");
            Assert.That(_tabs.SelectedIndex, Is.Zero);
        });
    }

    // The scroll takes the finger, and the tab it began on is not told of its lift.
    [Test]
    public void AMousePressedElsewhere_CarriesNoTabAFingerScrolledBy()
    {
        _tabs.AllowTabDrag = true;
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        Send(RawPointerEventType.Down, 250);
        Send(RawPointerEventType.Move, 200);
        Send(RawPointerEventType.Move, 180);
        Send(RawPointerEventType.Up, 180);
        Update();

        // The button went down below the tabs.
        MoveMouseHeld(150);
        MoveMouseHeld(200);
        var captured = TreeLoop.Context.Pointers.MousePointer.Captured;
        TreeLoop.Context.Pointers.MousePointer.Capture(null);

        Assert.That(captured, Is.Null);
    }

    [Test]
    public void AFingerOnATabTheMouseCarries_NeitherStopsNorDropsIt()
    {
        var carried = CarryFirstWithMouse();

        Send(RawPointerEventType.Down, 60);
        SendMouse(RawPointerEventType.Move, 80, InputModifiers.LeftMouseButton);
        var offset = ((Transform)carried.RenderTransform).TranslateX;
        Send(RawPointerEventType.Up, 60);
        var isCarried = carried.ZIndex != 0;
        SendMouse(RawPointerEventType.Cancel, 80, InputModifiers.None);

        Assert.Multiple(() =>
        {
            Assert.That(offset, Is.EqualTo(20).Within(0.5), "the tab went on with the mouse, from where it was taken");
            Assert.That(isCarried, Is.True, "the finger's lift did not drop it");
        });
    }

    // Nobody tells of a button-up then.
    [Test]
    public void ACarriedTabWhosePointerTheSystemTook_GoesBackToItsPlace()
    {
        var carried = CarryFirstWithMouse();

        SendMouse(RawPointerEventType.Cancel, 60, InputModifiers.None);

        Assert.Multiple(() =>
        {
            Assert.That(carried.ZIndex, Is.Zero);
            Assert.That((carried.RenderTransform as Transform)?.TranslateX ?? 0, Is.Zero);
            Assert.That(_tabs.Items[0], Is.SameAs(carried));
        });
    }

    [Test]
    public void ATapSelectsTheTab_OnlyAsTheFingerLifts()
    {
        Send(RawPointerEventType.Down, 150);
        Assert.That(_tabs.SelectedIndex, Is.Zero, "the finger may still go on to scroll");

        Send(RawPointerEventType.Up, 150);
        Assert.That(_tabs.SelectedIndex, Is.EqualTo(1));
    }

    [Test]
    public void AFingerPastTheEnd_StopsTheTabsAtIt()
    {
        Send(RawPointerEventType.Down, 100);
        Send(RawPointerEventType.Move, 200);
        Send(RawPointerEventType.Up, 200);
        Update();

        Assert.That(LeftOfFirst(), Is.Zero);
    }

    // Turned sideways the wheel goes the other way round than turned down: right is on toward the end.
    [Test]
    public void AWheelTurnedToTheRight_ScrollsTowardTheEnd_AsOneTurnedDownDoes()
    {
        Turn(120, isHorizontal: true);
        Assert.That(LeftOfFirst(), Is.EqualTo(-48).Within(0.5));

        Turn(-120, isHorizontal: false);
        Assert.That(LeftOfFirst(), Is.EqualTo(-96).Within(0.5));
    }

    private double LeftOfFirst() =>
        ((IUIComponent)_tabs.Items.OfType<TabItem>().First()).TransformBoundsToVisual(_strip).X;

    private void Update()
    {
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }
    }

    private void Turn(int delta, bool isHorizontal)
    {
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerWheelEventArgs(delta, _window,
            new Vector2<double>(150, 15), InputModifiers.None, 0, isHorizontal));
        Update();
    }

    private TabItem CarryFirstWithMouse()
    {
        _tabs.AllowTabDrag = true;
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        SendMouse(RawPointerEventType.Move, 10, InputModifiers.None);
        SendMouse(RawPointerEventType.Down, 10, InputModifiers.LeftMouseButton);
        SendMouse(RawPointerEventType.Move, 60, InputModifiers.LeftMouseButton);

        var first = (TabItem)_tabs.Items[0];
        Assert.That(first.ZIndex, Is.Not.Zero, "the mouse carries the tab");
        return first;
    }

    private void MoveMouseHeld(double x) => SendMouse(RawPointerEventType.Move, x, InputModifiers.LeftMouseButton);

    private void SendMouse(RawPointerEventType type, double x, InputModifiers modifiers) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window,
            new Vector2<double>(x, 15), modifiers, 0)
        {
            PointerId = PointerDevice.MouseId,
            PointerType = PointerType.Mouse,
            ChangedButton = type == RawPointerEventType.Down ? MouseButtons.Left : MouseButtons.None,
            IsPrimary = true
        });

    private void Send(RawPointerEventType type, double x) =>
        TreeLoop.Context.Pointers.ProcessEvent(
            new RawPointerEventArgs(type, _window, new Vector2<double>(x, 15), InputModifiers.None, 0)
            {
                PointerId = FingerId,
                PointerType = PointerType.Touch,
                IsPrimary = true
            });
}
