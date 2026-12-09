using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// A color of the theme where a property takes a color, not a brush - a pattern's two colors: {ThemeResource} gives the
// color of the theme's solid brush, follows the accent as it changes, and says so where the brush has no one color.
[TestFixture]
public class ThemeResourceOnColorTests
{
    private const string Striped =
        "<ResourceDictionary x:Namespace=\"Test.App\" xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\">" +
        "<PatternBrush x:Key=\"Live\" Pattern=\"Stripes\" CellSize=\"10\"" +
        " Color1=\"{ThemeResource AccentFillColorDefault}\" Color2=\"{ThemeResource AccentFillColorTertiary}\"/>" +
        "</ResourceDictionary>";

    private FakeApp _app;
    private ThemeManager _themes;

    private System.IDisposable _loopThread;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TearDown]
    public void LeaveTheLoopThread() => _loopThread?.Dispose();

    [SetUp]
    public void Fresh()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        _themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = _themes;
        _loopThread = TreeLoop.AsLoopThread();
    }

    [Test]
    public void APatternInTheAccentCompiles()
    {
        var errors = AumlCodegenHarness.Compile(Striped);

        Assert.That(errors, Is.Empty, "generated code did not compile: " + string.Join(" | ", errors.Select(d => d.ToString())));
    }

    [Test]
    public void APatternsColorIsTheAccents_AndFollowsIt()
    {
        var theme = Install(new Fluent());
        var stripes = new PatternBrush { Pattern = PatternType.Stripes };
        new ThemeResource("AccentFillColorDefault").Apply(stripes, nameof(PatternBrush.Color1));
        Assert.That(stripes.Color1, Is.EqualTo(ColorOf(theme.AccentFillColorDefault)), "the accent in force");

        theme.AccentColor = new SolidColorBrush(Colors.DarkOrange);

        Assert.That(stripes.Color1, Is.EqualTo(ColorOf(theme.AccentFillColorDefault)), "the new accent");
    }

    // A theme brush see-through by its opacity gives a color as see-through, and follows its opacity.
    [Test]
    public void ABrushesOpacity_IsTheColorsAlpha()
    {
        var theme = Install(new Fluent());
        var focus = new SolidColorBrush(Colors.White) { Opacity = 0.5 };
        theme.AccentFillColorDefault = focus;
        var stripes = new PatternBrush { Pattern = PatternType.Stripes };
        new ThemeResource("AccentFillColorDefault").Apply(stripes, nameof(PatternBrush.Color1));
        Assert.That(stripes.Color1.A, Is.EqualTo(128));

        focus.Opacity = 0.25;

        Assert.That(stripes.Color1.A, Is.EqualTo(64));
    }

    // The accent turned a gradient: what the solid accent gave is taken back, not left as if it still followed.
    [Test]
    public void TheAccentTurnedAGradient_TakesItsColorBack()
    {
        var theme = Install(new Fluent());
        var stripes = new PatternBrush { Pattern = PatternType.Stripes };
        var before = stripes.Color1;
        new ThemeResource("AccentFillColorDefault").Apply(stripes, nameof(PatternBrush.Color1));
        Assert.That(stripes.Color1, Is.Not.EqualTo(before));

        theme.AccentFillColorDefault = new LinearGradientBrush();

        Assert.That(stripes.Color1, Is.EqualTo(before));
    }

    // {ObservableResource} of a solid brush on a property of a color gives its color, not the brush.
    [Test]
    public void AnObservableBrushResource_GivesAColorItsColor()
    {
        Install(new Fluent());
        var probe = new SolidColorBrush(Colors.SeaGreen) { Opacity = 0.5 };
        var dictionary = new ResourceDictionary();
        dictionary.Add("ColorProbe", probe);
        _app.ResourceManager.AddSource(new PatternBrush(), dictionary, ResourceScope.Global);
        Assume.That(_app.ResourceManager.FindResource("ColorProbe"), Is.SameAs(probe), "and is found");
        var swatch = new Adamantium.UI.Controls.ColorPaletteSwatch();
        TreeLoop.Of(swatch);

        new ObservableResource("ColorProbe").Apply(swatch, nameof(Adamantium.UI.Controls.ColorPaletteSwatch.Color));

        Assert.That(swatch.Color?.G, Is.EqualTo(Colors.SeaGreen.G));
        Assert.That(swatch.Color?.A, Is.EqualTo(128));
    }

    // A property of a color that may be none takes the theme's color too.
    [Test]
    public void AColorThatMayBeNone_IsTheAccents()
    {
        var theme = Install(new Fluent());
        var swatch = new Adamantium.UI.Controls.ColorPaletteSwatch();
        TreeLoop.Of(swatch);

        new ThemeResource("AccentFillColorDefault").Apply(swatch, nameof(Adamantium.UI.Controls.ColorPaletteSwatch.Color));

        Assert.That(swatch.Color, Is.EqualTo(ColorOf(theme.AccentFillColorDefault)));
    }

    // The accent's brush lives as long as the theme: following its color must not keep a pattern let go of.
    [Test]
    public void APatternLetGo_IsNotKeptByTheAccent()
    {
        var theme = Install(new Fluent());
        var let = LetGoOfAPatternInTheAccent();

        for (var pass = 0; pass < 3 && let.IsAlive; pass++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(let.IsAlive, Is.False);
        GC.KeepAlive(theme);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference LetGoOfAPatternInTheAccent()
    {
        var stripes = new PatternBrush { Pattern = PatternType.Stripes };
        new ThemeResource("AccentFillColorDefault").Apply(stripes, nameof(PatternBrush.Color1));
        return new WeakReference(stripes);
    }

    // A theme swapped in: its accent, and its accent's changes from then on.
    [Test]
    public void APatternMovesWithASwappedTheme()
    {
        Install(new Fluent());
        var stripes = new PatternBrush { Pattern = PatternType.Stripes };
        new ThemeResource("AccentFillColorDefault").Apply(stripes, nameof(PatternBrush.Color1));
        var other = new Fluent();
        other.Initialize();
        other.AccentColor = new SolidColorBrush(Colors.SeaGreen);

        // A swap from a theme in force waits a frame for its busy overlay before it swaps the palette.
        _themes.SetTheme(other);
        for (var frame = 0; frame < 20 && _themes.IsThemeChanging; frame++) TreeLoop.Animations.Tick(0.05);
        Assert.That(stripes.Color1, Is.EqualTo(ColorOf(other.AccentFillColorDefault)), "the swapped theme's accent");

        other.AccentColor = new SolidColorBrush(Colors.DarkOrange);
        Assert.That(stripes.Color1, Is.EqualTo(ColorOf(other.AccentFillColorDefault)), "and its change");
    }

    // A brush of no one color gives a color property nothing: what it had stays, and the trace says why.
    [Test]
    public void ABrushOfNoOneColor_LeavesTheColor_AndIsSaid()
    {
        var theme = Install(new Fluent());
        theme.AccentFillColorDefault = new LinearGradientBrush();
        var stripes = new PatternBrush { Pattern = PatternType.Stripes, Color1 = Colors.Red };
        var said = new System.Collections.Generic.List<string>();
        Action<string> listen = said.Add;
        PropertyTrace.Sink += listen;
        try
        {
            new ThemeResource("AccentFillColorDefault").Apply(stripes, nameof(PatternBrush.Color1));
        }
        finally
        {
            PropertyTrace.Sink -= listen;
        }

        Assert.That(stripes.Color1, Is.EqualTo(Colors.Red));
        Assert.That(said, Has.Some.Contains("AccentFillColorDefault"));
    }

    private Theme Install(Theme theme)
    {
        theme.Initialize();
        _themes.SetTheme(theme);
        return theme;
    }

    private static Color ColorOf(Brush brush) => ((SolidColorBrush)brush).Color;
}
