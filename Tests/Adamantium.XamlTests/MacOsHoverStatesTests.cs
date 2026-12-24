using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// macOS controls answer the pointer as the other themes' do: what sets BackgroundPointerOver has a hover trigger reaching
// its plate - the plain push buttons too, so it is plain the pointer reaches them before anything is pressed.
[TestFixture]
public class MacOsHoverStatesTests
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

        var theme = new MacOs();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static void Lights(ButtonBase chip, string className)
    {
        if (className.Length > 0)
        {
            chip.ClassNames.Add(className);
        }
        else
        {
            className = chip.GetType().Name;
        }

        TreeLoop.Of(chip);
        chip.ApplyCurrentTheme();
        TreeLoop.Of(chip);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(chip);
        TreeLoop.Flush(chip);
        chip.Measure(new Size<double>(40, 30));
        chip.Arrange(new Rect(0, 0, 40, 30));

        var plate = chip.GetTemplateChild("InnerBorder") as Border;
        Assert.That(plate, Is.Not.Null, $"{className}: the part the hover fill is written to");

        var atRest = plate.Background;
        Adamantium.UITests.PointerInput.Enter(chip);
        TreeLoop.Flush(chip);

        TestContext.WriteLine($"{className}: rest={atRest} hover={plate.Background} declared={chip.BackgroundPointerOver}");

        Assert.That(chip.BackgroundPointerOver, Is.Not.Null, $"{className}: the theme names a hover fill");
        Assert.That(plate.Background, Is.SameAs(chip.BackgroundPointerOver),
            $"{className}: the pointer has to reach the plate, not just the brush the style declared");
        Assert.That(plate.Background?.ToString(), Is.Not.EqualTo(atRest?.ToString()),
            $"{className}: under the pointer it looks other than at rest");
    }

    [Test]
    public void ACaptionCommandLightsUpUnderThePointer()
    {
        Lights(new Button(), "CaptionCommand");
    }

    [Test]
    public void AQuickAccessCommandLightsUpUnderThePointer()
    {
        Lights(new Button(), "QuickAccessButton");
    }

    // Beside the ones that open a list, which have none: a plate under one that cannot be pressed reads as chosen.
    [Test]
    public void ADisabledQuickAccessCommandHasNoPlate()
    {
        var chip = new Button { IsEnabled = false };
        chip.ClassNames.Add("QuickAccessButton");
        TreeLoop.Of(chip);
        chip.ApplyCurrentTheme();
        TreeLoop.Of(chip);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(chip);
        TreeLoop.Flush(chip);
        chip.Measure(new Size<double>(40, 30));
        chip.Arrange(new Rect(0, 0, 40, 30));

        var plate = (Border)chip.GetTemplateChild("InnerBorder");
        Assert.That(((SolidColorBrush)plate.Background).Color.A, Is.Zero);
    }

    [Test]
    public void AQuickAccessToggleLightsUpUnderThePointer()
    {
        Lights(new ToggleButton(), "QuickAccessButton");
    }

    [TestCase("GalleryArrow")]
    [TestCase("RibbonScrollButton")]
    public void ARepeatingArrowLightsUpUnderThePointer(string className)
    {
        Lights(new RepeatButton(), className);
    }

    [Test]
    public void TheGalleryChevronLightsUpUnderThePointer()
    {
        Lights(new Button(), "GalleryArrow");
    }

    [Test]
    public void APlainButtonLightsUpUnderThePointer()
    {
        Lights(new Button(), "");
    }

    [Test]
    public void TheDefaultButtonLightsUpUnderThePointer()
    {
        Lights(new Button(), "Accent");
    }

    [Test]
    public void AToggleButtonLightsUpUnderThePointer()
    {
        Lights(new ToggleButton(), "");
    }

    [Test]
    public void ARepeatButtonLightsUpUnderThePointer()
    {
        Lights(new RepeatButton(), "");
    }

    // A text field's border darkens under the pointer; a disabled one stays as it is - nothing there to aim at.
    [Test]
    public void AFieldsBorderDarkensUnderThePointer_UnlessItIsDisabled()
    {
        var live = BorderUnderThePointer(new TextBox(), out var liveRest);
        var off = BorderUnderThePointer(new TextBox { IsEnabled = false }, out var offRest);

        Assert.Multiple(() =>
        {
            Assert.That(live, Is.Not.EqualTo(liveRest), "the live field answers");
            Assert.That(off, Is.EqualTo(offRest), "the disabled field does not");
        });
    }

    // Checked, the box keeps the accent under the pointer - a step darker, not the plain hover fill.
    [Test]
    public void ACheckedBoxTakesTheHoverAccent()
    {
        var box = new CheckBox { IsChecked = true };
        var plate = Prepare(box, "Box");
        var checkedFill = plate.Background?.ToString();

        Adamantium.UITests.PointerInput.Enter(box);
        TreeLoop.Flush(box);

        Assert.That(plate.Background?.ToString(), Is.Not.EqualTo(checkedFill).And.Not.EqualTo(
            UIAppContext.Current.ResourceManager.FindResource("ControlFillColorSecondary")?.ToString()));
    }

    private static string BorderUnderThePointer(TextBox field, out string atRest)
    {
        var border = Prepare(field, "PART_Border");
        atRest = border.BorderBrush?.ToString();
        Adamantium.UITests.PointerInput.Enter(field);
        TreeLoop.Flush(field);
        return border.BorderBrush?.ToString();
    }

    private static Border Prepare(Control control, string part)
    {
        TreeLoop.Of(control);
        control.ApplyCurrentTheme();
        TreeLoop.Of(control);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(control);
        TreeLoop.Flush(control);
        control.Measure(new Size<double>(120, 30));
        control.Arrange(new Rect(0, 0, 120, 30));
        var border = control.GetTemplateChild(part) as Border;
        Assert.That(border, Is.Not.Null, $"{control.GetType().Name}: its {part}");
        return border;
    }

    [Test]
    public void ACollapsedGroupChipLightsUpUnderThePointer()
    {
        Lights(new ToggleButton(), "CollapsedGroupButton");
    }
}
