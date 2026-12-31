using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>A disabled drop-down in the Fluent theme looks disabled: its value and its chevron go quiet.</summary>
[TestFixture]
public class DropDownDisabledLookTests
{
    [Test]
    public void Disabled_ItsValueAndChevronGoQuiet()
    {
        HeadlessApplication.Start<Fluent>();
        var live = NewDropDown(isEnabled: true);
        var disabled = NewDropDown(isEnabled: false);
        var panel = new StackPanel();
        panel.Children.Add(live);
        panel.Children.Add(disabled);
        var window = new Window { Width = 400, Height = 300, ClientWidth = 400, ClientHeight = 300, Content = panel };
        window.Show();
        window.ApplyCurrentTheme();
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.Multiple(() =>
        {
            Assert.That(ChevronOf(live).Opacity, Is.EqualTo(1), "the live one's chevron");
            Assert.That(ChevronOf(disabled).Opacity, Is.LessThan(0.6), "the disabled one's chevron");
            Assert.That(ValueOf(live).Opacity, Is.EqualTo(1), "the live one's value");
            Assert.That(ValueOf(disabled).Opacity, Is.LessThan(0.6), "the disabled one's value");
        });
        window.Close();
    }

    private static DropDown NewDropDown(bool isEnabled)
    {
        var drop = new DropDown { Width = 200, IsEnabled = isEnabled };
        drop.Items.Add(new DropDownItem { Content = "One" });
        drop.SelectedIndex = 0;
        return drop;
    }

    private static Image ChevronOf(DropDown drop) =>
        drop.GetVisualDescendants().OfType<Image>().Single(image => image.Name == "Chevron");

    private static ContentPresenter ValueOf(DropDown drop) =>
        drop.GetVisualDescendants().OfType<ContentPresenter>().First(part => part.Name == "PART_ContentPresenter");
}
