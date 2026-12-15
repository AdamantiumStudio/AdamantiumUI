using System;
using System.Linq;
using Adamantium.Core.Commands;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Sandbox.SceneUI;

/// <summary>What is dropped on a list of the stand - a light's name or a card's text - comes in where the gap was: a
/// drop between the window and the scene shows where it landed.</summary>
public class AddDroppedToList : ICommand
{
    public event EventHandler CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object parameter = null) => true;

    public void Execute(object parameter = null)
    {
        if (parameter is not DragDropEventArgs { OriginalSource: IUIComponent hit } drop ||
            hit.GetSelfAndVisualAncestors().OfType<ListBox>().FirstOrDefault() is not { } list)
        {
            return;
        }

        // A light carries its name as text from its plate: no entity is read off the scene's thread.
        var name = drop.Data.Get<string>();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        var at = drop.InsertIndex < 0 ? list.Items.Count : Math.Min(drop.InsertIndex, list.Items.Count);
        list.Items.Insert(at, new ListBoxItem { Content = name });
    }

    public void RaiseCanExecuteChanged()
    {
    }
}
