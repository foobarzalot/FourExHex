// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using Xunit;

namespace FourExHex.Tests;

/// <summary>
/// Tests for <see cref="CalendarMonth"/>: the month grid's integer layout —
/// a 7-column, Sunday-first grid of up to 6 rows where cell = row*7+col.
/// Leap days, 5- vs 6-row months and year rollover are the cases a hand
/// rolled calendar gets wrong.
/// </summary>
public class CalendarMonthTests
{
    [Theory]
    [InlineData(2028, 2, 29)]  // leap year
    [InlineData(2027, 2, 28)]
    [InlineData(2026, 10, 31)]
    [InlineData(2026, 11, 30)]
    [InlineData(2100, 2, 28)]  // century rule: not a leap year
    public void DaysInMonth_HandlesLeapRules(int year, int month, int expected) =>
        Assert.Equal(expected, CalendarMonth.DaysInMonth(year, month));

    [Theory]
    [InlineData(2026, 10, 4)]  // 1 Oct 2026 is a Thursday → Sun Mon Tue Wed blank
    [InlineData(2026, 11, 0)]  // 1 Nov 2026 is a Sunday
    [InlineData(2026, 8, 6)]   // 1 Aug 2026 is a Saturday
    [InlineData(2027, 1, 5)]   // 1 Jan 2027 is a Friday
    public void LeadingBlanks_SundayFirst(int year, int month, int expected) =>
        Assert.Equal(expected, CalendarMonth.LeadingBlanks(year, month));

    [Theory]
    [InlineData(2026, 10, 5)]  // 4 + 31 = 35 cells
    [InlineData(2026, 8, 6)]   // 6 + 31 = 37 cells → six rows
    [InlineData(2026, 2, 4)]   // 1 Feb 2026 is a Sunday, 28 days → exactly four rows
    [InlineData(2026, 11, 5)]  // 0 + 30 = 30 cells
    public void Rows_FourToSix(int year, int month, int expected) =>
        Assert.Equal(expected, CalendarMonth.Rows(year, month));

    [Fact]
    public void DateAt_BlankCellsAreNull_DaysMapInOrder()
    {
        Assert.Null(CalendarMonth.DateAt(2026, 10, 0));
        Assert.Null(CalendarMonth.DateAt(2026, 10, 3));
        Assert.Equal(new DateOnly(2026, 10, 1), CalendarMonth.DateAt(2026, 10, 4));
        Assert.Equal(new DateOnly(2026, 10, 16), CalendarMonth.DateAt(2026, 10, 19));
        Assert.Equal(new DateOnly(2026, 10, 31), CalendarMonth.DateAt(2026, 10, 34));
        Assert.Null(CalendarMonth.DateAt(2026, 10, 35));   // past the month's last cell
        Assert.Null(CalendarMonth.DateAt(2026, 10, 41));   // row 6 of a 5-row month
        Assert.Null(CalendarMonth.DateAt(2026, 10, -1));
    }

    [Fact]
    public void CellOf_RoundTripsThroughDateAt()
    {
        foreach ((int year, int month) in new[] { (2026, 10), (2026, 8), (2028, 2), (2027, 1) })
        {
            for (int day = 1; day <= CalendarMonth.DaysInMonth(year, month); day++)
            {
                var date = new DateOnly(year, month, day);
                int cell = CalendarMonth.CellOf(date);

                Assert.InRange(cell, 0, CalendarMonth.Rows(year, month) * CalendarMonth.Columns - 1);
                Assert.Equal(date, CalendarMonth.DateAt(year, month, cell));
                Assert.Equal((int)date.DayOfWeek, cell % CalendarMonth.Columns);
            }
        }
    }

    [Fact]
    public void PreviousAndNext_RollOverTheYear()
    {
        Assert.Equal((2027, 1), CalendarMonth.Next(2026, 12));
        Assert.Equal((2026, 12), CalendarMonth.Previous(2027, 1));
        Assert.Equal((2026, 11), CalendarMonth.Next(2026, 10));
        Assert.Equal((2026, 9), CalendarMonth.Previous(2026, 10));
    }

    [Theory]
    [InlineData(2026, 10, 16, 2026, 10, 16)]   // current month: days up to and including today
    [InlineData(2026, 10, 1, 2026, 10, 1)]
    [InlineData(2026, 9, 30, 2026, 10, 16)]    // past month: every day
    [InlineData(2026, 11, 0, 2026, 10, 16)]    // future month: none
    [InlineData(2027, 1, 0, 2026, 10, 16)]
    [InlineData(2028, 2, 29, 2028, 3, 1)]      // a whole leap February behind us
    public void UnlockedDays_CountsDaysNotAfterToday(int year, int month, int expected, int ty, int tm, int td) =>
        Assert.Equal(expected, CalendarMonth.UnlockedDays(year, month, new DateOnly(ty, tm, td)));
}
