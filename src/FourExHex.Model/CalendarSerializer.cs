// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FourExHex.Model;

/// <summary>
/// JSON (de)serialization for the calendar sidecar file
/// <c>user://calendar.json</c>. Pure model — the Godot-side
/// <c>CalendarStore</c> only does file I/O around these two methods. Same
/// posture as <see cref="CampaignSerializer"/>: Deserialize throws on
/// anything unreadable (corrupt JSON, unsupported version) and the store
/// falls back to fresh progress; readable damage (bad dates, unknown
/// statuses) degrades via <see cref="CalendarProgress.FromEntries"/>.
/// </summary>
public static class CalendarSerializer
{
    /// <summary>Bump on any breaking schema change. Unknown (future)
    /// versions are rejected rather than guessed at.</summary>
    public const int CurrentFormatVersion = 1;

    public static string Serialize(CalendarProgress progress)
    {
        var data = new CalendarData
        {
            FormatVersion = CurrentFormatVersion,
            Entries = progress.ToEntries()
                .Select(e => new CalendarDayData { Date = e.Key, Status = e.Status })
                .ToList(),
        };
        return JsonSerializer.Serialize(data, FourExHexJsonContext.Default.CalendarData);
    }

    public static CalendarProgress Deserialize(string json)
    {
        CalendarData? data = JsonSerializer.Deserialize(json, FourExHexJsonContext.Default.CalendarData);
        if (data == null)
        {
            throw new InvalidOperationException("Calendar file is empty or malformed.");
        }
        if (data.FormatVersion is < 1 or > CurrentFormatVersion)
        {
            throw new InvalidOperationException(
                $"Unsupported calendar format version {data.FormatVersion} " +
                $"(expected 1..{CurrentFormatVersion}).");
        }
        return CalendarProgress.FromEntries(data.Entries?.Select(d => (d.Date, d.Status)));
    }
}

/// <summary>Wire DTO for <see cref="CalendarSerializer"/>: a version stamp plus
/// one <c>{ Date: yyyymmdd, Status }</c> row per day with a recorded attempt
/// (numeric <see cref="CampaignLevelStatus"/>: 1=Lost, 2=Won, 3=Underway;
/// Untried days are absent).</summary>
public sealed class CalendarData
{
    public int FormatVersion { get; set; }
    public List<CalendarDayData>? Entries { get; set; }
}

public sealed class CalendarDayData
{
    public int Date { get; set; }
    public int Status { get; set; }
}
