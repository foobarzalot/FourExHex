// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FourExHex.Model;

/// <summary>What a level's stored attempt file holds.</summary>
public enum CampaignAttemptKind
{
    /// <summary>No readable attempt stored.</summary>
    None,
    /// <summary>A game in progress — Continue resumes it.</summary>
    Unfinished,
    /// <summary>A game that reached its end — Watch Replay plays it back.</summary>
    Finished,
}

/// <summary>
/// The Godot-free half of per-level campaign attempt storage. Each campaign
/// level keeps its most recent attempt as a gzipped save
/// (<c>user://campaign_saves/level_XX.json.gz</c>, see
/// <see cref="SaveCompression"/>); the Godot-side <c>CampaignStore</c> owns
/// the file I/O and calls these for naming and classification.
/// </summary>
public static class CampaignAttempts
{
    public static CampaignAttemptKind Classify(LoadedSave? save) => save switch
    {
        null => CampaignAttemptKind.None,
        { IsFinished: true } => CampaignAttemptKind.Finished,
        _ => CampaignAttemptKind.Unfinished,
    };

    /// <summary>A finished attempt is watchable only if its replay survived
    /// the <see cref="SaveSerializer.CurrentReplayVersion"/> gate on load.</summary>
    public static bool CanReplay(LoadedSave save) => save.Replay != null;

    /// <summary>Slot name of a level's attempt file (no extension).</summary>
    public static string FileNameFor(int level) => "level_" + CampaignProgress.LabelFor(level);

    /// <summary>The campaign's <see cref="AttemptIndex"/> key validity: a
    /// level number.</summary>
    public static bool IsValidLevel(int key) => key >= 0 && key < CampaignProgress.LevelCount;
}

/// <summary>
/// What the landing page's Resume button opens: the most recently saved
/// <em>unfinished</em> game across the freeform autosave slot, every stored
/// campaign attempt and every stored calendar attempt. Both ladder fields
/// null = the autosave.
/// </summary>
public readonly record struct ResumeTarget(int? CampaignLevel, DateOnly? CalendarDate)
{
    public bool IsAutosave => CampaignLevel == null && CalendarDate == null;

    /// <summary>Null when nothing is resumable. Ties go to the autosave,
    /// then to the campaign.</summary>
    public static ResumeTarget? Pick(
        long? autosaveSavedAtUnix,
        IEnumerable<AttemptEntry> campaignAttempts,
        IEnumerable<AttemptEntry> calendarAttempts)
    {
        ResumeTarget? best = autosaveSavedAtUnix != null ? new ResumeTarget(null, null) : null;
        long bestAt = autosaveSavedAtUnix ?? long.MinValue;
        foreach (AttemptEntry entry in campaignAttempts)
        {
            if (entry.IsFinished) continue;
            if (best != null && entry.SavedAtUnix <= bestAt) continue;
            best = new ResumeTarget(entry.Key, null);
            bestAt = entry.SavedAtUnix;
        }
        foreach (AttemptEntry entry in calendarAttempts)
        {
            if (entry.IsFinished) continue;
            if (!CalendarDay.TryFromKey(entry.Key, out DateOnly date)) continue;
            if (best != null && entry.SavedAtUnix <= bestAt) continue;
            best = new ResumeTarget(null, date);
            bestAt = entry.SavedAtUnix;
        }
        return best;
    }
}
