using System.Linq;
using System.Collections.Generic;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.GraphiteTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// The SECOND theme. Its job is not only to dress the editor: a theme that changes the metrics of every control is what
/// proves the first theme was a theme and not the framework's own look, so what is asserted here is mostly that it is a
/// complete, self-consistent theme rather than a palette.
/// </summary>
[TestFixture]
public class GraphiteThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer());
        UIAppContext.Initialize(_app, null);
    }

    [Test]
    public void ItDeclaresBothVariants()
    {
        var theme = new Graphite();

        Assert.That(theme.VariantsByKey.Keys, Is.EquivalentTo(new[] { ThemeVariant.Dark, ThemeVariant.Light }));
    }

    /// <summary>A key one variant answers and another does not would leave the palette holding whatever the previous
    /// variant put there, so the appearance would depend on which variant it was switched FROM.</summary>
    [Test]
    public void BothVariantsAnswerTheSameKeys()
    {
        var theme = new Graphite();

        Assert.That(theme.ValidateVariants(), Is.Empty, string.Join(" | ", theme.ValidateVariants()));
    }

    /// <summary>It opens DARK - order is what says so, and an editor is usually set to dark.</summary>
    [Test]
    public void ItOpensOnTheDarkVariant()
    {
        var theme = new Graphite();

        Assert.That(theme.DefaultVariant, Is.EqualTo(ThemeVariant.Dark));
    }

    /// <summary>Both halves of "follow the system" are declared, so a subtree resolving to System has an answer either
    /// way the OS goes.</summary>
    [Test]
    public void ItSaysWhichOfItsVariantsIsLightAndWhichIsDark()
    {
        var theme = new Graphite();

        Assert.Multiple(() =>
        {
            Assert.That(theme.ResolveSystemVariant(true), Is.EqualTo(ThemeVariant.Dark));
            Assert.That(theme.ResolveSystemVariant(false), Is.EqualTo(ThemeVariant.Light));
        });
    }

    /// <summary>A theme answers for EVERY control: styles come only from the current theme, and a control with no styled
    /// ancestor gets no template and draws nothing at all. This is the assertion that catches a set dropped from the
    /// include list - a mistake whose symptom on screen is a blank area, which says nothing about its cause.</summary>
    [Test]
    public void ItCoversEveryControlFluentCovers()
    {
        var graphite = new Graphite();
        var fluent = new Adamantium.UI.Themes.FluentTheme.Fluent();
        graphite.Initialize();
        fluent.Initialize();

        var covered = new HashSet<string>();
        foreach (var style in graphite.MergedStyles.Styles)
            foreach (var type in style.Selector.Types)
                covered.Add(type.FullName);

        var missing = new List<string>();
        foreach (var style in fluent.MergedStyles.Styles)
            foreach (var type in style.Selector.Types)
                if (!covered.Contains(type.FullName))
                    missing.Add(type.FullName);

        Assert.That(missing, Is.Empty, "controls left with no style at all: " + string.Join(", ", missing));
    }

    // Coverage by type plus classes (e.g. "ToggleButton.RibbonFileTab"); property conditions are ignored.
    [Test]
    public void ItCoversEveryCLASSFluentStyles()
    {
        var graphite = new Graphite();
        var fluent = new Adamantium.UI.Themes.FluentTheme.Fluent();
        graphite.Initialize();
        fluent.Initialize();

        static IEnumerable<string> Signatures(IEnumerable<Adamantium.UI.Core.Resources.Style> styles)
        {
            foreach (var style in styles)
            {
                if (style.Selector.Classes.Count == 0) continue;

                var classes = new List<string>(style.Selector.Classes);
                classes.Sort(System.StringComparer.Ordinal);
                var suffix = "." + string.Join(".", classes);

                if (style.Selector.Types.Count == 0) { yield return suffix; continue; }
                foreach (var type in style.Selector.Types) yield return type.FullName + suffix;
            }
        }

        var covered = new HashSet<string>(Signatures(graphite.MergedStyles.Styles));
        var missing = new List<string>();
        foreach (var signature in Signatures(fluent.MergedStyles.Styles))
            if (!covered.Contains(signature))
                missing.Add(signature);

        Assert.That(missing, Is.Empty, "class looks left to the default of their type: " + string.Join(", ", missing));
    }

    // Every control Fluent gives a template also gets one here, not just some style.
    [Test]
    public void ItGivesATemplateToEveryControlFluentTemplates()
    {
        var graphite = new Graphite();
        var fluent = new Adamantium.UI.Themes.FluentTheme.Fluent();
        graphite.Initialize();
        fluent.Initialize();

        // TYPE + CLASSES, not the type alone. A class-scoped template ("ListBox.TabOverflowList") is a template for
        // THAT class of list and no other, so counting it as the type's would have said ListBox was covered while every
        // ordinary list in the application drew nothing - which is precisely what happened.
        static HashSet<string> Templated(ITheme theme)
        {
            var signatures = new HashSet<string>();
            foreach (var style in theme.MergedStyles.Styles)
            {
                if (!style.Setters.Any(s => s.Property == "Template")) continue;

                var classes = new List<string>(style.Selector.Classes);
                classes.Sort(System.StringComparer.Ordinal);
                var suffix = classes.Count == 0 ? "" : "." + string.Join(".", classes);

                foreach (var type in style.Selector.Types) signatures.Add(type.FullName + suffix);
            }
            return signatures;
        }

        var covered = Templated(graphite);
        var missing = Templated(fluent).Where(t => !covered.Contains(t)).OrderBy(t => t).ToList();

        Assert.That(missing, Is.Empty, "controls left with NO TEMPLATE - they draw nothing: " + string.Join(", ", missing));
    }

    // Every control state (trigger property) Fluent reacts to, this theme reacts to as well.
    [Test]
    public void ItReactsToEveryStateFluentReactsTo()
    {
        var graphite = new Graphite();
        var fluent = new Adamantium.UI.Themes.FluentTheme.Fluent();
        graphite.Initialize();
        fluent.Initialize();

        // "TabItem watches IsPointerOver" - the type, its classes, and one property the theme reacts to. A MultiTrigger
        // contributes each of its conditions: reacting to ShowCloseButton alone is not reacting to
        // ShowCloseButton+IsPointerOver, but a theme that never mentions the property at all is the case worth catching.
        static HashSet<string> WatchedStates(ITheme theme)
        {
            var watched = new HashSet<string>();

            foreach (var style in theme.MergedStyles.Styles)
            {
                var classes = new List<string>(style.Selector.Classes);
                classes.Sort(System.StringComparer.Ordinal);
                var suffix = classes.Count == 0 ? "" : "." + string.Join(".", classes);

                foreach (var trigger in style.Triggers)
                {
                    var properties = trigger switch
                    {
                        Adamantium.UI.Core.Resources.Triggers.PropertyTrigger p => new[] { p.Property },
                        Adamantium.UI.Core.Resources.Triggers.MultiTrigger m => m.Conditions.Select(c => c.Property).ToArray(),
                        _ => System.Array.Empty<string>()
                    };

                    foreach (var property in properties)
                        foreach (var type in style.Selector.Types)
                            watched.Add(type.FullName + suffix + " -> " + property);
                }
            }

            return watched;
        }

        // DELIBERATE divergences. Each one is a decision this theme made, written down here so that it stays a decision:
        // an entry has to be added on purpose, which is exactly what distinguishes it from the accidents this test is
        // for. Keep the reason with the entry.
        var byDesign = new HashSet<string>
        {
            // Fluent fades its scrollbars in on hover. Graphite's are ALWAYS visible - in a dense editor a bar that
            // appears only once you are already pointing at it cannot be used to see where you are in a long file - so
            // there is no hover state to have.
            "Adamantium.UI.Controls.ScrollViewer -> IsPointerOver",
            // Fluent rounds a tab's outer corners by the side its strip is on, and squares a stretched one. Graphite's
            // tabs are square on every side, so there are no corners to follow the strip.
            "Adamantium.UI.Controls.TabItem -> IsStretched",
            "Adamantium.UI.Controls.TabItem -> StripPlacement",
            // Out of use, the outline of every button of Graphite goes quiet, the accent one's with them.
            "Adamantium.UI.Controls.Buttons.Button.Accent -> IsEnabled",
            // A checked button is not filled with the accent here but underlined: the arrow on it reads as before.
            "Adamantium.UI.Controls.ToolBar -> IsOverflowOpen",
        };

        var covered = WatchedStates(graphite);
        var missing = WatchedStates(fluent)
            .Where(s => !covered.Contains(s) && !byDesign.Contains(s))
            .OrderBy(s => s)
            .ToList();

        Assert.That(missing, Is.Empty,
            "states this theme never reacts to - the control will look static: " + string.Join(", ", missing));
    }
}
