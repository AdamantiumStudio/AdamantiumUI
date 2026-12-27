using System;
using System.Collections.Generic;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UITests;

/// <summary>Picks as another selector does, and remembers the threads it was asked on.</summary>
internal sealed class ThreadNotingSelector(DataTemplateSelector inner) : DataTemplateSelector
{
    public HashSet<int> Threads { get; } = [];

    public override DataTemplate SelectTemplate(object item, AdamantiumComponent container)
    {
        Threads.Add(Environment.CurrentManagedThreadId);
        return inner.SelectTemplate(item, container);
    }
}
