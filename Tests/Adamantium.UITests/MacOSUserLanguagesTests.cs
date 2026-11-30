using Adamantium.UI.Platforms.MacOS;
using NUnit.Framework;

namespace Adamantium.UITests;

[TestFixture]
public class MacOSUserLanguagesTests
{
    // The ABC layout types English though the system speaks only Russian: English is still the user's.
    [Test]
    public void ALayoutsLanguage_IsTheUsers_ThoughTheSystemSpeaksAnother() =>
        Assert.That(MacOSUserLanguages.Of(["ru-UA"], ["en", "ru"]), Is.EqualTo(new[] { "ru-UA", "en" }));

    // One layout types French and German too: the languages the user works in stay.
    [Test]
    public void TheLanguagesTheUserWorksIn_StayWhateverTheLayouts() =>
        Assert.That(MacOSUserLanguages.Of(["fr-FR", "de-DE", "en-US"], ["en"]),
            Is.EqualTo(new[] { "fr-FR", "de-DE", "en-US" }));

    [Test]
    public void ALanguageOfTwoLayouts_IsListedOnce() =>
        Assert.That(MacOSUserLanguages.Of(["de-AT"], ["en", "de", "en"]), Is.EqualTo(new[] { "de-AT", "en" }));

    // Serbian in Latin letters names the Latin layout, not the Cyrillic one.
    [Test]
    public void ALanguageInAnotherScript_DoesNotNameTheLayout() =>
        Assert.That(MacOSUserLanguages.Of(["sr-Latn-RS"], ["sr", "sr-Latn"]), Is.EqualTo(new[] { "sr-Latn-RS", "sr" }));

    [Test]
    public void NoLayouts_LeaveTheLanguagesTheUserWorksIn() =>
        Assert.That(MacOSUserLanguages.Of(["fr-FR"], []), Is.EqualTo(new[] { "fr-FR" }));
}
