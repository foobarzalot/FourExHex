// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The calendar ladder model: one <see cref="CampaignLevelStatus"/> per
/// calendar date, keyed by <see cref="CalendarDay.Key"/>. Pure model —
/// Godot-free, persisted via <see cref="CalendarSerializer"/>. Shares the
/// campaign's status truth table (<see cref="LevelStatusRules"/>): launching
/// a day puts it Underway (from Untried or Lost), an ending without a human
/// win marks it Lost, a human win marks it Won, which is terminal. Days
/// never recorded are Untried and are not stored.
/// </summary>
public sealed class CalendarProgress
{
    private readonly Dictionary<int, CampaignLevelStatus> _byKey = new();

    /// <summary>Fresh progress: every day <see cref="CampaignLevelStatus.Untried"/>.</summary>
    public CalendarProgress()
    {
    }

    /// <summary>
    /// Build progress from persisted rows (deserialize path). Tolerant by
    /// design, like <see cref="CampaignProgress.FromStatuses"/>: keys that
    /// are not real dates are dropped, statuses outside the enum range (and
    /// explicit Untried) are dropped, a duplicate key keeps its last row — a
    /// damaged file costs at worst some re-recordable progress, never a crash.
    /// </summary>
    public static CalendarProgress FromEntries(IEnumerable<(int Key, int Status)>? entries)
    {
        var progress = new CalendarProgress();
        if (entries == null) return progress;
        foreach ((int key, int status) in entries)
        {
            if (!CalendarDay.TryFromKey(key, out _)) continue;
            CampaignLevelStatus parsed = status switch
            {
                (int)CampaignLevelStatus.Lost => CampaignLevelStatus.Lost,
                (int)CampaignLevelStatus.Won => CampaignLevelStatus.Won,
                (int)CampaignLevelStatus.Underway => CampaignLevelStatus.Underway,
                _ => CampaignLevelStatus.Untried,
            };
            if (parsed == CampaignLevelStatus.Untried) progress._byKey.Remove(key);
            else progress._byKey[key] = parsed;
        }
        return progress;
    }

    public CampaignLevelStatus StatusOf(DateOnly date) =>
        _byKey.TryGetValue(CalendarDay.Key(date), out CampaignLevelStatus status)
            ? status
            : CampaignLevelStatus.Untried;

    /// <summary>Mark a day launched (Untried | Lost → Underway). Won is
    /// terminal. Returns true iff the status changed (caller saves).</summary>
    public bool MarkUnderway(DateOnly date) => Apply(date, LevelStatusRules.Launched);

    /// <summary>Mark a day's game ended without a human win (Untried |
    /// Underway → Lost). Won is terminal. Returns true iff changed.</summary>
    public bool MarkLost(DateOnly date) => Apply(date, LevelStatusRules.Lost);

    /// <summary>Mark a day won (terminal). Returns true iff changed.</summary>
    public bool MarkWon(DateOnly date) => Apply(date, LevelStatusRules.Won);

    private bool Apply(DateOnly date, Func<CampaignLevelStatus, CampaignLevelStatus?> rule)
    {
        CampaignLevelStatus? next = rule(StatusOf(date));
        if (next == null) return false;
        _byKey[CalendarDay.Key(date)] = next.Value;
        return true;
    }

    /// <summary>Total days won, for the header stat.</summary>
    public int WonCount => _byKey.Values.Count(s => s == CampaignLevelStatus.Won);

    /// <summary>Won days in one month — keys are <c>yyyymmdd</c>, so a month
    /// is one contiguous key range.</summary>
    public int WonCountIn(int year, int month) => WonCountInRange(year * 10000 + month * 100, year * 10000 + month * 100 + 99);

    /// <summary>Won days in one year.</summary>
    public int WonCountInYear(int year) => WonCountInRange(year * 10000, year * 10000 + 9999);

    private int WonCountInRange(int lowKey, int highKey) =>
        _byKey.Count(kv => kv.Key >= lowKey && kv.Key <= highKey && kv.Value == CampaignLevelStatus.Won);

    /// <summary>
    /// Bring the ladder in line with the stored attempts: a day marked
    /// <see cref="CampaignLevelStatus.Lost"/> that has an <em>unfinished</em>
    /// attempt stored is really <see cref="CampaignLevelStatus.Underway"/>.
    /// Won is terminal; Untried days are left alone (the launch path marks
    /// them itself). Returns the number of days changed (caller saves when
    /// non-zero).
    /// </summary>
    public int ReconcileWithAttempts(IEnumerable<AttemptEntry> attempts)
    {
        int changed = 0;
        foreach (AttemptEntry attempt in attempts)
        {
            if (attempt.IsFinished) continue;
            if (!CalendarDay.TryFromKey(attempt.Key, out _)) continue;
            if (!_byKey.TryGetValue(attempt.Key, out CampaignLevelStatus s) || s != CampaignLevelStatus.Lost) continue;
            _byKey[attempt.Key] = CampaignLevelStatus.Underway;
            changed++;
        }
        return changed;
    }

    /// <summary>Snapshot of every recorded (non-Untried) day as
    /// <c>(key, numeric status)</c> rows sorted by date (serialize path).</summary>
    public IReadOnlyList<(int Key, int Status)> ToEntries() =>
        _byKey.OrderBy(kv => kv.Key).Select(kv => (kv.Key, (int)kv.Value)).ToList();
}
