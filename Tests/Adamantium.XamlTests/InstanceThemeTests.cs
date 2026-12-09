using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>Each UI instance wears a theme of its own - a scene's controls are the game's, and the editor's theme changing
/// must not restyle them. Its elements find it through their dispatcher, and so does what they show.</summary>
[TestFixture]
public class InstanceThemeTests
{
    // An instance: its loop, its resources and themes, and the windows a swap restyles.
    private sealed class Instance
    {
        private readonly List<IRootVisualComponent> _windows = [];

        public Instance()
        {
            Resources = new ResourceManager { Loop = Dispatcher.Loop };
            Themes = new ThemeManager(Resources, () => _windows);
            Dispatcher.Loop.ResourceManager = Resources;
            Dispatcher.Loop.ThemeManager = Themes;
            var fluent = new Fluent();
            Themes.AddTheme(fluent.Name, fluent);
            Themes.SetTheme(fluent);
        }

        public LoopDispatcher Dispatcher { get; } = new();

        public ResourceManager Resources { get; }

        public ThemeManager Themes { get; }

        public Button Show()
        {
            var button = new Button { Content = "Go" };
            var window = new Window { Width = 200, Height = 100, Content = button, Dispatcher = Dispatcher };
            _windows.Add(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            return button;
        }

        public void Swap(Theme theme)
        {
            Themes.AddTheme(theme.Name, theme);
            Themes.SetTheme(theme);
            for (var frame = 0; frame < 20 && Themes.IsThemeChanging; frame++)
            {
                Dispatcher.Loop.Animations.Tick(0.05);
                foreach (var window in _windows) Adamantium.UI.Extensions.WindowExtension.UpdateTree((IUIComponent)window);
            }

            Assert.That(Themes.IsThemeChanging, Is.False, "the swap finished");
        }
    }

    [Test]
    public void ASwapInOneInstance_LeavesTheOthersLookAsItIs()
    {
        var editor = new Instance();
        var scene = new Instance();
        var inEditor = editor.Show();
        var inScene = scene.Show();
        var sceneTemplate = inScene.Template;

        editor.Swap(new Graphite());

        Assert.Multiple(() =>
        {
            Assert.That(inEditor.ThemeManager.CurrentTheme, Is.InstanceOf<Graphite>());
            Assert.That(inScene.ThemeManager.CurrentTheme, Is.InstanceOf<Fluent>(), "the scene keeps its theme");
            Assert.That(inScene.Template, Is.SameAs(sceneTemplate), "and its look");
            Assert.That(inEditor.Template, Is.Not.SameAs(sceneTemplate));
        });
    }

    // Built in no instance and on no loop's thread - a brush of a theme's dictionary, made while the application starts -
    // it takes the theme of the instance whose element shows it.
    [Test]
    public void ABrushOfNoInstance_TakesTheThemeOfTheElementShowingIt()
    {
        var editor = new Instance();
        var scene = new Instance();
        scene.Swap(new Graphite());
        var brush = new SolidColorBrush();
        new ThemeResource("AccentFillColorDefault").Apply(brush, nameof(SolidColorBrush.Color));
        var shownIn = new Border { Dispatcher = scene.Dispatcher };

        shownIn.Background = brush;

        var accent = ((SolidColorBrush)((Theme)scene.Themes.CurrentTheme).AccentFillColorDefault).Color;
        Assert.Multiple(() =>
        {
            Assert.That(brush.Color, Is.EqualTo(accent), "the scene's accent");
            Assert.That(brush.Color,
                Is.Not.EqualTo(((SolidColorBrush)((Theme)editor.Themes.CurrentTheme).AccentFillColorDefault).Color));
        });
    }

    // An element made before it joins an instance wears none; joining styles it with that instance's theme.
    [Test]
    public void AnElementMadeInNoInstance_IsStyledByTheOneItJoins()
    {
        var scene = new Instance();
        scene.Swap(new Graphite());
        var button = new Button { Content = "Go" };
        var before = button.Template;

        button.Dispatcher = scene.Dispatcher;

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null, "no theme in no instance");
            Assert.That(button.IsStyleApplied, Is.True);
            Assert.That(button.Template, Is.Not.Null, "the scene's theme");
        });
    }
}
