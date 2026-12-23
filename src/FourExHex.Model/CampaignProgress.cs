// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;

/// <summary>
/// Persistent status of one campaign level. Member order is
/// load-bearing: statuses persist numerically in the campaign sidecar
/// file (<c>user://campaign.json</c>) — same convention as
/// <c>PlaybackSpeed</c> in <c>user://settings.json</c> — so
/// Untried=0, Lost=1, Won=2, Underway=3 must stay fixed (a new value is
/// appended, never inserted).
/// </summary>
public enum CampaignLevelStatus : byte
{
    /// <summary>Never launched.</summary>
    Untried = 0,
    /// <summary>A game on this level reached an ending that was not a human win.</summary>
    Lost = 1,
    /// <summary>A human win. Terminal.</summary>
    Won = 2,
    /// <summary>Launched, no ending reached yet — exited mid-game or currently playing.</summary>
    Underway = 3,
}

/// <summary>
/// The campaign ladder model: 256 levels labeled <c>00</c>–<c>FF</c>, in
/// four tiers of 64 mapped onto <see cref="Difficulty"/> (Recruit 00–3F …
/// Commander C0–FF). Pure model — Godot-free, persisted via
/// <see cref="CampaignSerializer"/>. The status describes the level's
/// latest attempt: launching puts it <see cref="CampaignLevelStatus.Underway"/>
/// (from Untried or Lost), an ending without a human win marks it Lost,
/// a human win marks it Won, which is terminal.
/// </summary>
public sealed class CampaignProgress
{
    public const int LevelCount = 256;
    public const int TierSize = 64;
    public const int TierCount = 4;

    private readonly CampaignLevelStatus[] _statuses = new CampaignLevelStatus[LevelCount];

    /// <summary>Fresh progress: every level <see cref="CampaignLevelStatus.Untried"/>.</summary>
    public CampaignProgress()
    {
    }

    /// <summary>
    /// Build progress from a persisted status list (deserialize path).
    /// Tolerant by design: shorter lists pad with Untried, extras beyond
    /// <see cref="LevelCount"/> are ignored, and values outside the enum
    /// range degrade to Untried — a damaged file costs at worst some
    /// re-recordable progress, never a crash.
    /// </summary>
    public static CampaignProgress FromStatuses(IReadOnlyList<int> statuses)
    {
        var progress = new CampaignProgress();
        int count = Math.Min(statuses.Count, LevelCount);
        for (int i = 0; i < count; i++)
        {
            progress._statuses[i] = statuses[i] switch
            {
                (int)CampaignLevelStatus.Lost => CampaignLevelStatus.Lost,
                (int)CampaignLevelStatus.Won => CampaignLevelStatus.Won,
                (int)CampaignLevelStatus.Underway => CampaignLevelStatus.Underway,
                _ => CampaignLevelStatus.Untried,
            };
        }
        return progress;
    }

    public CampaignLevelStatus StatusOf(int level)
    {
        ValidateLevel(level);
        return _statuses[level];
    }

    /// <summary>Mark a level launched (Untried | Lost → Underway). Won is
    /// terminal and stays Won. Returns true iff the status changed (caller saves).</summary>
    public bool MarkUnderway(int level) => Apply(level, LevelStatusRules.Launched);

    /// <summary>Mark a level's game ended without a human win
    /// (Untried | Underway → Lost). Won is terminal and stays Won. Returns
    /// true iff the status changed (caller saves).</summary>
    public bool MarkLost(int level) => Apply(level, LevelStatusRules.Lost);

    /// <summary>
    /// Bring the ladder in line with the stored attempts: a level marked
    /// <see cref="CampaignLevelStatus.Lost"/> that has an <em>unfinished</em>
    /// attempt stored is really <see cref="CampaignLevelStatus.Underway"/>
    /// (a file written before Underway existed marked every launch Lost).
    /// Won is terminal. Returns the number of levels changed (caller saves
    /// when non-zero).
    /// </summary>
    public int ReconcileWithAttempts(IEnumerable<AttemptEntry> attempts)
    {
        int changed = 0;
        foreach (AttemptEntry attempt in attempts)
        {
            if (attempt.IsFinished) continue;
            if (!CampaignAttempts.IsValidLevel(attempt.Key)) continue;
            if (_statuses[attempt.Key] != CampaignLevelStatus.Lost) continue;
            _statuses[attempt.Key] = CampaignLevelStatus.Underway;
            changed++;
        }
        return changed;
    }

    private bool Apply(int level, Func<CampaignLevelStatus, CampaignLevelStatus?> rule)
    {
        ValidateLevel(level);
        CampaignLevelStatus? next = rule(_statuses[level]);
        if (next == null) return false;
        _statuses[level] = next.Value;
        return true;
    }

    /// <summary>Mark a level won (terminal). Returns true iff the status
    /// changed (caller saves).</summary>
    public bool MarkWon(int level) => Apply(level, LevelStatusRules.Won);

    /// <summary>Total levels won, for the «won» / 256 header stat.</summary>
    public int WonCount
    {
        get
        {
            int count = 0;
            foreach (CampaignLevelStatus s in _statuses)
            {
                if (s == CampaignLevelStatus.Won) count++;
            }
            return count;
        }
    }

    /// <summary>Won count within one tier (0..3), for the per-tier
    /// «won» / 64 header stat.</summary>
    public int TierWonCount(int tier)
    {
        if (tier is < 0 or >= TierCount)
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier,
                $"Campaign tier must be 0..{TierCount - 1}.");
        }
        int count = 0;
        for (int i = tier * TierSize; i < (tier + 1) * TierSize; i++)
        {
            if (_statuses[i] == CampaignLevelStatus.Won) count++;
        }
        return count;
    }

    /// <summary>The "next up" level: lowest level not yet won (the one hex
    /// drawn with the thick outline). Null once all 256 are won.</summary>
    public int? NextUp
    {
        get
        {
            for (int i = 0; i < LevelCount; i++)
            {
                if (_statuses[i] != CampaignLevelStatus.Won) return i;
            }
            return null;
        }
    }

    /// <summary>Snapshot of all statuses as ints (serialize path).</summary>
    public int[] ToStatusArray()
    {
        var result = new int[LevelCount];
        for (int i = 0; i < LevelCount; i++) result[i] = (int)_statuses[i];
        return result;
    }

    /// <summary>Tier difficulty of a level — the high hex digit pair:
    /// 00–3F Recruit, 40–7F Soldier, 80–BF Captain, C0–FF Commander.
    /// Applied as the HUMAN slot's handicap when launching the level.</summary>
    public static Difficulty DifficultyForLevel(int level)
    {
        ValidateLevel(level);
        return (Difficulty)(level / TierSize);
    }

    /// <summary>Display label: two-digit uppercase hex ("00".."FF").</summary>
    public static string LabelFor(int level)
    {
        ValidateLevel(level);
        return level.ToString("X2");
    }

    /// <summary>Level → master-seed mapping, read from the baked winnable-seed
    /// table (<see cref="CampaignSeeds.ByLevel"/>): every level's seed carries a
    /// proof that the level's human slot can win at Soldier difficulty. Levels
    /// whose original map (seed = level number) already proved winnable keep it;
    /// the rest carry a searched replacement. See <c>CAMPAIGN_SEEDS.md</c> for
    /// the regeneration runbook.</summary>
    public static int SeedForLevel(int level)
    {
        ValidateLevel(level);
        return CampaignSeeds.ByLevel[level];
    }

    /// <summary>Exact number of levels each complication mode gets in every
    /// Soldier+ tier (<see cref="LevelDerivation.ComplicationLevelsPerModePerTier"/>).</summary>
    public const int ComplicationLevelsPerModePerTier = LevelDerivation.ComplicationLevelsPerModePerTier;

    /// <summary>Game mode for a campaign level. Complication modes are
    /// later-game challenges: never in the Recruit tier, and every Soldier+
    /// tier holds exactly <see cref="ComplicationLevelsPerModePerTier"/> levels
    /// of each mode in the rotation. Deterministic — same level always yields
    /// the same mode — via a tier-seeded shuffle of the tier's level offsets
    /// sliced per mode, with a magic offset distinct from the map-gen
    /// (2671/40503), roster (6151/24593) and slot-hash draws so it doesn't
    /// track them. Integer-only (no floats — Model rule).</summary>
    public static GameMode ModeForLevel(int level) => ModeForLevel(level, LevelDerivation.ComplicationModes);

    /// <summary>Rotation-explicit overload backing <see cref="ModeForLevel(int)"/>.
    /// Public so tests can pin extension-stability: because modes take
    /// consecutive slices of one tier shuffle, any prefix of the rotation
    /// yields the same assignments for its modes as the full rotation.</summary>
    public static GameMode ModeForLevel(int level, IReadOnlyList<GameMode> rotation)
    {
        ValidateLevel(level);
        if (DifficultyForLevel(level) < Difficulty.Soldier) return GameMode.Freeform;
        int tier = level / TierSize;
        return LevelDerivation.ModeForSlot(
            ShuffledPositionInTier(tier, level - tier * TierSize), rotation);
    }

    /// <summary>Position of a tier-relative level offset in the tier's
    /// Fisher–Yates shuffle (same seeded-<see cref="DeterministicRng"/> idiom as
    /// <see cref="ComputeRoster"/>, distinct offset domain: tier, not level).</summary>
    private static int ShuffledPositionInTier(int tier, int offset)
    {
        var rng = new DeterministicRng(unchecked(tier * 8209 + 49157));
        int[] order = new int[TierSize];
        for (int i = 0; i < TierSize; i++) order[i] = i;
        for (int i = TierSize - 1; i > 0; i--)
        {
            int j = rng.NextBounded(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        return Array.IndexOf(order, offset);
    }

    /// <summary>The tree/mountain/gold/unclaimed densities and territory clumping for a
    /// campaign level — <see cref="LevelDerivation.DrawMapGenOptions"/> on a
    /// per-level rng. Deterministic — same level always yields the same
    /// options — and decorrelated from both the freeform steppers and the map seed, so a
    /// level's terrain is a fixed part of its identity.</summary>
    public static MapGenOptions MapGenOptionsForLevel(int level)
    {
        ValidateLevel(level);
        // Per-level rng offset off the level number so it doesn't track the
        // map seed (= level) or the roster draw.
        return LevelDerivation.DrawMapGenOptions(
            new DeterministicRng(unchecked(level * 2671 + 40503)), ModeForLevel(level));
    }

    /// <summary>Which roster slot the human occupies for a campaign level.
    /// Deterministic and stable forever, always in
    /// <c>[0, playerCount)</c>, spread across slots (no trivial 0,1,2… cycle),
    /// so a given level always plays byte-identically while the human's start
    /// varies across the ladder. <paramref name="playerCount"/> is the active
    /// roster size; the result is always a real color slot, never neutral
    /// (<c>PlayerId.None</c> is not a roster slot). Integer-only (no floats —
    /// Model rule).</summary>
    public static int HumanSlotForLevel(int level, int playerCount)
    {
        ValidateLevel(level);
        if (playerCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(playerCount), playerCount,
                "Player count must be >= 1.");
        }
        // Knuth-style multiplicative hash, decorrelated from the map seed
        // (= level) and from the per-level map-gen draw, mod playerCount for a
        // stable spread across slots.
        uint h = unchecked((uint)level * 2654435761u);
        return (int)(h % (uint)playerCount);
    }

    /// <summary>Smallest campaign roster. A 2-player start splits the board at
    /// parity, so the &gt;50% claim-victory tier is reachable almost
    /// immediately; three players keep the ladder a real game at every rung.</summary>
    public const int MinPlayers = 3;

    /// <summary>How many roster sizes the ladder fields (3..6).</summary>
    private const int RosterSizeCount = 4;

    /// <summary>Number of players in a campaign level — a weighted-random 3..6
    /// derived from the level, so not every level fields all six colors. Stable
    /// forever per level.</summary>
    public static int PlayerCountForLevel(int level)
    {
        ValidateLevel(level);
        return ComputeRoster(level).ActiveSlots.Length;
    }

    /// <summary>The active color slots for a campaign level — a deterministic
    /// sorted subset of [0,6) of size <see cref="PlayerCountForLevel"/>. Returns
    /// a fresh array (callers may mutate).</summary>
    public static int[] ActiveColorSlotsForLevel(int level)
    {
        ValidateLevel(level);
        return ComputeRoster(level).ActiveSlots;
    }

    /// <summary>The human's actual color slot (0..5) for a campaign level —
    /// always one of <see cref="ActiveColorSlotsForLevel"/>, picked via the
    /// multiplicative hash within the active set so it stays spread across the ladder.</summary>
    public static int HumanColorSlotForLevel(int level)
    {
        ValidateLevel(level);
        return ComputeRoster(level).HumanSlot;
    }

    /// <summary>The per-level roster rng: same seeded-<see cref="DeterministicRng"/>
    /// idiom as <see cref="MapGenOptionsForLevel"/> with a distinct offset, so the
    /// player set is decorrelated from both the map seed (= level) and the
    /// terrain-density draw.</summary>
    private static DeterministicRng RosterRng(int level) =>
        new DeterministicRng(unchecked(level * 6151 + 24593));

    /// <summary>The level's weighted player-count draw
    /// (<see cref="LevelDerivation.RawPlayerCountDraw"/>), before the
    /// <see cref="MinPlayers"/> re-apportionment. It is the roster rng's first
    /// draw, so <see cref="ComputeRoster"/> reads it straight off the shared
    /// stream.</summary>
    private static int RawPlayerCountDraw(int level) =>
        LevelDerivation.RawPlayerCountDraw(RosterRng(level));

    /// <summary>Rank of a level among the ladder's two-drawing levels (0 for
    /// the lowest such level), which deals them their replacement sizes in
    /// turn. Only meaningful for a level that drew 2.</summary>
    private static int TwoDrawOrdinal(int level)
    {
        int ordinal = 0;
        for (int i = 0; i < level; i++)
        {
            if (RawPlayerCountDraw(i) < MinPlayers) ordinal++;
        }
        return ordinal;
    }

    /// <summary>Deterministic per-level roster: a weighted-random count of distinct
    /// color slots, with the human at one of them. Integer-only (no floats — Model
    /// rule) and reproducible forever — a level's terrain is unchanged by it; only
    /// who plays the level varies. All draws come from one <see cref="RosterRng"/>
    /// in a fixed order so the stream never shifts.</summary>
    private static (int[] ActiveSlots, int HumanSlot) ComputeRoster(int level)
    {
        DeterministicRng rng = RosterRng(level);
        int count = LevelDerivation.RawPlayerCountDraw(rng);

        // The weighted draw can land on 2, a size the ladder does not field
        // (see MinPlayers). Those levels are dealt the four legal sizes in
        // turn — the nth two-drawing level takes 3 + n % 4 — so the
        // replacements spread evenly instead of piling onto one size. Applied
        // after the draw, like the clumping clamps in MapGenOptionsForLevel,
        // and the shuffle below consumes a fixed number of draws whatever the
        // count, so every other level's roster is untouched.
        if (count < MinPlayers)
        {
            count = MinPlayers + TwoDrawOrdinal(level) % RosterSizeCount;
        }

        int[] active = LevelDerivation.DrawActiveSlots(rng, count);
        int humanSlot = active[HumanSlotForLevel(level, count)];
        return (active, humanSlot);
    }

    private static void ValidateLevel(int level)
    {
        if (level is < 0 or >= LevelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level,
                $"Campaign level must be 0..{LevelCount - 1}.");
        }
    }
}
