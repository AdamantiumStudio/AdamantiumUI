using System;
using System.Collections.Generic;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls;

internal static class CalendarParts
{
    /// <summary>Fills a panel with new parts. Those given a <paramref name="holder"/> are its logical children, as a
    /// list holds its rows: a style written around the calendar reaches them.</summary>
    public static void Fill<T>(Panel panel, List<T> made, int count, Func<int, T> make, Calendar holder = null)
        where T : MeasurableUIComponent
    {
        panel?.Children.Clear();
        LetGo(made, holder);
        if (panel == null)
        {
            return;
        }

        panel.ShowsChildrenOfAnother = holder != null;
        for (var i = 0; i < count; i++)
        {
            var element = make(i);
            made.Add(element);
            holder?.AddLogicalChild(element);
            panel.Children.Add(element);
        }
    }

    public static void LetGo<T>(List<T> made, Calendar holder) where T : MeasurableUIComponent
    {
        if (holder != null)
        {
            foreach (var element in made)
            {
                holder.RemoveLogicalChild(element);
            }
        }

        made.Clear();
    }
}
