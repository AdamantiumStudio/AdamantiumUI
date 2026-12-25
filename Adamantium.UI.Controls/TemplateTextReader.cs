using System;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>Reads what the rows of a list say, its item template's triggers applied. One row, built for the first item
/// asked for, is given each item in turn: a list of thousands is read as fast as the row takes another item.</summary>
internal sealed class TemplateTextReader(ItemsControl list) : IDisposable
{
    private TemplateResult _row;
    private bool _isBuilt;

    /// <summary>The first text the row of an item shows; empty without a template, or for an item that is an element
    /// itself.</summary>
    public string Read(object item)
    {
        if (item is null or IUIComponent)
        {
            return string.Empty;
        }

        if (!_isBuilt)
        {
            _isBuilt = true;
            _row = list.ItemTemplate?.Build(list);
        }

        if (_row?.RootComponent is not { } root)
        {
            return string.Empty;
        }

        root.DataContext = item;
        // A text the template writes out is a label, the same for every item.
        return FindFirstText(root) is { } block &&
               BindingEngine.GetBindingExpression(block, TextBlock.TextProperty) != null
            ? block.Text ?? string.Empty
            : string.Empty;
    }

    public void Dispose()
    {
        if (_row?.RootComponent is { } root)
        {
            // Not left on it: the row would listen to the item for as long as the item lives.
            root.DataContext = null;
        }

        _row?.Destroy();
        _row = null;
    }

    private static TextBlock FindFirstText(IUIComponent element)
    {
        if (element.Visibility != Visibility.Visible)
        {
            return null;
        }

        if (element is TextBlock block)
        {
            return block;
        }

        foreach (var child in element.VisualChildren)
        {
            if (FindFirstText(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
