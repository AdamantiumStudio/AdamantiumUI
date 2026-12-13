using Adamantium.Localization;
using Adamantium.UI.Controls.Buttons;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A plate's words follow the application's language, as a window's do: the universe's instance hears the
/// language change and its plates write again.</summary>
[TestFixture]
[NonParallelizable]
public class SceneLanguageTests
{
    [TearDown]
    public void BackToTheBaseLanguage() => Languages.Current = null;

    [Test]
    public void APlatesWords_FollowTheLanguage()
    {
        var ui = new UniverseUI();
        ui.BeginFrame();
        var plate = new WordedPlate();
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(plate);
        overlay.UpdateLayout(400, 300);
        // A frame on: the plate, made in no instance, follows the language in the one it joined.
        ui.EndFrame();
        ui.BeginFrame();
        var button = (Button)plate.Content;
        var before = button.Content;

        Languages.Current = "ru";
        overlay.UpdateLayout(400, 300);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo("Apply"));
            Assert.That(button.Content, Is.EqualTo("Применить"));
        });
    }
}
