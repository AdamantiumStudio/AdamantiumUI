using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

public partial class Calendar
{
    public static readonly AdamantiumProperty SelectedRangeProperty = AdamantiumProperty.Register(nameof(SelectedRange),
        typeof(CalendarDateRange), typeof(Calendar),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedRangeChanged));

    /// <summary>The run of days selected, first to last, for a view model to bind; null for none. Where several runs
    /// are, the one <see cref="SelectedDate"/> is in. A range is read once: another run is selected by giving another
    /// range, changes in the one given are not followed. One with a day that cannot be selected, or of several days
    /// where <see cref="SelectionMode"/> allows one, is refused: the property goes back to the run selected.</summary>
    public CalendarDateRange SelectedRange
    {
        get => GetValue<CalendarDateRange>(SelectedRangeProperty);
        set => SetValue(SelectedRangeProperty, value);
    }

    private static void OnSelectedRangeChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var calendar = (Calendar)a;
        var range = (CalendarDateRange)e.NewValue;
        var run = calendar.SelectedRun();
        if (IsSameRun(range, run))
        {
            return;
        }

        if (range == null)
        {
            calendar.SelectedDates.ReplaceWith([]);
            return;
        }

        if (!calendar.CanSelect(range))
        {
            calendar.SetCurrentValue(SelectedRangeProperty, run);
            return;
        }

        calendar._cursor = range.First;
        List<DateTime> days = [];
        for (var day = range.First; day < range.Last; day = day.AddDays(1))
        {
            days.Add(day);
        }

        calendar.SelectedDates.ReplaceWith([.. days, range.Last]);
    }

    private static bool IsSameRun(CalendarDateRange one, CalendarDateRange other) =>
        one?.First == other?.First && one?.Last == other?.Last;

    private bool CanSelect(CalendarDateRange range) =>
        SelectionMode != CalendarSelectionMode.None &&
        (SelectionMode != CalendarSelectionMode.SingleDate || range.First == range.Last) &&
        range.First >= RangeStart() && range.Last <= RangeEnd() && !BlackoutDates.ContainsAny(range.First, range.Last);

    private CalendarDateRange SelectedRun()
    {
        if (FirstSelected() is not { } first)
        {
            return null;
        }

        var last = first;
        var selected = SelectedDates.ToHashSet();
        while (first > DateTime.MinValue && selected.Contains(first.AddDays(-1)))
        {
            first = first.AddDays(-1);
        }

        while (last < DateTime.MaxValue.Date && selected.Contains(last.AddDays(1)))
        {
            last = last.AddDays(1);
        }

        return new CalendarDateRange(first, last);
    }

    private void ShowSelectedRange()
    {
        var run = SelectedRun();
        if (!IsSameRun(SelectedRange, run))
        {
            SetCurrentValue(SelectedRangeProperty, run);
        }
    }
}
