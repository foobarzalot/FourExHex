// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Text.Json;
using FourExHex.Model;
using Xunit;

namespace FourExHex.Tests;

/// <summary>
/// Tests for <see cref="CalendarSerializer"/>: the <c>user://calendar.json</c>
/// sidecar. Round-trips every recorded day, carries a format version,
/// throws on unreadable input (the store catches and starts fresh), and
/// degrades readable damage through <see cref="CalendarProgress.FromEntries"/>.
/// </summary>
public class CalendarSerializerTests
{
    [Fact]
    public void RoundTrip_PreservesEveryRecordedDay()
    {
        var p = new CalendarProgress();
        p.MarkWon(new DateOnly(2026, 10, 16));
        p.MarkLost(new DateOnly(2026, 10, 15));
        p.MarkUnderway(new DateOnly(2028, 2, 29));

        string json = CalendarSerializer.Serialize(p);
        CalendarProgress back = CalendarSerializer.Deserialize(json);

        Assert.Contains("\"FormatVersion\": 1", json);
        Assert.Contains("20261016", json);
        Assert.Equal(CampaignLevelStatus.Won, back.StatusOf(new DateOnly(2026, 10, 16)));
        Assert.Equal(CampaignLevelStatus.Lost, back.StatusOf(new DateOnly(2026, 10, 15)));
        Assert.Equal(CampaignLevelStatus.Underway, back.StatusOf(new DateOnly(2028, 2, 29)));
        Assert.Equal(3, back.ToEntries().Count);
    }

    [Fact]
    public void Serialize_Fresh_HasNoEntries()
    {
        CalendarProgress back = CalendarSerializer.Deserialize(CalendarSerializer.Serialize(new CalendarProgress()));

        Assert.Empty(back.ToEntries());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all {")]
    [InlineData("null")]
    public void Deserialize_CorruptOrEmpty_Throws(string json) =>
        Assert.ThrowsAny<Exception>(() => CalendarSerializer.Deserialize(json));

    [Fact]
    public void Deserialize_UnsupportedFutureVersion_Throws()
    {
        string json = CalendarSerializer.Serialize(new CalendarProgress())
            .Replace("\"FormatVersion\": 1", "\"FormatVersion\": 99");

        Assert.ThrowsAny<Exception>(() => CalendarSerializer.Deserialize(json));
    }

    [Fact]
    public void Deserialize_MissingEntries_IsFresh()
    {
        CalendarProgress p = CalendarSerializer.Deserialize("{ \"FormatVersion\": 1 }");

        Assert.Empty(p.ToEntries());
    }

    [Fact]
    public void Deserialize_DamagedRows_DegradeNotThrow()
    {
        string json = "{ \"FormatVersion\": 1, \"Entries\": [" +
            "{ \"Date\": 20261016, \"Status\": 2 }," +
            "{ \"Date\": 20261332, \"Status\": 2 }," +
            "{ \"Date\": 20261015, \"Status\": 9 } ] }";

        CalendarProgress p = CalendarSerializer.Deserialize(json);

        Assert.Equal(1, p.WonCount);
        Assert.Single(p.ToEntries());
    }

    [Fact]
    public void Context_RoundTripsCalendarData_ViaSourceGenJsonTypeInfo()
    {
        // iOS AOT: the DTO must be reachable through the source-generated context.
        var data = new CalendarData
        {
            FormatVersion = CalendarSerializer.CurrentFormatVersion,
            Entries = new() { new CalendarDayData { Date = 20261016, Status = 2 } },
        };

        string json = JsonSerializer.Serialize(data, FourExHexJsonContext.Default.CalendarData);
        CalendarData? back = JsonSerializer.Deserialize(json, FourExHexJsonContext.Default.CalendarData);

        Assert.NotNull(back);
        CalendarDayData row = Assert.Single(back!.Entries!);
        Assert.Equal((20261016, 2), (row.Date, row.Status));
    }
}
