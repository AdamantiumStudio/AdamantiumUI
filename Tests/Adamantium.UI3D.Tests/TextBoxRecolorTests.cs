using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A text box's placeholder is drawn by its presenter in the box's brush: recolored in place - a theme's
/// variant - the presenter draws it again, though the placeholder's brush is no inherited one it would hear itself.
/// </summary>
[TestFixture]
public class TextBoxRecolorTests
{
    [Test]
    public void ThePlaceholdersBrushRecolored_RedrawsThePresenter()
    {
        var ui = new UniverseUI { StartupThemeName = "Fluent", StartupThemeVariant = ThemeVariant.Dark };
        ui.BeginFrame();
        var ink = new SolidColorBrush(Colors.Gray);
        var box = new TextBox { Placeholder = "Note", Width = 120, PlaceholderForeground = ink };
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(new UIRoot3D { Content = box });
        ui.Show(overlay);
        for (var frame = 0; frame < 5; frame++)
        {
            ui.BeginFrame();
            overlay.UpdateLayout(400, 300);
            ui.EndFrame();
        }

        var presenter = box.GetTemplateChild("PART_TextPresenter") as IUIComponent;
        Assume.That(presenter, Is.Not.Null, "the theme's template gives the presenter");
        var redrawn = new List<IUIComponent>();
        void Note(IUIComponent component) => redrawn.Add(component);
        VisualTreeNotifications.ContentInvalidated += Note;
        try
        {
            ink.Color = Colors.Red;
        }
        finally
        {
            VisualTreeNotifications.ContentInvalidated -= Note;
        }

        Assert.That(redrawn, Does.Contain(presenter));
    }
}
