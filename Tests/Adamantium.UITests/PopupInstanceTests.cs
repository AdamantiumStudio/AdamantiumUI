using Adamantium.UI.Core;
using System.ComponentModel;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A popup's content is drawn on its window's layer with no parent there, and is of the window's instance all
/// the same: it posts and binds on the window's loop.</summary>
[TestFixture]
public class PopupInstanceTests
{
    private sealed class Words : INotifyPropertyChanged
    {
        private string _said = "first";

        public string Said
        {
            get => _said;
            set
            {
                _said = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Said)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    // Made in code and shown by a target: the popup is in no tree, so nothing above hands its content an instance.
    [Test]
    public void APopupMadeInCodesContent_TakesItsWindowsInstance_AndBindsOnItsLoop()
    {
        var words = new Words();
        var said = new TextBlock();
        said.SetBinding(TextBlock.TextProperty, new Binding(nameof(Words.Said)) { Source = words });
        var target = new TextBlock { Text = "here" };
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
        var window = new Window
        {
            Width = 400, Height = 300, ClientWidth = 400, ClientHeight = 300, UIContext = context,
            Content = new StackPanel { Children = { target } }
        };
        WindowExtension.UpdateTree(window);
        var popup = new Popup { Child = said, PlacementTarget = target };

        popup.IsOpen = true;
        words.Said = "second";
        context.Dispatcher.Drain();
        WindowExtension.UpdateTree(window);

        Assert.Multiple(() =>
        {
            Assert.That(said.UIContext, Is.SameAs(context), "the content is of its window's context");
            Assert.That(said.Text, Is.EqualTo("second"), "a change waits for the window's frame, and the frame applies it");
        });
    }
}
