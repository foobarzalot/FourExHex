// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FourExHex.Tests;

/// <summary>
/// Tests for <see cref="CalendarDay"/>: the calendar ladder's date → level
/// derivation. Every player who opens the game on a date must get the same
/// seed, mode, roster and human slot, so the derivation is pure, integer-only
/// and pinned here; month, leap-day and year boundaries all yield distinct,
/// valid levels; the human always plays at Soldier.
/// </summary>
public class CalendarDayTests
{
    private static readonly DateOnly Today = new(2026, 10, 16);

    /// <summary>Dates that straddle every calendar boundary a date hash
    /// could mishandle: a month end/start, a leap day, a year rollover.</summary>
    private static readonly DateOnly[] BoundaryDates =
    {
        new(2026, 10, 16),
        new(2026, 10, 31), new(2026, 11, 1),
        new(2028, 2, 29),
        new(2026, 12, 31), new(2027, 1, 1),
    };

    private static IEnumerable<DateOnly> Year(int year)
    {
        for (DateOnly d = new(year, 1, 1); d.Year == year; d = d.AddDays(1)) yield return d;
    }

    // ── Key ────────────────────────────────────────────────────────

    [Fact]
    public void Key_IsYyyyMmDd()
    {
        Assert.Equal(20261016, CalendarDay.Key(Today));
        Assert.Equal(20280229, CalendarDay.Key(new DateOnly(2028, 2, 29)));
        Assert.Equal(20270101, CalendarDay.Key(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void TryFromKey_RoundTripsEveryBoundaryDate()
    {
        foreach (DateOnly d in BoundaryDates)
        {
            Assert.True(CalendarDay.TryFromKey(CalendarDay.Key(d), out DateOnly back));
            Assert.Equal(d, back);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-20261016)]
    [InlineData(20261332)]  // month 13
    [InlineData(20261000)]  // day 0
    [InlineData(20260230)]  // Feb 30
    [InlineData(20270229)]  // not a leap year
    [InlineData(1016)]      // year 0
    public void TryFromKey_RejectsInvalidKeys(int key)
    {
        Assert.False(CalendarDay.TryFromKey(key, out _));
    }

    // ── Seed ───────────────────────────────────────────────────────

    [Fact]
    public void SeedFor_IsDeterministic()
    {
        foreach (DateOnly d in BoundaryDates)
        {
            Assert.Equal(CalendarDay.SeedFor(d), CalendarDay.SeedFor(d));
        }
    }

    [Fact]
    public void SeedFor_DistinctAcrossMonthLeapAndYearBoundaries()
    {
        int[] seeds = BoundaryDates.Select(CalendarDay.SeedFor).ToArray();

        Assert.Equal(seeds.Length, seeds.Distinct().Count());
    }

    [Fact]
    public void SeedFor_AYearOfDaysIsAllDistinctAndSpansTheFullRange()
    {
        int[] seeds = Year(2026).Select(CalendarDay.SeedFor).ToArray();

        Assert.Equal(365, seeds.Distinct().Count());
        // A yyyymmdd key never exceeds ~1e8; an avalanche over it must reach
        // the negative half of the 32-bit seed range (a plain key would not).
        Assert.Contains(seeds, s => s < 0);
        Assert.Contains(seeds, s => s > 0);
    }

    // ── Mode ───────────────────────────────────────────────────────

    [Fact]
    public void ModeFor_IsDeterministic()
    {
        foreach (DateOnly d in Year(2026))
        {
            Assert.Equal(CalendarDay.ModeFor(d), CalendarDay.ModeFor(d));
        }
    }

    [Fact]
    public void ModeFor_EveryModeAppearsInAYear_FreeformIsThePlurality()
    {
        Dictionary<GameMode, int> counts = Year(2026)
            .GroupBy(CalendarDay.ModeFor)
            .ToDictionary(g => g.Key, g => g.Count());

        foreach (GameMode mode in LevelDerivation.ComplicationModes)
        {
            Assert.True(counts.TryGetValue(mode, out int n) && n > 0, $"{mode} never appears");
        }
        Assert.True(counts[GameMode.Freeform] > counts.Where(kv => kv.Key != GameMode.Freeform).Sum(kv => kv.Value),
            "Freeform should be the majority of days");
    }

    // ── Terrain ────────────────────────────────────────────────────

    [Fact]
    public void MapGenOptionsFor_DensitiesStayWithinTheirAllowedSets()
    {
        foreach (DateOnly d in Year(2026))
        {
            MapGenOptions o = CalendarDay.MapGenOptionsFor(d);
            GameMode mode = CalendarDay.ModeFor(d);

            Assert.Contains(o.TreeDensity, new[] { 0, 5, 10 });
            Assert.Contains(o.MountainDensity, new[] { 0, 10 });
            Assert.Contains(o.GoldDensity, new[] { 0, 5 });
            Assert.Contains(o.ClumpingFactor, MapGenOptions.ClumpingFactorStops);
            if (mode == GameMode.VikingRaiders) Assert.True(o.ClumpingFactor >= 90);
            if (mode == GameMode.FogOfWar) Assert.Equal(100, o.ClumpingFactor);
            int expectedNeutral = mode is GameMode.Freeform or GameMode.FogOfWar
                ? LevelDerivation.NeutralForClumping(o.ClumpingFactor)
                : 0;
            Assert.Equal(expectedNeutral, o.NeutralDensity);
        }
    }

    [Fact]
    public void MapGenOptionsFor_VariesAcrossAYear()
    {
        int distinct = Year(2026).Select(CalendarDay.MapGenOptionsFor).Distinct().Count();

        Assert.True(distinct > 4, $"only {distinct} distinct terrain mixes in a year");
    }

    // ── Roster ─────────────────────────────────────────────────────

    [Fact]
    public void Roster_ThreeToSixSortedDistinctSlots_HumanAmongThem()
    {
        var sizes = new HashSet<int>();
        foreach (DateOnly d in Year(2026))
        {
            int[] active = CalendarDay.ActiveColorSlotsFor(d);
            int count = CalendarDay.PlayerCountFor(d);
            int human = CalendarDay.HumanColorSlotFor(d);

            Assert.Equal(count, active.Length);
            Assert.InRange(count, CampaignProgress.MinPlayers, GameSettings.PlayerConfig.Length);
            Assert.Equal(active.OrderBy(s => s), active);
            Assert.Equal(active.Length, active.Distinct().Count());
            Assert.All(active, s => Assert.InRange(s, 0, GameSettings.PlayerConfig.Length - 1));
            Assert.Contains(human, active);
            sizes.Add(count);
        }
        Assert.Equal(new[] { 3, 4, 5, 6 }, sizes.OrderBy(s => s));
    }

    [Fact]
    public void Roster_HumanSlotVariesAcrossAYear()
    {
        int distinct = Year(2026).Select(CalendarDay.HumanColorSlotFor).Distinct().Count();

        Assert.Equal(GameSettings.PlayerConfig.Length, distinct);
    }

    [Fact]
    public void BuildCalendarRoster_OneHumanAtSoldier_RestSoldierComputers()
    {
        foreach (DateOnly d in BoundaryDates)
        {
            List<Player> roster = Player.BuildCalendarRoster(d);

            Assert.Equal(CalendarDay.ActiveColorSlotsFor(d), roster.Select(p => p.Id.Index));
            Player human = Assert.Single(roster, p => p.Kind == PlayerKind.Human);
            Assert.Equal(CalendarDay.HumanColorSlotFor(d), human.Id.Index);
            Assert.Equal(Difficulty.Soldier, human.Difficulty);
            Assert.All(roster.Where(p => p != human), p =>
            {
                Assert.Equal(PlayerKind.Computer, p.Kind);
                Assert.Equal(Difficulty.Soldier, p.Difficulty);
            });
        }
    }

    [Fact]
    public void HumanDifficulty_IsSoldier()
    {
        Assert.Equal(Difficulty.Soldier, CalendarDay.HumanDifficulty);
    }

    // ── Names ──────────────────────────────────────────────────────

    [Fact]
    public void LabelFor_IsIsoDate()
    {
        Assert.Equal("2026-10-16", CalendarDay.LabelFor(Today));
        Assert.Equal("2028-02-29", CalendarDay.LabelFor(new DateOnly(2028, 2, 29)));
    }

    [Fact]
    public void FileNameFor_IsDayPrefixedCompactDate()
    {
        Assert.Equal("day_20261016", CalendarDay.FileNameFor(Today));
    }

    // ── Characterization pins: a date's derived identity is frozen ─────
    // Two devices (or two builds) opening the same date must produce this
    // exact level, forever. A refactor that changes any value here silently
    // reshuffles every player's calendar history — change these only with a
    // deliberate decision to do so.

    [Theory]
    [InlineData(2026, 10, 16, 1698363657, GameMode.Freeform, 5, 0, 5, 90, 50, "0,2,3,4,5", 0)]
    [InlineData(2026, 10, 31, 605514052, GameMode.Freeform, 10, 0, 5, 95, 60, "3,4,5", 4)]
    [InlineData(2026, 11, 1, 517266544, GameMode.Freeform, 5, 0, 0, 75, 0, "0,1,2,3,4,5", 4)]
    [InlineData(2028, 2, 29, 134109661, GameMode.Freeform, 5, 0, 0, 100, 75, "0,1,2,3,4,5", 3)]
    [InlineData(2026, 12, 31, -1223138199, GameMode.Freeform, 0, 10, 5, 95, 60, "0,1,2", 1)]
    [InlineData(2027, 1, 1, -621923542, GameMode.Freeform, 10, 10, 0, 90, 50, "0,1,3,4,5", 5)]
    public void DerivedDayIdentity_IsFrozen(
        int year, int month, int day, int seed, GameMode mode, int trees, int mountains,
        int gold, int clumping, int neutral, string activeSlots, int humanSlot)
    {
        var date = new DateOnly(year, month, day);
        MapGenOptions opts = CalendarDay.MapGenOptionsFor(date);

        Assert.Equal(seed, CalendarDay.SeedFor(date));
        Assert.Equal(mode, CalendarDay.ModeFor(date));
        Assert.Equal(trees, opts.TreeDensity);
        Assert.Equal(mountains, opts.MountainDensity);
        Assert.Equal(gold, opts.GoldDensity);
        Assert.Equal(clumping, opts.ClumpingFactor);
        Assert.Equal(neutral, opts.NeutralDensity);
        Assert.Equal(activeSlots, string.Join(",", CalendarDay.ActiveColorSlotsFor(date)));
        Assert.Equal(humanSlot, CalendarDay.HumanColorSlotFor(date));
    }

    [Fact]
    public void FirstDay_IsNewYears2026_AndIsAValidKey()
    {
        Assert.Equal(new DateOnly(2026, 1, 1), CalendarDay.FirstDay);
        Assert.Equal(20260101, CalendarDay.Key(CalendarDay.FirstDay));
    }
}
