// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using Xunit;

namespace FourExHex.Tests;

/// <summary>Tests for <see cref="CalendarSheetPaging"/>: the calendar confirm
/// sheet steps by day, never past today (future days are locked) and never
/// before the ladder's first day.</summary>
public class CalendarSheetPagingTests
{
    private static readonly DateOnly Today = new(2026, 10, 16);

    [Fact]
    public void Forward_StopsAtToday()
    {
        Assert.Equal(new DateOnly(2026, 10, 16), CalendarSheetPaging.Neighbor(new DateOnly(2026, 10, 15), Today, forward: true));
        Assert.Null(CalendarSheetPaging.Neighbor(Today, Today, forward: true));
        Assert.Null(CalendarSheetPaging.Neighbor(new DateOnly(2026, 10, 20), Today, forward: true));
    }

    [Fact]
    public void Backward_CrossesMonths_StopsAtFirstDay()
    {
        Assert.Equal(new DateOnly(2026, 9, 30), CalendarSheetPaging.Neighbor(new DateOnly(2026, 10, 1), Today, forward: false));
        Assert.Equal(CalendarDay.FirstDay, CalendarSheetPaging.Neighbor(new DateOnly(2026, 1, 2), Today, forward: false));
        Assert.Null(CalendarSheetPaging.Neighbor(CalendarDay.FirstDay, Today, forward: false));
    }
}
