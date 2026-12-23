// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FourExHex.Tests;

/// <summary>
/// Tests for <see cref="CalendarProgress"/>: per-day status for the calendar
/// ladder, sharing the campaign's status truth table (launch → Underway, an
/// ending without a human win → Lost, a win → Won, terminal), reconciled
/// against stored attempts, and read tolerantly from its sidecar rows.
/// </summary>
public class CalendarProgressTests
{
    private static readonly DateOnly Day = new(2026, 10, 16);
    private static readonly DateOnly Other = new(2026, 10, 15);
    private static int Key(DateOnly d) => CalendarDay.Key(d);

    [Fact]
    public void Fresh_EveryDayUntried_NoWins()
    {
        var p = new CalendarProgress();

        Assert.Equal(CampaignLevelStatus.Untried, p.StatusOf(Day));
        Assert.Equal(0, p.WonCount);
        Assert.Empty(p.ToEntries());
    }

    // ── Launch: Untried | Lost → Underway; Won terminal ─────────

    [Fact]
    public void MarkUnderway_UntriedBecomesUnderway()
    {
        var p = new CalendarProgress();

        Assert.True(p.MarkUnderway(Day));
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(Day));
    }

    [Fact]
    public void MarkUnderway_LostBecomesUnderway()
    {
        var p = new CalendarProgress();
        p.MarkLost(Day);

        Assert.True(p.MarkUnderway(Day));
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(Day));
    }

    [Fact]
    public void MarkUnderway_UnderwayReportsNoChange()
    {
        var p = new CalendarProgress();
        p.MarkUnderway(Day);

        Assert.False(p.MarkUnderway(Day));
    }

    [Fact]
    public void MarkUnderway_WonIsTerminal()
    {
        var p = new CalendarProgress();
        p.MarkWon(Day);

        Assert.False(p.MarkUnderway(Day));
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(Day));
    }

    // ── Game end without a human win: Untried | Underway → Lost ──

    [Fact]
    public void MarkLost_UntriedAndUnderwayBecomeLost()
    {
        var p = new CalendarProgress();
        Assert.True(p.MarkLost(Day));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(Day));

        p.MarkUnderway(Other);
        Assert.True(p.MarkLost(Other));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(Other));
    }

    [Fact]
    public void MarkLost_LostReportsNoChange_WonStaysWon()
    {
        var p = new CalendarProgress();
        p.MarkLost(Day);
        Assert.False(p.MarkLost(Day));

        p.MarkWon(Other);
        Assert.False(p.MarkLost(Other));
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(Other));
    }

    // ── Win: terminal ───────────────────────────────────────────

    [Fact]
    public void MarkWon_FromAnyStatus_OnceOnly()
    {
        var p = new CalendarProgress();
        Assert.True(p.MarkWon(Day));
        Assert.False(p.MarkWon(Day));

        p.MarkLost(Other);
        Assert.True(p.MarkWon(Other));
        Assert.Equal(2, p.WonCount);
    }

    [Fact]
    public void WonCount_CountsOnlyWonDays()
    {
        var p = new CalendarProgress();
        p.MarkWon(Day);
        p.MarkLost(Other);
        p.MarkUnderway(new DateOnly(2026, 10, 14));

        Assert.Equal(1, p.WonCount);
    }

    // ── Reconcile against stored attempts ───────────────────────

    [Fact]
    public void ReconcileWithAttempts_LostWithUnfinishedAttempt_BecomesUnderway()
    {
        var p = new CalendarProgress();
        p.MarkLost(Day);          // unfinished attempt stored → really underway
        p.MarkLost(Other);        // finished attempt stored → stays lost
        var won = new DateOnly(2026, 10, 14);
        p.MarkWon(won);           // won is terminal

        int changed = p.ReconcileWithAttempts(new[]
        {
            new AttemptEntry(Key(Day), 100, 4, null),
            new AttemptEntry(Key(Other), 100, 9, 1),
            new AttemptEntry(Key(won), 100, 2, null),
            new AttemptEntry(20261332, 100, 2, null), // not a date: ignored
        });

        Assert.Equal(1, changed);
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(Day));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(Other));
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(won));
    }

    [Fact]
    public void ReconcileWithAttempts_UntriedDayWithAttempt_IsNotTouched()
    {
        // Only Lost flips; an Untried day with a stray file stays Untried
        // (the launch path marks Underway itself).
        var p = new CalendarProgress();

        Assert.Equal(0, p.ReconcileWithAttempts(new[] { new AttemptEntry(Key(Day), 100, 4, null) }));
        Assert.Equal(CampaignLevelStatus.Untried, p.StatusOf(Day));
    }

    // ── Entries round trip / tolerant read ──────────────────────

    [Fact]
    public void ToEntries_SortedByDate_OmitsUntried()
    {
        var p = new CalendarProgress();
        p.MarkWon(Day);
        p.MarkLost(Other);
        p.MarkUnderway(new DateOnly(2026, 1, 1));

        IReadOnlyList<(int Key, int Status)> entries = p.ToEntries();

        Assert.Equal(new[]
        {
            (20260101, (int)CampaignLevelStatus.Underway),
            (20261015, (int)CampaignLevelStatus.Lost),
            (20261016, (int)CampaignLevelStatus.Won),
        }, entries);
    }

    [Fact]
    public void FromEntries_RoundTrips()
    {
        var p = new CalendarProgress();
        p.MarkWon(Day);
        p.MarkLost(Other);

        CalendarProgress back = CalendarProgress.FromEntries(p.ToEntries());

        Assert.Equal(CampaignLevelStatus.Won, back.StatusOf(Day));
        Assert.Equal(CampaignLevelStatus.Lost, back.StatusOf(Other));
        Assert.Equal(1, back.WonCount);
    }

    [Fact]
    public void FromEntries_ToleratesDamage()
    {
        CalendarProgress p = CalendarProgress.FromEntries(new[]
        {
            (20261016, 2),   // won
            (20261015, 1),
            (20261015, 3),   // duplicate: last wins
            (20261332, 2),   // not a date: dropped
            (0, 2),          // not a date: dropped
            (20261014, 7),   // unknown status: untried (dropped)
            (20261013, -1),  // unknown status: untried (dropped)
            (20261012, 0),   // explicit untried: dropped
        });

        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(Day));
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(Other));
        Assert.Equal(CampaignLevelStatus.Untried, p.StatusOf(new DateOnly(2026, 10, 14)));
        Assert.Equal(CampaignLevelStatus.Untried, p.StatusOf(new DateOnly(2026, 10, 13)));
        Assert.Equal(2, p.ToEntries().Count);
    }

    [Fact]
    public void FromEntries_NullIsFresh()
    {
        CalendarProgress p = CalendarProgress.FromEntries(null);

        Assert.Equal(0, p.WonCount);
        Assert.Empty(p.ToEntries());
    }

    [Fact]
    public void WonCountIn_ScopesByMonthAndYear()
    {
        var p = new CalendarProgress();
        foreach (DateOnly d in new[] { new DateOnly(2026, 10, 3), new DateOnly(2026, 10, 9), new DateOnly(2026, 11, 1), new DateOnly(2027, 10, 3) })
        {
            p.MarkUnderway(d);
            p.MarkWon(d);
        }
        p.MarkUnderway(new DateOnly(2026, 10, 20));   // underway, not won
        p.MarkUnderway(new DateOnly(2026, 10, 21));
        p.MarkLost(new DateOnly(2026, 10, 21));        // lost, not won

        Assert.Equal(2, p.WonCountIn(2026, 10));
        Assert.Equal(1, p.WonCountIn(2026, 11));
        Assert.Equal(0, p.WonCountIn(2026, 12));
        Assert.Equal(3, p.WonCountInYear(2026));
        Assert.Equal(1, p.WonCountInYear(2027));
        Assert.Equal(4, p.WonCount);
    }
}
