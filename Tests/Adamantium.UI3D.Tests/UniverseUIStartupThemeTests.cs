using System;
using System.Collections.Generic;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>The theme a scene's UI starts on is told before it starts, as an application's is: by name, by type, with a
/// variant; worn as it starts - its first frame - as the first theme, not a swap; once started, it changes only by its
/// own command.</summary>
[TestFixture]
public class UniverseUIStartupThemeTests
{
    [Test]
    public void AThemeToldByName_IsWornAsItStarts()
    {
        var ui = Started(new UniverseUI { StartupThemeName = "Graphite" });

        Assert.That(ui.ThemeManager.CurrentTheme, Is.InstanceOf<Graphite>());
    }

    [Test]
    public void AThemeToldByType_IsWornAsItStarts()
    {
        var ui = Started(new UniverseUI { StartupTheme = typeof(Graphite) });

        Assert.That(ui.ThemeManager.CurrentTheme, Is.InstanceOf<Graphite>());
    }

    [Test]
    public void AName_WinsOverAType_AndANameNoThemeHas_IsPassedOverForTheType()
    {
        var named = Started(new UniverseUI { StartupTheme = typeof(Fluent), StartupThemeName = "Graphite" });
        var unknown = Started(new UniverseUI { StartupTheme = typeof(Graphite), StartupThemeName = "Gone" });

        Assert.Multiple(() =>
        {
            Assert.That(named.ThemeManager.CurrentTheme, Is.InstanceOf<Graphite>(), "the name wins");
            Assert.That(unknown.ThemeManager.CurrentTheme, Is.InstanceOf<Graphite>(), "an unknown name gives way");
        });
    }

    [Test]
    public void TheThemeTold_IsWornAsTheFirst_NotSwappedTo()
    {
        var ui = new UniverseUI { StartupTheme = typeof(Fluent), StartupThemeName = "Graphite" };
        var swaps = new List<ThemeChangedEventArgs>();
        ui.ThemeManager.ThemeChanging += (_, args) => swaps.Add(args);

        Started(ui);

        Assert.Multiple(() =>
        {
            Assert.That(swaps, Has.Count.EqualTo(1), "one theme put on, whatever was told and in what order");
            Assert.That(swaps[0].OldTheme, Is.Null, "the first, with nothing to swap from");
            Assert.That(ui.ThemeManager.IsThemeChanging, Is.False, "and done as it starts");
        });
    }

    [Test]
    public void AVariantTold_IsWornAsItStarts_WhateverTheOrderItWasToldIn()
    {
        var ui = Started(new UniverseUI { StartupThemeVariant = ThemeVariant.Dark, StartupThemeName = "Fluent" });

        Assert.That(ui.ThemeManager.CurrentTheme.CurrentVariant, Is.EqualTo(ThemeVariant.Dark));
    }

    [Test]
    public void AVariantTheThemeLacks_IsRefusedAsItStarts_NamingItsVariants()
    {
        var ui = new UniverseUI { StartupThemeName = "Fluent", StartupThemeVariant = ThemeVariant.Named("Sepia") };

        var refused = Assert.Throws<InvalidOperationException>(() => ui.BeginFrame());

        Assert.That(refused.Message, Does.Contain("Sepia").And.Contain("Dark"));
    }

    [Test]
    public void OnceStarted_TheStartupThemeIsRefused_AndTheWornOneKept()
    {
        var ui = Started(new UniverseUI { StartupThemeName = "Fluent" });

        Assert.Multiple(() =>
        {
            Assert.Throws<InvalidOperationException>(() => ui.StartupThemeName = "Graphite");
            Assert.That(ui.ThemeManager.CurrentTheme, Is.InstanceOf<Fluent>());
        });
    }

    [Test]
    public void AThemeTheGameSetBeforeTheStart_IsKept()
    {
        var ui = new UniverseUI { StartupThemeName = "Fluent" };
        ui.ThemeManager.SetTheme(ui.ThemeManager["Graphite"]);

        Started(ui);

        Assert.That(ui.ThemeManager.CurrentTheme, Is.InstanceOf<Graphite>());
    }

    private static UniverseUI Started(UniverseUI ui)
    {
        ui.BeginFrame();
        ui.EndFrame();
        return ui;
    }
}
