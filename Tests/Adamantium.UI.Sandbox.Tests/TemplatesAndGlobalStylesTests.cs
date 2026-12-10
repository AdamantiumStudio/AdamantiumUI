using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Sandbox.Views;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>The Resources tab's "Templates and global styles" demo, as it is shown: the same text with the class a global
/// style gives takes that style written in the view and built by a template that can be overridden, and keeps the
/// theme's look built by one that cannot.</summary>
[TestFixture]
public class TemplatesAndGlobalStylesTests
{
    [Test]
    public void TheGlobalStyle_ReachesTheViewAndTheOverridableTemplate_AndNotTheOther()
    {
        HeadlessApplication.Start<Fluent>();
        var view = new ResourcesView();
        var window = new Window { Width = 1200, Height = 2000, ClientWidth = 1200, ClientHeight = 2000, Content = view };
        // Shown by the application: the view's global dictionary is given to it as it joins.
        window.Show();
        window.ApplyCurrentTheme();
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        var demo = view.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Text == "Aa Bb Cc").ToList();

        Assert.Multiple(() =>
        {
            Assert.That(demo, Has.Count.EqualTo(3), "in the view, in a template, in one that can be overridden");
            Assert.That(demo[0].FontSize, Is.EqualTo(18), "written in the view");
            Assert.That(demo[1].FontSize, Is.Not.EqualTo(18), "a template that keeps what it builds its own");
            Assert.That(demo[2].FontSize, Is.EqualTo(18), "a template that can be overridden");
        });
        window.Close();
    }
}
