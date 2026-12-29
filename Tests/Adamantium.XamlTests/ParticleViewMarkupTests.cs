using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>Sparks round a button, as markup writes them: a particle view laid over the button in its cell, burst by an
/// action of the button's click trigger.</summary>
[TestFixture]
public class ParticleViewMarkupTests
{
    private const string Markup =
        "<Grid xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\">" +
        "<Button x:Name=\"Ok\" Content=\"Ok\">" +
        "<Button.Triggers><EventTrigger Event=\"ButtonBase.Click\"><EventTrigger.EnterActions>" +
        "<EmitParticlesAction TargetName=\"Sparks\" Count=\"25\"/>" +
        "</EventTrigger.EnterActions></EventTrigger></Button.Triggers></Button>" +
        "<ParticleView x:Name=\"Sparks\" Rate=\"0\" LifeMax=\"0.5\"/>" +
        "</Grid>";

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
        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [Test]
    public void AParticleView_IsQuiet_UntilTheButtonIsClicked()
    {
        var result = AumlLoader.Load(Markup);
        Assert.That(result.Diagnostics, Is.Empty, string.Join(" | ", result.Diagnostics));
        var cell = (UIComponent)result.Root;
        var window = new Window { Width = 400, Height = 300, ClientWidth = 400, ClientHeight = 300, Content = cell };
        Update(window);
        var button = cell.VisualChildren.OfType<Button>().Single();
        var sparks = cell.VisualChildren.OfType<ParticleView>().Single();
        var before = sparks.IsQuiet;

        button.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.True, "before the click");
            Assert.That(sparks.IsQuiet, Is.False, "after it");
        });
    }

    // A stream stopped leaves what it threw to live their lives: not quiet until one has passed.
    [Test]
    public void AStreamStopped_IsNotQuiet_WhileWhatItThrewLives()
    {
        var result = AumlLoader.Load(Markup);
        var cell = (UIComponent)result.Root;
        var window = new Window { Width = 400, Height = 300, ClientWidth = 400, ClientHeight = 300, Content = cell };
        Update(window);
        var sparks = cell.VisualChildren.OfType<ParticleView>().Single();

        sparks.Rate = 40;
        var streaming = sparks.IsQuiet;
        sparks.Rate = 0;

        Assert.Multiple(() =>
        {
            Assert.That(streaming, Is.False, "streaming");
            Assert.That(sparks.IsQuiet, Is.False, "just stopped");
        });
    }

    private static void Update(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Of(window);
            window.ApplyCurrentTheme();
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }
    }
}
