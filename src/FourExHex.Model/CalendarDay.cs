// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Globalization;

/// <summary>
/// The calendar ladder's date → level derivation: one level per calendar
/// date, a pure function of the date and nothing else, so every player who
/// opens the game on a day gets a byte-identical board, roster, human slot
/// and mode. Mirrors how <see cref="CampaignProgress"/> derives a level from
/// its number, on the shared <see cref="LevelDerivation"/> cores, with the
/// date's <see cref="Key"/> (<c>yyyymmdd</c>) as the integer identity. The
/// human always plays at <see cref="HumanDifficulty"/> — the baseline
/// handicap, the same for everyone. Pure model — Godot-free, never reads
/// the clock (the view layer supplies "today"), integer-only (no floats —
/// Model rule). There is no winnability proof: tomorrow's map is unknown to
/// any shipped build, so a day is whatever its date produces.
/// </summary>
public static class CalendarDay
{
    /// <summary>Every day's human handicap.</summary>
    public const Difficulty HumanDifficulty = Difficulty.Soldier;

    /// <summary>The ladder's first day: the calendar screen shows one page per
    /// year from this year on, and the confirm sheet never pages before it.</summary>
    public static readonly DateOnly FirstDay = new(2026, 1, 1);

    /// <summary>The date's integer identity, <c>yyyymmdd</c> (2026-10-16 →
    /// 20261016). The persisted form in the calendar sidecar and the input
    /// to every derivation below.</summary>
    public static int Key(DateOnly date) => date.Year * 10000 + date.Month * 100 + date.Day;

    /// <summary>Inverse of <see cref="Key"/> for the tolerant sidecar read:
    /// false for anything that is not a real date (month 13, Feb 30, a
    /// non-leap Feb 29, year 0, negatives).</summary>
    public static bool TryFromKey(int key, out DateOnly date)
    {
        date = default;
        if (key <= 0) return false;
        int year = key / 10000;
        int month = key / 100 % 100;
        int day = key % 100;
        if (year < 1 || year > 9999 || month < 1 || month > 12 || day < 1) return false;
        if (day > DateTime.DaysInMonth(year, month)) return false;
        date = new DateOnly(year, month, day);
        return true;
    }

    /// <summary>The calendar's <see cref="AttemptIndex"/> key validity: a real date.</summary>
    public static bool IsValidKey(int key) => TryFromKey(key, out _);

    /// <summary>The day's master seed: an integer avalanche of the key, so
    /// consecutive dates land on uncorrelated seeds across the full 32-bit
    /// range. No table lookup, no per-date tuning.</summary>
    public static int SeedFor(DateOnly date) =>
        LevelDerivation.Avalanche32(unchecked((uint)Key(date)));

    // Per-draw rng offsets off the key, distinct from each other and from the
    // campaign's (2671/40503 map-gen, 6151/24593 roster, 8209/49157 mode) so no
    // derivation tracks another or the master seed.
    private static DeterministicRng ModeRng(DateOnly date) =>
        new DeterministicRng(unchecked(Key(date) * 3301 + 57331));

    private static DeterministicRng MapGenRng(DateOnly date) =>
        new DeterministicRng(unchecked(Key(date) * 4219 + 70001));

    private static DeterministicRng RosterRng(DateOnly date) =>
        new DeterministicRng(unchecked(Key(date) * 5003 + 81799));

    /// <summary>Game mode for a day. One uniform draw over
    /// <see cref="CampaignProgress.TierSize"/> slots mapped through the shared
    /// rotation, so each complication mode gets
    /// <see cref="LevelDerivation.ComplicationLevelsPerModePerTier"/>/64 of
    /// days — the same share a Soldier+ campaign tier gives it — and Freeform
    /// the rest.</summary>
    public static GameMode ModeFor(DateOnly date) =>
        LevelDerivation.ModeForSlot(
            ModeRng(date).NextBounded(CampaignProgress.TierSize),
            LevelDerivation.ComplicationModes);

    /// <summary>The day's terrain densities and clumping —
    /// <see cref="LevelDerivation.DrawMapGenOptions"/> on the day's own rng,
    /// clamped for the day's mode.</summary>
    public static MapGenOptions MapGenOptionsFor(DateOnly date) =>
        LevelDerivation.DrawMapGenOptions(MapGenRng(date), ModeFor(date));

    public static int PlayerCountFor(DateOnly date) => ComputeRoster(date).ActiveSlots.Length;

    /// <summary>The active color slots for a day — a sorted subset of [0,6)
    /// of size <see cref="PlayerCountFor"/>. Returns a fresh array.</summary>
    public static int[] ActiveColorSlotsFor(DateOnly date) => ComputeRoster(date).ActiveSlots;

    /// <summary>The human's color slot (0..5) for a day — always one of
    /// <see cref="ActiveColorSlotsFor"/>.</summary>
    public static int HumanColorSlotFor(DateOnly date) => ComputeRoster(date).HumanSlot;

    /// <summary>The day's roster, all from one rng in a fixed order: the
    /// weighted count draw; a 2 (a size the ladders do not field, see
    /// <see cref="CampaignProgress.MinPlayers"/>) is re-drawn uniformly over
    /// the four legal sizes; then the shared slot shuffle; then the human's
    /// position within the active set.</summary>
    private static (int[] ActiveSlots, int HumanSlot) ComputeRoster(DateOnly date)
    {
        DeterministicRng rng = RosterRng(date);
        int count = LevelDerivation.RawPlayerCountDraw(rng);
        if (count < CampaignProgress.MinPlayers)
        {
            count = CampaignProgress.MinPlayers
                + rng.NextBounded(GameSettings.PlayerConfig.Length - CampaignProgress.MinPlayers + 1);
        }
        int[] active = LevelDerivation.DrawActiveSlots(rng, count);
        int humanSlot = active[rng.NextBounded(count)];
        return (active, humanSlot);
    }

    /// <summary>Display / log label: ISO <c>yyyy-MM-dd</c>.</summary>
    public static string LabelFor(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Slot name of a day's attempt file (no extension):
    /// <c>day_yyyyMMdd</c>.</summary>
    public static string FileNameFor(DateOnly date) =>
        "day_" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
}
