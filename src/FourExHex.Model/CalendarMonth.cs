// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;

/// <summary>
/// The calendar screen's month layout: a 7-column, Sunday-first grid of 4–6
/// rows where cell <c>= row * 7 + col</c>, leading cells before the 1st are
/// blank, and cells past the last day are blank. Pure integer model so the
/// leap-day, 6-row and year-rollover cases are unit-tested; the view only
/// draws what <see cref="DateAt"/> hands it.
/// </summary>
public static class CalendarMonth
{
    public const int Columns = 7;

    public static int DaysInMonth(int year, int month) => DateTime.DaysInMonth(year, month);

    /// <summary>Blank cells before the 1st: its <see cref="DayOfWeek"/>
    /// (Sunday = 0).</summary>
    public static int LeadingBlanks(int year, int month) =>
        (int)new DateOnly(year, month, 1).DayOfWeek;

    /// <summary>Days of the month that are not after <paramref name="today"/>:
    /// the whole month once it is behind us, the elapsed days of the current
    /// month, none for a future month. The calendar screen's per-month and
    /// per-year "won / unlocked" denominators.</summary>
    public static int UnlockedDays(int year, int month, DateOnly today)
    {
        if ((year, month).CompareTo((today.Year, today.Month)) > 0) return 0;
        return (year, month) == (today.Year, today.Month) ? today.Day : DaysInMonth(year, month);
    }

    public static int Rows(int year, int month) =>
        (LeadingBlanks(year, month) + DaysInMonth(year, month) + Columns - 1) / Columns;

    /// <summary>The date at a cell, or null for a leading / trailing blank or
    /// a cell outside the month's rows.</summary>
    public static DateOnly? DateAt(int year, int month, int cell)
    {
        int day = cell - LeadingBlanks(year, month) + 1;
        if (cell < 0 || day < 1 || day > DaysInMonth(year, month)) return null;
        return new DateOnly(year, month, day);
    }

    /// <summary>Inverse of <see cref="DateAt"/> within the date's own month.</summary>
    public static int CellOf(DateOnly date) => LeadingBlanks(date.Year, date.Month) + date.Day - 1;

    public static (int Year, int Month) Previous(int year, int month) =>
        month == 1 ? (year - 1, 12) : (year, month - 1);

    public static (int Year, int Month) Next(int year, int month) =>
        month == 12 ? (year + 1, 1) : (year, month + 1);
}
