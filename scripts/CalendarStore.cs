// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Process-wide calendar progress, persisted to <c>user://calendar.json</c> —
/// a sidecar independent of game saves, so deleting saves never touches a
/// day's result. Mirrors <see cref="CampaignStore"/> exactly: lazy load on
/// first access, atomic tmp+rename writes on every status transition, fresh
/// progress on a corrupt or missing file (the next status change overwrites
/// it cleanly). All serialization lives in the Godot-free model
/// (<see cref="CalendarSerializer"/> / <see cref="CalendarProgress"/>); this
/// class is thin file I/O and is test-excluded like <see cref="SaveStore"/>.
///
/// Also owns the per-day <b>attempt</b> lifecycle: each day's most recent
/// game lives as a gzipped save in <see cref="SaveStore.CalendarAttemptsDirectory"/>
/// (<c>day_yyyyMMdd.json.gz</c>), with a recency index sidecar at
/// <c>user://calendar_attempts.json</c> that the landing Resume pick reads.
/// The attempt file is the authority whenever a day is opened; the index is
/// a cache rebuilt from the files when missing or unreadable. Attempts are
/// kept indefinitely (a day's file is a few KB).
/// </summary>
public static class CalendarStore
{
    private const string CalendarPath = "user://calendar.json";
    private const string AttemptIndexPath = "user://calendar_attempts.json";

    private static CalendarProgress? _progress;
    private static AttemptIndex? _attempts;
    private static readonly SaveStore Saves = new();

    /// <summary>The loaded (or fresh) calendar progress. Mutate only via
    /// <see cref="MarkUnderway"/> / <see cref="MarkLost"/> / <see cref="MarkWon"/>
    /// so changes hit disk.</summary>
    public static CalendarProgress Progress
    {
        get
        {
            EnsureLoaded();
            return _progress!;
        }
    }

    /// <summary>Mark a day launched (Untried | Lost → Underway, Won terminal)
    /// and persist if anything changed.</summary>
    public static void MarkUnderway(DateOnly date)
    {
        EnsureLoaded();
        bool changed = _progress!.MarkUnderway(date);
        Log.Info(Log.LogCategory.Calendar,
            $"[calendar] mark underway date={CalendarDay.LabelFor(date)} changed={changed}");
        if (changed) Save();
    }

    /// <summary>Mark a day's game ended without a human win (Untried |
    /// Underway → Lost, Won terminal) and persist if anything changed.</summary>
    public static void MarkLost(DateOnly date)
    {
        EnsureLoaded();
        bool changed = _progress!.MarkLost(date);
        Log.Info(Log.LogCategory.Calendar,
            $"[calendar] mark lost date={CalendarDay.LabelFor(date)} changed={changed}");
        if (changed) Save();
    }

    /// <summary>Mark a day won (terminal) and persist if anything changed.
    /// Returns true iff the day was NEWLY won.</summary>
    public static bool MarkWon(DateOnly date)
    {
        EnsureLoaded();
        bool changed = _progress!.MarkWon(date);
        Log.Info(Log.LogCategory.Calendar,
            $"[calendar] mark won date={CalendarDay.LabelFor(date)} changed={changed} " +
            $"(total {_progress.WonCount} won)");
        if (changed) Save();
        return changed;
    }

    /// <summary>
    /// Configure <see cref="GameSettings"/> for a calendar-day launch and mark
    /// the day attempted: master seed from <see cref="CalendarDay.SeedFor"/>,
    /// the campaign pointer cleared (the two ladders are mutually exclusive),
    /// any stale load / watch handoff cleared, the day's stored attempt
    /// replaced. The roster is built from the date in <c>Main</c>
    /// (<see cref="Player.BuildCalendarRoster"/>), never written into the
    /// freeform <see cref="GameSettings.PlayerKinds"/>. The caller performs
    /// the scene change.
    /// </summary>
    public static void PrepareLaunch(DateOnly date)
    {
        GameSettings.CalendarDate = date;
        GameSettings.CampaignLevel = null;
        GameSettings.MasterSeed = CalendarDay.SeedFor(date);
        LoadRequest.Pending = null;
        LoadRequest.WatchReplay = false;
        DiscardAttempt(date);
        MarkUnderway(date);
        MapGenOptions options = CalendarDay.MapGenOptionsFor(date);
        int humanSlot = CalendarDay.HumanColorSlotFor(date);
        Log.Info(Log.LogCategory.Calendar,
            $"[calendar] launch date={CalendarDay.LabelFor(date)} key={CalendarDay.Key(date)} " +
            $"seed={GameSettings.MasterSeed} mode={CalendarDay.ModeFor(date)} " +
            $"players=[{string.Join(",", CalendarDay.ActiveColorSlotsFor(date))}] " +
            $"human={humanSlot} ({GameSettings.PlayerConfig[humanSlot].Name}) " +
            $"difficulty={CalendarDay.HumanDifficulty} " +
            $"trees={options.TreeDensity} mtn={options.MountainDensity} gold={options.GoldDensity} " +
            $"clumping={options.ClumpingFactor} neutral={options.NeutralDensity}");
    }

    // --- Attempts -----------------------------------------------------------

    /// <summary>The recency index: one entry per day with a stored attempt.</summary>
    public static AttemptIndex AttemptIndex
    {
        get
        {
            EnsureAttemptsLoaded();
            return _attempts!;
        }
    }

    /// <summary>The day's stored attempt, or null when none (or none
    /// readable — a failed read is logged, treated as none, and its index
    /// entry dropped).</summary>
    public static LoadedSave? LoadAttempt(DateOnly date)
    {
        LoadedSave? save = Saves.TryLoadCalendarAttempt(date);
        string label = CalendarDay.LabelFor(date);
        if (save == null)
        {
            if (AttemptIndex.Remove(CalendarDay.Key(date)))
            {
                Log.Warn(Log.LogCategory.Calendar,
                    $"[calendar] attempt load date={label} -> none, index entry dropped");
                SaveAttemptIndex();
            }
            else
            {
                Log.Info(Log.LogCategory.Calendar, $"[calendar] attempt load date={label} -> none");
            }
            return null;
        }
        Log.Info(Log.LogCategory.Calendar,
            $"[calendar] attempt load date={label} -> " +
            (save.IsFinished
                ? $"finished(winner={save.WinnerIndex}, replay={(CampaignAttempts.CanReplay(save) ? "yes" : "no")})"
                : $"unfinished(turn {save.State.Turns.TurnNumber})"));
        return save;
    }

    /// <summary>Store the day's current game as its attempt (file, then
    /// index). Called on every human turn start and once at game end (with
    /// <paramref name="winnerIndex"/> set). Throws on I/O failure so the
    /// caller can surface it like an autosave failure.</summary>
    public static void RecordAttempt(
        DateOnly date,
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        int maxTurnNumber,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay,
        int? winnerIndex)
    {
        (int raw, int packed) = Saves.WriteCalendarAttempt(date, state, masterSeed, players,
            maxTurnNumber, claimVictoryPromptedHighestThreshold, replay, winnerIndex);
        AttemptIndex.Set(new AttemptEntry(
            CalendarDay.Key(date),
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            state.Turns.TurnNumber,
            winnerIndex));
        SaveAttemptIndex();
        Log.Info(Log.LogCategory.Calendar,
            $"[calendar] attempt write date={CalendarDay.LabelFor(date)} " +
            $"turn={state.Turns.TurnNumber} " +
            $"winner={(winnerIndex is int w ? (w < 0 ? "none" : w.ToString()) : "in-progress")} " +
            $"raw={raw} gz={packed}");
    }

    /// <summary>Delete the day's attempt file and index entry. No-op when none.</summary>
    public static void DiscardAttempt(DateOnly date)
    {
        try
        {
            Saves.DeleteCalendarAttempt(date);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to discard calendar attempt: {ex.Message}");
        }
        if (AttemptIndex.Remove(CalendarDay.Key(date))) SaveAttemptIndex();
        Log.Info(Log.LogCategory.Calendar, $"[calendar] attempt discard date={CalendarDay.LabelFor(date)}");
    }

    private static void EnsureAttemptsLoaded()
    {
        if (_attempts != null) return;
        _attempts = new AttemptIndex();
        bool readable = false;
        try
        {
            if (FileAccess.FileExists(AttemptIndexPath))
            {
                using FileAccess f = FileAccess.Open(AttemptIndexPath, FileAccess.ModeFlags.Read);
                if (f != null)
                {
                    _attempts = AttemptIndexSerializer.Deserialize(f.GetAsText(), CalendarDay.IsValidKey);
                    readable = true;
                    Log.Debug(Log.LogCategory.Calendar,
                        $"[calendar] attempt index loaded ({_attempts.Entries.Count} entries)");
                }
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to load calendar attempt index: {ex.Message}");
        }
        if (!readable) RebuildAttemptIndexFromFiles();
    }

    // Index missing or unreadable: inflate each attempt file once and
    // reconstruct it, so a lost sidecar never hides a resumable game.
    private static void RebuildAttemptIndexFromFiles()
    {
        IReadOnlyList<DateOnly> dates = Saves.ListCalendarAttemptDates();
        foreach (DateOnly date in dates)
        {
            LoadedSave? save = Saves.TryLoadCalendarAttempt(date);
            if (save == null) continue;
            _attempts!.Set(new AttemptEntry(
                CalendarDay.Key(date),
                Saves.CalendarAttemptSavedAtUnix(date),
                save.State.Turns.TurnNumber,
                save.WinnerIndex));
        }
        if (dates.Count > 0) SaveAttemptIndex();
        Log.Debug(Log.LogCategory.Calendar,
            $"[calendar] attempt index rebuilt from files ({_attempts!.Entries.Count} entries)");
    }

    private static void SaveAttemptIndex()
    {
        try
        {
            AtomicUserFile.Write(AttemptIndexPath, AttemptIndexSerializer.Serialize(_attempts!));
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to save calendar attempt index: {ex.Message}");
        }
    }

    private static void EnsureLoaded()
    {
        if (_progress != null) return;
        // Fresh progress first so a parse failure doesn't retry on every
        // access — we fall back and stay there until the next mark
        // overwrites the file cleanly.
        _progress = new CalendarProgress();
        try
        {
            if (!FileAccess.FileExists(CalendarPath))
            {
                Log.Debug(Log.LogCategory.Calendar, "[calendar] no calendar.json — starting fresh");
                return;
            }
            using FileAccess f = FileAccess.Open(CalendarPath, FileAccess.ModeFlags.Read);
            if (f == null) return;
            _progress = CalendarSerializer.Deserialize(f.GetAsText());
            Log.Info(Log.LogCategory.Calendar,
                $"[calendar] loaded — {_progress.WonCount} won, {_progress.ToEntries().Count} days recorded");
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to load calendar progress: {ex.Message}");
        }
        int reconciled = _progress!.ReconcileWithAttempts(AttemptIndex.Entries);
        if (reconciled > 0)
        {
            Log.Info(Log.LogCategory.Calendar,
                $"[calendar] reconciled {reconciled} lost day(s) with unfinished attempts -> underway");
            Save();
        }
    }

    private static void Save()
    {
        try
        {
            AtomicUserFile.Write(CalendarPath, CalendarSerializer.Serialize(_progress!));
            Log.Debug(Log.LogCategory.Calendar, "[calendar] saved calendar.json");
        }
        catch (Exception ex)
        {
            // In-memory state is already updated, so the session still sees
            // the result — we just won't persist it.
            GD.PushWarning($"Failed to save calendar progress: {ex.Message}");
        }
    }
}
