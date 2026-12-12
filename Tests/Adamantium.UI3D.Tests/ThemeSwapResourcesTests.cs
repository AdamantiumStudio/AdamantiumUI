using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A look global to the scene's UI - a game's plate - names the palette: across a theme swap it reads the new
/// theme's brushes, and the variants after the swap recolor it.</summary>
[TestFixture]
public class ThemeSwapResourcesTests
{
    [Test]
    public void AGlobalStylesResource_FollowsASwap_AndTheVariantAfterIt()
    {
        var ui = new UniverseUI { StartupThemeName = "macOS", StartupThemeVariant = ThemeVariant.Dark };
        ui.BeginFrame();
        var plate = new Border();
        plate.Classes.Add("SwapPlate");
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        ui.ResourceManager.AddSource(overlay, typeof(SwapLooks), ResourceScope.Global);
        overlay.Children.Add(new UIRoot3D { Content = plate });
        ui.Show(overlay);
        Frames(ui, overlay);

        ui.ThemeManager.SetVariant(ThemeVariant.Light);
        Frames(ui, overlay);
        var before = Shown(plate);
        Assume.That(before, Is.Not.Null.And.EqualTo(Expected(ui)), "the plate must wear the look before the swap");
        ui.ThemeManager.SetTheme(ui.ThemeManager["Fluent"]);
        ui.ThemeManager.SetVariant(ThemeVariant.Light);
        Frames(ui, overlay);
        var swapped = Shown(plate);
        var fluentLight = Expected(ui);
        ui.ThemeManager.SetVariant(ThemeVariant.Dark);
        Frames(ui, overlay);

        Assert.Multiple(() =>
        {
            Assert.That(swapped, Is.EqualTo(fluentLight).And.Not.EqualTo(before), "the new theme's brush after the swap");
            Assert.That(Shown(plate), Is.Not.Null.And.EqualTo(Expected(ui)).And.Not.EqualTo(swapped),
                "and the variant after it recolors it");
        });
    }

    // A key the new theme has not: the old theme's brush is taken back, not left behind.
    [Test]
    public void AResourceTheNewThemeLacks_IsTakenBack()
    {
        var ui = new UniverseUI { StartupThemeName = "macOS", StartupThemeVariant = ThemeVariant.Dark };
        ui.BeginFrame();
        var plate = new Border();
        plate.Classes.Add("SwapMacOnly");
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        ui.ResourceManager.AddSource(overlay, typeof(SwapLooks), ResourceScope.Global);
        overlay.Children.Add(new UIRoot3D { Content = plate });
        ui.Show(overlay);
        Frames(ui, overlay);
        var macOnly = Shown(plate);
        Assume.That(macOnly, Is.Not.Null, "the macOS theme gives it");

        ui.ThemeManager.SetTheme(ui.ThemeManager["Fluent"]);
        Frames(ui, overlay);

        Assert.That(Shown(plate), Is.Not.EqualTo(macOnly), "what is under the style's value shows instead");
    }

    private static void Frames(UniverseUI ui, SceneOverlay overlay)
    {
        for (var frame = 0; frame < 5; frame++)
        {
            ui.BeginFrame();
            overlay.UpdateLayout(400, 300);
            ui.EndFrame();
        }
    }

    private static string Shown(Border plate) => plate.Background?.ToString();

    private static string Expected(UniverseUI ui) => ui.ResourceManager.FindResource("SolidBackgroundFillColorBase")?.ToString();
}
