using System;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A green text on a success's pale ground can be read in every variant of every theme.</summary>
[TestFixture(typeof(Fluent), "Light")]
[TestFixture(typeof(Fluent), "Dark")]
[TestFixture(typeof(Graphite), "Light")]
[TestFixture(typeof(Graphite), "Dark")]
[TestFixture(typeof(MacOs), "Light")]
[TestFixture(typeof(MacOs), "Dark")]
public class SuccessTextColorTests<TTheme>(string variant) where TTheme : Theme, new()
{
    [Test]
    public void TheText_StandsOutFromItsGround()
    {
        HeadlessApplication.Start<TTheme>();
        UIAppContext.Current.ThemeManager.SetVariant(ThemeVariant.Parse(variant));

        var text = Lightness("TextFillColorSuccess");
        var ground = Lightness("SystemFillColorSuccessBackground");
        var contrast = (Math.Max(text, ground) + 0.05) / (Math.Min(text, ground) + 0.05);

        Assert.That(contrast, Is.GreaterThan(4.5));
    }

    private static double Lightness(string key)
    {
        var color = ((SolidColorBrush)UIAppContext.Current.ResourceManager.FindResource(key)).Color;
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    private static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
