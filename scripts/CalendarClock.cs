// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Globalization;

/// <summary>
/// The one place the calendar ladder reads "today": the device's <b>local</b>
/// date (a day rolls over at the player's midnight), so the Model never
/// touches the clock and stays pure. There is no server; a player who moves
/// their clock simply plays another date's level. <c>FOUREXHEX_TODAY=yyyy-MM-dd</c>
/// overrides the clock for manual testing of day rollover and future-day
/// locking.
/// </summary>
public static class CalendarClock
{
    private static bool _logged;

    public static DateOnly Today()
    {
        string? env = Environment.GetEnvironmentVariable("FOUREXHEX_TODAY");
        DateOnly today;
        string source;
        if (env != null && DateOnly.TryParseExact(env, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateOnly forced))
        {
            today = forced;
            source = "env";
        }
        else
        {
            today = DateOnly.FromDateTime(DateTime.Now);
            source = "clock";
        }
        if (!_logged)
        {
            _logged = true;
            Log.Info(Log.LogCategory.Calendar,
                $"[calendar] today={CalendarDay.LabelFor(today)} (source={source})");
        }
        return today;
    }
}
