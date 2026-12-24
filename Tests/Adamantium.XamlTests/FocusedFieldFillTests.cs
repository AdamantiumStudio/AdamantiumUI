using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A field typed into tells of it by its frame alone: grayed, it would look turned off.</summary>
[TestFixture]
public class FocusedFieldFillTests
{
    [TestCase(typeof(TextBox))]
    [TestCase(typeof(PasswordBox))]
    [TestCase(typeof(DateTimeField))]
    [TestCase(typeof(DurationField))]
    [TestCase(typeof(DatePicker))]
    public async Task AFieldInFocus_HasAnotherFrame_AndTheSameFill(System.Type type)
    {
        HeadlessApplication.Start<Fluent>();
        var field = (Control)System.Activator.CreateInstance(type);
        var row = new StackPanel();
        row.Children.Add(field);
        await using var session = AutomationSession.InProcess(new Window
        {
            Width = 300, Height = 200, ClientWidth = 300, ClientHeight = 200, UseCustomChrome = false, Content = row
        });
        await session.WaitForIdleAsync();
        var border = (Border)field.GetTemplateChild("PART_Border");
        var (fill, frame) = (ColorOf(border.Background), ColorOf(border.BorderBrush));

        field.Focus();
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(field.IsFocused, Is.True);
            Assert.That(ColorOf(border.Background), Is.EqualTo(fill));
            Assert.That(ColorOf(border.BorderBrush), Is.Not.EqualTo(frame));
        });
    }

    private static Adamantium.Mathematics.Color ColorOf(Brush brush) => ((SolidColorBrush)brush).Color;
}
