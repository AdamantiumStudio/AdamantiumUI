using System;
using Adamantium.Localization;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>Bindings write numbers and dates by the application's language, follow it when it changes, and keep their own
/// culture where one is stated.</summary>
[TestFixture]
public class LanguageFormatBindingTests
{
    private sealed class Reading
    {
        public double Value { get; set; } = 1234.5;

        public DateTime At { get; set; } = new(2026, 10, 3, 17, 45, 0);
    }

    [TearDown]
    public void BackToBase()
    {
        Languages.Current = null;
        Languages.SetFormat("en-GB", new LanguageFormat());
    }

    [Test]
    public void AFormattedNumber_FollowsTheApplicationsLanguage()
    {
        var text = Bound(new Binding { Path = new PropertyPath("Value"), StringFormat = "{0:N1}" });

        Languages.Current = "ru";
        TreeLoop.Flush(text);
        var russian = text.Text;
        Languages.Current = "en";
        TreeLoop.Flush(text);

        Assert.Multiple(() =>
        {
            Assert.That(russian, Is.EqualTo("1 234,5").Or.EqualTo("1 234,5").Or.EqualTo("1 234,5"));
            Assert.That(text.Text, Is.EqualTo("1,234.5"));
        });
    }

    [Test]
    public void AStatedCulture_KeepsItsWayOnAnyLanguage()
    {
        Languages.Current = "ru";
        var text = Bound(new Binding { Path = new PropertyPath("Value"), StringFormat = "{0:F1}", Culture = "Invariant" });

        Assert.That(text.Text, Is.EqualTo("1234.5"));
    }

    [Test]
    public void ANumberShownAsText_FollowsTheLanguageToo()
    {
        Languages.Current = "ru";
        var text = Bound(new Binding { Path = new PropertyPath("Value") });

        Assert.That(text.Text, Is.EqualTo("1234,5"));
    }

    [Test]
    public void ALanguagesOwnFormat_IsWhatABindingWrites()
    {
        Languages.SetFormat("en-GB", new LanguageFormat { ShortTime = "HH:mm" });
        Languages.Current = "en-GB";
        var text = Bound(new Binding { Path = new PropertyPath("At"), StringFormat = "{0:t}" });

        Assert.That(text.Text, Is.EqualTo("17:45"));
    }

    // What listens to the language itself - a window, a pane's title - finds the bindings written in it already.
    [Test]
    public void ABinding_IsWrittenInTheNewLanguage_BeforeWhatListensToTheLanguage()
    {
        var text = new TextBlock();
        TreeLoop.Of(text);
        text.SetBinding("Text", new MultiBinding
        {
            StringFormat = "{0:N1}",
            Bindings = { new Binding { Path = new PropertyPath("Value"), Source = new Reading() } },
        });
        string seen = null;
        EventHandler listener = (_, _) => seen = text.Text;
        Languages.Changed += listener;
        try
        {
            Languages.Current = "ru";
        }
        finally
        {
            Languages.Changed -= listener;
        }

        Assert.That(seen, Is.EqualTo(text.Text).And.Not.EqualTo("1,234.5"));
    }

    private sealed class Words
    {
        public string Play => Languages.Current == "ru" ? "Играть" : "Play";

        public string[] PlayLabels => Languages.Current == "ru" ? ["Играть", "Продолжить"] : ["Play", "Resume"];
    }

    // A ribbon command's LabelsToFit: a list of strings is words too.
    [Test]
    public void AListOfLabels_IsSaidAgainInTheNewLanguage()
    {
        Languages.Current = "en";
        var play = new RibbonButton();
        play.SetBinding("LabelsToFit", new Binding { Path = new PropertyPath("PlayLabels"), Source = new Words() });
        var english = play.LabelsToFit;

        Languages.Current = "ru";
        TreeLoop.Flush(play);

        Assert.Multiple(() =>
        {
            Assert.That(english, Is.EqualTo(new[] { "Play", "Resume" }));
            Assert.That(play.LabelsToFit, Is.EqualTo(new[] { "Играть", "Продолжить" }));
        });
    }

    // A button's content and a header hold anything; text bound there is said again as a text block's is.
    [Test]
    public void TextBoundToAnyContent_IsSaidAgainInTheNewLanguage()
    {
        Languages.Current = "en";
        var button = new ContentControl();
        button.SetBinding("Content", new Binding { Path = new PropertyPath("Play"), Source = new Words() });
        var english = button.Content;

        Languages.Current = "ru";
        TreeLoop.Flush(button);

        Assert.Multiple(() =>
        {
            Assert.That(english, Is.EqualTo("Play"));
            Assert.That(button.Content, Is.EqualTo("Играть"));
        });
    }

    private static TextBlock Bound(Binding binding)
    {
        binding.Source = new Reading();
        var text = new TextBlock();
        text.SetBinding("Text", binding);
        return text;
    }
}
