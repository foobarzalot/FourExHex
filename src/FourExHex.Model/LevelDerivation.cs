// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;

/// <summary>
/// The rng-driven cores every "ladder" derives a level's identity from —
/// terrain densities, roster size and colors, the complication-mode
/// rotation — shared by the campaign (<see cref="CampaignProgress"/>, keyed
/// by level number) and the calendar (<see cref="CalendarDay"/>, keyed by
/// date). Each ladder seeds its own <see cref="DeterministicRng"/> per draw
/// and owns any ladder-specific post-processing; the cores themselves consume
/// a fixed number of draws for a given input so a ladder's stream never
/// shifts. Integer-only (no floats — Model rule).
/// </summary>
public static class LevelDerivation
{
    /// <summary>Exact number of levels each complication mode gets in every
    /// Soldier+ campaign tier — and, for the calendar, each mode's share of
    /// days out of <see cref="CampaignProgress.TierSize"/>. The rotation size
    /// times this must stay ≤ <see cref="CampaignProgress.TierSize"/>.</summary>
    public const int ComplicationLevelsPerModePerTier = 6;

    /// <summary>The complication rotation. Modes are assigned as consecutive
    /// <see cref="ComplicationLevelsPerModePerTier"/>-sized slices of a
    /// per-ladder draw, so appending a future mode here consumes the next
    /// slice and never moves existing assignments (the campaign's baked
    /// winnable seeds stay valid).</summary>
    public static readonly IReadOnlyList<GameMode> ComplicationModes = new[]
    {
        GameMode.RisingTides,
        GameMode.FogOfWar,
        GameMode.VikingRaiders,
    };

    /// <summary>Which complication (or Freeform) a slot of a 64-wide draw
    /// maps to: slot <c>s</c> in <c>[0, 64)</c> → mode <c>s / 6</c> of
    /// <paramref name="rotation"/>, Freeform past the rotation's end.</summary>
    public static GameMode ModeForSlot(int slot, IReadOnlyList<GameMode> rotation)
    {
        int index = slot / ComplicationLevelsPerModePerTier;
        return index < rotation.Count ? rotation[index] : GameMode.Freeform;
    }

    // Terrain densities. Mountains/gold are present at fixed odds and use a
    // single "on" density; trees vary across a small set so forest cover is
    // part of a level's identity too.
    private const int MountainChance = 55; // %; mountains slightly common
    private const int GoldChance = 45;     // %; gold the rarer prize
    private const int MountainOnDensity = 10; // % of land when mountains present
    private const int GoldOnDensity = 5;      // % of land when gold present

    /// <summary>Minimum territory clumping for a Viking Raiders level.
    /// Fragmented starts are near-unwinnable in that mode (10-game all-AI
    /// probes: AI survival ~20% at clumping ≤75, ~80% at ≥90 — every fragment
    /// is coastline, so raiders eat the board).</summary>
    private const int VikingMinClumpingFactor = 90;

    /// <summary>Territory clumping for a Fog of War level. Fog plays best as
    /// one compact blob per player exploring fogged unclaimed ground, so fog
    /// levels ignore the drawn clumping entirely and lock to 100 — which also
    /// pins every one of them to the top of <see cref="NeutralForClumping"/>
    /// (75% unclaimed).</summary>
    private const int FogClumpingFactor = 100;

    /// <summary>The clumping→unclaimed coupling: unclaimed (neutral) land
    /// plays well only with few, large territories, so the unclaimed share is
    /// a pure function of the final clumping stop — no rng draw of its own —
    /// and stops below 90 get none.</summary>
    public static int NeutralForClumping(int clumping) => clumping switch
    {
        90 => 50,
        95 => 60,
        100 => 75,
        _ => 0,
    };

    /// <summary>The tree/mountain/gold/unclaimed densities and territory
    /// clumping for a level, from four sequential draws on
    /// <paramref name="rng"/> (mountains, gold, trees, clumping — the clumping
    /// draw goes last). Mountains/gold are present at fixed odds (and a fixed
    /// density when present); trees vary across {0, 5, 10}% of land; clumping
    /// is drawn from the shared nonlinear stop set — except Viking Raiders
    /// levels, whose draw clamps to ≥<see cref="VikingMinClumpingFactor"/>,
    /// and Fog of War levels, which lock to <see cref="FogClumpingFactor"/>.
    /// Freeform and Fog of War levels then derive their unclaimed share from
    /// the final clumping via <see cref="NeutralForClumping"/>; the other
    /// complication modes never get any. The clamps apply after the full
    /// draw, so the stream is the same whatever the mode.</summary>
    public static MapGenOptions DrawMapGenOptions(DeterministicRng rng, GameMode mode)
    {
        int mountains = rng.NextBounded(100) < MountainChance ? MountainOnDensity : 0;
        int gold = rng.NextBounded(100) < GoldChance ? GoldOnDensity : 0;
        int trees = 5 * rng.NextBounded(0, 3); // {0, 5, 10}
        int clumping = MapGenOptions.ClumpingFactorStops[
            rng.NextBounded(MapGenOptions.ClumpingFactorStops.Length)];
        if (mode == GameMode.VikingRaiders)
        {
            clumping = Math.Max(clumping, VikingMinClumpingFactor);
        }
        if (mode == GameMode.FogOfWar)
        {
            clumping = FogClumpingFactor;
        }
        int neutral = mode == GameMode.Freeform || mode == GameMode.FogOfWar
            ? NeutralForClumping(clumping)
            : 0;
        return new MapGenOptions(
            TreeDensity: trees, MountainDensity: mountains, GoldDensity: gold,
            ClumpingFactor: clumping, NeutralDensity: neutral);
    }

    /// <summary>The weighted player-count draw (one draw): weight a count of
    /// c by (c-1), so 6 is the plurality, then 5, 4, 3, with 2 the least
    /// likely. Total weight = sum(1..slotCount-1) = slotCount*(slotCount-1)/2
    /// (= 15 for 6). A ladder that does not field 2-player levels
    /// re-apportions a 2 itself (see <see cref="CampaignProgress.MinPlayers"/>).</summary>
    public static int RawPlayerCountDraw(DeterministicRng rng)
    {
        int slotCount = GameSettings.PlayerConfig.Length; // 6
        int totalWeight = slotCount * (slotCount - 1) / 2;
        int draw = rng.NextBounded(totalWeight);
        int acc = 0;
        for (int c = slotCount; c >= 2; c--)
        {
            acc += c - 1;
            if (draw < acc) return c;
        }
        return 2;
    }

    /// <summary>A deterministic sorted subset of <paramref name="count"/>
    /// color slots out of [0,6): a Fisher–Yates shuffle of the slot indices
    /// (a fixed slotCount-1 draws whatever the count), take the first
    /// <paramref name="count"/>, sort ascending so the roster order (and thus
    /// map-gen owner assignment) is canonical and stable. Returns a fresh
    /// array (callers may mutate).</summary>
    public static int[] DrawActiveSlots(DeterministicRng rng, int count)
    {
        int slotCount = GameSettings.PlayerConfig.Length; // 6
        int[] order = new int[slotCount];
        for (int i = 0; i < slotCount; i++) order[i] = i;
        for (int i = slotCount - 1; i > 0; i--)
        {
            int j = rng.NextBounded(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        int[] active = new int[count];
        Array.Copy(order, active, count);
        Array.Sort(active);
        return active;
    }

    /// <summary>A 32-bit integer avalanche (xorshift-multiply, the
    /// "lowbias32" pattern): a bijection on <c>uint</c> in which every input
    /// bit affects every output bit, so adjacent keys (consecutive dates)
    /// land on uncorrelated seeds spanning the full 32-bit range. Integer
    /// math only.</summary>
    public static int Avalanche32(uint x)
    {
        unchecked
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return (int)x;
        }
    }
}
