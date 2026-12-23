// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;

/// <summary>
/// Day stepping on the calendar confirm sheet (swipe / arrow keys): one day
/// at a time, never forward past <c>today</c> (future days are locked) and
/// never back before <see cref="CalendarDay.FirstDay"/>.
/// </summary>
public static class CalendarSheetPaging
{
    public static DateOnly? Neighbor(DateOnly date, DateOnly today, bool forward)
    {
        if (!forward) return date > CalendarDay.FirstDay ? date.AddDays(-1) : null;
        return date < today ? date.AddDays(1) : null;
    }
}
